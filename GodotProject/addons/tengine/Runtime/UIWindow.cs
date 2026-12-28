using System;
using System.Collections.Generic;
using Godot;

namespace TEngine;

public enum UILayer { Bottom, UI, Top, Tips, System }

[AttributeUsage(AttributeTargets.Class)]
public sealed class WindowAttribute : Attribute
{
    public UILayer Layer { get; }
    public string Location { get; }
    public bool FullScreen { get; }
    public float HideTimeToClose { get; }

    public WindowAttribute(UILayer windowLayer = UILayer.UI, string location = "", bool fullScreen = false, float hideTimeToClose = 10)
    {
        Layer = windowLayer;
        Location = location;
        FullScreen = fullScreen;
        HideTimeToClose = hideTimeToClose;
    }
}

/// <summary>A C# controller bound to a Control tree. No Node inheritance required.</summary>
public abstract class UIBase
{
    private readonly Stack<Action> _cleanup = new();
    public Control Panel { get; private set; } = null!;
    public bool IsDestroyed { get; private set; }
    protected object[] UserDatas { get; private set; } = Array.Empty<object>();

    protected T FindChildComponent<T>(string path) where T : Node =>
        Panel.GetNodeOrNull<T>(path) ?? throw new InvalidOperationException($"{GetType().Name}: expected {typeof(T).Name} at {path}");

    protected void Bind(Button button, Action action)
    {
        button.Pressed += action;
        _cleanup.Push(() => { if (GodotObject.IsInstanceValid(button)) button.Pressed -= action; });
    }

    protected void AddUIEvent(object id, Action action)
    {
        if (GameEvent.AddEventListener(id, action))
            _cleanup.Push(() => GameEvent.RemoveEventListener(id, action));
    }

    protected void AddUIEvent<T1, T2>(object id, Action<T1, T2> action)
    {
        if (GameEvent.AddEventListener(id, action))
            _cleanup.Push(() => GameEvent.RemoveEventListener(id, action));
    }

    protected void AddUIEvent<T>(object id, Action<T> action)
    {
        if (GameEvent.AddEventListener(id, action))
            _cleanup.Push(() => GameEvent.RemoveEventListener(id, action));
    }

    protected T CreateWidget<T>(string path) where T : UIWidget, new()
    {
        var child = new T();
        _cleanup.Push(child.Destroy);
        child.Create(FindChildComponent<Control>(path), Array.Empty<object>());
        child.Refresh(Array.Empty<object>());
        return child;
    }

    protected virtual void ScriptGenerator() { }
    protected virtual void BindMemberProperty() { }
    protected virtual void RegisterEvent() { }
    protected virtual void OnCreate() { }
    protected virtual void OnRefresh() { }
    protected virtual void OnDestroy() { }

    internal void Create(Control panel, object[] data)
    {
        Panel = panel;
        UserDatas = data;
        ScriptGenerator();
        BindMemberProperty();
        RegisterEvent();
        OnCreate();
    }

    internal void Refresh(object[] data)
    {
        UserDatas = data;
        OnRefresh();
    }

    internal void Destroy()
    {
        if (IsDestroyed) return;
        IsDestroyed = true;
        while (_cleanup.TryPop(out var dispose))
        {
            try { dispose(); }
            catch (Exception e) { GD.PushError(e.ToString()); }
        }
        OnDestroy();
    }
}

public abstract class UIWidget : UIBase { }
public abstract class UIWindow : UIBase { }
