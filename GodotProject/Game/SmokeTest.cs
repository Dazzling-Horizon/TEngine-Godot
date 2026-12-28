using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using TEngine;

namespace GameLogic;

/// <summary>Optional integration tests for both the editor build and the exported executable.</summary>
internal static class SmokeTest
{
    public static async Task Run(Node owner, GameApp app, bool capture)
    {
        var tree = owner.GetTree();
        var ui = GameModule.UI;
        var resource = GameModule.Resource;
        int checks = 0;
        void Check(bool value, string message)
        {
#if TENGINE_LEANCLR
            if (checks < 38 || checks >= 138) GD.Print($"[Probe {checks}] {message}");
#endif
            if (!value) throw new InvalidOperationException($"Smoke test failed: {message}");
            checks++;
        }
        async Task Frame() => await owner.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        async Task Capture(string name)
        {
            if (!capture) return;
            await Frame();
            await owner.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = owner.GetViewport().GetTexture().GetImage();
            string path = $"user://{name}.png";
            Check(image.SavePng(path) == Error.Ok, $"save {name}");
            GD.Print(ProjectSettings.GlobalizePath(path));
        }
        static void Press(UIWindow window, string path) =>
            window.Panel.GetNode<Button>(path).EmitSignal(BaseButton.SignalName.Pressed);

        void Click(UIWindow window, string path)
        {
            var position = window.Panel.GetNode<Button>(path).GetGlobalRect().GetCenter();
            var viewport = owner.GetViewport();
            using var motion = new InputEventMouseMotion { Position = position, GlobalPosition = position };
            viewport.PushInput(motion, true);
            foreach (bool pressed in new[] { true, false })
            {
                using var input = new InputEventMouseButton
                {
                    Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = pressed
                };
                viewport.PushInput(input, true);
            }
        }

        await Frame();
        Check(resource.CheckLocationValid("Harbor") && resource.GetAssetInfos("ui").Count == 3, "YooAsset tags");
        Check(resource.DefaultPackage.HandleCount == 2, "world and HUD handles");
        var tables = ConfigSystem.Instance.Tables;
        var harbor = tables.TbStation.Get(ConfigSystem.HarborId);
        var range = tables.TbStation.Get(ConfigSystem.RangeId);
        int gain = app.Rules.Reward(harbor);
        Check(ReferenceEquals(tables, ConfigSystem.Instance.Tables), "tables cached");
        try
        {
            LubanReader.Load("res://Game/Config/Missing", read => read("tbstation"));
            throw new Exception("Missing table accepted");
        }
        catch (InvalidDataException e) { Check(e.Message.Contains("Missing/tbstation.bytes"), "missing table path"); }
        try
        {
            LubanReader.Load("res://Game/Config/Data", read => read("tbstation"));
            throw new Exception("Unread bytes accepted");
        }
        catch (InvalidDataException e) { Check(e.Message.Contains("Data/tbstation.bytes") && e.InnerException is InvalidDataException, "unused bytes"); }

        void CheckStation(UIWindow window, GameConfig.Station row)
        {
            Check(ReferenceEquals(app.CurrentStation, row) && GameModule.Scene.Current == row.Scene, "scene from config");
            Check(window.Panel.GetNode<Label>("Title").Text == row.Title &&
                  window.Panel.GetNode<Label>("Area").Text == row.Area &&
                  window.Panel.GetNode<Label>("Description").Text == row.Description, "copy from config");
            Check(window.Panel.GetNode<Button>("Travel").Text.StartsWith(row.TravelLabel) &&
                  window.Panel.GetNode<Button>("Collect").Text.EndsWith($"+{app.Rules.Reward(row)}"), "buttons from config");
        }

        var main = ui.GetUI<BattleMainUI>()!;
        Check(main != null && main.Panel.Visible, "boot");
        CheckStation(main!, harbor);
        await Capture("harbor");
        Click(main!, "Collect");
        Check(main!.Refreshes == 1 && app.Energy == gain && main.Panel.GetNode<Label>("Energy/Value").Text == gain.ToString("D3"), "event and widget");
        Check(GameEvent.ListenerCount == 2, "two active listeners");

        using var stop = new CancellationTokenSource();
        var cancelled = resource.LoadAssetAsync<PackedScene>("SettingsUI", stop.Token);
        var kept = resource.LoadAssetAsync<PackedScene>("SettingsUI");
        Check(resource.PendingCount == 1, "coalesced asset load");
        stop.Cancel();
        try { await cancelled; throw new Exception("Cancellation ignored"); }
        catch (OperationCanceledException) { checks++; }
        Check(await kept != null && resource.PendingCount == 0, "independent waiters");

        Check(resource.UnloadUnusedAssets() == 1, "only unowned asset released");
        var pending = ui.ShowUIAsyncAwait<SettingsUI>(app);
        ui.CloseUI<SettingsUI>();
        try { await pending; throw new Exception("Closed window reopened"); }
        catch (OperationCanceledException) { checks++; }
        var first = ui.ShowUIAsyncAwait<SettingsUI>(app);
        var second = ui.ShowUIAsyncAwait<SettingsUI>(app);
        var settings = await first;
        Check(ReferenceEquals(settings, await second) && ui.Count == 2, "one panel on double open");
        if (capture) await owner.ToSignal(tree.CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
        await Capture("settings");
        Click(main, "Collect");
        Check(app.Energy == gain, "modal blocks clicks on underlying buttons");
        Press(settings, "Card/Toggle");
        var chineseFont = GameModule.Localization.Font;
        var chineseIcon = GameModule.Localization.Icon;
        Press(settings, "Card/Hide");
        Check(!settings.Panel.Visible && GameModule.Timer.Count == 1, "timed hide");
        Click(main, "Settings");
        Check(settings.Panel.Visible && GameModule.Timer.Count == 0 && settings.Panel.GetNode<Button>("Card/Toggle").Text == "已关闭", "restore draft");
        Press(settings, "Card/Close");
        settings = await ui.ShowUIAsyncAwait<SettingsUI>(app);
        Check(settings.Panel.GetNode<Button>("Card/Toggle").Text == "已开启", "discard draft");
        Press(settings, "Card/Toggle");
        Press(settings, "Card/Volume");
        Press(settings, "Card/Language");
        Press(settings, "Card/Save");
        Check(!app.Orbits && GameModule.Audio.Volume == 1, "apply settings");
        Check(main.Panel.GetNode<Label>("Title").Text == "Star Harbor" && GameModule.Localization.Language == "en", "live translation");
        Check(chineseIcon != GameModule.Localization.Icon && chineseFont != GameModule.Localization.Font &&
              GameModule.Localization.GetString("language.name") == "English", "Luban localization assets");
        var persisted = new SettingModule();
        persisted.Load(app.TestSettings);
        Check(!persisted.GetBool("orbits", true) && persisted.GetInt("volume") == 100 &&
              persisted.GetString("language") == "en", "settings survive reload");
        await Capture("english");
        app.SaveSettings(true, 75, "zh");
        GameModule.Audio.StopAll();
        InterfaceSound.Play();
        Check(GameModule.Audio.PlayingCount == 1 && GameModule.ObjectPool.InUseCount == 1, "sound uses node pool");
        GameModule.Audio.StopAll();
        int idle = GameModule.ObjectPool.IdleCount;
        InterfaceSound.Play();
        Check(idle > 0 && GameModule.ObjectPool.IdleCount == idle - 1, "recycle player");
        GameModule.Audio.StopAll();
        GameModule.Audio.Volume = 0;
        InterfaceSound.Play();
        Check(GameModule.Audio.PlayingCount == 0, "mute");
        GameModule.Audio.Volume = 0.75f;
        using (var silence = new AudioStreamWav { Data = new byte[44100], MixRate = 22050 })
        {
            var player = GameModule.Audio.Play(silence, AudioGroup.Music, true, 1)!;
            GameModule.Audio.Update(0.5f, 0.5f);
            Check(Math.Abs(player.VolumeLinear - 0.5f) < 0.01, "music fade in");
            GameModule.Audio.StopGroup(AudioGroup.Music, 0.4f);
            GameModule.Audio.Update(0.5f, 0.5f);
            Check(GameModule.Audio.PlayingCount == 0, "music fade out");
        }
        var listHost = new ScrollContainer { Size = new(220,160) };
        owner.AddChild(listHost);
        using (var list = new VirtualList<int>(listHost, 32, () => new Label(), (row,_,id) => ((Label)row).Text = id.ToString()))
        {
            list.SetItems(new int[10000]);
            await Frame();
            await Frame();
            listHost.ScrollVertical = 5000;
            await Frame();
            Check(list.First > 100 && list.RowCount <= 8, "virtual list reuses rows");
        }
        listHost.QueueFree();
        GameModule.Debugger.ToggleConsole();
        await Frame();
        GameModule.Debugger.ToggleConsole();
        await Frame();
        GameModule.Debugger.ToggleConsole();
        using var debugKey = new InputEventKey { Keycode = Key.F3, Pressed = true };
        if (capture) await owner.ToSignal(tree.CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
        owner.GetViewport().PushInput(debugKey, true);
        await Frame();
        Check(GameModule.Debugger.Visible, "debugger");
        await Capture("debug");
        owner.GetViewport().PushInput(debugKey, true);
        Check(!GameModule.Debugger.Visible, "toggle F3");

        for (int i = 0; i < 100; ++i)
        {
            var popup = await ui.ShowUIAsyncAwait<SettingsUI>(app);
            ui.CloseUI<SettingsUI>();
            Check(popup.IsDestroyed && GameEvent.ListenerCount == 2 && ui.Count == 1, $"close cycle {i}");
        }
        await Frame();
        Check(owner.GetNode("/root/TEngineRoot/Top").GetChildCount() == 0, "freed popups");
        var old = GameModule.Scene.Instance;
        try { await GameModule.Scene.LoadSceneAsync("Missing"); throw new Exception("Missing scene accepted"); }
        catch (KeyNotFoundException) { Check(old == GameModule.Scene.Instance, "scene survives lookup failure"); }

        int arrived = 0;
        var listener = IPilotEvents.ListenArrived((id, _, _) => arrived = id);
        Click(main, "Travel");
        for (int i = 0; i < 180 && app.IsTraveling; i++) await Frame();
        var training = ui.GetUI<TrainingUI>()!;
        listener.Dispose();
        Check(arrived == range.Id, "generated three argument event");
        Check(main.IsDestroyed && training.Panel.Visible, "travel");
        CheckStation(training, range);
        Check(training.Panel.GetNode<Label>("Energy/Value").Text == gain.ToString("D3"), "energy preserved");
        await Capture("range");
        Press(training, "Collect");
        Check(app.Energy == gain + app.Rules.Reward(range) &&
              training.Panel.GetNode<Label>("Status").Text.Contains($"+{app.Rules.Reward(range)} "), "training reward");
        await app.Travel(false);
        main = ui.GetUI<BattleMainUI>()!;
        Press(main, "Collect");
        Check(training.IsDestroyed && app.Energy == gain * 2 + app.Rules.Reward(range) && main.Refreshes == 1 && GameEvent.ListenerCount == 2, "return");
        ui.HideUI<BattleMainUI>();
        ModuleSystem.Update(0, 11);
        await Frame();
        Check(ui.Count == 0 && GameEvent.ListenerCount == 0 && GameModule.Timer.Count == 0 && resource.PendingCount == 0, "cleanup");
        GameModule.Scene.Unload();
        resource.UnloadUnusedAssets();
        Check(resource.DefaultPackage.HandleCount == 0 && resource.DefaultPackage.CachedCount == 0, "YooAsset cleanup");
        GameModule.Audio.StopAll();
        Check(MemoryPool.InUseCount == 0 && GameModule.ObjectPool.InUseCount == 0, "pool cleanup");
        var scenes = GameModule.Scene;
        await scenes.LoadAdditiveAsync("Range",suspendLoad:true);
        Check(scenes.IsContainScene("Range") && !scenes.IsMainScene("Range") && scenes.Instance == null, "suspended scene");
        var extra = scenes.ActivateScene("Range");
        Check(extra.IsInsideTree() && scenes.ActivateScene("Range") == extra, "additive activation");
        resource.OnLowMemory();
        Check(GameModule.ObjectPool.IdleCount == 0 && resource.DefaultPackage.HandleCount == 1, "low memory preserves active handles");
        Check(scenes.Unload("Range") && !scenes.IsContainScene("Range") && resource.DefaultPackage.HandleCount == 0, "additive unload");
        resource.OnLowMemory();
        File.Delete(ProjectSettings.GlobalizePath(app.TestSettings));
        // Give the audio mixer time to retire the last two short voices before quitting headless.
        await owner.ToSignal(tree.CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
        GD.Print($"TENGINE_SMOKE_PASS checks={checks} windows=0 listeners=0 timers=0 requests=0");
        tree.Quit();
    }
}
