using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using TEngine;

namespace GameLogic;

public partial class GameEntry : Node
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly GameApp _app = new();
    private CanvasLayer _launch = null!;
    private Button _retry = null!, _exit = null!;
    private Label _status = null!;
    private bool _booting;
    private bool _faultInjected;
    private bool _offline;

    public override void _Ready()
    {
#if TOOLS
        var args = OS.GetCmdlineUserArgs();
        var check = Array.Exists(args, a => a == "--check-ui");
        if (check || Array.Exists(args, a => a == "--generate-ui"))
        {
            try
            {
                foreach (var name in new[] { "Hud", "SettingsUI" })
                    TEngine.Editor.UiBindings.Generate($"res://Game/UI/{name}.tscn", check);
                if (Array.Exists(args, a => a == "--test-atlas")) TEngine.Editor.AtlasBuilder.Test();
                GetTree().Quit();
            }
            catch (Exception error) { GD.PushError(error.Message); GetTree().Quit(1); }
            return;
        }
#endif
        _launch = GetNode<CanvasLayer>("Launch");
        _status = _launch.GetNode<Label>("Status");
        _retry = _launch.GetNode<Button>("Retry");
        _exit = _launch.GetNode<Button>("Exit");
        _retry.Pressed += Boot;
        _exit.Pressed += () =>
        {
            if (GameModule.Procedure.Current == "UpdateContent") { _offline = true; Boot(); }
            else GetTree().Quit();
        };
        GameModule.Procedure.Changed += Step;
        GameModule.Scene.SetRoot(GetNode("World"));
        Boot();
    }

    private void Step(string name)
    {
        _status.Text = $"TEngine    /    {name}";
        GD.Print($"[Procedure] {name}");
        Log.Info($"Procedure {name}");
    }

    private async void Boot()
    {
        if (_booting) return;
        _booting = true;
        _exit.Visible = _retry.Visible = false;
        var args = OS.GetCmdlineUserArgs();
        bool test = Array.Exists(args, a => a == "--smoke-test");
        bool checkUpdates = Array.Exists(args, a => a == "--check-updates");
        try
        {
            await GameModule.Procedure.StartProcedureAsync(
                new("Launch", _ => Task.CompletedTask),
                new("Splash", async _ => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame)),
                new("InitPackage", _ =>
                {
                    var resources = GameModule.Resource;
                    _app.Rules.Initialize();
                    ContentUpdate.Initialize(resources.DefaultPackage);
                    resources.Register("Harbor", "res://Game/World/Harbor.tscn", "world");
                    resources.Register("Range", "res://Game/World/Range.tscn", "world");
                    if (!_faultInjected && Array.Exists(args, a => a == "--missing-ui"))
                        _faultInjected = true;
                    else
                        resources.Register(nameof(BattleMainUI), "res://Game/UI/Hud.tscn", "ui");
                    resources.Register(nameof(TrainingUI), "res://Game/UI/Hud.tscn", "ui");
                    resources.Register(nameof(SettingsUI), "res://Game/UI/SettingsUI.tscn", "ui");
                    return Task.CompletedTask;
                }),
                new("UpdateContent", _ => _offline ? Task.CompletedTask : ContentUpdate.Check(_launch, checkUpdates, test, _lifetime.Token)),
                new("UpdateRules", _ => _offline ? Task.CompletedTask : _app.Rules.Check(_lifetime.Token)),
                new("InitResources", _ =>
                {
                    GameModule.Resource.Validate(nameof(BattleMainUI), nameof(TrainingUI), nameof(SettingsUI));
                    return Task.CompletedTask;
                }),
                new("LoadConfig", _ =>
                {
                    var stations = ConfigSystem.Instance.Load().TbStation;
                    foreach (var row in stations.DataList) _app.Rules.Reward(row);
                    GD.Print($"[Rules] harbor={_app.Rules.Reward(stations.Get(ConfigSystem.HarborId))} range={_app.Rules.Reward(stations.Get(ConfigSystem.RangeId))}");
                    _app.LoadSettings(test);
                    GD.Print($"[Luban] TbStation rows={stations.DataList.Count} harbor={stations.Get(ConfigSystem.HarborId).EnergyPerClick} range={stations.Get(ConfigSystem.RangeId).EnergyPerClick}");
                    return Task.CompletedTask;
                }),
                new("Preload", token => GameModule.Resource.LoadAssetAsync<PackedScene>(nameof(BattleMainUI), token)),
                new("StartGame", _ => _app.Entrance(_lifetime.Token)));
            _launch.Hide();
            var updates = GameModule.Resource.DefaultPackage.Updates;
            bool trial = updates?.IsTrial == true;
            updates?.ConfirmLaunch();
            _app.Rules.Confirm();
            if (checkUpdates && trial) await ContentUpdate.Download(_lifetime.Token);
            if (test) await SmokeTest.Run(this, _app, Array.Exists(args, a => a == "--capture"));
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            bool expectedFault = _faultInjected && error is System.Collections.Generic.KeyNotFoundException
                && GameModule.Procedure.Current == "InitResources" && error.Message.Contains(nameof(BattleMainUI));
            if (expectedFault) GD.Print($"[Expected fault] {error.Message}");
            else
            {
#if TENGINE_LEANCLR
                GD.PushError($"Boot failed in {GameModule.Procedure.Current}: {error.GetType().FullName}");
                GD.PushError(error.Message);
#else
                Log.Exception(error);
                GD.PushError(error.ToString());
#endif
            }
            if (test && !expectedFault) { GetTree().Quit(1); return; }
            _launch.Show();
            _exit.Text = GameModule.Procedure.Current == "UpdateContent" ? "离线继续" : "退出";
            _status.Text = $"启动失败   /   {GameModule.Procedure.Current}\n{error.Message}";
            _exit.Visible = _retry.Visible = true;
            if (test)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _retry.CallDeferred(GodotObject.MethodName.EmitSignal, BaseButton.SignalName.Pressed);
            }
        }
        finally { _booting = false; }
    }

    public override void _ExitTree()
    {
        _lifetime.Cancel();
        GameModule.Procedure.Changed -= Step;
        GameModule.UI.CloseAll();
        GameModule.Scene.Unload();
        ConfigSystem.Instance.Clear();
        GameModule.Audio.StopAll();
        InterfaceSound.Clear();
        OrbitScene.Clear();
        Style.Clear();
        _app.Rules.Dispose();
        _lifetime.Dispose();
    }
}
