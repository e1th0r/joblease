# JobLease

**Technical portfolio project by Hector Colina ([@e1th0r](https://github.com/e1th0r)), developed with AI assistance.**

A focused Windows process-tree execution supervisor in C#/.NET. It launches one explicitly supplied executable, owns an unnamed Job Object, enforces a wall-clock execution lease and records whether the job actually became empty.

**Status:** original technical portfolio prototype; not a production sandbox or a replacement for endpoint security. See `docs/VALIDATION.md` for the actual build/test status.

## Requirements

- Windows 10 / Windows Server 2016 or later; x64 is the initial integration target.
- .NET 10 SDK.
- PowerShell 7 for the optional integration suite.
- Launch an existing executable by absolute path under the caller's own permissions. No elevation, external dependencies or remote access are required.

## Build and use

```powershell
dotnet build src/JobLease/JobLease.csproj -c Release
$lease = Resolve-Path 'src/JobLease/bin/Release/net10.0/JobLease.exe'
$exe = Join-Path $env:SystemRoot 'System32/whoami.exe'
& $lease run --timeout 10s --report (Join-Path $PWD 'run.json') -- $exe
Get-Content run.json
```

The report destination must be a new file. The tool does not overwrite an existing report. Use a new path for every run. Arguments follow the usual Windows C runtime quoting convention; JobLease does not invoke a shell implicitly. Explicit child stdout/stderr capture is intentionally out of scope. Report contents omit argument values, but native error messages, executable paths and PIDs may still be sensitive.

## What it guarantees by design (validated for the documented Windows integration cases)

1. An unnamed, non-inheritable job handle and kill-on-last-close policy, without breakaway flags.
2. Root process creation suspended, with handle inheritance disabled.
3. Checked assignment into the job before attempting resume; unexpected suspend count is treated as an error.
4. No reopen-by-PID and no selection or termination of unrelated existing processes.
5. Whole-job accounting based on a checked QueryInformationJobObject result. Root exit alone is insufficient.
6. On timeout/cancellation/error, explicit TerminateJobObject for an assigned job; before assignment, termination targets only the suspended process created by this invocation. Bounded cleanup verification; last job-handle close is a fallback, not evidence of confirmation.

Nested jobs are supported only when Windows accepts assignment in the inherited environment. The existing-job status is reported; the tool does not request a breakaway or attempt to bypass restrictions. Assignment failure is an infrastructure failure and triggers root rollback.

## Exit codes

| Exit | Meaning |
|---|---|
| 0 | Job emptied normally, root exit 0 (descendant exit codes are not collected) |
| 10 | Job emptied normally, root exit nonzero |
| 2 | Usage or invalid input |
| 124 | Timeout with verified cleanup |
| 130 | Cancellation; verified cleanup if a root was created |
| 125 | Infrastructure error or cleanup not confirmed |

The timeout includes launch setup and monitoring. It is **not** a hard upper bound on entire CLI wall-clock duration: native calls can block and bounded cleanup adds time. Ctrl+C requests cooperative cancellation, followed by cleanup. Abrupt termination may prevent JSON completion; do not treat an absent or partial report as success.

## Evidence report

JSON reports include launch stages, job membership, native error codes, termination acceptance and confirmation, last accounting result, root exit code and monotonic elapsed timestamps. Null means unknown/no observation; zero is not substituted for failed accounting. `job_empty_confirmed` refers to the last successful observation, not a general guarantee about actions outside the job. See `docs/REPORT.md`.

## Tests

```powershell
dotnet run --project tests/JobLease.Tests/JobLease.Tests.csproj
pwsh -File scripts/Test-JobLease.ps1
```

The first command checks quoting, option rejection and ABI layouts without calling native Windows APIs. The second compiles locally and uses the project's own benign worker fixture for normal, nonzero, timeout, descendant-after-root-exit, invalid executable and no-overwrite cases. It creates JSON evidence under `artifacts/`. The test script does not kill unrelated processes or require an external service.

## Limitations

- Job Objects are not a full security sandbox. No token restriction, filesystem/network restriction, privilege isolation, Authenticode trust policy or signature validation is implemented. Execute only trusted workloads.
- Only processes associated with this job are controlled. Work delegated to pre-existing out-of-job services is not covered.
- No named jobs, handle allowlist for redirected I/O, or process-creation attribute job list. No guarantees of x86/ARM64 runtime behavior without testing.
- A Job Object inherited from the supervisor's environment can impose restrictions; assignment failure is handled, not bypassed.
- Not peer-reviewed, fuzzed or certified; not a client deliverable.

See [architecture](docs/ARCHITECTURE.md) for native contracts and design choices.

## License

Distributed under the [MIT License](LICENSE).
