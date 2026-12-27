# Validation record

## Executed in the development environment

Date: 2026-12-27. Environment: Linux x64. SDK: .NET 10.0.405.

```text
dotnet build tests/JobLease.Tests/JobLease.Tests.csproj -c Release --nologo
Build succeeded.
    0 Warning(s)
    0 Error(s)

dotnet run --project tests/JobLease.Tests/JobLease.Tests.csproj -c Release --no-build
PASS: 16 platform-independent checks (X64)
```

The build includes the application and the fixture. Unit checks validate argument quoting (empty, whitespace, embedded quotes and backslashes); invalid input and command length rejection; managed Win32 ABI layout sizes and PID offset on x64.

The CLI help was invoked and returned the usage string. Invocation with `run` on Linux was rejected with exit 125 before attempting any Windows P/Invoke. These tests do not establish native runtime correctness.

## Prepared, not executed

Run on a Windows machine with .NET 10 SDK and PowerShell 7:

```powershell
pwsh -File scripts/Test-JobLease.ps1
```

The integration harness has six cases:

- Normal completion, exit 0.
- Non-zero child exit retained in JSON.
- Timeout, explicit termination of job, accounting zero.
- Root exits normally and leaves its benign child running: job remains supervised until timeout.
- Invalid executable: checked native launch failure and no assignment/resume.
- Existing report rejected without overwriting its sentinel bytes.

Collect the actual console output and JSON files after running. Do not present these tests as passed until that has occurred.

## Remaining validation

- Concurrent cancellation and setup failure injection; nested-job restriction scenarios.
- Abrupt supervisor exit and the kill-on-last-close fallback.
- Runtime x86 and ARM64; handle inheritance behavior beyond the deliberately non-inheriting launch.
- Native resource leak measurements, adversarial workloads and operational review.

No third-party project source was compiled or executed as part of this prototype. The project is a technical demonstration, not proof of prior production use.
