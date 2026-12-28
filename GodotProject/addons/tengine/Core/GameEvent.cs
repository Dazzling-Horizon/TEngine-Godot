using System;
using System.Collections.Generic;

namespace TEngine;

[AttributeUsage(AttributeTargets.Interface)]
public sealed class EventInterfaceAttribute(string group) : Attribute
{
    public string Group { get; } = group;
}

/// <summary>Main-thread events. String and integer IDs occupy separate domains.</summary>
public static class GameEvent
{
    private static readonly Dictionary<object, Delegate> Handlers = new();
    public static int ListenerCount { get; private set; }

    private sealed class Subscription(Action detach) : IDisposable
    {
        private Action? _detach = detach;
        public void Dispose() { _detach?.Invoke(); _detach = null; }
    }
    public static T? GetHandler<T>(object id) where T : Delegate => Find<T>(id);
    public static IDisposable Subscribe<T>(object id, T handler) where T : Delegate
    {
        bool added = Add(id,handler);
        return new Subscription(() => { if (added) Remove(id,handler); });
    }

    public static bool AddEventListener(object id, Action action) => Add(id, action);
    public static bool AddEventListener<T>(object id, Action<T> action) => Add(id, action);
    public static bool AddEventListener<T1, T2>(object id, Action<T1, T2> action) => Add(id, action);
    public static void RemoveEventListener(object id, Action action) => Remove(id, action);
    public static void RemoveEventListener<T>(object id, Action<T> action) => Remove(id, action);
    public static void RemoveEventListener<T1, T2>(object id, Action<T1, T2> action) => Remove(id, action);
    public static void Send(object id) => Find<Action>(id)?.Invoke();
    public static void Send<T>(object id, T value) => Find<Action<T>>(id)?.Invoke(value);
    public static void Send<T1, T2>(object id, T1 first, T2 second) => Find<Action<T1, T2>>(id)?.Invoke(first, second);

    private static T? Find<T>(object id) where T : Delegate
    {
        if (id is not (string or int)) throw new ArgumentException("Use a string or int event ID.");
        if (!Handlers.TryGetValue(id, out var handler)) return null;
        return handler as T ?? throw new InvalidOperationException($"Event signature mismatch: {id}");
    }

    private static bool Add<T>(object id, T handler) where T : Delegate
    {
        ArgumentNullException.ThrowIfNull(handler);
        var previous = Find<T>(id);
        if (previous != null && Array.IndexOf(previous.GetInvocationList(), handler) >= 0) return false;
        Handlers[id] = Delegate.Combine(previous, handler)!;
        ListenerCount++;
        return true;
    }

    private static void Remove<T>(object id, T handler) where T : Delegate
    {
        var previous = Find<T>(id);
        var next = Delegate.Remove(previous, handler);
        if (ReferenceEquals(previous, next)) return;
        if (next == null) Handlers.Remove(id);
        else Handlers[id] = next;
        ListenerCount--;
    }

    public static void Shutdown()
    {
        Handlers.Clear();
        ListenerCount = 0;
    }
}
