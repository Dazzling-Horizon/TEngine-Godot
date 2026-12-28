#if TOOLS
using System;
using Godot;

namespace TEngine.Editor;

[Tool]
public partial class TEngineEditor : EditorPlugin
{
    private const string Menu = "TEngine / 生成当前 UI 绑定";
    private bool _busy;
    public override void _EnterTree()
    {
        AddToolMenuItem(Menu, Callable.From(Generate));
        AddToolMenuItem("TEngine / 打包选中图片为图集", Callable.From(AtlasBuilder.BuildSelection));
        AddToolMenuItem("TEngine / Luban 导表", Callable.From(() => RunGenerator("ConfigExporter")));
        AddToolMenuItem("TEngine / 生成接口事件", Callable.From(() => RunGenerator("EventGenerator")));
    }
    public override void _ExitTree()
    {
        RemoveToolMenuItem(Menu);
        RemoveToolMenuItem("TEngine / 打包选中图片为图集");
        RemoveToolMenuItem("TEngine / Luban 导表");
        RemoveToolMenuItem("TEngine / 生成接口事件");
    }
    private async void RunGenerator(string project)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var root = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), ".."));
            var start = new System.Diagnostics.ProcessStartInfo("dotnet")
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var arg in new[] { "run", "--project", "Tools/" + project }) start.ArgumentList.Add(arg);
            using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException(project);
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            GD.Print(await stdout);
            var error = await stderr;
            if (process.ExitCode != 0) throw new InvalidOperationException(error);
            if (GodotObject.IsInstanceValid(this)) EditorInterface.Singleton.GetResourceFilesystem().Scan();
        }
        catch (Exception error) { GD.PushError(error.Message); }
        finally { _busy = false; }
    }
    private static void Generate()
    {
        try
        {
            var scene = EditorInterface.Singleton.GetEditedSceneRoot();
            if (scene is not Control || string.IsNullOrEmpty(scene.SceneFilePath))
                throw new InvalidOperationException("请先保存以 Control 为根节点的 UI 场景。");
            UiBindings.Generate(scene.SceneFilePath);
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        }
        catch (Exception error) { GD.PushError(error.Message); }
    }
}
#endif
