# Report semantics

The report is one JSON object, emitted after the supervisor finishes. Field names are snake_case.

| Field | Meaning |
|---|---|
| status | completed, timeout, cancelled, infrastructure_error, or cleanup_unconfirmed |
| supervisor_in_existing_job | result of IsProcessInJob, null if unknown |
| process_assigned | native assignment succeeded |
| process_resumed | expected prior suspend count of exactly one observed |
| termination_requested | explicit rollback/drain path entered |
| termination_accepted | the termination API returned success |
| termination_confirmed | job accounting reached zero after accepted job termination, or own unassigned root exit was observed |
| termination_target | job, unassigned_root or null |
| remaining_processes | last valid active count; null if not queried or query failed |
| total_processes_observed | total processes from last valid job accounting |
| job_empty_confirmed | last successful accounting observed zero; null if no valid current observation |
| root_exit_code | native root process exit code, only read after signal |
| errors | stage, Win32 code (when available) and error message |
| events | stage and monotonic elapsed milliseconds |
| supervisor_exit_code | CLI result, independent of the child exit code |

A success claim requires a completed report and exit code consistent with the reported status. A failed native call is not evidence of process exit. The last-handle-close policy is a fallback, not a substitute for observed accounting confirmation.
