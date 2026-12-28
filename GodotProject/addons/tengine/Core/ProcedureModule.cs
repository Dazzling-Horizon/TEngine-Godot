using System;
using System.Threading;
using System.Threading.Tasks;

namespace TEngine;

public sealed record Procedure(string Name, Func<CancellationToken, Task> Execute);

public interface IProcedureModule
{
    string? Current { get; }
    event Action<string>? Changed;
    Task StartProcedureAsync(params Procedure[] steps);
}

public sealed class ProcedureModule : Module, IProcedureModule
{
    private CancellationTokenSource? _run;
    public override int Priority => -100;
    public string? Current { get; private set; }
    public event Action<string>? Changed;

    public async Task StartProcedureAsync(params Procedure[] steps)
    {
        using var run = new CancellationTokenSource();
        var old = _run;
        _run = run;
        old?.Cancel();
        try
        {
            foreach (var step in steps)
            {
                run.Token.ThrowIfCancellationRequested();
                Current = step.Name;
                Changed?.Invoke(step.Name);
                run.Token.ThrowIfCancellationRequested();
                await step.Execute(run.Token);
            }
            run.Token.ThrowIfCancellationRequested();
        }
        finally { if (ReferenceEquals(_run, run)) _run = null; }
    }

    public override void Shutdown()
    {
        _run?.Cancel();
        Changed = null;
        Current = null;
    }
}
