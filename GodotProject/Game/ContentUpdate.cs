using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using TEngine;
using YooAsset;

namespace GameLogic;

/// <summary>The packaged client policy is read before any downloadable content.</summary>
internal static class ContentUpdate
{
    private const string Client = "res://Game/Updates/client.json";
    private sealed record Settings(string Url, string PublicKey, string? Fallback = null,
        bool CheckOnLaunch = true, string[]? Tags = null, string Platform = "Windows-x64",
        bool AllowTrustedPacks = false, int Concurrent = 4, int RetryCount = 2);
    private static Settings? _settings;
    public static void Initialize(ResourcePackage package)
    {
        if (!Godot.FileAccess.FileExists(Client) || package.Updates != null) return;
        _settings = JsonSerializer.Deserialize<Settings>(Godot.FileAccess.GetFileAsString(Client))
            ?? throw new InvalidDataException($"Invalid {Client}");
        var updates = package.ConfigureUpdates(_settings.PublicKey,
            ProjectSettings.GlobalizePath("user://packages"), _settings.Platform, _settings.AllowTrustedPacks);
        updates.Options = new DownloadOptions(_settings.Concurrent, _settings.RetryCount);
        if (_settings.AllowTrustedPacks && updates.IsInstalled("res://catalog.json")) package.LoadCatalog();
        GD.Print($"[YooAsset] active={updates.ActiveVersion} pending={updates.PendingVersion}");
        if (updates.LastError != null) Log.Warning(updates.LastError);
    }

    public static async Task Check(CanvasLayer layer, bool force, bool test, CancellationToken token)
    {
        var settings = _settings;
        var updates = GameModule.Resource.DefaultPackage.Updates;
        if (settings == null || updates == null || (!settings.CheckOnLaunch && !force)) return;
        if (updates.IsTrial) return; // First prove the cached snapshot can boot before requesting another one.
        var status = layer.GetNode<Label>("Status");
        var panel = new ProgressBar { Position = new(390, 399), Size = new(500, 14), ShowPercentage = false, MaxValue = 1 };
        panel.AddThemeStyleboxOverride("background", Style.Box("223751", 7));
        panel.AddThemeStyleboxOverride("fill", Style.Box("5fe6cd", 7));
        var skip = new Button { Position = new(533, 454), Size = new(214, 54), Text = "跳过本次更新" };
        skip.AddThemeFontOverride("font", status.GetThemeFont("font"));
        Style.Button(skip);
        layer.AddChild(panel);
        layer.AddChild(skip);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        skip.Pressed += cancel.Cancel;
        try
        {
            status.Text = $"正在检查资源版本    /    v{updates.ActiveVersion}";
            var plan = await updates.RequestPackageVersionAsync(new Uri(settings.Url),
                string.IsNullOrWhiteSpace(settings.Fallback) ? null : new Uri(settings.Fallback), cancel.Token);
            if (settings.Tags != null) plan = plan.ForTags(settings.Tags);
            await plan.BeginDownloadAsync(p =>
            {
                if (cancel.IsCancellationRequested) return;
                panel.Value = (double)p.Bytes / Math.Max(1,p.TotalBytes);
                status.Text = $"正在更新    /    v{plan.Version}     {p.Completed} / {p.Total}     {p.Bytes / 1024.0:N1} KB    {panel.Value:P0}";
            }, cancel.Token);
            GD.Print($"[YooAsset] staged={updates.PendingVersion} downloads={plan.TotalDownloadCount}");
            if (updates.PendingVersion > 0 && !test)
            {
                skip.Hide();
                status.Text = $"已下载 v{updates.PendingVersion}，下次启动生效。";
                panel.Value = 1;
                await layer.ToSignal(layer.GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested && !token.IsCancellationRequested)
        { Log.Info("Skipped content update."); }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            Log.Warning($"Content update: {ex.GetType().Name} {ex.Message}");
            if (!test) throw new IOException("资源更新失败。可重试或使用本地版本继续。",ex);
            GD.Print("[YooAsset] offline fallback");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(panel)) panel.QueueFree();
            if (GodotObject.IsInstanceValid(skip)) skip.QueueFree();
        }
    }

    public static async Task Download(CancellationToken token)
    {
        var settings = _settings;
        if (settings == null) return;
        try
        {
            var plan = await GameModule.Resource.DefaultPackage.Updates!.RequestPackageVersionAsync(new Uri(settings.Url),
                string.IsNullOrWhiteSpace(settings.Fallback) ? null : new Uri(settings.Fallback), token);
            if (settings.Tags != null) plan = plan.ForTags(settings.Tags);
            await plan.BeginDownloadAsync(null,token);
            GD.Print($"[YooAsset] staged={GameModule.Resource.DefaultPackage.Updates!.PendingVersion} downloads={plan.TotalDownloadCount}");
        }
        catch (Exception ex) when (!token.IsCancellationRequested) { Log.Warning(ex.Message); }
    }
}
