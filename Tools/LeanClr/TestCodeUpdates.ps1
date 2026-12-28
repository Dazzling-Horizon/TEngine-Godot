#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$BaseClient,
    [Parameter(Mandatory)][string]$Candidate,
    [string]$YooRoot="$PSScriptRoot/../../../Yooasset-Godot",
    [int]$ExpectedBase=1,
    [int]$ExpectedNext=5,
    [switch]$SelfContained
)
$ErrorActionPreference='Stop'
$tool=(Resolve-Path -LiteralPath "$YooRoot/Tools/YooPack").Path
$product='TECode-'+[guid]::NewGuid().ToString('N').Substring(0,12)
$work=Join-Path ([IO.Path]::GetTempPath()) $product
$client="$work/client"
$feed="$work/feed"
$latest="$feed/latest.json"
$null=New-Item -ItemType Directory -Path $work
Write-Output "LEAN_TEST_ROOT $work"
$listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$listener.Start()
$port=$listener.LocalEndpoint.Port
$listener.Stop()
$server=$null

function Test-LeanBoot([string]$Name,[int]$Version,[int]$Rule,[string[]]$Patterns,[switch]$Offline,[int]$RequireVersion=$Version) {
    $flags=@('--verify','--require-version',"$RequireVersion")
    if ($Offline) {$flags+='--offline'}
    $p=Start-Process -WindowStyle Hidden -FilePath "$client/TEngineLauncher.exe" -ArgumentList $flags -PassThru -RedirectStandardOutput "$work/$Name.out" -RedirectStandardError "$work/$Name.err"
    if (!$p.WaitForExit(270000)) { $p.Kill($true); throw "Timed out during $Name" }
    $log=[IO.File]::ReadAllText("$work/$Name.out")+[IO.File]::ReadAllText("$work/$Name.err")
    $expectedExit=if ($RequireVersion -ne $Version) {3} else {0}
    if ($p.ExitCode -ne $expectedExit) {throw "Failed launch $Name $log"}
    foreach ($pattern in @("LEAN_CODE_VERSION $Version ",'LEANCLR_GODOT_READY backend=LeanCLR',"\[Rules\] harbor=$Rule ",'\[Luban\] TbStation rows=2 harbor=1 ','TENGINE_SMOKE_PASS','CLIENT_HEALTH_PASS')+$Patterns) {
        if ($pattern -and $log -notmatch $pattern) {throw "Missing $pattern during $Name $log"}
    }
    if ($log -notmatch 'CLIENT_HEALTH_TIME elapsed_ms=(\d+) exit=0') {throw "No timing data for $Name"}
    Write-Output "PASS $Name version=$Version harbor=$Rule health_ms=$($Matches[1])"
}
function Write-TestFeed([int]$Version) {
    dotnet run --project $tool -- build $channel LeanCLR-Windows-x64 $Version "$work/parts" $feed "$work/secret.pem"
    if ($LASTEXITCODE) {throw 'Test feed signing failed.'}
}
try {
    dotnet run --project $tool -- keygen "$work/secret.pem" "$work/public.pem"
    if ($LASTEXITCODE) {throw 'Test keygen failed.'}
    $build=@(& "$PSScriptRoot/NewCodeLauncher.ps1" -BaseClient $BaseClient -Product $product -PublicKey "$work/public.pem" -Output $client -Url "http://127.0.0.1:$port/primary/" -Fallback "http://127.0.0.1:$port/" -SelfContained:$SelfContained)
    $build
    $channel=($build | Where-Object {$_ -match '^CHANNEL '}).Substring(8)
    if ($channel -notmatch "^$product-LC-[0-9A-F]{64}$") {throw 'Unexpected channel.'}
    $cache="$env:LOCALAPPDATA/TEngineLauncher/$channel/$channel/LeanCLR-Windows-x64"
    Test-LeanBoot initial 0 $ExpectedBase -Offline
    & "$PSScriptRoot/PublishCode.ps1" -BaseClient $BaseClient -Candidate $Candidate -Product $product -Version 1 -PrivateKey "$work/secret.pem" -Feed $feed -YooRoot $YooRoot
    $good=[IO.File]::ReadAllBytes($latest)
    $envelope=[Text.Encoding]::UTF8.GetString($good) | ConvertFrom-Json
    $manifest=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($envelope.Payload)) | ConvertFrom-Json
    if ($manifest.Package -cne $channel -or $manifest.Platform -cne 'LeanCLR-Windows-x64' -or
        ($manifest.Files.Path -join ',') -cne 'Gameplay.dll.bytes,manifest.json') { throw 'Unexpected files or channel.' }
    $game=$manifest.Files[0]
    $meta=$manifest.Files[1]
    $total=$game.Size+$meta.Size
    $server=Start-Process -WindowStyle Hidden -FilePath (Get-Command python.exe).Source -WorkingDirectory $feed -ArgumentList @('-m','http.server',"$port",'--bind','127.0.0.1') -PassThru -RedirectStandardError "$work/server.log"
    Start-Sleep -Milliseconds 600
    if ($server.HasExited) {throw 'Test server failed.'}
    $envelope.Signature=[Convert]::ToBase64String([byte[]]::new(64))
    [IO.File]::WriteAllText($latest,($envelope | ConvertTo-Json -Compress))
    Test-LeanBoot invalidSignature 0 $ExpectedBase @('Invalid manifest signature')
    [IO.File]::WriteAllBytes($latest,$good)
    Test-LeanBoot install 1 $ExpectedNext @("LEAN_CODE_STAGE version=1 files=2 bytes=$total","LEAN_CODE_SHA256 $($game.Sha256)",'trial=True','CLIENT_CACHE_PRUNED bytes=0')
    Test-LeanBoot unchanged 1 $ExpectedNext @('files=0 bytes=0','trial=False')
    Test-LeanBoot offline 1 $ExpectedNext -Offline
    # Deliberately sign an incompatible SDK manifest to exercise the client independently of preflight.
    $null=New-Item -ItemType Directory -Path "$work/parts"
    Copy-Item -LiteralPath "$feed/blobs/$($game.Blob)" -Destination "$work/parts/Gameplay.dll.bytes"
    $original=[IO.File]::ReadAllText("$feed/blobs/$($meta.Blob)")
    [IO.File]::WriteAllText("$work/parts/manifest.json",($original.Replace('"godot_commit"','"incompatible_commit"')))
    Write-TestFeed 2
    Test-LeanBoot incompatible 1 $ExpectedNext @('CLIENT_TRIAL_FAILED','Publish a new base client','rejected=2')
    Test-LeanBoot quarantine 1 $ExpectedNext @('Version 2 quarantined','rejected=2')
    Test-LeanBoot versionMismatch 1 $ExpectedNext @('CLIENT_VERSION_MISMATCH expected=2 actual=1') -Offline -RequireVersion 2
    [IO.File]::WriteAllText("$work/parts/manifest.json",$original)
    Write-TestFeed 3
    Test-LeanBoot recovery 3 $ExpectedNext @('trial=True','CLIENT_CACHE_PRUNED bytes=[1-9]')
    Test-LeanBoot confirmed 3 $ExpectedNext -Offline
    # Publish the original code under a higher version, without weakening downgrade protection.
    & "$PSScriptRoot/PublishCode.ps1" -BaseClient $BaseClient -RestoreBase -Product $product -Version 4 -PrivateKey "$work/secret.pem" -Feed $feed -YooRoot $YooRoot
    $restore=[IO.File]::ReadAllText($latest) | ConvertFrom-Json
    $baseManifest=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($restore.Payload)) | ConvertFrom-Json
    Test-LeanBoot restored 4 $ExpectedBase @('trial=True','files=2')
    [IO.File]::WriteAllBytes($latest,$good)
    Test-LeanBoot downgrade 4 $ExpectedBase @('Refusing an older version')
    $restoredBlob=(Resolve-Path -LiteralPath "$cache/blobs/$($baseManifest.Files[0].Blob)").Path
    [IO.File]::WriteAllBytes($restoredBlob,[byte[]]::new(1))
    Test-LeanBoot previous 3 $ExpectedNext @('CACHE_RECOVERY') -Offline
    Test-LeanBoot afterRecovery 3 $ExpectedNext @('Refusing an older version')
    $blob=(Resolve-Path -LiteralPath "$cache/blobs/$($game.Blob)").Path
    [IO.File]::WriteAllBytes($blob,[byte[]]::new(1))
    Test-LeanBoot corruptCache 0 $ExpectedBase @('CACHE_RECOVERY') -Offline
    Test-LeanBoot afterLoss 0 $ExpectedBase @('Refusing an older version')
    $server.Kill()
    foreach ($file in 'TEngineGodot.exe','TEngineGodot.pck') {
        if ((Get-FileHash "$client/win64/$file").Hash -ne (Get-FileHash "$BaseClient/$file").Hash) {throw "Modified base file $file"}
    }
    Write-Output "TE_LEAN_CODE_PASS bytes=$total logs=$work"
} finally {
    if ($null -ne $server -and !$server.HasExited) {$server.Kill()}
    [IO.File]::Delete("$work/secret.pem")
}
