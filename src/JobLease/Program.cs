using System.Text.Json;
using JobLease;

if (args.Length == 0 || (args.Length == 1 && args[0] is "--help" or "-h"))
{
    Console.WriteLine(CommandLine.Usage);
    return 0;
}
if (!OperatingSystem.IsWindowsVersionAtLeast(10))
{
    Console.Error.WriteLine("JobLease requires Windows 10 / Windows Server 2016 or newer.");
    return 125;
}

try
{
    RunOptions options = CommandLine.Parse(args);
    // Reserve a new report before starting anything; avoid overwriting files.
    using var stream = new FileStream(options.ReportPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
    using var cancel = new CancellationTokenSource();
    ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancel.Cancel(); };
    Console.CancelKeyPress += handler;
    ExecutionReport report;
    try { report = new JobSupervisor().Run(options, cancel.Token); }
    finally { Console.CancelKeyPress -= handler; }
    JsonSerializer.Serialize(stream, report, new JsonSerializerOptions
        { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
    stream.Flush(flushToDisk: true);
    Console.WriteLine($"JobLease: {report.Status}; report={options.ReportPath}");
    return report.SupervisorExitCode;
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"JobLease: {ex.Message}");
    return 125;
}
