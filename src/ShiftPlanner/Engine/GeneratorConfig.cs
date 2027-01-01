namespace ShiftPlanner.Engine;

public enum RunMode
{
    Unlimited,
    Limit,
    Timeout
}

public class GeneratorConfig
{
    public RunMode Mode { get; set; } = RunMode.Unlimited;
    public long SolutionLimit { get; set; } = 10;
    public double TimeoutSeconds { get; set; } = 10.0;
    public int WorkerCount { get; set; } = Math.Max(1, Environment.ProcessorCount);
    public int MaxStoredSolutions { get; set; } = 1000;
    public string? LogDirectory { get; set; }
}
