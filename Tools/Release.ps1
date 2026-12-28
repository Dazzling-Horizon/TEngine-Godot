#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Godot,
    [string]$YooRoot="$PSScriptRoot/../../Yooasset-Godot",
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(-[a-zA-Z0-9]+)?$')][string]$Version='0.4.0-rc1',
    [switch]$Full,
    [switch]$Capture
)
$ErrorActionPreference='Stop'
$gd=(Resolve-Path -LiteralPath $Godot).Path
$root=(Resolve-Path "$PSScriptRoot/..").Path
$tag=[guid]::NewGuid().ToString('N').Substring(0,8)
$dest=Join-Path $root "artifacts/release-$Version-$tag"
$bin=Join-Path $dest 'win64'
$null=New-Item -ItemType Directory -Path $bin
function Get-RuntimeIndex([string]$directory) {
    $directory=(Resolve-Path -LiteralPath $directory).Path
    foreach ($file in Get-ChildItem -LiteralPath $directory -File -Recurse) {
        $name=[IO.Path]::GetRelativePath($directory,$file.FullName)
        if ($file.Extension -in '.cs','.uid') {
            $content = [IO.File]::ReadAllText($file.FullName).ReplaceLineEndings([string][char]10)
            $bytes = [Text.Encoding]::UTF8.GetBytes($content)
            $name + [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
        } else {
            $name + (Get-FileHash -LiteralPath $file.FullName).Hash
        }
    }
}
function Invoke-ProjectCheck([string]$name,[string[]]$flags,[string]$marker='') {
    $saved=$env:UseSharedCompilation
    try {
        # Prevent the compiler server from retaining Godot console output pipes after export.
        $env:UseSharedCompilation='false'
        $out=& $gd --headless --path GodotProject @flags 2>&1
    } finally { $env:UseSharedCompilation=$saved }
    $out | Set-Content -LiteralPath "$dest/$name.log"
    if ($LASTEXITCODE -or $out -match '^(ERROR|WARNING|SCRIPT ERROR):' -or ($marker -and !($out -match $marker))) {
        throw "Failed $name. Inspect $dest/$name.log"
    }
    $out | Select-Object -Last 2
}
function Test-WindowsClient([string]$name,[string[]]$options) {
    $p=Start-Process -WindowStyle Hidden -FilePath "$bin/TEngineGodot.exe" -WorkingDirectory $bin -ArgumentList $options -PassThru -RedirectStandardOutput "$dest/$name.out" -RedirectStandardError "$dest/$name.err"
    if(!$p.WaitForExit(120000)){ $p.Kill(); throw "Timeout: $name" }
    $log=Get-Content -LiteralPath "$dest/$name.out","$dest/$name.err" -Raw | Out-String
    if($p.ExitCode -or $log -notmatch 'TENGINE_SMOKE_PASS' -or $log -match 'ERROR:|WARNING:') {
        throw "$name failed $log"
    }
    $log -split [Environment]::NewLine | Select-String 'TENGINE_SMOKE_PASS'
}
Push-Location $root
try {
    if (Test-Path 'GodotProject/Game/Updates/*.json') {throw 'This reproducible offline release requires an unconfigured client. Use a clean checkout.'}
    foreach($tool in 'ConfigExporter','EventGenerator') {
        dotnet run --project "Tools/$tool" -- --check
        if ($LASTEXITCODE) {throw "$tool outputs are stale."}
    }
    dotnet run --project Tests/CoreTests.csproj
    if ($LASTEXITCODE) {throw 'Core tests failed'}
    dotnet build GodotProject/TEngineGodot.sln -warnaserror -v:q
    if ($LASTEXITCODE) {throw 'Game build failed'}
    Invoke-ProjectCheck import @('--import')
    Invoke-ProjectCheck bindings @('--quit-after','600','--','--check-ui','--test-atlas') 'TE_ATLAS_PASS'
    Invoke-ProjectCheck game @('--quit-after','2000','--','--smoke-test') 'TENGINE_SMOKE_PASS'
    Invoke-ProjectCheck retry @('--quit-after','2000','--','--smoke-test','--missing-ui') 'TENGINE_SMOKE_PASS'
    if (!(Select-String -Path "$dest/retry.log" -SimpleMatch '[Expected fault]')){throw 'Retry scenario did not run.'}
    if($Full) {
        $YooRoot=(Resolve-Path -LiteralPath $YooRoot).Path
        $left=Get-RuntimeIndex 'GodotProject/addons/yooasset'
        $right=Get-RuntimeIndex "$YooRoot/addons/yooasset"
        if (Compare-Object $left $right) {throw 'Yooasset runtime drift.'}
        if ([IO.File]::ReadAllText("$PSScriptRoot/CheckWindows.ps1").ReplaceLineEndings() -cne
            [IO.File]::ReadAllText("$YooRoot/Tools/CheckWindows.ps1").ReplaceLineEndings()) {throw 'Windows package check drift.'}
        & "$PSScriptRoot/NewProject.ps1" -Name Orion -Destination "$dest/Orion" -Godot $gd
        & "$PSScriptRoot/TestUpdates.ps1" -Godot $gd -YooRoot $YooRoot
        & "$YooRoot/Tools/Verify.ps1" -Godot $gd
    }
    Invoke-ProjectCheck export @('--export-release','Windows Desktop',"$bin/TEngineGodot.exe")
    $null=New-Item -ItemType Directory -Path "$dest/symbols"
    foreach($symbol in Get-ChildItem -LiteralPath $bin -Recurse -File -Filter '*.pdb'){
        Move-Item -LiteralPath $symbol.FullName -Destination "$dest/symbols"
    }
    Copy-Item -LiteralPath Notices -Destination $bin -Recurse
    Copy-Item -LiteralPath docs/Windows.txt -Destination "$bin/README.txt"
    & "$PSScriptRoot/CheckWindows.ps1" -Client $bin -Name TEngineGodot -Report "$dest/windows-checks.json"
    Test-WindowsClient headless @('--headless','--quit-after','1800','--','--smoke-test')
    if($Capture) {
        Test-WindowsClient rendered @('--quit-after','1800','--','--smoke-test','--capture')
        $null=New-Item -ItemType Directory "$dest/screenshots"
        foreach($key in 'range','settings','harbor','english','debug') {
            Copy-Item -LiteralPath "$env:APPDATA/Godot/app_userdata/TEngine Godot/$key.png" -Destination "$dest/screenshots"
        }
    }
    $zip=Join-Path $dest "TEngine-Godot-$Version-Windows-x64.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($bin,$zip,[IO.Compression.CompressionLevel]::Fastest,$true)
    $archive=[IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($entry in $archive.Entries) {
            $stream=$entry.Open()
            try {
                $expected=(Get-FileHash -LiteralPath (Join-Path $dest $entry.FullName)).Hash
                if ((Get-FileHash -InputStream $stream).Hash -ne $expected){throw "Bad archive entry $($entry.FullName)"}
            } finally {$stream.Dispose()}
        }
    } finally {$archive.Dispose()}
    $sha=(Get-FileHash -LiteralPath $zip).Hash
    "$sha  $(Split-Path -Leaf $zip)" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
    if ($Full) {
        & "$PSScriptRoot/TestLauncher.ps1" -Zip $zip -YooRoot $YooRoot
    }
    Write-Output "TE_RELEASE_PASS $zip"
} finally {Pop-Location}
