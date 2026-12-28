param(
    [Parameter(Mandatory=$true)][string]$SdkRoot,
    [Parameter(Mandatory=$true)][string]$GodotMono,
    [string]$Project = "$PSScriptRoot/../../GodotProject"
)
$ErrorActionPreference='Stop'
$SdkRoot=(Resolve-Path -LiteralPath $SdkRoot).Path
$source=Join-Path $SdkRoot 'tools/prepare_m1_managed.py'
# Keep the pinned SDK untouched. Its helper resolves ROOT from the file location.
$adapter=Join-Path $SdkRoot 'tools/prepare_tengine_managed.py'
$analyzer=Join-Path $env:USERPROFILE '.nuget/packages/godot.sourcegenerators/4.7.2/analyzers/dotnet/cs/Godot.SourceGenerators.dll'
if(!(Test-Path -LiteralPath $analyzer)){throw 'First restore the official Godot .NET project.'}
$script=[IO.File]::ReadAllText($source).ReplaceLineEndings("`n")
$pos=$script.IndexOf("source_files = sorted(args.sample.glob('*.cs'))")
$end=$script.IndexOf("logic = build / 'managed/DemoLogic'")
if($pos -lt 0 -or $end -lt $pos){throw 'Expected leanclr-godot SDK snapshot 525d29f9'}
$collector=@'
def project_sources(pattern):
    return [p for p in args.sample.rglob(pattern) if not set(p.relative_to(args.sample).parts).intersection({'.godot', '.mono', 'bin', 'obj', '.git', 'artifacts'})]
source_files = sorted(project_sources('*.cs'))
if not source_files:
    raise RuntimeError('Missing C# source files')
owned = game / '.tengine-sources.json'
relative = [p.relative_to(args.sample) for p in source_files]
if owned.is_file():
    for name in json.loads(owned.read_text(encoding='utf-8')):
        candidate = (game / name).resolve()
        if not candidate.is_relative_to(game.resolve()) or candidate.suffix != '.cs':
            raise RuntimeError('Bad staging path')
        if candidate.relative_to(game.resolve()) not in relative and candidate.is_file():
            candidate.unlink()
for source_file, rel in zip(source_files, relative):
    target = game / rel
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source_file, target)
owned.write_text(json.dumps([str(p) for p in relative]), encoding='utf-8')
public_analyzer = Path(r'ANALYZER')
'@
$script=$script.Substring(0,$pos)+$collector.Replace('ANALYZER',$analyzer)+"`n"+$script.Substring($end)
$script=$script.Replace("for p in args.sample.glob(pattern)","for p in project_sources(pattern)")
$script=$script.Replace('<GodotProjectDir>','<DefineConstants>TENGINE_LEANCLR</DefineConstants><Nullable>enable</Nullable><GodotProjectDir>')
[IO.File]::WriteAllText($adapter,$script)
$projectPath=(Resolve-Path -LiteralPath $Project).Path
Push-Location -LiteralPath $SdkRoot
try {
    if (!(Test-Path 'extern/godot/modules/mono/SdkPackageVersions.props')) {
        python -c 'import sys; sys.path.insert(0, sys.argv[1]); import build_assemblies; build_assemblies.generate_sdk_package_versions()' "$SdkRoot/extern/godot/modules/mono/build_scripts"
        if ($LASTEXITCODE) { throw 'Godot SDK version generation failed.' }
    }
    dotnet build "extern/godot/modules/mono/glue/GodotSharp/Godot.SourceGenerators.Internal/Godot.SourceGenerators.Internal.csproj" -c Debug -v:q
    if ($LASTEXITCODE) { throw 'Cannot build the SDK source generator.' }
    python $adapter --godot-mono $GodotMono --sample $projectPath
    if ($LASTEXITCODE) { throw 'LeanCLR managed build failed.' }
} finally { Pop-Location }
