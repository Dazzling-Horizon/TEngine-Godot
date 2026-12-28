using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace TEngine;

public interface ISceneModule
{
    string? Current { get; }
    Node? Instance { get; }
    void SetRoot(Node container);
    Task<Node> LoadSceneAsync(string location, CancellationToken token = default);
    Task LoadAdditiveAsync(string location, bool suspendLoad = false, CancellationToken token = default);
    Node ActivateScene(string location);
    bool IsContainScene(string location);
    bool IsMainScene(string location);
    bool Unload(string location);
    void Unload();
}

internal sealed class SceneModule : Module, ISceneModule
{
    private Node? _root;
    private readonly Dictionary<string,YooAsset.SceneHandle> _extras = new(StringComparer.Ordinal);
    private readonly Dictionary<string,CancellationTokenSource> _staging = new(StringComparer.Ordinal);
    private CancellationTokenSource? _load;
    private YooAsset.AssetHandle<PackedScene>? _sceneHandle;
    public string? Current { get; private set; }
    public Node? Instance { get; private set; }
    public override int Priority => -50;

    public void SetRoot(Node container)
    {
        if (_root == container) return;
        Unload();
        _root = container;
    }

    public async Task<Node> LoadSceneAsync(string location, CancellationToken token = default)
    {
        if (_extras.ContainsKey(location) || _staging.ContainsKey(location))
            throw new InvalidOperationException($"Unload additive scene first: {location}");
        if (!GodotObject.IsInstanceValid(_root) || !_root!.IsInsideTree())
            throw new InvalidOperationException("Call GameModule.Scene.SetRoot with a live node.");
        using var load = new CancellationTokenSource();
#if !TENGINE_LEANCLR
        using var registration = token.Register(load.Cancel);
#endif
        token.ThrowIfCancellationRequested();
        var previous = _load;
        _load = load;
        previous?.Cancel();
        YooAsset.AssetHandle<PackedScene>? incoming = null;
        try
        {
            incoming = await GameModule.Resource.LoadAssetAsyncHandle<PackedScene>(location, load.Token);
            token.ThrowIfCancellationRequested();
            load.Token.ThrowIfCancellationRequested();
            if (!GodotObject.IsInstanceValid(_root) || !_root.IsInsideTree())
                throw new OperationCanceledException("Scene owner exited.");
            var next = incoming.AssetObject.Instantiate();
            var old = Instance;
            _root.AddChild(next);
            if (next.GetParent() != _root)
            {
                next.QueueFree();
                throw new InvalidOperationException($"Cannot attach {location}");
            }
            Instance = next;
            Current = location;
            _sceneHandle?.Release();
            _sceneHandle = incoming;
            incoming = null;
            Release(old);
            return next;
        }
        finally { incoming?.Release(); if (_load == load) _load = null; }
    }

    public bool IsMainScene(string location) => Current == location && GodotObject.IsInstanceValid(Instance);
    public bool IsContainScene(string location) => IsMainScene(location) || _extras.ContainsKey(location);

    public async Task LoadAdditiveAsync(string location, bool suspendLoad = false, CancellationToken token = default)
    {
        if (!GodotObject.IsInstanceValid(_root) || !_root!.IsInsideTree())
            throw new InvalidOperationException("Set the scene root first.");
        using var cts = new CancellationTokenSource();
#if !TENGINE_LEANCLR
        using var registration = token.Register(cts.Cancel);
#endif
        token.ThrowIfCancellationRequested();
        if (IsContainScene(location) || !_staging.TryAdd(location,cts))
            throw new InvalidOperationException($"Scene already active or loading: {location}");
        YooAsset.SceneHandle? scene = null;
        try
        {
            scene = await GameModule.Resource.DefaultPackage.LoadSceneAsync(location, token: cts.Token);
            token.ThrowIfCancellationRequested();
            cts.Token.ThrowIfCancellationRequested();
            if (Current == location) throw new InvalidOperationException("Scene already active.");
            if (!suspendLoad) scene.Activate(_root);
            cts.Token.ThrowIfCancellationRequested();
            _extras.Add(location,scene);
            scene = null;
        }
        finally { scene?.Dispose(); _staging.Remove(location); }
    }
    public Node ActivateScene(string location)
    {
        if (IsMainScene(location)) return Instance!;
        return _extras[location].Activate(_root!);
    }
    public bool Unload(string location)
    {
        if (_staging.TryGetValue(location, out var load)) { load.Cancel(); return true; }
        if (_extras.Remove(location,out var scene)) { scene.Dispose(); return true; }
        if (Current != location) return false;
        UnloadMain();
        return true;
    }

    private static void Release(Node? node)
    {
        if (!GodotObject.IsInstanceValid(node) || node!.IsQueuedForDeletion()) return;
        if (node.IsInsideTree()) node.GetParent()?.RemoveChild(node);
        node.QueueFree();
    }

    public void Unload()
    {
        foreach (var loading in new List<CancellationTokenSource>(_staging.Values)) loading.Cancel();
        foreach (var extra in _extras.Values) extra.Dispose();
        _extras.Clear();
        UnloadMain();
    }

    private void UnloadMain()
    {
        _load?.Cancel();
        Release(Instance);
        _sceneHandle?.Release();
        _sceneHandle = null;
        Instance = null;
        Current = null;
    }

    public override void Shutdown()
    {
        Unload();
        _root = null;
    }
}
