#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$BaseClient,
    [Parameter(Mandatory,ParameterSetName='Upgrade')][string]$Candidate,
    [Parameter(Mandatory,ParameterSetName='Restore')][switch]$RestoreBase,
    [Parameter(Mandatory)][ValidateRange(1,2147483647)][int]$Version,
    [Parameter(Mandatory)][string]$Product,
    [Parameter(Mandatory)][string]$PrivateKey,
    [Parameter(Mandatory)][string]$Feed,
    [string]$YooRoot="$PSScriptRoot/../../../Yooasset-Godot"
)
$ErrorActionPreference='Stop'
$tool=(Resolve-Path -LiteralPath "$YooRoot/Tools/YooPack").Path
$secret=(Resolve-Path -LiteralPath $PrivateKey).Path
$destination=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Feed)
if ($secret.StartsWith($destination.TrimEnd('\','/')+'\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Store the signing key outside the feed.'
}
$work=Join-Path ([IO.Path]::GetTempPath()) ('TEngine-Code-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $work
try {
    if ($RestoreBase) {
        $lines=dotnet run --project "$PSScriptRoot/CodePublisher" -c Release -- restore $BaseClient $Product $work
    } else {
        $lines=dotnet run --project "$PSScriptRoot/CodePublisher" -c Release -- stage $BaseClient $Product $work $Candidate
    }
    $lines
    if ($LASTEXITCODE) {throw 'Code preflight failed. Nothing was published.'}
    $channel=@($lines | Where-Object {$_ -match '^CHANNEL [a-zA-Z0-9_-]+$'})
    if ($channel.Count -ne 1) {throw 'Missing or duplicate channel.'}
    dotnet run --project $tool -- build ($channel[0].Substring(8)) LeanCLR-Windows-x64 $Version "$work/content" $destination $secret
    if ($LASTEXITCODE) {throw 'Could not sign the code snapshot.'}
    Write-Output "LEAN_CODE_PUBLISHED version=$Version feed=$destination"
} finally {
    foreach ($name in 'TEngineGodot.exe','TEngineGodot.pck','content/Gameplay.dll.bytes','content/manifest.json') {
        [IO.File]::Delete((Join-Path $work $name))
    }
    if (Test-Path -LiteralPath "$work/content") { [IO.Directory]::Delete("$work/content") }
    [IO.Directory]::Delete($work)
}
