#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$BaseClient,
    [Parameter(Mandatory)][string]$Product,
    [Parameter(Mandatory)][string]$Url,
    [Parameter(Mandatory)][string]$PublicKey,
    [Parameter(Mandatory)][string]$Output,
    [string]$Fallback,
    [switch]$SelfContained
)
$ErrorActionPreference='Stop'
$client=(Resolve-Path -LiteralPath $BaseClient).Path
$key=(Resolve-Path -LiteralPath $PublicKey).Path
if (Test-Path -LiteralPath $Output) { throw 'Choose a new launcher directory.' }
$install=(New-Item -ItemType Directory -Path $Output).FullName
$policy=Join-Path $install 'binding.json'
$urls=@()
if ($Fallback) { $urls+=$Fallback }
dotnet run --project "$PSScriptRoot/CodePublisher" -c Release -- bind $client $Product $policy $Url $key @urls
if ($LASTEXITCODE) {throw 'Cannot validate the base client, URL or signing key.'}
dotnet publish "$PSScriptRoot/../WindowsLauncher" -r win-x64 -c Release --self-contained ($SelfContained.IsPresent.ToString().ToLowerInvariant()) "-p:LauncherPolicy=$policy" -o "$install" -v:q
if ($LASTEXITCODE) {throw 'Failed to compile the launcher.'}
$null=New-Item -ItemType Directory -Path "$install/win64"
foreach($file in 'TEngineGodot.exe','TEngineGodot.pck','Notices','LeanCLR-LICENSE.txt','Godot-LICENSE.txt','LICENSE.txt','ThirdPartyNotices.txt') {
    Copy-Item -LiteralPath "$client/$file" -Destination "$install/win64" -Recurse
}
if ($SelfContained) {
    $config=Get-Content "$install/TEngineLauncher.runtimeconfig.json" -Raw | ConvertFrom-Json
    $version=($config.runtimeOptions.includedFrameworks | Where-Object name -eq 'Microsoft.NETCore.App').version
    $assets=Get-Content "$PSScriptRoot/../WindowsLauncher/obj/project.assets.json" -Raw | ConvertFrom-Json
    $runtime=$assets.packageFolders.PSObject.Properties.Name | ForEach-Object {
        Join-Path $_ "microsoft.netcore.app.runtime.win-x64/$version"
    } | Where-Object { Test-Path -LiteralPath "$_/LICENSE.TXT" } | Select-Object -First 1
    if ($runtime) {
        foreach ($name in 'LICENSE.TXT','THIRD-PARTY-NOTICES.TXT') {
            Copy-Item -LiteralPath "$runtime/$name" -Destination "$install/dotnet-$name"
        }
    } else {
        Write-Warning "Add the notices from Microsoft.NETCore.App.Runtime.win-x64 $version before distribution."
    }
}
# The policy lives inside the launcher. Do not rely on an editable sidecar.
Remove-Item -LiteralPath $policy
Write-Output "LEAN_LAUNCHER_READY $install/TEngineLauncher.exe"
