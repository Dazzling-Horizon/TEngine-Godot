#requires -Version 7.0
param([Parameter(Mandatory=$true)][string]$Godot,
    [string]$YooRoot="$PSScriptRoot/../../Yooasset-Godot")
$ErrorActionPreference='Stop'
$gd=(Resolve-Path -LiteralPath $Godot).Path
$tool=(Resolve-Path -LiteralPath "$YooRoot/Tools/YooPack").Path
$work=Join-Path ([IO.Path]::GetTempPath()) ("TEngine-feed-"+[guid]::NewGuid().ToString("N"))
$null=New-Item -ItemType Directory -Path "$work/content/Game/Config/Data","$work/rules"
Copy-Item -LiteralPath "$PSScriptRoot/../Tests/Fixtures/harbor-7.bytes" -Destination "$work/content/Game/Config/Data/tbstation.bytes"
function Invoke-YooPack {
    dotnet run --project $tool -- @args
    if ($LASTEXITCODE) { throw "YooPack failed: $($args[0])" }
}
Push-Location "$PSScriptRoot/.."
try {
    Invoke-YooPack keygen "$work/private.pem" "$work/public.pem"
    Invoke-YooPack keygen "$work/code.pem" "$work/rules.pem"
    dotnet build Tools/RulesSample -c Release -v:q
    if ($LASTEXITCODE) { throw 'Rules sample build failed.' }
    Copy-Item -LiteralPath Tools/RulesSample/bin/Release/net10.0/StationRules.dll -Destination "$work/rules/StationRules.bytes"
    Invoke-YooPack build DefaultPackage Windows-x64 1 "$work/content" "$work/feed/content" "$work/private.pem"
    Invoke-YooPack build StationRulesV1 Windows-x64 1 "$work/rules" "$work/feed/rules" "$work/code.pem"
$data=Join-Path $work 'content/Game/Config/Data'; $pub=Join-Path $work 'feed'; $key=Join-Path $work 'private.pem'; $pubkey=Join-Path $work 'public.pem'; $id='YooAsset-E2E-'+[guid]::NewGuid().ToString('N').Substring(0,8); $copy="$work/$id"; $bin="$work/$id-win64"
robocopy GodotProject "$copy" /E /XD .godot /NFL /NDL /NJH /NJS /NP
if($LASTEXITCODE -ge 8){ throw 'Copy failed' }
(Get-Content "$copy/project.godot" -Raw).Replace('config/name="TEngine Godot"', ('config/name="'+$id+'"')) | Set-Content "$copy/project.godot" -Encoding utf8
$null=New-Item -ItemType Directory -Path "$copy/Game/Updates",$bin -Force
$listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0); $listener.Start(); $port=$listener.LocalEndpoint.Port; $listener.Stop()
@{PublicKey=Get-Content $pubkey -Raw;Url="http://127.0.0.1:$port/content/"} | ConvertTo-Json | Set-Content -LiteralPath "$copy/Game/Updates/client.json" -Encoding utf8 
@{PublicKey=Get-Content "$work/rules.pem" -Raw;Url="http://127.0.0.1:$port/rules/"} | ConvertTo-Json | Set-Content -LiteralPath "$copy/Game/Updates/rules.json" -Encoding utf8
Add-Content -LiteralPath "$copy/project.godot" -Value @'

[editor_plugins]
enabled=PackedStringArray("res://addons/tengine_editor/plugin.cfg")
'@
dotnet build "$copy/TEngineGodot.sln" -p:NuGetAudit=false -v:q; if($LASTEXITCODE){throw 'build error'}
$editorLog=& $gd --headless --path "$copy" --import 2>&1
$editorLog | Select-String 'ERROR:|WARNING:|TEngineEditor'
if($editorLog -match 'ERROR:'){throw "Editor plugin error"}
$shared=$env:UseSharedCompilation
try {
    $env:UseSharedCompilation='false'
    & $gd --headless --path "$copy" --export-release "Windows Desktop" "$bin/TEngineGodot.exe" 2>&1 | Select-String 'client.json|ERROR:'
} finally { $env:UseSharedCompilation=$shared }
if($LASTEXITCODE){throw 'export error'}
function Test-UpdatedClient([string]$name,[string]$expected,[switch]$check){
  $options=@('--headless','--quit-after','1800','--','--smoke-test')
  if($check){$options+='--check-updates'}
  $launch=Start-Process -WindowStyle Hidden -FilePath "$bin/TEngineGodot.exe" -WorkingDirectory "$bin" -ArgumentList $options -PassThru -RedirectStandardOutput "$bin/$name.log" -RedirectStandardError "$bin/$name.err"
  if(!$launch.WaitForExit(90000)){throw 'Timeout'}
  $log=Get-Content -LiteralPath "$bin/$name.log","$bin/$name.err" -Raw | Out-String; $log -split "`n" | Select-String 'Rules|Luban|YooAsset|PASS|ERROR'
  if($launch.ExitCode -or $log -notmatch $expected -or $log -match 'ERROR:|WARNING:' -or $log -notmatch 'TENGINE_SMOKE_PASS'){throw "$name failed $log"}
}
$http=Start-Process -WindowStyle Hidden -FilePath (Get-Command python.exe).Source -WorkingDirectory "$pub" -ArgumentList @('-m','http.server',"$port",'--bind','127.0.0.1') -PassThru -RedirectStandardError "$work/$id-http.log"
try {
    Start-Sleep -Milliseconds 600
    Test-UpdatedClient stage '\[Rules\] harbor=1 range=3' -check
    foreach ($channel in 'Rules','YooAsset') {
        if(!(Select-String -Path "$bin/stage.log" -Pattern "\[$channel\] staged=1 downloads=1")){throw "Missing $channel download"}
    }
    Test-UpdatedClient apply '\[Rules\] harbor=11 range=3' -check
    if(!(Select-String -Path "$bin/apply.log" -Pattern 'downloads=0')){throw 'Did not reuse blob'}
    # A signed but invalid next code release must fail the trial, then roll back once.
    [IO.File]::WriteAllBytes("$work/rules/StationRules.bytes",[byte[]](1,2,3,4))
    Invoke-YooPack build StationRulesV1 Windows-x64 2 "$work/rules" "$work/feed/rules" "$work/code.pem"
    Test-UpdatedClient pending '\[Rules\] staged=2 downloads=1'
    $bad=Start-Process -WindowStyle Hidden -FilePath "$bin/TEngineGodot.exe" -WorkingDirectory $bin -ArgumentList @('--headless','--quit-after','900','--','--smoke-test') -PassThru -RedirectStandardOutput "$bin/bad.log" -RedirectStandardError "$bin/bad.err"
    if (!$bad.WaitForExit(90000) -or !$bad.ExitCode -or !(Select-String -Path "$bin/bad.err","$bin/bad.log" -Pattern 'BadImageFormatException')) { throw 'The invalid trial was not rejected.' }
    Test-UpdatedClient recovered '\[Rules\] harbor=11 range=3'
    $appdata="$env:APPDATA/Godot/app_userdata/$id"
    $state=Get-Content "$appdata/business/StationRulesV1/Windows-x64/state.json" -Raw | ConvertFrom-Json
    if ($state.Current -ne 1 -or $state.Pending -ne 0 -or $state.Rejected -ne 2) {throw 'Bad code release not quarantined.'}
} finally { if(!$http.HasExited){$http.Kill()} }
Test-UpdatedClient offline '\[Rules\] harbor=11 range=3'
$cache=Get-ChildItem "$appdata/business/StationRulesV1/Windows-x64/blobs/" -Filter *.bytes | Where-Object Length -gt 4 | Select-Object -First 1
[IO.File]::WriteAllBytes($cache.FullName,[byte[]]@(0))
Test-UpdatedClient codeFallback '\[Rules\] harbor=7 range=3'
$cache=Get-ChildItem "$appdata/packages/DefaultPackage/Windows-x64/blobs/" -Filter *.bytes | Select-Object -First 1
[IO.File]::WriteAllBytes($cache.FullName,[byte[]]@(0))
Test-UpdatedClient baseFallback '\[Rules\] harbor=1 range=3'
Write-Host "TE_CONTENT_AND_RULES_PASS $bin"
} finally {
    Pop-Location
    foreach ($file in "$work/private.pem","$work/code.pem") {
        if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}
    }
}
