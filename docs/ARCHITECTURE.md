# Architecture and native API contracts

JobLease is a standalone example for examining Windows process containment. It is an independently developed prototype; no third-party application source was copied.

```text
CLI parse / reserve new JSON report
             |
  CreateJobObjectW (unnamed)
             |
  SetInformationJobObject (KILL_ON_JOB_CLOSE)
             |
  CreateProcessW (CREATE_SUSPENDED, inherit=false)
             |
  AssignProcessToJobObject ---- rejected ---> terminate only new root
             |
  ResumeThread (expect previous count 1)
             |
  QueryInformationJobObject --- failure ----> terminate job / verify
             |
  monitor all associated processes until empty
            / \
       empty    timeout / cancellation
         |          |
   root exit   TerminateJobObject
         |          |
         |    bounded accounting drain
         +----------+
          close handles / JSON report
```

## Review checklist

| Area | Code | Design evidence |
|---|---|---|
| Ownership | `NativeMethods.cs`, `JobSupervisor.cs` | SafeHandle wrappers; job/process/thread handles disposed in finally |
| Launch atomicity | `JobSupervisor.Run` | Must create suspended, assign successfully, then resume |
| Native return semantics | `NativeMethods.cs`, supervisor | BOOL marshaling, SetLastError, previous suspend count, failed-query rejection |
| Failure rollback | `Drain` | Explicit job termination when assigned; otherwise terminate own root |
| Timeout | `Run`, `Drain` | Stopwatch; 50ms polling; bounded 5s drain, plus root-exit observation |
| Inheritance | `CreateProcess` call | false; unnamed job; no job handle passed to child |
| Nested jobs | `IsProcessInJob`, assignment | Diagnostic only; no breakaway request |
| Evidence | `ExecutionReport.cs` | Distinguishes request, acceptance, and confirmation |

## Contract references

- [CreateProcessW](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessw)
- [CreateJobObjectW](https://learn.microsoft.com/en-us/windows/win32/api/jobapi2/nf-jobapi2-createjobobjectw)
- [AssignProcessToJobObject](https://learn.microsoft.com/en-us/windows/win32/api/jobapi2/nf-jobapi2-assignprocesstojobobject)
- [TerminateJobObject](https://learn.microsoft.com/en-us/windows/win32/api/jobapi2/nf-jobapi2-terminatejobobject)
- [Nested Jobs](https://learn.microsoft.com/en-us/windows/win32/procthread/nested-jobs)
- [QueryInformationJobObject](https://learn.microsoft.com/en-us/windows/win32/api/jobapi2/nf-jobapi2-queryinformationjobobject)
- [ResumeThread](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-resumethread)
- [TerminateProcess](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-terminateprocess)
- [CloseHandle](https://learn.microsoft.com/en-us/windows/win32/api/handleapi/nf-handleapi-closehandle)
- [DllImportAttribute.SetLastError](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.dllimportattribute.setlasterror)

The source is intended for review and controlled Windows testing. These references specify the API contracts; they do not certify this implementation.
