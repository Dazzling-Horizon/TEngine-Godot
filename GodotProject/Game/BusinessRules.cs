using System;
using System.Threading;
using System.Threading.Tasks;
using GameConfig;
#if TENGINE_MANAGED_RULES
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Runtime.Loader;
using TEngine;
using YooAsset;
using Godot;
#endif

namespace GameLogic;

/// <summary>Optional Windows .NET publisher channel. No code is read from the asset package.</summary>
internal sealed class BusinessRules : IDisposable
{
    private Func<int,int,int>? _reward = null;
    public int Reward(Station row)
    {
        int value = _reward?.Invoke(row.Id, row.EnergyPerClick) ?? row.EnergyPerClick;
        if (value is < 1 or > 99) throw new InvalidOperationException("Invalid station reward.");
        return value;
    }

#if TENGINE_MANAGED_RULES
    private sealed record Policy(string Url, string PublicKey);
    private PackageUpdates? _updates;
    private AssemblyLoadContext? _context;
    private Policy? _policy;

    public void Initialize()
    {
        if (!OperatingSystem.IsWindows()) return;
        if (_updates != null)
        {
            if (_updates.ActiveVersion != 0 && _reward == null)
                throw new InvalidDataException("业务程序集加载失败，请重启以回退版本。");
            return;
        }
        // The policy belongs to the application binary. Downloaded PCKs cannot change its key.
        using var source = typeof(BusinessRules).Assembly.GetManifestResourceStream("TEngine.RulesPolicy")
            ?? throw new InvalidDataException("Missing embedded rules policy.");
        _policy = JsonSerializer.Deserialize<Policy>(source) ?? throw new InvalidDataException("Invalid rules policy.");
        _updates = new PackageUpdates("StationRulesV1", "Windows-x64", _policy.PublicKey,
            ProjectSettings.GlobalizePath("user://business"), false);
        if (_updates.LastError != null) Log.Warning(_updates.LastError);
        if (_updates.ActiveVersion == 0) return;
        const string entry = "res://StationRules.bytes";
        if (!_updates.IsInstalled(entry)) throw new InvalidDataException("No rules for this ABI.");
        var path = _updates.Resolve(entry);
        using var input = File.OpenRead(path);
        if (input.Length is < 1 or > 4194304) throw new InvalidDataException("Invalid rules file length.");
        var bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        // The path is derived from the signature-verified manifest. Check the actual loaded bytes again.
        if (Convert.ToHexString(SHA256.HashData(bytes)) != Path.GetFileNameWithoutExtension(path))
            throw new InvalidDataException("Rules have changed after validation.");
        _context = new AssemblyLoadContext("StationRulesV1", isCollectible:true);
        using var stream = new MemoryStream(bytes, writable:false);
        var assembly = _context.LoadFromStream(stream);
        if (assembly.GetName().Name != "StationRules") throw new InvalidDataException("Unexpected assembly.");
        var type = assembly.GetType("TEngine.Business.V1.StationRules", throwOnError:true)!;
        var method = type.GetMethod("Reward", new[] { typeof(int), typeof(int) });
        if (method is not { IsStatic:true }) throw new InvalidDataException("Invalid reward ABI.");
        _reward = method.CreateDelegate<Func<int,int,int>>();
    }

    public async Task Check(CancellationToken token)
    {
        if (_updates == null || _updates.IsTrial) return;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            var plan = await _updates.RequestPackageVersionAsync(new Uri(_policy!.Url), timeout.Token);
            await plan.BeginDownloadAsync(token:timeout.Token);
            GD.Print($"[Rules] staged={_updates.PendingVersion} downloads={plan.TotalDownloadCount}");
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            Log.Warning($"Rules update unavailable: {ex.Message}");
        }
    }

    public void Confirm() => _updates?.ConfirmLaunch();

    public void Dispose()
    {
        _reward = null;
        _context?.Unload();
        _context = null;
    }
#else
    public void Initialize() { }
    public Task Check(CancellationToken token) => Task.CompletedTask;
    public void Confirm() { }
    public void Dispose() { }
#endif
}
