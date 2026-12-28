using System;
using System.Collections.Generic;
using Godot;

namespace TEngine;

public interface IPooledNode
{
    void OnSpawn();
    void OnUnspawn();
}

/// <summary>Each key has one factory and may retain up to capacity detached nodes.</summary>
public sealed class ObjectPoolModule : Module, IUpdateModule
{
    private double _time;
    private sealed record Pool(Func<Node> Create, int Capacity, float Lifetime)
    {
        public readonly Queue<(Node Node, double Created)> Idle = new();
    }
    private readonly Dictionary<string, Pool> _pools = new();
    private readonly Dictionary<Node, Pool> _active = new();
    public int InUseCount => _active.Count;
    public int IdleCount { get; private set; }
    public override int Priority => 20;

    public void Register(string name, Func<Node> create, int capacity = 16, float idleSeconds = 60)
    {
        ArgumentNullException.ThrowIfNull(create);
        if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        if (idleSeconds < 0 || !float.IsFinite(idleSeconds)) throw new ArgumentOutOfRangeException(nameof(idleSeconds));
        _pools.Add(name, new Pool(create, capacity, idleSeconds));
    }

    public void Prewarm(string name, int count)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var pool = _pools[name];
        while (pool.Idle.Count < Math.Min(count, pool.Capacity))
        {
            var node = pool.Create();
            if (node.GetParent() != null) throw new InvalidOperationException("Prewarm requires a detached node.");
            pool.Idle.Enqueue((node, _time));
            IdleCount++;
        }
    }

    public void Update(float delta, float realDelta)
    {
        _time += realDelta;
        foreach (var pool in _pools.Values)
            while (pool.Lifetime > 0 && pool.Idle.TryPeek(out var entry) && _time - entry.Created >= pool.Lifetime)
            {
                pool.Idle.Dequeue();
                IdleCount--;
                if (GodotObject.IsInstanceValid(entry.Node)) entry.Node.Free();
            }
    }

    public Node Spawn(string name, Node parent)
    {
        var pool = _pools[name];
        Node? node = null;
        while (pool.Idle.TryDequeue(out var entry))
        {
            node = entry.Node;
            IdleCount--;
            if (GodotObject.IsInstanceValid(node) && !node.IsQueuedForDeletion()) break;
            node = null;
        }
        node ??= pool.Create();
        if (node.GetParent() != null || !_active.TryAdd(node, pool))
            throw new InvalidOperationException("Pool factory must return a new detached node.");
        parent.AddChild(node);
        try { (node as IPooledNode)?.OnSpawn(); }
        catch { _active.Remove(node); node.QueueFree(); throw; }
        return node;
    }

    public void Unspawn(Node node)
    {
        if (!_active.Remove(node, out var pool)) throw new InvalidOperationException("Unknown or already returned node.");
        if (!GodotObject.IsInstanceValid(node) || node.IsQueuedForDeletion()) return;
        try { (node as IPooledNode)?.OnUnspawn(); }
        catch { node.QueueFree(); throw; }
        node.GetParent()?.RemoveChild(node);
        if (pool.Idle.Count >= pool.Capacity) node.QueueFree();
        else { pool.Idle.Enqueue((node, _time)); IdleCount++; }
    }

    public int TrimIdle()
    {
        int released = IdleCount;
        foreach (var pool in _pools.Values)
            while (pool.Idle.TryDequeue(out var entry))
                if (GodotObject.IsInstanceValid(entry.Node)) entry.Node.Free();
        IdleCount = 0;
        return released;
    }

    public override void Shutdown()
    {
        foreach (var node in _active.Keys)
            if (GodotObject.IsInstanceValid(node)) node.QueueFree();
        TrimIdle();
        _pools.Clear();
        _active.Clear();
    }
}
