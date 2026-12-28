param(
    [Parameter(Mandatory=$true)][string]$SdkRoot,
    [string]$Assembly = "$SdkRoot/build/m1/managed/Gameplay/bin/Release/net10.0/Gameplay.dll"
)
$ErrorActionPreference = 'Stop'
$inspection = Join-Path $SdkRoot 'tools/managed-info'
$dll = Join-Path $inspection 'bin/Release/net10.0/ManagedInfo.dll'
$game = (Resolve-Path -LiteralPath $Assembly).Path
dotnet build (Join-Path $inspection 'ManagedInfo.csproj') -c Release -v:q
if ($LASTEXITCODE) { throw "ManagedInfo failed to build" }
$raw = dotnet $dll --scan $game
if ($LASTEXITCODE) { throw "Cannot scan $game" }
$report = @($raw | ConvertFrom-Json)[0]
$raw = dotnet $dll --scripts $game
if ($LASTEXITCODE) { throw "Cannot inspect scripts" }
$scripts = $raw | ConvertFrom-Json
# Match the upstream Windows deny list in tools/check-publication.py (525d29f9).
$denied = @($report.members | Where-Object { $_ -cmatch '^(System\.Threading\.(Thread|ThreadPool)::|System\.Threading\.Tasks\.Task::Run|System\.Reflection\.Emit\.|System\.Runtime\.Loader\.|System\.Runtime\.InteropServices\.NativeLibrary::(Load|TryLoad|GetExport|TryGetExport|Free)|System\.Reflection\.Assembly::Load)' })
$errors = @($denied) + @($report.imports)
$gameDir = Join-Path $PSScriptRoot '../../GodotProject'
$uncollected = @(Get-ChildItem $gameDir -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch '[\\/]\.godot[\\/]' -and $_.Directory.FullName -ne (Resolve-Path $gameDir).Path })
[pscustomobject]@{
    Assembly = $report.assembly
    Scripts = ($scripts.path -join ', ')
    MemberReferences = $report.members.Count
    RejectedReferences = $denied.Count
    NativeImports = $report.imports.Count
    NestedSourcesOutsideSampleCollector = $uncollected.Count
    HasWindowsTemplate = Test-Path (Join-Path $SdkRoot 'build/sdk/templates/win64/interpreter/template.json')
    CheckScope = 'Direct references only. No runtime or hot-update certification.'
} | Format-List | Out-String | Write-Host
if ($errors.Count) { $errors; throw 'Unsupported direct references' }
