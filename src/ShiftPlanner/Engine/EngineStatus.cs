namespace ShiftPlanner.Engine;

public enum EngineState { Idle, Running, Paused, Completed, Stopped, Faulted }

public enum WorkerState { Idle, Running, Paused, Finished, Stopped, Faulted }

public class WorkerStatus
{
    public int WorkerId { get; init; }
    public int ManagedThreadId { get; set; }
    public volatile WorkerState State = WorkerState.Idle;
    public long NodesExplored;
    public long SolutionsFound;
    public int WorkItemsProcessed;
    public int CurrentWorkItemId;

    public WorkerStatus Snapshot() => new()
    {
        WorkerId = WorkerId,
        ManagedThreadId = ManagedThreadId,
        State = State,
        NodesExplored = Interlocked.Read(ref NodesExplored),
        SolutionsFound = Interlocked.Read(ref SolutionsFound),
        WorkItemsProcessed = WorkItemsProcessed,
        CurrentWorkItemId = CurrentWorkItemId
    };
}

public class EngineStatus
{
    public EngineState State { get; init; }
    public RunMode Mode { get; init; }
    public TimeSpan Elapsed { get; init; }
    public long TotalSolutionsFound { get; init; }
    public long TotalNodesExplored { get; init; }
    public int TotalWorkItems { get; init; }
    public int CompletedWorkItems { get; init; }
    public string StopReason { get; init; } = string.Empty;
    public string? LogFilePath { get; init; }
    public IReadOnlyList<WorkerStatus> Workers { get; init; } = [];
}
