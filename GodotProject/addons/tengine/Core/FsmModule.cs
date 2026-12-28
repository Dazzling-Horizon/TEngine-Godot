using System;
using System.Collections.Generic;

namespace TEngine;

public interface IFsmModule
{
    int Count { get; }
    IFsm<T> CreateFsm<T>(T owner, params FsmState<T>[] states) where T : class;
    IFsm<T> CreateFsm<T>(string name, T owner, params FsmState<T>[] states) where T : class;
    IFsm<T>? GetFsm<T>(string name = "") where T : class;
    bool HasFsm<T>(string name = "") where T : class;
    bool DestroyFsm<T>(string name = "") where T : class;
}

public interface IFsm<T> where T : class
{
    string Name { get; }
    T Owner { get; }
    FsmState<T>? CurrentState { get; }
    float CurrentStateTime { get; }
    bool IsRunning { get; }
    bool IsDestroyed { get; }
    void Start<TState>() where TState : FsmState<T>;
    void ChangeState<TState>() where TState : FsmState<T>;
    TState? GetState<TState>() where TState : FsmState<T>;
}

public abstract class FsmState<T> where T : class
{
    protected internal virtual void OnInit(IFsm<T> fsm) { }
    protected internal virtual void OnEnter(IFsm<T> fsm) { }
    protected internal virtual void OnUpdate(IFsm<T> fsm, float elapseSeconds, float realElapseSeconds) { }
    protected internal virtual void OnLeave(IFsm<T> fsm, bool isShutdown) { }
    protected internal virtual void OnDestroy(IFsm<T> fsm) { }
    protected void ChangeState<TState>(IFsm<T> fsm) where TState : FsmState<T> => fsm.ChangeState<TState>();
}

public sealed class FsmModule : Module, IFsmModule, IUpdateModule
{
    private interface IMachine : IUpdateModule { void Destroy(); }

    private sealed class Machine<T> : IMachine, IFsm<T> where T : class
    {
        private readonly Dictionary<Type, FsmState<T>> _states = new();
        private bool _leaving;
        public string Name { get; }
        public T Owner { get; }
        public FsmState<T>? CurrentState { get; private set; }
        public float CurrentStateTime { get; private set; }
        public bool IsRunning => CurrentState != null;
        public bool IsDestroyed { get; private set; }

        public Machine(string name, T owner, FsmState<T>[] states)
        {
            Name = name;
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            if (states.Length == 0) throw new ArgumentException("A machine needs at least one state.");
            foreach (var state in states) _states.Add(state.GetType(), state);
        }

        public void Init()
        {
            foreach (var state in _states.Values) state.OnInit(this);
        }

        public TState? GetState<TState>() where TState : FsmState<T> =>
            _states.GetValueOrDefault(typeof(TState)) as TState;

        public void Start<TState>() where TState : FsmState<T>
        {
            if (IsRunning) throw new InvalidOperationException("Already running.");
            Enter<TState>();
        }

        public void ChangeState<TState>() where TState : FsmState<T>
        {
            if (!IsRunning || _leaving) throw new InvalidOperationException("Transition outside an active state.");
            Enter<TState>();
        }

        private void Enter<TState>() where TState : FsmState<T>
        {
            ObjectDisposedException.ThrowIf(IsDestroyed, this);
            var next = GetState<TState>() ?? throw new InvalidOperationException($"Unknown state {typeof(TState).Name}");
            _leaving = true;
            try { CurrentState?.OnLeave(this, false); }
            finally { _leaving = false; }
            if (IsDestroyed) return;
            CurrentStateTime = 0;
            CurrentState = next;
            next.OnEnter(this);
        }

        public void Update(float delta, float realDelta)
        {
            if (!IsRunning) return;
            CurrentStateTime += delta;
            CurrentState!.OnUpdate(this, delta, realDelta);
        }

        public void Destroy()
        {
            if (IsDestroyed) return;
            IsDestroyed = true;
            var last = CurrentState;
            CurrentState = null;
            if (!_leaving) last?.OnLeave(this, true);
            foreach (var state in _states.Values) state.OnDestroy(this);
            _states.Clear();
        }
    }

    private readonly Dictionary<(Type, string), IMachine> _machines = new();
    private readonly List<IMachine> _frame = new();
    public int Count => _machines.Count;

    public IFsm<T> CreateFsm<T>(T owner, params FsmState<T>[] states) where T : class =>
        CreateFsm("", owner, states);

    public IFsm<T> CreateFsm<T>(string name, T owner, params FsmState<T>[] states) where T : class
    {
        var machine = new Machine<T>(name, owner, states);
        var key = (typeof(T), name);
        _machines.Add(key, machine);
        try { machine.Init(); }
        catch { _machines.Remove(key); machine.Destroy(); throw; }
        return machine;
    }

    public IFsm<T>? GetFsm<T>(string name = "") where T : class =>
        _machines.GetValueOrDefault((typeof(T), name)) as IFsm<T>;

    public bool HasFsm<T>(string name = "") where T : class => _machines.ContainsKey((typeof(T), name));

    public bool DestroyFsm<T>(string name = "") where T : class
    {
        if (!_machines.Remove((typeof(T), name), out var machine)) return false;
        machine.Destroy();
        return true;
    }

    public void Update(float delta, float realDelta)
    {
        _frame.Clear();
        _frame.AddRange(_machines.Values);
        foreach (var machine in _frame) machine.Update(delta, realDelta);
        _frame.Clear();
    }

    public override void Shutdown()
    {
        var machines = new List<IMachine>(_machines.Values);
        _machines.Clear();
        foreach (var machine in machines) machine.Destroy();
    }
}
