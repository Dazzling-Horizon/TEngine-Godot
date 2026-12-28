#requires -Version 7.0
param(
    [Parameter(Mandatory=$true)][string]$SdkRoot,
    [string]$ExporterRoot=$SdkRoot,
    [string]$Bcl='C:/Program Files/dotnet/shared/Microsoft.NETCore.App/10.0.8',
    [string]$Project="$PSScriptRoot/../../GodotProject",
    [switch]$Run
)
$ErrorActionPreference='Stop'
$SdkRoot=(Resolve-Path -LiteralPath $SdkRoot).Path
$Project=(Resolve-Path -LiteralPath $Project).Path
$helper=(Resolve-Path "$ExporterRoot/extern/godot/bin/godot.windows.editor.x86_64.leanclr_m0.mono.console.exe").Path
$Bcl=(Resolve-Path -LiteralPath $Bcl).Path.Replace('\','/')
if($Bcl.Contains("'")){throw 'Use a BCL path without single quotes.'}
if(Test-Path "$Project/Game/Updates/rules.json"){throw 'The Windows .NET managed plugin channel is incompatible with LeanCLR.'}
$script=[IO.File]::ReadAllText("$SdkRoot/tools/publish-m1.py").ReplaceLineEndings([string][char]10)
$script=$script.Replace('C:/Program Files/dotnet/shared/Microsoft.NETCore.App/10.0.8',$Bcl)
$script=$script.Replace('include_filter=""','include_filter="Game/Config/Data/*.bytes,Game/Locale/*.json,Game/Updates/client.json"')
$script=$script.Replace("sample.glob(pattern)]","sources(pattern)]")
$collector=@'
def sources(pattern):
    return [p for p in sample.rglob(pattern) if not set(p.relative_to(sample).parts).intersection({'.godot', '.mono', 'bin', 'obj', '.git', 'artifacts'})]
current_inputs = [
'@
$script=$script.Replace('current_inputs = [',$collector)
$start=$script.IndexOf('protected = [')
$end=$script.IndexOf("shutil.copytree(sample / '.godot/mono'")
if ($start -lt 0 -or $end -lt $start) {throw 'Unexpected SDK source.'}
$stage=@'
protected = list(current_inputs)
before = {str(p): hashlib.sha256(p.read_bytes()).hexdigest() for p in protected}
for pattern in ('*.cs', '*.uid', '*.tscn', '*.tres', '*.csproj', '*.sln', 'project.godot', 'NuGet.Config',
                'Game/Locale/*.json', 'Game/Config/Data/*.bytes', 'Game/Updates/client.json'):
    for source in sources(pattern):
        destination = stage / source.relative_to(sample)
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, destination)
'@
$script=$script.Substring(0,$start)+$stage+[char]10+$script.Substring($end)
$tag=[Guid]::NewGuid().ToString('N').Substring(0,8)
$script=$script.Replace('export-project-', "export-project-$tag-")
$script=$script.Replace("payload-' + args.target","payload-$tag-' + args.target")
$script=$script.Replace('leanclr-node2d','TEngineGodot')
$script=$script.Replace("text = project.read_text(encoding='utf-8')","text = project.read_text(encoding='utf-8') + '\n[physics]\n3d/physics_engine=`"Dummy`"\n'")
$script=$script.Replace('timeout=180','timeout=360')
$publish="$SdkRoot/tools/publish-tengine.py"
[IO.File]::WriteAllText($publish,$script)
$output="$SdkRoot/build/export/TEngine-$tag"
Write-Host "LEANCLR_OUTPUT $output"
& "$PSScriptRoot/Check.ps1" -SdkRoot $SdkRoot -Assembly "$SdkRoot/build/m1/managed/Gameplay/bin/Release/net10.0/Gameplay.dll"
python $publish --sample $Project --helper $helper --output $output
if ($LASTEXITCODE) {throw 'Publishing failed. Inspect build/m1/publish-*.log'}
python "$SdkRoot/tools/check-publication.py" "$output/publication.json" --sample $Project --experimental
if ($LASTEXITCODE) {throw 'Upstream compatibility check rejected this build.'}
Copy-Item -LiteralPath "$PSScriptRoot/../../Notices" -Destination "$output" -Recurse
Copy-Item -LiteralPath "$SdkRoot/LICENSE" -Destination "$output/Notices/LeanCLR-Godot-LICENSE.txt"
Copy-Item -LiteralPath "$SdkRoot/THIRD_PARTY_NOTICES.md" -Destination "$output/Notices/LeanCLR-Godot-NOTICES.md"
if ($Run) {
    $proc=Start-Process -WindowStyle Hidden -FilePath "$output/TEngineGodot.exe" -WorkingDirectory $output -ArgumentList @('--headless','--quit-after','3000','--','--smoke-test') -PassThru -RedirectStandardOutput "$output/smoke.out" -RedirectStandardError "$output/smoke.err"
    if (!$proc.WaitForExit(120000)) { $proc.Kill(); throw 'LeanCLR runtime timed out.' }
    $log=Get-Content -LiteralPath "$output/smoke.out","$output/smoke.err" -Raw | Out-String
    if ($proc.ExitCode -or $log -notmatch 'TENGINE_SMOKE_PASS' -or $log -match 'ERROR:|WARNING:') {
        throw "LeanCLR smoke failed. Inspect $output/smoke.out and smoke.err."
    }
    Write-Output "TE_LEANCLR_WINDOWS_PASS $output"
}
