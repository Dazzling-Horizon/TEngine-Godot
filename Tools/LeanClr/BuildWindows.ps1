param(
    [Parameter(Mandatory=$true)][string]$SdkRoot,
    [Parameter(Mandatory=$true)][string]$GodotMono,
    [string]$Bcl = 'C:/Program Files/dotnet/shared/Microsoft.NETCore.App/10.0.8',
    [string]$Project = "$PSScriptRoot/../../GodotProject",
    [ValidateRange(1,64)][int]$Jobs = 5,
    [switch]$ReuseManaged
)
$ErrorActionPreference='Stop'
$SdkRoot=(Resolve-Path -LiteralPath $SdkRoot).Path
$Bcl=(Resolve-Path -LiteralPath $Bcl).Path.Replace('\','/')
if ($Bcl.Contains("'")) {throw 'Use a BCL path without single quotes.'}
$lock=Get-Content "$SdkRoot/dependencies.json" -Raw | ConvertFrom-Json
if ((git -C $SdkRoot rev-parse HEAD) -ne '525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9' -or
    (git -C "$SdkRoot/extern/leanclr" rev-parse HEAD) -ne $lock.leanclr.commit -or
    (Get-FileHash "$Bcl/System.Private.CoreLib.dll").Hash -ne $lock.corelib.native_sha256) {
    throw 'Unexpected SDK, LeanCLR or CoreLib. Use the pinned source and runtime.'
}
$projectPath=(Resolve-Path -LiteralPath $Project).Path
& "$PSScriptRoot/PrepareTextServer.ps1" -SdkRoot $SdkRoot
if (!$ReuseManaged) {
    & "$PSScriptRoot/PrepareManaged.ps1" -SdkRoot $SdkRoot -GodotMono $GodotMono -Project $projectPath
}
$original=[IO.File]::ReadAllText("$SdkRoot/tools/build-m1.ps1")
$adapted=$original.Replace('C:/Program Files/dotnet/shared/Microsoft.NETCore.App/10.0.8',$Bcl)
# PrepareManaged already compiled the recursively collected source tree in this SDK.
$adapted=$adapted -replace '(?m)^Run .python. .*prepare_m1_managed[.]py.*$',''
[IO.File]::WriteAllText("$SdkRoot/tools/build-tengine.ps1",$adapted)
Push-Location -LiteralPath $SdkRoot
try {
    & "$SdkRoot/tools/build-tengine.ps1" -GodotMono $GodotMono -Sample $projectPath -Jobs $Jobs
} finally {Pop-Location}
