using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using static JobLease.NativeMethods;

namespace JobLease;

internal sealed class JobSupervisor
{
    private static readonly TimeSpan CleanupBudget = TimeSpan.FromSeconds(5);
    private const int PollMs = 50;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    internal ExecutionReport Run(RunOptions options, CancellationToken cancellation)
    {
        var report = new ExecutionReport { Executable = options.Executable,
            TimeoutMs = (long)options.Timeout.TotalMilliseconds };
        SafeJobHandle? job = null;
        SafeKernelHandle? process = null, thread = null;
        string stage = "preflight";
        try
        {
            if (!IsProcessInJob(GetCurrentProcess(), IntPtr.Zero, out bool alreadyInJob))
                throw LastError("IsProcessInJob");
            report.SupervisorInExistingJob = alreadyInJob;
            cancellation.ThrowIfCancellationRequested();

            stage = "create_job";
            job = CreateJobObject(IntPtr.Zero, null);
            if (job.IsInvalid) throw LastError("CreateJobObjectW");
            report.JobCreated = true;
            Mark(report, stage);

            stage = "configure_job";
            var limits = new ExtendedLimits { BasicLimitInformation = new BasicLimits { LimitFlags = KillOnJobClose } };
            if (!SetInformationJobObject(job, ExtendedLimitInformation, ref limits,
                    (uint)Marshal.SizeOf<ExtendedLimits>()))
                throw LastError("SetInformationJobObject");
            report.KillOnCloseConfigured = true;
            cancellation.ThrowIfCancellationRequested();

            stage = "create_suspended";
            var startup = new StartupInfo { cb = (uint)Marshal.SizeOf<StartupInfo>() };
            var commandLine = CommandLine.Build(options.Executable, options.Arguments);
            if (!CreateProcess(options.Executable, commandLine, IntPtr.Zero, IntPtr.Zero,
                    false, CreateSuspended, IntPtr.Zero, null, ref startup, out var pi))
                throw LastError("CreateProcessW");
            process = new SafeKernelHandle(pi.hProcess);
            thread = new SafeKernelHandle(pi.hThread);
            report.RootPid = pi.dwProcessId;
            Mark(report, stage);

            stage = "assign_process";
            if (!AssignProcessToJobObject(job, process))
                throw LastError("AssignProcessToJobObject");
            report.ProcessAssigned = true;
            Mark(report, stage);
            cancellation.ThrowIfCancellationRequested();

            // Deadline includes setup; never resume after it has already expired.
            if (_clock.Elapsed >= options.Timeout)
            {
                report.Status = "timeout";
                report.SupervisorExitCode = 124;
                Drain(job, process, report, "timeout");
                return report;
            }

            stage = "resume_thread";
            uint previous = ResumeThread(thread);
            if (previous == uint.MaxValue) throw LastError("ResumeThread");
            report.PreviousSuspendCount = previous;
            if (previous != 1)
                throw new InvalidOperationException($"Unexpected suspend count: {previous}; expected exactly one.");
            report.ProcessResumed = true;
            Mark(report, stage);

            // Track the whole job, not just the root. No external PIDs are reopened.
            stage = "monitor_job";
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                if (ReadAccounting(job, report) == 0)
                {
                    stage = "read_root_exit";
                    ReadRootExit(process, report, 1000);
                    report.Status = "completed";
                    report.SupervisorExitCode = report.RootExitCode == 0 ? 0 : 10;
                    Mark(report, "job_empty");
                    return report;
                }
                TimeSpan remaining = options.Timeout - _clock.Elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    report.Status = "timeout";
                    report.SupervisorExitCode = 124;
                    Drain(job, process, report, "timeout");
                    return report;
                }
                cancellation.WaitHandle.WaitOne((int)Math.Min(PollMs, Math.Max(1, remaining.TotalMilliseconds)));
            }
        }
        catch (OperationCanceledException)
        {
            report.Status = "cancelled";
            report.SupervisorExitCode = 130;
            if (process is not null) Drain(job, process, report, "cancelled");
        }
        catch (Exception ex)
        {
            Record(report, stage, ex);
            report.Status = "infrastructure_error";
            report.SupervisorExitCode = 125;
            if (process is not null) Drain(job, process, report, "launch_or_monitor_error");
        }
        finally
        {
            // Closing the job is the fallback. The report never claims confirmation from CloseHandle alone.
            thread?.Dispose();
            process?.Dispose();
            job?.Dispose();
            report.FinishedUtc = DateTimeOffset.UtcNow;
            report.ElapsedMs = _clock.ElapsedMilliseconds;
        }
        return report;
    }

    private void Drain(SafeJobHandle? job, SafeKernelHandle process, ExecutionReport report, string reason)
    {
        report.TerminationReason = reason;
        report.TerminationRequested = true;
        report.TerminationTarget = report.ProcessAssigned ? "job" : "unassigned_root";
        Mark(report, "termination_requested");
        try
        {
            if (report.ProcessAssigned)
            {
                if (job is null) throw new InvalidOperationException("Assigned job handle is missing.");
                if (!TerminateJobObject(job, 125)) throw LastError("TerminateJobObject");
                report.TerminationAccepted = true;
                var cleanup = Stopwatch.StartNew();
                while (ReadAccounting(job, report) != 0)
                {
                    if (cleanup.Elapsed >= CleanupBudget)
                        throw new TimeoutException("Job drain was not confirmed within cleanup budget.");
                    Thread.Sleep(PollMs);
                }
                report.TerminationConfirmed = true;
                Mark(report, "job_empty");
                ReadRootExit(process, report, 1000);
            }
            else
            {
                if (!TerminateProcess(process, 125))
                {
                    var error = LastError("TerminateProcess");
                    // Assignment may itself have terminated the child. Observe the original handle.
                    if (WaitForSingleObject(process, 0) != WaitSignaled) throw error;
                    Record(report, "unassigned_root_already_exited", error);
                }
                else report.TerminationAccepted = true;
                ReadRootExit(process, report, (uint)CleanupBudget.TotalMilliseconds);
                report.TerminationConfirmed = true;
                Mark(report, "root_exit_confirmed");
            }
        }
        catch (Exception ex)
        {
            Record(report, "rollback_or_drain", ex);
            report.Status = "cleanup_unconfirmed";
            report.SupervisorExitCode = 125;
        }
    }

    private static uint ReadAccounting(SafeJobHandle job, ExecutionReport report)
    {
        if (!QueryInformationJobObject(job, BasicAccountingInformation, out var info,
                (uint)Marshal.SizeOf<Accounting>(), IntPtr.Zero))
        {
            var error = LastError("QueryInformationJobObject");
            report.RemainingProcesses = null;
            report.JobEmptyConfirmed = null;
            throw error;
        }
        report.RemainingProcesses = info.ActiveProcesses;
        report.TotalProcessesObserved = info.TotalProcesses;
        report.JobEmptyConfirmed = info.ActiveProcesses == 0;
        return info.ActiveProcesses;
    }

    private static void ReadRootExit(SafeKernelHandle process, ExecutionReport report, uint waitMs)
    {
        uint result = WaitForSingleObject(process, waitMs);
        if (result == WaitTimeout) throw new TimeoutException("Root exit was not confirmed.");
        if (result == WaitFailed) throw LastError("WaitForSingleObject");
        if (result != WaitSignaled) throw new InvalidOperationException($"Unexpected wait result: {result}");
        if (!GetExitCodeProcess(process, out uint code)) throw LastError("GetExitCodeProcess");
        report.RootExitCode = code;
    }

    private void Mark(ExecutionReport report, string stage) =>
        report.Events.Add(new Observation(stage, _clock.ElapsedMilliseconds));

    private static void Record(ExecutionReport report, string stage, Exception ex) =>
        report.Errors.Add(new NativeError(stage, (ex as Win32Exception)?.NativeErrorCode, ex.Message));
}
