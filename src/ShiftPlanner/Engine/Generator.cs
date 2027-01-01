using System.Collections.Concurrent;
using System.Diagnostics;
using ShiftPlanner.IO;
using ShiftPlanner.Models;
using ShiftPlanner.Rules;

namespace ShiftPlanner.Engine;

/// <summary>
/// Parallel hospital shift scheduler using backtracking across OS worker threads.
/// Synchronization primitives:
///   1. ConcurrentQueue         - distributes disjoint Day-1 starting schedules (no duplicate work).
///   2. ManualResetEventSlim    - pauses/resumes all workers with 0% CPU while paused.
///   3. CancellationTokenSource - stops workers cleanly on Stop, Restart, Limit, or Timeout.
///   4. Interlocked + lock      - thread-safe counters and solution storage.
/// </summary>
public class Generator : IDisposable
{
    public string ProblemName { get; set; } = "Hospital Schedule";
    public int DayCount { get; set; }
    public Weekday StartWeekday { get; set; } = Weekday.Monday;
    public HashSet<Doctor> Doctors { get; set; } = new();
    public List<DayRequirement> DayRequirements { get; set; } = new();
    public List<Rule> Rules { get; set; } = new();
    public GeneratorConfig Config { get; set; } = new();

    private readonly object _lifecycleLock = new();
    private readonly object _solutionsLock = new();
    private readonly ManualResetEventSlim _pauseGate = new(initialState: true);
    private CancellationTokenSource? _cts;
    private ConcurrentQueue<WorkItem> _workQueue = new();

    private readonly Stopwatch _stopwatch = new();
    private readonly List<Schedule> _storedSolutions = new();
    private Schedule? _bestSchedule;
    private List<Thread> _workerThreads = new();
    private WorkerStatus[] _workers = [];
    private List<List<Doctor>>[][] _shiftCandidates = [];
    private RunLogger? _logger;

    private EngineState _state = EngineState.Idle;
    private string _stopReason = string.Empty;
    private bool _userStopped;
    private bool _limitReached;
    private int _activeWorkers;
    private int _totalWorkItems;
    private int _completedWorkItems;
    private long _totalSolutionsFound;
    private long _totalNodesExplored;

    public void SetUniformRequirement(int doctorsPerShift, Dictionary<Certification, int>? requiredCerts = null)
    {
        DayRequirements = new List<DayRequirement>(DayCount);
        for (int d = 0; d < DayCount; d++)
        {
            var dayReq = new ShiftRequirement(doctorsPerShift, requiredCerts != null ? new(requiredCerts) : null);
            var nightReq = new ShiftRequirement(doctorsPerShift, requiredCerts != null ? new(requiredCerts) : null);
            DayRequirements.Add(new DayRequirement(dayReq, nightReq));
        }
    }

    public ValidationResult Validate() => ProblemValidator.Validate(this);

    public ValidationResult Start()
    {
        lock (_lifecycleLock)
        {
            if (_state is EngineState.Running or EngineState.Paused)
                throw new InvalidOperationException("Výpočet již běží. Použijte Pause, Stop nebo Restart.");

            var validation = Validate();
            if (!validation.IsValid)
            {
                _state = EngineState.Idle;
                return validation;
            }

            ResetState();

            _logger?.Dispose();
            _logger = new RunLogger(Config.LogDirectory);
            _logger.Log("START",
                $"Problem='{ProblemName}', Days={DayCount}, Doctors={Doctors.Count}, Mode={Config.Mode}, Workers={Config.WorkerCount}",
                flushToDisk: true);

            // 1. Precompute valid doctor teams for every (day, shift)
            _shiftCandidates = BuildShiftCandidates();

            // 2. Create one independent WorkItem for each valid Day 0 (day + night) combination
            var workItems = CreateDayZeroWorkItems();
            if (workItems.Count == 0)
            {
                _state = EngineState.Completed;
                _stopReason = "Prohledán celý stavový prostor (0 řešení).";
                _logger.Log("COMPLETE", _stopReason, flushToDisk: true);
                return validation;
            }

            // 3. Put all WorkItems into the thread-safe queue and start worker threads
            _workQueue = new ConcurrentQueue<WorkItem>(workItems);
            _totalWorkItems = workItems.Count;

            _cts = new CancellationTokenSource();
            if (Config.Mode == RunMode.Timeout && Config.TimeoutSeconds > 0)
                _cts.CancelAfter(TimeSpan.FromSeconds(Config.TimeoutSeconds));

            _pauseGate.Set();
            _state = EngineState.Running;
            _stopwatch.Restart();

            int workerCount = Math.Min(Math.Max(1, Config.WorkerCount), workItems.Count);
            _activeWorkers = workerCount;
            _workers = new WorkerStatus[workerCount];
            _workerThreads = new List<Thread>(workerCount);

            _logger.Log("DISPATCH", $"Created {_totalWorkItems} work items for {workerCount} workers.", flushToDisk: true);

            for (int i = 0; i < workerCount; i++)
            {
                var status = new WorkerStatus { WorkerId = i + 1 };
                _workers[i] = status;

                var thread = new Thread(() => WorkerLoop(status, _cts.Token))
                {
                    Name = $"SchedulerWorker-{status.WorkerId}"
                };
                _workerThreads.Add(thread);
                thread.Start();
            }

            return validation;
        }
    }

    public void Pause()
    {
        lock (_lifecycleLock)
        {
            if (_state != EngineState.Running) return;
            _pauseGate.Reset();
            _stopwatch.Stop();
            _state = EngineState.Paused;
            _logger?.Log("PAUSE", "Computation paused by user.", flushToDisk: true);
        }
    }

    public void Resume()
    {
        lock (_lifecycleLock)
        {
            if (_state != EngineState.Paused) return;
            _state = EngineState.Running;
            _stopwatch.Start();
            _pauseGate.Set();
            _logger?.Log("RESUME", "Computation resumed by user.", flushToDisk: true);
        }
    }

    public void Stop()
    {
        List<Thread> threads;
        lock (_lifecycleLock)
        {
            if (_state is not (EngineState.Running or EngineState.Paused)) return;

            _userStopped = true;
            _stopReason = "Ukončeno uživatelem.";
            _cts?.Cancel();
            _pauseGate.Set(); // Wake paused workers so they exit immediately
            threads = new List<Thread>(_workerThreads);
            _logger?.Log("STOP", "Stop requested by user.", flushToDisk: true);
        }

        foreach (var thread in threads)
            if (thread.IsAlive) thread.Join();

        lock (_lifecycleLock)
        {
            _stopwatch.Stop();
            _state = EngineState.Stopped;
            _logger?.Log("STOPPED", $"All workers terminated. Solutions={_totalSolutionsFound}", flushToDisk: true);
        }
    }

    public ValidationResult Restart()
    {
        Stop();
        return Start();
    }

    public void WaitForCompletion()
    {
        List<Thread> threads;
        lock (_lifecycleLock)
            threads = new List<Thread>(_workerThreads);

        foreach (var thread in threads)
            if (thread.IsAlive) thread.Join();
    }

    public EngineStatus GetStatus() => new()
    {
        State = _state,
        Mode = Config.Mode,
        Elapsed = _stopwatch.Elapsed,
        TotalSolutionsFound = Interlocked.Read(ref _totalSolutionsFound),
        TotalNodesExplored = Interlocked.Read(ref _totalNodesExplored),
        TotalWorkItems = _totalWorkItems,
        CompletedWorkItems = _completedWorkItems,
        StopReason = _stopReason,
        LogFilePath = _logger?.LogFilePath,
        Workers = _workers.Select(w => w.Snapshot()).ToList()
    };

    public List<Schedule> GetStoredSolutions()
    {
        lock (_solutionsLock) return new List<Schedule>(_storedSolutions);
    }

    public Schedule? GetBestSolution()
    {
        lock (_solutionsLock) return _bestSchedule;
    }

    // =========================================================================
    // Worker execution & simple recursive backtracking
    // =========================================================================

    private void WorkerLoop(WorkerStatus worker, CancellationToken token)
    {
        worker.ManagedThreadId = Environment.CurrentManagedThreadId;
        worker.State = WorkerState.Running;
        _logger?.Log("WORKER_UP", "Worker thread started.", worker.WorkerId);

        try
        {
            while (!token.IsCancellationRequested)
            {
                WaitIfPaused(worker, token);
                if (token.IsCancellationRequested || !_workQueue.TryDequeue(out var item))
                    break;

                worker.CurrentWorkItemId = item.Id;
                SearchSubtree(item.Schedule, item.NextSlot, worker, token);

                worker.WorkItemsProcessed++;
                Interlocked.Increment(ref _completedWorkItems);
            }

            worker.State = _userStopped ? WorkerState.Stopped : WorkerState.Finished;
            _logger?.Log("WORKER_END",
                $"State={worker.State}, Items={worker.WorkItemsProcessed}, Nodes={worker.NodesExplored}, Solutions={worker.SolutionsFound}",
                worker.WorkerId);
        }
        catch (OperationCanceledException)
        {
            worker.State = _userStopped ? WorkerState.Stopped : WorkerState.Finished;
            _logger?.Log("WORKER_END", $"Cancelled ({worker.State}).", worker.WorkerId);
        }
        catch (Exception ex)
        {
            worker.State = WorkerState.Faulted;
            _state = EngineState.Faulted;
            _stopReason = $"Chyba ve vlákně Worker-{worker.WorkerId}: {ex.Message}";
            _logger?.Log("ERROR", ex.ToString(), worker.WorkerId, flushToDisk: true);
        }
        finally
        {
            if (Interlocked.Decrement(ref _activeWorkers) == 0)
                FinalizeRun();
        }
    }

    private void SearchSubtree(Schedule schedule, int slot, WorkerStatus worker, CancellationToken token)
    {
        if (slot == DayCount * 2)
        {
            if (CheckCompleteRules(schedule))
                RecordSolution(schedule, worker);
            return;
        }

        int day = slot / 2;
        int shift = slot % 2;

        foreach (var team in _shiftCandidates[day][shift])
        {
            if (token.IsCancellationRequested) return;
            if (!_pauseGate.IsSet) WaitIfPaused(worker, token);

            schedule.SetAssigned(day, shift, team);
            long nodes = Interlocked.Increment(ref worker.NodesExplored);
            Interlocked.Increment(ref _totalNodesExplored);

            if (nodes % 250_000 == 0)
            {
                _logger?.Log("CHECKPOINT",
                    $"Item={worker.CurrentWorkItemId}, Nodes={nodes}, Solutions={worker.SolutionsFound}",
                    worker.WorkerId, flushToDisk: true);
            }

            if (CheckPartialRules(schedule, day, shift))
                SearchSubtree(schedule, slot + 1, worker, token);
        }

        schedule.SetAssigned(day, shift, new List<Doctor>());
    }

    private void WaitIfPaused(WorkerStatus worker, CancellationToken token)
    {
        if (_pauseGate.IsSet) return;

        worker.State = WorkerState.Paused;
        _logger?.Log("W_PAUSE", $"Paused at work item #{worker.CurrentWorkItemId}.", worker.WorkerId);
        _pauseGate.Wait(token);
        worker.State = WorkerState.Running;
        _logger?.Log("W_RESUME", $"Resumed at work item #{worker.CurrentWorkItemId}.", worker.WorkerId);
    }

    private void RecordSolution(Schedule schedule, WorkerStatus worker)
    {
        double score = schedule.CalculateScore(Doctors);
        bool limitHit = false;

        lock (_solutionsLock)
        {
            if (Config.Mode == RunMode.Limit && _totalSolutionsFound >= Config.SolutionLimit)
                return;

            _totalSolutionsFound++;
            Interlocked.Increment(ref worker.SolutionsFound);

            bool store = _storedSolutions.Count < Config.MaxStoredSolutions;
            bool isNewBest = _bestSchedule == null || score > _bestSchedule.Score;

            if (store || isNewBest)
            {
                var snapshot = schedule.Clone();
                snapshot.Score = score;
                if (store) _storedSolutions.Add(snapshot);
                if (isNewBest) _bestSchedule = snapshot;
            }

            if (Config.Mode == RunMode.Limit && _totalSolutionsFound >= Config.SolutionLimit)
            {
                _limitReached = true;
                limitHit = true;
            }
        }

        if (limitHit)
            _cts?.Cancel();
    }

    private bool CheckPartialRules(Schedule schedule, int day, int shift)
    {
        foreach (var rule in Rules)
            if (!rule.CheckPartial(schedule, day, shift)) return false;
        return true;
    }

    private bool CheckCompleteRules(Schedule schedule)
    {
        foreach (var rule in Rules)
            if (!rule.CheckComplete(schedule)) return false;
        return true;
    }

    // =========================================================================
    // Setup helpers
    // =========================================================================

    /// <summary>
    /// Creates one disjoint WorkItem for every valid Day 0 (day shift + night shift) assignment.
    /// </summary>
    private List<WorkItem> CreateDayZeroWorkItems()
    {
        var items = new List<WorkItem>();
        foreach (var dayTeam in _shiftCandidates[0][0])
        {
            foreach (var nightTeam in _shiftCandidates[0][1])
            {
                var schedule = new Schedule(DayCount, StartWeekday);
                schedule.SetAssigned(0, 0, dayTeam);
                if (!CheckPartialRules(schedule, 0, 0)) continue;

                schedule.SetAssigned(0, 1, nightTeam);
                if (!CheckPartialRules(schedule, 0, 1)) continue;

                items.Add(new WorkItem(items.Count + 1, schedule, NextSlot: 2));
            }
        }
        return items;
    }

    private List<List<Doctor>>[][] BuildShiftCandidates()
    {
        var sortedDoctors = Doctors.OrderBy(d => d.Id).ToList();
        var result = new List<List<Doctor>>[DayCount][];

        for (int d = 0; d < DayCount; d++)
        {
            result[d] = new List<List<Doctor>>[2];
            for (int s = 0; s < 2; s++)
            {
                var req = DayRequirements[d][s];
                var available = sortedDoctors.Where(doc => doc.IsAvailable(d, s)).ToList();
                var teams = new List<List<Doctor>>();
                GenerateTeams(available, req, 0, new List<Doctor>(), teams);
                result[d][s] = teams;
            }
        }
        return result;
    }

    private static void GenerateTeams(
        List<Doctor> available, ShiftRequirement req, int start, List<Doctor> current, List<List<Doctor>> output)
    {
        if (current.Count == req.TotalDoctors)
        {
            if (req.IsSatisfiedBy(current))
                output.Add(new List<Doctor>(current));
            return;
        }

        int needed = req.TotalDoctors - current.Count;
        for (int i = start; i <= available.Count - needed; i++)
        {
            current.Add(available[i]);
            GenerateTeams(available, req, i + 1, current, output);
            current.RemoveAt(current.Count - 1);
        }
    }

    private void FinalizeRun()
    {
        _stopwatch.Stop();
        if (_state == EngineState.Faulted) return;
        if (_userStopped) { _state = EngineState.Stopped; return; }

        _stopReason = _limitReached
            ? $"Dosažen limit {Config.SolutionLimit} řešení."
            : (_cts?.IsCancellationRequested == true && Config.Mode == RunMode.Timeout)
                ? $"Vypršel časový limit {Config.TimeoutSeconds} s."
                : "Prohledán celý stavový prostor.";

        _state = EngineState.Completed;
        _logger?.Log("COMPLETE",
            $"{_stopReason} Elapsed={_stopwatch.Elapsed.TotalSeconds:F3}s, Solutions={_totalSolutionsFound}, Nodes={_totalNodesExplored}",
            flushToDisk: true);
    }

    private void ResetState()
    {
        _cts?.Dispose();
        _cts = null;
        _workQueue = new ConcurrentQueue<WorkItem>();
        _workerThreads.Clear();
        _workers = [];
        _storedSolutions.Clear();
        _bestSchedule = null;
        _stopReason = string.Empty;
        _userStopped = false;
        _limitReached = false;
        _activeWorkers = 0;
        _totalWorkItems = 0;
        _completedWorkItems = 0;
        _totalSolutionsFound = 0;
        _totalNodesExplored = 0;
        _stopwatch.Reset();
    }

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
        _pauseGate.Dispose();
        _logger?.Dispose();
    }

    private sealed record WorkItem(int Id, Schedule Schedule, int NextSlot);
}
