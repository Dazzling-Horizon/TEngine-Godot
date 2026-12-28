using System;
using System.Collections.Generic;

namespace TEngine;

public delegate void TimerHandler(object[] args);

public interface ITimerModule
{
    int AddTimer(Action callback, float time, bool isLoop = false, bool isUnscaled = false);
    int AddTimer(TimerHandler callback, float time, bool isLoop = false, bool isUnscaled = false, params object[] args);
    void Stop(int timerId);
    void Resume(int timerId);
    void Restart(int timerId);
    float GetLeftTime(int timerId);
    void RemoveTimer(int timerId);
    bool IsRunning(int timerId);
    int Count { get; }
}

public sealed class TimerModule : Module, ITimerModule, IUpdateModule
{
    private sealed class Entry : IMemory
    {
        public Action Callback = null!;
        public float Period, Left;
        public bool Loop, RealTime, Paused;
        public void Clear()
        {
            Callback = null!;
            Period = Left = 0;
            Loop = RealTime = Paused = false;
        }
    }

    private int _nextId;
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly List<int> _frame = new();
    public override int Priority => 50;
    public int Count => _entries.Count;

    public int AddTimer(TimerHandler callback, float time, bool isLoop = false, bool isUnscaled = false, params object[] args) =>
        AddTimer(() => callback(args), time, isLoop, isUnscaled);

    public int AddTimer(Action callback, float time, bool isLoop = false, bool isUnscaled = false)
    {
        if (!float.IsFinite(time) || time < 0 || (isLoop && time == 0))
            throw new ArgumentOutOfRangeException(nameof(time));
        ArgumentNullException.ThrowIfNull(callback);
        var entry = MemoryPool.Acquire<Entry>();
        entry.Callback = callback;
        entry.Period = entry.Left = time;
        entry.Loop = isLoop;
        entry.RealTime = isUnscaled;
        _entries.Add(++_nextId, entry);
        return _nextId;
    }

    public void RemoveTimer(int timerId)
    {
        if (_entries.Remove(timerId, out var entry)) MemoryPool.Release(entry);
    }
    public bool IsRunning(int timerId) => _entries.TryGetValue(timerId, out var e) && !e.Paused;
    public void Stop(int timerId) { if (_entries.TryGetValue(timerId, out var e)) e.Paused = true; }
    public void Resume(int timerId) { if (_entries.TryGetValue(timerId, out var e)) e.Paused = false; }
    public float GetLeftTime(int timerId) => _entries.TryGetValue(timerId, out var e) ? e.Left : 0;
    public void Restart(int timerId)
    {
        if (!_entries.TryGetValue(timerId, out var e)) return;
        e.Paused = false;
        e.Left = e.Period;
    }

    public void Update(float elapseSeconds, float realElapseSeconds)
    {
        // Callbacks can remove another timer or add one for the next frame.
        _frame.Clear();
        _frame.AddRange(_entries.Keys);
        foreach (int id in _frame)
        {
            if (!_entries.TryGetValue(id, out var entry) || entry.Paused) continue;
            var delta = entry.RealTime ? realElapseSeconds : elapseSeconds;
            if (delta <= 0 || (entry.Left -= delta) > 0) continue;
            var callback = entry.Callback;
            if (entry.Loop) entry.Left = entry.Period + entry.Left % entry.Period;
            else RemoveTimer(id);
            callback();
        }
    }

    public override void Shutdown()
    {
        foreach (var entry in _entries.Values) MemoryPool.Release(entry);
        _entries.Clear();
    }
}
