#requires -Version 7.0
param(
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,48}$')][string]$Name = $(Read-Host '项目名称 (ASCII)'),
    [string]$Destination = $(Read-Host '新项目目录'),
    [string]$Godot
)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Destination)) { throw 'Please specify a new directory.' }
$template=(Resolve-Path "$PSScriptRoot/../GodotProject").Path
$target=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if ((Test-Path -LiteralPath $target) -or $target.StartsWith($template + '\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a new folder outside GodotProject. Existing folders are never overwritten.'
}
$null=New-Item -ItemType Directory -Path $target
$null=New-Item -ItemType Directory -Path "$target/addons","$target/Game"
foreach($module in 'tengine','yooasset','tengine_luban') {
    Copy-Item -LiteralPath "$template/addons/$module" -Destination "$target/addons" -Recurse
}
foreach($suffix in 'sln','csproj','csproj.DotSettings','sln.DotSettings') {
    $file="$template/TEngineGodot.$suffix"
    if(Test-Path $file) {
        $contents=[IO.File]::ReadAllText($file).Replace('TEngineGodot',$Name)
        [IO.File]::WriteAllText("$target/$Name.$suffix",$contents)
    }
}
foreach($file in 'project.godot','export_presets.cfg') {
    $text=[IO.File]::ReadAllText("$template/$file").Replace('TEngineGodot',$Name).Replace('TEngine Godot',$Name)
    $text=$text.Replace('GameEntry.tscn','Main.tscn').Replace('../artifacts/win64/','build/')
    $text=$text -replace 'include_filter="[^"]*"','include_filter="Game/**/*.bytes,Game/**/*.json"'
    [IO.File]::WriteAllText("$target/$file",$text)
}
@'
[gd_scene load_steps=2 format=3]
[ext_resource type="Script" path="res://Game/Main.cs" id="1"]
[node name="Main" type="Node"]
script = ExtResource("1")
'@ | Set-Content "$target/Game/Main.tscn" -Encoding utf8
@'
using System;
using Godot;
using TEngine;
public partial class Main : Node
{
    public override void _Ready()
    {
        var text = new Label { Text = ProjectSettings.GetSetting("application/config/name").AsString(),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        AddChild(text);
        text.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        text.AddThemeFontSizeOverride("font_size", 42);
        GameModule.Scene.SetRoot(this);
        GameModule.Resource.Register("Main", "res://Game/Main.tscn", "world");
        GameModule.Resource.Validate("Main");
        Log.Info("Project running.");
        if (Array.Exists(OS.GetCmdlineUserArgs(), arg => arg == "--smoke-test"))
        {
            GD.Print("NEW_PROJECT_PASS");
            GetTree().Quit();
        }
    }
}
'@ | Set-Content "$target/Game/Main.cs" -Encoding utf8
@'
.godot/
.mono/
bin/
obj/
build/
*.pem
*.pfx
'@ | Set-Content "$target/.gitignore"
Copy-Item -LiteralPath "$PSScriptRoot/../Notices" -Destination "$target" -Recurse
dotnet build "$target/$Name.sln" -v:q
if ($LASTEXITCODE) {throw 'Generated project build failed.'}
if ($Godot) {
    $messages=& $Godot --headless --path $target --import 2>&1
    if ($LASTEXITCODE -or $messages -match 'ERROR:') {throw ($messages -join [Environment]::NewLine)}
    $messages=& $Godot --headless --path $target --quit-after 300 -- --smoke-test 2>&1
    if ($LASTEXITCODE -or $messages -match 'ERROR:|WARNING:' -or !($messages -match 'NEW_PROJECT_PASS')) {
        throw ($messages -join [Environment]::NewLine)
    }
    Write-Host 'NEW_PROJECT_PASS'
}
Write-Host "$target/project.godot"
