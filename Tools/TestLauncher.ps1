#requires -Version 7.0
param(
    [Parameter(Mandatory=$true)][string]$Zip,
    [string]$YooRoot="$PSScriptRoot/../../Yooasset-Godot"
)
$ErrorActionPreference='Stop'
$Zip=(Resolve-Path -LiteralPath $Zip).Path
$tool=(Resolve-Path "$YooRoot/Tools/YooPack").Path
$product="TEngineTest-"+[guid]::NewGuid().ToString("N")
$work=Join-Path ([IO.Path]::GetTempPath()) $product
$null=New-Item -ItemType Directory -Path "$work/content"
$listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$listener.Start()
$port=$listener.LocalEndpoint.Port
$listener.Stop()
$http=$null
function Publish-TestClient([int]$version) {
    dotnet run --project $tool -- build $product Windows-x64 $version "$work/content" "$work/feed" "$work/secret.pem"
    if ($LASTEXITCODE){throw 'Failed to publish client.'}
}
function Test-ClientBoot([string]$name,[string]$expected,[switch]$Offline) {
    $flags=@('--verify')
    if($Offline){$flags+='--offline'}
    $messages=& dotnet "$work/bin/TEngineLauncher.dll" @flags 2>&1
    $messages | Set-Content -Path "$work/$name.log"
    $messages
    if($LASTEXITCODE -or !($messages -match $expected) -or !($messages -match 'CLIENT_HEALTH_PASS')){throw "Client failed $name"}
}
try {
    dotnet run --project $tool -- keygen "$work/secret.pem" "$work/public.pem"
    if ($LASTEXITCODE){throw 'Key generation failed.'}
    @{Product=$product;PublicKey=Get-Content "$work/public.pem" -Raw;Url="http://127.0.0.1:$port/"} | ConvertTo-Json | Set-Content "$work/policy.json" -Encoding utf8
    dotnet publish "$PSScriptRoot/WindowsLauncher" -c Release --self-contained false "-p:LauncherPolicy=$work/policy.json" -o "$work/bin" -v:q
    if ($LASTEXITCODE){throw 'Launcher build failed.'}
    Copy-Item -LiteralPath $Zip -Destination "$work/content/client.zip.bytes"
    Publish-TestClient 1
    $http=Start-Process -WindowStyle Hidden -FilePath (Get-Command python.exe).Source -WorkingDirectory "$work/feed" -ArgumentList @('-m','http.server',"$port",'--bind','127.0.0.1') -PassThru -RedirectStandardError "$work/server.log"
    Start-Sleep -Milliseconds 500
    Test-ClientBoot install 'CLIENT_VERSION 1'
    [IO.File]::WriteAllBytes("$work/content/client.zip.bytes",[byte[]](1,2,3,4))
    Publish-TestClient 2
    Test-ClientBoot rollback 'CLIENT_TRIAL_FAILED'
    if (!(Select-String "$work/rollback.log" -Pattern 'CLIENT_VERSION 1')) {throw 'Rollback to 1 not observed'}
    $http.Kill()
    Test-ClientBoot restart 'CLIENT_VERSION 1' -Offline
    Write-Output "TE_LAUNCHER_PASS $work"
} finally {
    if($null -ne $http -and !$http.HasExited){$http.Kill()}
    if(Test-Path "$work/secret.pem"){Remove-Item -LiteralPath "$work/secret.pem"}
}
