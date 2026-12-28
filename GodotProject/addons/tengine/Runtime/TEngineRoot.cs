using System;
using Godot;

namespace TEngine;

public static class GameModule
{
    public static LogModule Logger => ModuleSystem.GetModule<LogModule>();
    public static NetworkModule Network => ModuleSystem.GetModule<NetworkModule>();
    public static SettingModule Setting => ModuleSystem.GetModule<SettingModule>();
    public static LocalizationModule Localization => ModuleSystem.GetModule<LocalizationModule>();
    public static ObjectPoolModule ObjectPool => ModuleSystem.GetModule<ObjectPoolModule>();
    public static AudioModule Audio => ModuleSystem.GetModule<AudioModule>();
    public static DebuggerModule Debugger => ModuleSystem.GetModule<DebuggerModule>();
    public static IResourceModule Resource => ModuleSystem.GetModule<IResourceModule>();
    public static ITimerModule Timer => ModuleSystem.GetModule<ITimerModule>();
    public static IProcedureModule Procedure => ModuleSystem.GetModule<IProcedureModule>();
    public static IFsmModule Fsm => ModuleSystem.GetModule<IFsmModule>();
    public static ISceneModule Scene => ModuleSystem.GetModule<ISceneModule>();
    public static UIModule UI => ModuleSystem.GetModule<UIModule>();
}

/// <summary>Register this script once in Project Settings → Globals → Autoload.</summary>
public partial class TEngineRoot : Node
{
    private static TEngineRoot? _active;
    private ulong _last;

    public override void _EnterTree()
    {
        if (_active != null) throw new InvalidOperationException("Duplicate TEngineRoot autoload.");
        _active = this;
        ProcessMode = ProcessModeEnum.Always;
        _last = Time.GetTicksUsec();
        ModuleSystem.RegisterModule<LogModule>(() => new LogModule());
        ModuleSystem.RegisterModule<NetworkModule>(() => new NetworkModule());
        GameModule.Logger.Configure(ProjectSettings.GlobalizePath("user://logs/game.log"));
        ModuleSystem.RegisterModule<IResourceModule>(() => new ResourceModule());
        ModuleSystem.RegisterModule<SettingModule>(() => new SettingModule());
        ModuleSystem.RegisterModule<LocalizationModule>(() => new LocalizationModule());
        ModuleSystem.RegisterModule<ObjectPoolModule>(() => new ObjectPoolModule());
        ModuleSystem.RegisterModule<AudioModule>(() => new AudioModule(this));
        ModuleSystem.RegisterModule<DebuggerModule>(() => new DebuggerModule(this));
        ModuleSystem.RegisterModule<ITimerModule>(() => new TimerModule());
        ModuleSystem.RegisterModule<IProcedureModule>(() => new ProcedureModule());
        ModuleSystem.RegisterModule<IFsmModule>(() => new FsmModule());
        ModuleSystem.RegisterModule<ISceneModule>(() => new SceneModule());
        ModuleSystem.RegisterModule<UIModule>(() => new UIModule(this));
    }

    public override void _Input(InputEvent input)
    {
        if (input is InputEventKey { Keycode: Key.F3, Pressed: true, Echo: false })
            GameModule.Debugger.Visible = !GameModule.Debugger.Visible;
        if (input is InputEventKey { Keycode: Key.F4, Pressed: true, Echo: false })
            GameModule.Debugger.ToggleConsole();
    }

    public override void _Notification(int what)
    {
        if (_active == this && what == NotificationOsMemoryWarning)
            GameModule.Resource.OnLowMemory();
    }

    public override void _Process(double delta)
    {
        if (_active != this) return;
        ulong now = Time.GetTicksUsec();
        float elapsed = (now - _last) / 1_000_000f;
        _last = now;
        ModuleSystem.Update(GetTree().Paused ? 0f : (float)delta, elapsed);
    }

    public override void _ExitTree()
    {
        if (_active != this) return;
        _active = null;
        ModuleSystem.Shutdown();
    }
}
