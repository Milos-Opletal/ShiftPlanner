using System.Text;

namespace ShiftPlanner.IO;

/// <summary>
/// Thread-safe, crash-resilient logger writing to a unique per-run file (safe for multiple instances).
/// </summary>
public sealed class RunLogger : IDisposable
{
    private readonly object _lock = new();
    private readonly FileStream _fileStream;
    private readonly StreamWriter _writer;
    private readonly int _processId;
    private bool _disposed;

    public string LogFilePath { get; }

    public RunLogger(string? logDirectory = null)
    {
        _processId = Environment.ProcessId;
        string dir = string.IsNullOrWhiteSpace(logDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "logs")
            : logDirectory;

        Directory.CreateDirectory(dir);

        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        LogFilePath = Path.Combine(dir, $"run_{timestamp}_pid{_processId}.log");

        _fileStream = new FileStream(LogFilePath, FileMode.Create, FileAccess.Write, FileShare.Read);
        _writer = new StreamWriter(_fileStream, Encoding.UTF8) { AutoFlush = true };

        Log("INIT", $"Log session started. PID={_processId}, Cores={Environment.ProcessorCount}", flushToDisk: true);
    }

    public void Log(string eventType, string message, int? workerId = null, bool flushToDisk = false)
    {
        lock (_lock)
        {
            if (_disposed) return;

            string time = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            string workerTag = workerId.HasValue ? $"Worker-{workerId.Value}" : "Coordinator";
            int threadId = Environment.CurrentManagedThreadId;

            _writer.WriteLine($"{time} | PID={_processId} | TID={threadId} | {workerTag,-11} | {eventType,-10} | {message}");

            if (flushToDisk)
            {
                _writer.Flush();
                _fileStream.Flush(flushToDisk: true);
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _writer.Flush();
            _fileStream.Flush(flushToDisk: true);
            _writer.Dispose();
            _fileStream.Dispose();
        }
    }
}
