[CmdletBinding()]
param([string]$Configuration = 'Release')

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -and $PSVersionTable.PSEdition -eq 'Core') {
    throw 'Windows is required for the Job Object integration tests.'
}
$root = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $root 'src/JobLease/JobLease.csproj'
$testProject = Join-Path $root 'tests/JobLease.Tests/JobLease.Tests.csproj'

dotnet build $appProject -c $Configuration
if ($LASTEXITCODE -ne 0) { throw 'JobLease build failed.' }
dotnet build $testProject -c $Configuration
if ($LASTEXITCODE -ne 0) { throw 'Fixture build failed.' }

$lease = Join-Path $root "src/JobLease/bin/$Configuration/net10.0/JobLease.exe"
$fixture = Join-Path $root "tests/JobLease.Tests/bin/$Configuration/net10.0/JobLease.Tests.exe"
& $fixture
if ($LASTEXITCODE -ne 0) { throw 'Unit checks failed.' }

$reports = Join-Path $root ('artifacts/run-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $reports | Out-Null
function Assert-Condition([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}
function Invoke-Case {
    param([string]$Name, [string]$Timeout, [string[]]$WorkerArgs, [int]$ExpectedExit,
          [string]$ExpectedStatus, [bool]$ExpectTermination, [int]$MinProcesses = 1)
    $path = Join-Path $reports "$Name.json"
    & $lease run --timeout $Timeout --report $path -- $fixture --worker @WorkerArgs
    $code = $LASTEXITCODE
    Assert-Condition ($code -eq $ExpectedExit) "$Name : unexpected supervisor exit $code"
    $r = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json
    Assert-Condition ($r.status -eq $ExpectedStatus) "$Name : unexpected status"
    Assert-Condition ($r.job_created -and $r.kill_on_close_configured -and $r.process_assigned -and $r.process_resumed) "$Name : launch invariant failed"
    Assert-Condition ($r.previous_suspend_count -eq 1) "$Name : suspend-count contract failed"
    Assert-Condition ($r.job_empty_confirmed -eq $true -and $r.remaining_processes -eq 0) "$Name : job not confirmed empty"
    Assert-Condition ($r.total_processes_observed -ge $MinProcesses) "$Name : expected more job members"
    Assert-Condition ($r.termination_requested -eq $ExpectTermination) "$Name : unexpected termination policy"
    if ($ExpectTermination) {
        Assert-Condition ($r.termination_accepted -and $r.termination_confirmed -and $r.termination_target -eq 'job') "$Name : termination unconfirmed"
    }
    Assert-Condition ($r.errors.Count -eq 0) "$Name : native or infrastructure errors"
    if ($Name -eq 'nonzero') {
        Assert-Condition ($r.root_exit_code -eq 7) "$Name : root exit code lost"
    }
    if ($Name -eq 'descendant') {
        Assert-Condition ($r.root_exit_code -eq 0) "$Name : root should have exited normally before descendant timeout"
    }
    Write-Host "PASS: $Name ($path)"
}
Invoke-Case -Name normal -Timeout 10s -WorkerArgs @('exit', '0') -ExpectedExit 0 -ExpectedStatus completed -ExpectTermination $false
Invoke-Case -Name nonzero -Timeout 10s -WorkerArgs @('exit', '7') -ExpectedExit 10 -ExpectedStatus completed -ExpectTermination $false
Invoke-Case -Name timeout -Timeout 3s -WorkerArgs @('sleep') -ExpectedExit 124 -ExpectedStatus timeout -ExpectTermination $true
Invoke-Case -Name descendant -Timeout 6s -WorkerArgs @('tree') -ExpectedExit 124 -ExpectedStatus timeout -ExpectTermination $true -MinProcesses 2
# Negative cases: malformed executable and a previously reserved report path.
$invalidExe = Join-Path $reports 'invalid-fixture.exe'
Set-Content -LiteralPath $invalidExe -Value 'This is deliberately not a PE executable.'
$invalidReport = Join-Path $reports 'invalid-launch.json'
& $lease run --timeout 10s --report $invalidReport -- $invalidExe
Assert-Condition ($LASTEXITCODE -eq 125) 'invalid launch: expected infrastructure failure'
$r = Get-Content -Raw -LiteralPath $invalidReport | ConvertFrom-Json
Assert-Condition ($r.status -eq 'infrastructure_error' -and -not $r.process_assigned -and -not $r.process_resumed) 'invalid launch: incorrect status'
Assert-Condition ($null -eq $r.root_pid -and -not $r.termination_requested) 'invalid launch: unexpected root or rollback'
Assert-Condition (@($r.errors | Where-Object { $_.stage -eq 'create_suspended' -and $null -ne $_.win32_code }).Count -eq 1) 'invalid launch: error evidence missing'
Write-Host 'PASS: invalid executable'
$existingPath = Join-Path $reports 'existing.json'
Set-Content -LiteralPath $existingPath -Value '{"sentinel":true}'
$before = (Get-FileHash -LiteralPath $existingPath -Algorithm SHA256).Hash
& $lease run --timeout 10s --report $existingPath -- $fixture --worker exit 0
Assert-Condition ($LASTEXITCODE -eq 125) 'existing report: expected refusal'
$after = (Get-FileHash -LiteralPath $existingPath -Algorithm SHA256).Hash
Assert-Condition ($before -eq $after) 'existing report: overwritten'
Write-Host 'PASS: existing report not overwritten'
Write-Host "All integration cases passed. Reports: $reports"
