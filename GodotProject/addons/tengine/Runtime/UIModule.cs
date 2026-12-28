using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace TEngine;

public sealed class UIModule : Module
{
    private sealed class Slot
    {
        public required Type Key;
        public required WindowAttribute Options;
        public required object[] Data;
        public readonly CancellationTokenSource Lifetime = new();
        public readonly TaskCompletionSource<UIWindow> Ready = new();
        public UIWindow? Window;
        public YooAsset.AssetHandle<PackedScene>? Handle;
        public bool Hidden;
        public int CloseTimer;
    }

    private readonly Dictionary<UILayer, CanvasLayer> _layers = new();
    private readonly List<Slot> _stack = new();
    private readonly Node _root;
    public int Count => _stack.Count;
    internal UIModule(Node root) => _root = root;

    public override void OnInit()
    {
        foreach (var layer in Enum.GetValues<UILayer>())
        {
            var canvas = new CanvasLayer { Name = layer.ToString(), Layer = 10 + (int)layer };
            _root.AddChild(canvas);
            _layers.Add(layer, canvas);
        }
    }

    public bool HasWindow<T>() where T : UIWindow => Find<T>() != null;
    public T? GetUI<T>() where T : UIWindow => Find<T>()?.Window as T;
    private Slot? Find<T>() where T : UIWindow => _stack.Find(item => item.Key == typeof(T));

    // Keep the original fire-and-forget calling convention, but observe failures.
    public async void ShowUIAsync<T>(params object[] userDatas) where T : UIWindow, new()
    {
        try { await ShowUIAsyncAwait<T>(userDatas); }
        catch (OperationCanceledException) { }
        catch (Exception error) { GD.PushError(error.ToString()); }
    }

    public async Task<T> ShowUIAsyncAwait<T>(params object[] userDatas) where T : UIWindow, new()
    {
        var slot = Find<T>();
        if (slot == null)
        {
            slot = new Slot
            {
                Key = typeof(T), Data = userDatas,
                Options = typeof(T).GetCustomAttribute<WindowAttribute>() ?? new WindowAttribute()
            };
            _stack.Add(slot);
            _ = Open<T>(slot);
        }
        else
        {
            CancelHide(slot);
            slot.Hidden = false;
            slot.Data = userDatas;
            _stack.Remove(slot);
            _stack.Add(slot);
            slot.Window?.Refresh(userDatas);
            Sort();
        }
        return (T)await slot.Ready.Task;
    }

    private async Task Open<T>(Slot slot) where T : UIWindow, new()
    {
        Control? panel = null;
        try
        {
            var path = string.IsNullOrEmpty(slot.Options.Location) ? slot.Key.Name : slot.Options.Location;
            var token = slot.Lifetime.Token;
            var handle = await GameModule.Resource.LoadAssetAsyncHandle<PackedScene>(path, token);
            if (token.IsCancellationRequested) { handle.Release(); return; }
            slot.Handle = handle;
            var instance = handle.AssetObject.Instantiate();
            if (instance is not Control root)
            {
                instance.QueueFree();
                throw new InvalidOperationException($"{path} must have a Control root.");
            }
            panel = root;
            _layers[slot.Options.Layer].AddChild(panel);
            if (token.IsCancellationRequested) { panel.QueueFree(); return; }
            var window = new T();
            slot.Window = window;
            window.Create(panel, slot.Data);
            token.ThrowIfCancellationRequested();
            window.Refresh(slot.Data);
            Sort();
            slot.Ready.TrySetResult(window);
        }
        catch (Exception error)
        {
            if (!_stack.Contains(slot)) return;
            if (slot.Window == null) panel?.QueueFree();
            Close(slot, error);
        }
    }

    public void HideUI<T>() where T : UIWindow
    {
        var slot = Find<T>();
        if (slot == null) return;
        if (slot.Options.HideTimeToClose <= 0) { Close(slot); return; }
        CancelHide(slot);
        slot.Hidden = true;
        slot.CloseTimer = GameModule.Timer.AddTimer(() => Close(slot), slot.Options.HideTimeToClose, isUnscaled: true);
        Sort();
    }

    private static void CancelHide(Slot slot)
    {
        if (slot.CloseTimer != 0) GameModule.Timer.RemoveTimer(slot.CloseTimer);
        slot.CloseTimer = 0;
    }

    public void CloseUI<T>() where T : UIWindow
    {
        if (Find<T>() is { } slot) Close(slot);
    }

    private void Close(Slot slot, Exception? error = null)
    {
        if (!_stack.Remove(slot)) return;
        CancelHide(slot);
        slot.Lifetime.Cancel();
        slot.Lifetime.Dispose();
        slot.Handle?.Release();
        slot.Handle = null;
        if (slot.Window is { } ui)
        {
            try { ui.Destroy(); }
            catch (Exception cleanupError) { GD.PushError(cleanupError.ToString()); }
            if (GodotObject.IsInstanceValid(ui.Panel))
            {
                ui.Panel.Hide();
                ui.Panel.QueueFree();
            }
        }
        Sort();
        if (error != null) slot.Ready.TrySetException(error);
        else slot.Ready.TrySetCanceled();
    }

    private void Sort()
    {
        bool covered = false;
        for (int layer = (int)UILayer.System; layer >= 0; --layer)
        {
            for (int i = _stack.Count - 1; i >= 0; --i)
            {
                var slot = _stack[i];
                if ((int)slot.Options.Layer != layer || slot.Window is not { } window) continue;
                var panel = window.Panel;
                panel.GetParent().MoveChild(panel, 0);
                panel.Visible = !covered && !slot.Hidden;
                if (panel.Visible && slot.Options.FullScreen) covered = true;
            }
        }
    }

    public void CloseAll()
    {
        foreach (var slot in _stack.ToArray()) Close(slot);
    }

    public override void Shutdown()
    {
        CloseAll();
        _layers.Clear();
    }
}
