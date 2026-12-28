using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TEngine;

int passed = 0;
void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
    ++passed;
}

void Reject(Action action, string label)
{
    try { action(); }
    catch (InvalidOperationException) { ++passed; return; }
    throw new Exception(label);
}

var log = new List<string>();
ModuleSystem.RegisterModule<IA>(() => new Probe("a", 1, log));
ModuleSystem.RegisterModule<IB>(() => new Probe("b", 3, log));
ModuleSystem.RegisterModule<IC>(() => new Probe("c", 1, log));
ModuleSystem.GetModule<IA>();
var b = ModuleSystem.GetModule<IB>();
Check(ReferenceEquals(b, ModuleSystem.GetModule<IB>()), "singleton");
Reject(() => ModuleSystem.RegisterModule<IB>(() => new Probe("x", 0, log)), "duplicate");
ModuleSystem.Update(1, 1);
Check(string.Join("", log) == "ba", "module added during tick should wait");
ModuleSystem.Update(1, 1);
ModuleSystem.Shutdown();
Check(string.Join("", log) == "babac-c-a-b", "priority, ties and reverse shutdown");
Reject(() => ModuleSystem.GetModule<IA>(), "missing registration");
ModuleSystem.RegisterModule<IA>(() => (Module)ModuleSystem.GetModule<IA>());
Reject(() => ModuleSystem.GetModule<IA>(), "circular dependency");
ModuleSystem.Shutdown();

int calls = 0;
void Tick(int amount) => calls += amount;
Check(GameEvent.AddEventListener<int>("1", Tick) && !GameEvent.AddEventListener<int>("1", Tick), "duplicate listener");
GameEvent.AddEventListener(1, () => calls += 10);
GameEvent.Send(1);
GameEvent.Send("1", 2);
Check(calls == 12, "string/int identifiers");
Reject(() => GameEvent.Send("1", true), "signature mismatch");
GameEvent.RemoveEventListener<int>("1", Tick);
GameEvent.Send("1", 5);
Check(calls == 12 && GameEvent.ListenerCount == 1, "removed handler");
GameEvent.Shutdown();

var timer = new TimerModule();
int ticks = 0;
int clock = timer.AddTimer(() => ticks++, 1, isLoop: true);
timer.AddTimer(args => ticks += (int)args[0], 1, false, true, 5);
timer.Update(0, 1);
Check(ticks == 5 && timer.GetLeftTime(clock) == 1, "real time only");
timer.Stop(clock);
timer.Update(2, 2);
Check(ticks == 5 && !timer.IsRunning(clock), "pause");
timer.Resume(clock);
timer.Update(1, 1);
Check(ticks == 6, "resume");
timer.RemoveTimer(clock);
timer.AddTimer(() => timer.AddTimer(() => ticks++, 0), 0);
timer.Update(1, 1);
Check(timer.Count == 1 && ticks == 6, "callback adds a timer");
timer.Update(1, 1);
Check(timer.Count == 0 && ticks == 7, "next tick");
Check(MemoryPool.InUseCount == 0, "all timers returned");
var instance = MemoryPool.Acquire<TestMemory>();
instance.Value = 5;
MemoryPool.Release(instance);
var reused = MemoryPool.Acquire<TestMemory>();
Check(reused == instance && reused.Value == 0, "managed pool reset and reuse");
MemoryPool.Release(reused);
try { MemoryPool.Release(reused); throw new Exception("double release accepted"); }
catch (InvalidOperationException) { Check(MemoryPool.InUseCount == 0, "managed pool double release"); }
MemoryPool.ClearAll();
MemoryPool.Add<TestMemory>(3);
Check(MemoryPool.Available<TestMemory>() == 3, "prewarm memory");
MemoryPool.Remove<TestMemory>(1);
Check(MemoryPool.Available<TestMemory>() == 2, "trim memory");
MemoryPool.Update(65);
Check(MemoryPool.Available<TestMemory>() == 0, "expire memory");
await NetworkTests.Run(Check);

log.Clear();
var fsms = new FsmModule();
var fsm = fsms.CreateFsm("travel", log, new Idle(), new Moving());
fsm.Start<Idle>();
fsms.Update(0.5f, 1);
Check(fsm.CurrentState is Moving && fsm.CurrentStateTime == 0, "state transition");
Check(ReferenceEquals(fsm, fsms.GetFsm<List<string>>("travel")), "named lookup");
fsms.DestroyFsm<List<string>>("travel");
Check(fsm.IsDestroyed && !fsm.IsRunning && string.Join("", log) == "leave-move-stop", "FSM shutdown");

var procedures = new ProcedureModule();
var gate = new TaskCompletionSource();
bool stale = false;
var first = procedures.StartProcedureAsync(new Procedure("wait", _ => gate.Task),
    new Procedure("stale", _ => { stale = true; return Task.CompletedTask; }));
await procedures.StartProcedureAsync(new Procedure("new", _ => Task.CompletedTask));
gate.SetResult();
try { await first; throw new Exception("stale run completed"); }
catch (OperationCanceledException) { Check(!stale && procedures.Current == "new", "stale procedure"); }
Console.WriteLine($"TENGINE_CORE_PASS checks={passed}");

interface IA { }
sealed class TestMemory : IMemory
{
    public int Value;
    public void Clear() => Value = 0;
}
interface IB { }
interface IC { }
sealed class Probe(string id, int priority, List<string> output) : Module, IUpdateModule, IA, IB, IC
{
    public override int Priority => priority;
    public void Update(float delta, float real)
    {
        output.Add(id);
        if (id == "a") ModuleSystem.GetModule<IC>();
    }
    public override void Shutdown() => output.Add("-" + id);
}

sealed class Idle : FsmState<List<string>>
{
    protected internal override void OnUpdate(IFsm<List<string>> fsm, float elapsed, float real) => ChangeState<Moving>(fsm);
    protected internal override void OnLeave(IFsm<List<string>> fsm, bool shutdown) => fsm.Owner.Add("leave");
}

sealed class Moving : FsmState<List<string>>
{
    protected internal override void OnEnter(IFsm<List<string>> fsm) => fsm.Owner.Add("-move");
    protected internal override void OnLeave(IFsm<List<string>> fsm, bool shutdown) => fsm.Owner.Add(shutdown ? "-stop" : "-exit");
}
