#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Client,
    [Parameter(Mandatory)][string]$Output,
    [ValidateRange(1,1000)][int]$Runs=5,
    [ValidateSet('Godot','LeanCLR')][string]$Backend='Godot',
    [ValidateRange(0,3600000)][int]$MaxRunMs=0,
    [ValidateRange(0,1048576)][int]$MaxWorkingSetMiB=0
)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath "$Client/TEngineGodot.exe").Path
$pack=(Resolve-Path -LiteralPath "$Client/TEngineGodot.pck").Path
$root=(New-Item -ItemType Directory -Path $Output).FullName
$results=[Collections.Generic.List[object]]::new()
for ($i=1; $i -le $Runs; $i++) {
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $process=Start-Process -WindowStyle Hidden -FilePath $exe -WorkingDirectory (Split-Path $exe -Parent) -ArgumentList @('--headless','--quit-after','3000','--','--smoke-test') -PassThru -RedirectStandardOutput "$root/$i.out" -RedirectStandardError "$root/$i.err"
    $peak=0L
    try {
        while (!$process.WaitForExit(50)) {
            if ($clock.Elapsed.TotalSeconds -gt 120) { $process.Kill($true); throw "Test timed out on run $i" }
            try {
                $process.Refresh()
                $peak=[Math]::Max($peak,$process.PeakWorkingSet64)
            } catch [InvalidOperationException] { if (!$process.HasExited) {throw} }
        }
        $clock.Stop()
        $process.WaitForExit()
        $log=[IO.File]::ReadAllText("$root/$i.out")+[IO.File]::ReadAllText("$root/$i.err")
        if ($process.ExitCode -ne 0 -or $log -match 'ERROR:|WARNING:|LEANCLR_GODOT_FATAL' -or
            ($Backend -eq 'LeanCLR') -ne ($log -match 'LEANCLR_GODOT_READY backend=LeanCLR') -or
            !$peak -or $log -notmatch 'TENGINE_SMOKE_PASS checks=(\d+) windows=0 listeners=0 timers=0 requests=0') {
            throw "Failed $Backend iteration $i. Inspect $root."
        }
        $results.Add([ordered]@{run=$i; checks=[int]$Matches[1]; elapsedMs=$clock.ElapsedMilliseconds; peakWorkingSetMiB=[Math]::Round($peak/1MB,2)})
        Write-Output "PROFILE_RUN $i ms=$($clock.ElapsedMilliseconds) peakMiB=$($results[-1].peakWorkingSetMiB)"
    } finally { $process.Dispose() }
}
$times=@($results.elapsedMs | Sort-Object)
$memory=($results.peakWorkingSetMiB|Measure-Object -Maximum).Maximum
$ok=(!$MaxRunMs -or $times[-1] -le $MaxRunMs) -and (!$MaxWorkingSetMiB -or $memory -le $MaxWorkingSetMiB)
$report=[ordered]@{
    backend=$Backend; workload='headless full smoke process start through exit'; runs=$Runs
    utc=[DateTime]::UtcNow.ToString('o'); exeSha256=(Get-FileHash $exe).Hash; pckSha256=(Get-FileHash $pack).Hash
    medianMs=($times[[math]::Floor(($Runs-1)/2)]+$times[[math]::Floor($Runs/2)])/2
    maxMs=$times[-1]; maxObservedWorkingSetMiB=$memory; budgetMs=$MaxRunMs; budgetMiB=$MaxWorkingSetMiB
    withinConfiguredLimits=$ok; measurements=$results.ToArray()
}
$report | ConvertTo-Json -Depth 4 |Set-Content "$root/measurements.json" -Encoding utf8
if (!$ok) { throw "Exceeded configured budget. See $root/measurements.json" }
Write-Output "TE_PROFILE_PASS $Backend runs=$Runs median_ms=$($report.medianMs) max_ms=$($report.maxMs) peakMiB=$memory"
