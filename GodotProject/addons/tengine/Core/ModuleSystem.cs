using System;
using System.Collections.Generic;

namespace TEngine;

public abstract class Module
{
    public virtual int Priority => 0;
    public virtual void OnInit() { }
    public virtual void Shutdown() { }
}

public interface IUpdateModule
{
    void Update(float elapseSeconds, float realElapseSeconds);
}

public static class ModuleSystem
{
    private static readonly Dictionary<Type, Func<Module>> Factories = new();
    private static readonly Dictionary<Type, Module> Instances = new();
    private static readonly HashSet<Type> Initializing = new();
    private static readonly List<Module> Ordered = new();
    private static IUpdateModule[] _updates = Array.Empty<IUpdateModule>();
    private static bool _dirty;
    private static bool _closing;

    public static void RegisterModule<T>(Func<Module> factory) where T : class
    {
        if (_closing || !Factories.TryAdd(typeof(T), factory))
            throw new InvalidOperationException($"Cannot register {typeof(T).Name} twice or during shutdown.");
    }

    public static T GetModule<T>() where T : class
    {
        var key = typeof(T);
        if (Instances.TryGetValue(key, out var cached)) return (T)(object)cached;
        if (_closing || !Factories.TryGetValue(key, out var factory))
            throw new InvalidOperationException($"Module unavailable: {key.Name}");
        if (!Initializing.Add(key))
            throw new InvalidOperationException($"Circular module dependency: {key.Name}");
        try
        {
            var module = factory();
            if (module is not T service)
                throw new InvalidOperationException($"Factory does not implement {key.Name}");
            try { module.OnInit(); }
            catch { module.Shutdown(); throw; }
            Instances.Add(key, module);
            int index = Ordered.FindIndex(other => other.Priority < module.Priority);
            Ordered.Insert(index < 0 ? Ordered.Count : index, module);
            _dirty = true;
            return service;
        }
        finally { Initializing.Remove(key); }
    }

    public static void Update(float delta, float realDelta)
    {
        MemoryPool.Update(realDelta);
        if (_dirty)
        {
            _updates = Ordered.FindAll(m => m is IUpdateModule).ConvertAll(m => (IUpdateModule)m).ToArray();
            _dirty = false;
        }
        foreach (var module in _updates) module.Update(delta, realDelta);
    }

    public static void Shutdown()
    {
        if (_closing) return;
        _closing = true;
        var errors = new List<Exception>();
        for (int i = Ordered.Count - 1; i >= 0; --i)
        {
            try { Ordered[i].Shutdown(); }
            catch (Exception error) { errors.Add(error); }
        }
        GameEvent.Shutdown();
        MemoryPool.ClearAll();
        Ordered.Clear();
        Instances.Clear();
        Factories.Clear();
        _updates = Array.Empty<IUpdateModule>();
        _dirty = _closing = false;
        if (errors.Count > 0) throw new AggregateException(errors);
    }
}
