namespace JobLease;

internal sealed record NativeError(string Stage, int? Win32Code, string Message);
internal sealed record Observation(string Stage, long ElapsedMs);

internal sealed class ExecutionReport
{
    public int SchemaVersion { get; } = 1;
    public Guid ExecutionId { get; } = Guid.NewGuid();
    public DateTimeOffset StartedUtc { get; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedUtc { get; set; }
    public required string Executable { get; init; }
    public required long TimeoutMs { get; init; }
    public long ElapsedMs { get; set; }
    public bool? SupervisorInExistingJob { get; set; }
    public bool JobCreated { get; set; }
    public bool KillOnCloseConfigured { get; set; }
    public uint? RootPid { get; set; }
    public bool ProcessAssigned { get; set; }
    public bool ProcessResumed { get; set; }
    public uint? PreviousSuspendCount { get; set; }
    public uint? RootExitCode { get; set; }
    public string Status { get; set; } = "infrastructure_error";
    public string? TerminationReason { get; set; }
    public string? TerminationTarget { get; set; }
    public bool TerminationRequested { get; set; }
    public bool TerminationAccepted { get; set; }
    public bool TerminationConfirmed { get; set; }
    public bool? JobEmptyConfirmed { get; set; }
    public uint? RemainingProcesses { get; set; }
    public uint? TotalProcessesObserved { get; set; }
    public int SupervisorExitCode { get; set; } = 125;
    public List<NativeError> Errors { get; } = [];
    public List<Observation> Events { get; } = [];
}
