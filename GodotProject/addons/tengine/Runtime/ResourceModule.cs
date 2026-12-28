using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using YooAsset;

namespace TEngine;

public interface IResourceModule
{
    ResourcePackage DefaultPackage { get; }
    ResourcePackage InitPackage(string name);
    void Register(string location, string path, params string[] tags);
    void Validate(params string[] locations);
    bool CheckLocationValid(string location);
    IReadOnlyList<AssetInfo> GetAssetInfos(params string[] tags);
    AssetHandle<T> LoadAssetSyncHandle<T>(string location) where T : Resource;
    Task<AssetHandle<T>> LoadAssetAsyncHandle<T>(string location, CancellationToken cancellationToken = default) where T : Resource;
    T LoadAsset<T>(string location) where T : Resource;
    Task<T> LoadAssetAsync<T>(string location, CancellationToken cancellationToken = default) where T : Resource;
    int UnloadUnusedAssets();
    int OnLowMemory();
    int PendingCount { get; }
    int GetPackageVersion();
    Task<PackageUpdates.ResourceDownloader> RequestPackageVersionAsync(Uri server, CancellationToken token = default);
}

internal sealed class ResourceModule : Module, IResourceModule, IUpdateModule
{
    private readonly List<ResourcePackage> _owned = new();
    public ResourcePackage DefaultPackage { get; private set; } = null!;
    public override int Priority => 100;
    public int PendingCount => DefaultPackage.PendingCount;
    public override void OnInit() => DefaultPackage = InitPackage("DefaultPackage");

    public ResourcePackage InitPackage(string name)
    {
        if (YooAssets.TryGetPackage(name) is { } existing)
            return _owned.Contains(existing) ? existing : throw new InvalidOperationException($"Externally owned package: {name}");
#if TENGINE_LEANCLR
        var package = YooAssets.CreatePackage(name, threadedLoading: false);
#else
        var package = YooAssets.CreatePackage(name);
#endif
        _owned.Add(package);
        return package;
    }

    public void Register(string location, string path, params string[] tags) => DefaultPackage.Register(location, path, tags);
    public bool CheckLocationValid(string location) => DefaultPackage.CheckLocationValid(location);
    public IReadOnlyList<AssetInfo> GetAssetInfos(params string[] tags) => DefaultPackage.GetAssetInfos(tags);

    public void Validate(params string[] locations)
    {
        foreach (var location in locations)
        {
            var info = DefaultPackage.GetAssetInfo(location);
            if (!CheckLocationValid(location)) throw new InvalidOperationException($"Missing resource: {location} ({info.AssetPath})");
        }
    }

    public AssetHandle<T> LoadAssetSyncHandle<T>(string location) where T : Resource =>
        DefaultPackage.LoadAssetSync<T>(location);
    public Task<AssetHandle<T>> LoadAssetAsyncHandle<T>(string location, CancellationToken cancellationToken = default) where T : Resource =>
        DefaultPackage.LoadAssetAsync<T>(location, cancellationToken);

    // Direct callers retain a Godot reference. The wrapper does not retain a second lease.
    public T LoadAsset<T>(string location) where T : Resource
    {
        using var handle = LoadAssetSyncHandle<T>(location);
        return handle.AssetObject;
    }

    public async Task<T> LoadAssetAsync<T>(string location, CancellationToken cancellationToken = default) where T : Resource
    {
        using var handle = await LoadAssetAsyncHandle<T>(location, cancellationToken);
        return handle.AssetObject;
    }

    public int UnloadUnusedAssets() => DefaultPackage.UnloadUnusedAssets();
    public int OnLowMemory()
    {
        int released = 0;
        foreach (var package in _owned)
            if (!package.IsDisposed) released += package.UnloadUnusedAssets();
        MemoryPool.ClearAll();
        return released + GameModule.ObjectPool.TrimIdle();
    }
    public int GetPackageVersion() => DefaultPackage.PackageVersion;
    public Task<PackageUpdates.ResourceDownloader> RequestPackageVersionAsync(Uri server, CancellationToken token = default) =>
        (DefaultPackage.Updates ?? throw new InvalidOperationException("Configure package updates first."))
            .RequestPackageVersionAsync(server, token);
    public void Update(float delta, float realDelta)
    {
        int count = _owned.Count;
        for (int i = 0; i < count && i < _owned.Count; ++i) _owned[i].Update();
    }
    public override void Shutdown()
    {
        foreach (var package in _owned) package.Dispose();
        _owned.Clear();
    }
}
