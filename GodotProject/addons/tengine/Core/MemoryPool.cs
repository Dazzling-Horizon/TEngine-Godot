using System;
using System.Collections.Generic;

namespace TEngine;

public interface IMemory { void Clear(); }

/// <summary>Single-threaded managed object reuse with strict ownership and bounded idle storage.</summary>
public static class MemoryPool
{
    private static readonly Dictionary<Type, Stack<IMemory>> Free = new();
    private static readonly HashSet<IMemory> Rented = new(ReferenceEqualityComparer.Instance);
    public static int InUseCount => Rented.Count;
    public static int Count => Free.Count;
    public static int CapacityPerType { get; set; } = 128;
    private static readonly Dictionary<Type, double> LastUsed = new();
    private static double _now, _nextSweep;
    public static double IdleSeconds { get; set; } = 60;
    public static int Available<T>() where T : class, IMemory => Free.GetValueOrDefault(typeof(T))?.Count ?? 0;
    public static void Add<T>(int count) where T : class, IMemory, new()
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (!Free.TryGetValue(typeof(T), out var pool)) Free[typeof(T)] = pool = new();
        LastUsed[typeof(T)] = _now;
        while (count-- > 0 && pool.Count < CapacityPerType) pool.Push(new T());
    }
    public static void Remove<T>(int count) where T : class, IMemory
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (Free.TryGetValue(typeof(T), out var pool))
            while (count-- > 0 && pool.Count > 0) pool.Pop();
    }
    public static void Update(float seconds)
    {
        _now += seconds;
        if (_now < _nextSweep || IdleSeconds <= 0) return;
        _nextSweep = _now + 1;
        foreach (var (type, pool) in Free)
            if (_now - LastUsed[type] >= IdleSeconds) pool.Clear();
    }
    public static T Acquire<T>() where T : class, IMemory, new()
    {
        var type = typeof(T);
        LastUsed[type] = _now;
        if (!Free.TryGetValue(type, out var stack)) Free.Add(type, stack = new());
        var value = stack.TryPop(out var reused) ? (T)reused : new T();
        Rented.Add(value);
        return value;
    }
    public static void Release(IMemory value)
    {
        if (!Rented.Remove(value)) throw new InvalidOperationException("Object is not rented or already returned.");
        value.Clear();
        var stack = Free[value.GetType()];
        LastUsed[value.GetType()] = _now;
        if (stack.Count < CapacityPerType) stack.Push(value);
    }
    public static void ClearAll()
    {
        foreach (var stack in Free.Values) stack.Clear();
        if (Rented.Count == 0) { Free.Clear(); LastUsed.Clear(); _now = _nextSweep = 0; }
    }
}
