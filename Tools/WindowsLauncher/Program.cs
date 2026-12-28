using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using YooAsset;
using TEngine.Lean;

if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return 2;
try
{
    bool verify = args.Contains("--verify");
    int require = Array.IndexOf(args, "--require-version"), expectedVersion = -1;
    if (require >= 0 && (!verify || require + 1 >= args.Length ||
        !int.TryParse(args[require + 1], out expectedVersion) || expectedVersion < 0 ||
        args.Count(a => a == "--require-version") != 1))
        throw new ArgumentException("Usage: --verify [--require-version <nonnegative number>] [--offline]");
    using var policy = typeof(Program).Assembly.GetManifestResourceStream("TEngine.LauncherPolicy")
        ?? throw new InvalidOperationException("Build with -p:LauncherPolicy=<trusted policy.json>.");
    var settings = JsonSerializer.Deserialize<Policy>(policy) ?? throw new InvalidDataException("Missing policy.");
    if (string.IsNullOrEmpty(settings.PublicKey) || settings.PublicKey.Contains("PRIVATE KEY"))
        throw new InvalidDataException("Only a public key belongs in the launcher.");
    PackageUpdates.CheckName(settings.Product);
    string package = settings.Lean?.Channel(settings.Product) ?? settings.Product;
    var platform = settings.Lean == null ? "Windows-x64" : LeanBase.Platform;
    string installed = Path.Combine(AppContext.BaseDirectory, "win64");
    using var host = settings.Lean == null ? null : File.OpenRead(Path.Combine(installed, "TEngineGodot.exe"));
    if (host != null && Convert.ToHexString(SHA256.HashData(host)) != settings.Lean!.Executable)
        throw new InvalidDataException("Installed LeanCLR executable differs from the launcher baseline.");
    using var core = settings.Lean == null ? null :
        new LeanCodePack(Path.Combine(installed, "TEngineGodot.pck"), settings.Lean.Pack);
    var parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TEngineLauncher", package);
    Directory.CreateDirectory(parent);
    using var single = File.Open(Path.Combine(parent, "client.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    const string key = "res://client.zip.bytes";
    PackageUpdates Open() => new(package, platform, settings.PublicKey, parent);
    var channel = Open();
    if (channel.LastError != null) Console.Error.WriteLine($"CACHE_RECOVERY {channel.LastError}");
    if (!channel.IsTrial && !args.Contains("--offline"))
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            var plan = await channel.RequestPackageVersionAsync(new Uri(settings.Url),
                settings.Fallback == null ? null : new Uri(settings.Fallback), timeout.Token);
            if (core != null && (plan.SelectedPaths.Count != 2 ||
                !plan.SelectedPaths.Contains(LeanCodePack.Gameplay) || !plan.SelectedPaths.Contains(LeanCodePack.Manifest) ||
                plan.TotalDownloadBytes > LeanCodePack.CodeLimit + LeanCodePack.ManifestLimit))
                throw new InvalidDataException("Unexpected LeanCLR patch contents or size.");
            if (core != null && plan.Version != channel.ActiveVersion)
            {
                var tempVolume = new DriveInfo(Path.GetPathRoot(Path.GetTempPath())!);
                long needed = checked(host!.Length + new FileInfo(Path.Combine(installed, "TEngineGodot.pck")).Length +
                    LeanCodePack.CodeLimit + LeanCodePack.ManifestLimit + (32L << 20));
                if (string.Equals(Path.GetPathRoot(parent), tempVolume.Name, StringComparison.OrdinalIgnoreCase))
                    needed += plan.RemainingBytes;
                if (tempVolume.IsReady && tempVolume.AvailableFreeSpace < needed)
                    throw new IOException($"Insufficient staging space for LeanCLR update. Need {needed} bytes including reserve.");
            }
            await plan.BeginDownloadAsync(token: timeout.Token);
            if (core != null) Console.WriteLine($"LEAN_CODE_STAGE version={plan.Version} files={plan.TotalDownloadCount} bytes={plan.TotalDownloadBytes}");
            if (channel.PendingVersion > 0) channel = Open();
        }
        catch (Exception error) { Console.Error.WriteLine($"Update unavailable: {error.Message}"); }
    }
    for (int attempt = 0; attempt < 2; attempt++)
    {
        DirectoryInfo? temp = null;
        try
        {
            var root = installed;
            if (channel.ActiveVersion > 0 && core != null)
            {
                var gameplay = ReadVerified(channel, LeanCodePack.Gameplay, LeanCodePack.CodeLimit);
                var manifest = ReadVerified(channel, LeanCodePack.Manifest, LeanCodePack.ManifestLimit);
                temp = Directory.CreateTempSubdirectory("TEngine-Lean-");
                root = temp.FullName;
                core.Compose(installed, root, settings.Lean!, gameplay, manifest);
                Console.WriteLine($"LEAN_CODE_SHA256 {LeanCodePack.Digest(gameplay)}");
            }
            else if (channel.ActiveVersion > 0)
            {
                if (!channel.IsInstalled(key)) throw new InvalidDataException("Missing Windows client.");
                temp = Directory.CreateTempSubdirectory("TEngine-Client-");
                root = ExtractVerified(channel.Resolve(key), temp.FullName);
            }
            using var packLease = core != null && temp != null ? File.OpenRead(Path.Combine(root, "TEngineGodot.pck")) : null;
            using var exeLease = core != null && temp != null ? File.OpenRead(Path.Combine(root, "TEngineGodot.exe")) : null;
            Console.WriteLine($"CLIENT_VERSION {channel.ActiveVersion}");
            if (core != null) Console.WriteLine($"LEAN_CODE_VERSION {channel.ActiveVersion} trial={channel.IsTrial} rejected={channel.RejectedVersion}");
            if (channel.IsTrial || verify)
            {
                if (await RunClient(root, true, core != null) != 0) throw new InvalidOperationException("Client health check failed.");
                bool promoted = channel.IsTrial;
                channel.ConfirmLaunch();
                if (promoted)
                {
                    try
                    {
                        var removed = channel.ClearUnusedCache();
                        Console.WriteLine($"CLIENT_CACHE_PRUNED bytes={removed.ReclaimableBytes}");
                    }
                    catch (Exception error)
                    {
                        Console.Error.WriteLine($"Cache cleanup deferred: {error.Message}");
                    }
                }
                if (expectedVersion >= 0 && channel.ActiveVersion != expectedVersion)
                {
                    Console.Error.WriteLine($"CLIENT_VERSION_MISMATCH expected={expectedVersion} actual={channel.ActiveVersion}");
                    return 3;
                }
                if (verify) return 0;
            }
            return await RunClient(root, false, core != null);
        }
        catch (Exception ex) when (attempt == 0 && channel.IsTrial)
        {
            Console.Error.WriteLine($"CLIENT_TRIAL_FAILED {ex.GetType().Name} {ex.Message}");
            channel = Open(); // Unconfirmed trial is quarantined by the package journal.
        }
        finally
        {
            try { if (temp != null && temp.Exists) temp.Delete(true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { Console.Error.WriteLine($"Temporary client cleanup deferred: {e.Message}"); }
        }
    }
    return 1;
}
catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }

static byte[] ReadVerified(PackageUpdates channel, string name, int limit)
{
    string key = "res://" + name;
    if (!channel.IsInstalled(key)) throw new InvalidDataException($"Missing signed payload {name}.");
    string path = channel.Resolve(key);
    using var input = File.OpenRead(path);
    if (input.Length < 1 || input.Length > limit) throw new InvalidDataException("Invalid update length.");
    var bytes = new byte[checked((int)input.Length)];
    input.ReadExactly(bytes);
    if (Convert.ToHexString(SHA256.HashData(bytes)) != Path.GetFileNameWithoutExtension(path))
        throw new InvalidDataException("Signed file changed after verification.");
    return bytes;
}

static string ExtractVerified(string archive, string stage)
{
    using var input = File.OpenRead(archive);
    if (Convert.ToHexString(SHA256.HashData(input)) != Path.GetFileNameWithoutExtension(archive))
        throw new InvalidDataException("Archive integrity failed.");
    input.Position = 0;
    using var zip = new ZipArchive(input, ZipArchiveMode.Read);
    var root = Path.Combine(stage, "win64");
    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    long total = 0;
    if (zip.Entries.Count is < 3 or > 8192) throw new InvalidDataException("Invalid client archive.");
    foreach (var item in zip.Entries)
    {
        var name = item.FullName;
        total = checked(total + item.Length);
        if (total > (1L << 30) || !name.StartsWith("win64/", StringComparison.Ordinal) ||
            name.Split('/').Any(x => x.Length == 0 || x.EndsWith('.') || x.EndsWith(' ') ||
                x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) || !names.Add(name))
            throw new InvalidDataException("Invalid client path or expanded size.");
        var file = Path.GetFullPath(name, stage);
        if (!file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid destination.");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        item.ExtractToFile(file);
    }
    if (!names.Contains("win64/TEngineGodot.exe") || !names.Contains("win64/TEngineGodot.pck"))
        throw new InvalidDataException("Incomplete client.");
    return root;
}

static async Task<int> RunClient(string root, bool check, bool lean)
{
    var options = new ProcessStartInfo(Path.Combine(root, "TEngineGodot.exe"))
    {
        WorkingDirectory = root,
        UseShellExecute = false,
        CreateNoWindow = check,
        RedirectStandardOutput = check,
        RedirectStandardError = check
    };
    if (check)
        foreach (var arg in new[] { "--headless", "--quit-after", "1800", "--", "--smoke-test" }) options.ArgumentList.Add(arg);
    var clock = Stopwatch.StartNew();
    using var process = Process.Start(options) ?? throw new IOException("Cannot run client.");
    if (!check) { await process.WaitForExitAsync(); return process.ExitCode; }
    var output = process.StandardOutput.ReadToEndAsync();
    var errors = process.StandardError.ReadToEndAsync();
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    try { await process.WaitForExitAsync(timeout.Token); }
    catch (OperationCanceledException) { process.Kill(true); await process.WaitForExitAsync(); throw; }
    var log = await output + await errors;
    Console.WriteLine($"CLIENT_HEALTH_TIME elapsed_ms={clock.ElapsedMilliseconds} exit={process.ExitCode}");
    if (lean)
    {
        foreach (string line in log.Split('\n'))
            if (line.StartsWith("[Rules]") || line.StartsWith("[Luban]") || line.StartsWith("TENGINE_SMOKE_PASS") ||
                line.StartsWith("LEANCLR_GODOT_READY")) Console.WriteLine(line.TrimEnd());
        if (!log.Contains("LEANCLR_GODOT_READY backend=LeanCLR") || log.Contains("LEANCLR_GODOT_FATAL")) return 1;
    }
    if (process.ExitCode != 0 || !log.Contains("TENGINE_SMOKE_PASS") || log.Contains("ERROR:") || log.Contains("WARNING:")) return 1;
    Console.WriteLine("CLIENT_HEALTH_PASS");
    return process.ExitCode;
}

internal sealed record Policy(string Product, string Url, string PublicKey, LeanBase? Lean = null, string? Fallback = null);
