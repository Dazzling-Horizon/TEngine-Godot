using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

const string Version = "5.3.0";
const string Sha256 = "8DAAC7193F8B4E1676790EB37360DC154EAD5A1FDEF62D0D26A358FA44711006";

try
{
    if (args.Length > 1 || (args.Length == 1 && args[0] != "--check"))
        throw new ArgumentException("Usage: dotnet run --project Tools/ConfigExporter -- [--check]");
    bool check = args.Length == 1;
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root != null && !File.Exists(Path.Combine(root.FullName, "Configs/GameConfig/luban.conf")))
        root = root.Parent;
    if (root == null) throw new DirectoryNotFoundException("Cannot find Configs/GameConfig/luban.conf.");
    string config = Path.Combine(root.FullName, "Configs/GameConfig");
    string cache = Path.Combine(root.FullName, "Tools/.cache", Version);
    Directory.CreateDirectory(cache);
    using var mutex = File.Open(Path.Combine(cache, "export.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
    string dll = await GetLuban(cache);
    var stage = Directory.CreateTempSubdirectory("TEngine-Luban-");
    try
    {
        // Luban can write data before code generation fails. Keep both outside the project until it exits.
        string code = Path.Combine(stage.FullName, "Code");
        string data = Path.Combine(stage.FullName, "Data");
        Run(config, "dotnet", dll, "-t", "client", "-c", "cs-bin", "-d", "bin", "--strict", "--conf", "luban.conf",
            "-x", "outputCodeDir=" + code, "-x", "outputDataDir=" + data, "-x", "code.lineEnding=lf");
        if (!File.Exists(Path.Combine(code, "Tables.cs")) || !Directory.EnumerateFiles(data, "*.bytes", SearchOption.AllDirectories).Any())
            throw new InvalidDataException("No tables generated. Existing output was preserved.");

        var changes = new List<(string Path, byte[]? Content)>();
        Compare(code, Path.Combine(root.FullName, "GodotProject/Game/Config/Generated"), "*.cs", changes);
        Compare(data, Path.Combine(root.FullName, "GodotProject/Game/Config/Data"), "*.bytes", changes);
        foreach (var change in changes) Console.WriteLine(Path.GetRelativePath(root.FullName, change.Path));
        if (check && changes.Count != 0) throw new InvalidDataException("Generated files are stale. Run the exporter without --check.");
        foreach (var (path, content) in changes)
        {
            if (content == null)
            {
                File.Delete(path);
                File.Delete(path + ".uid");
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path + ".tmp", content);
            File.Move(path + ".tmp", path, true);
        }
        Console.WriteLine($"Luban {Version} OK ({changes.Count} files changed)");
    }
    finally { stage.Delete(true); }
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"Config export failed: {e.Message}");
    return 1;
}

static async Task<string> GetLuban(string cache)
{
    string dll = Path.Combine(cache, "Luban", "Luban.dll");
    if (File.Exists(dll)) return dll;
    string archive = Path.Combine(cache, "Luban.7z");
    if (!File.Exists(archive))
    {
        Console.WriteLine($"Downloading official Luban v{Version} ...");
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TEngine-Godot/1.0");
        var bytes = await http.GetByteArrayAsync($"https://github.com/focus-creative-games/luban/releases/download/v{Version}/Luban.7z");
        Verify(bytes);
        await File.WriteAllBytesAsync(archive, bytes);
    }
    else Verify(await File.ReadAllBytesAsync(archive));

    var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    string installed = Path.Combine(programFiles, "7-Zip", "7z.exe");
    string extractor = File.Exists(installed) ? installed : "7z";
    try { Run(cache, extractor, "x", "-y", "-o" + cache, archive); }
    catch (System.ComponentModel.Win32Exception e)
    {
        throw new IOException($"Install 7-Zip or extract {archive} into {cache}. {e.Message}", e);
    }
    if (!File.Exists(dll)) throw new FileNotFoundException(dll);
    return dll;

    static void Verify(byte[] bytes)
    {
        if (Convert.ToHexString(SHA256.HashData(bytes)) != Sha256)
            throw new InvalidDataException($"Luban {Version} archive hash mismatch.");
    }
}

static void Run(string cwd, string command, params string[] arguments)
{
    var start = new ProcessStartInfo(command) { WorkingDirectory = cwd, UseShellExecute = false };
    foreach (string arg in arguments) start.ArgumentList.Add(arg);
    using var child = Process.Start(start) ?? throw new IOException($"Cannot start {command}.");
    child.WaitForExit();
    if (child.ExitCode != 0) throw new InvalidOperationException($"{command} exited with {child.ExitCode}.");
}

static void Compare(string source, string target, string mask, List<(string Path, byte[]? Content)> changes)
{
    var expected = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    foreach (var file in Directory.EnumerateFiles(source, mask, SearchOption.AllDirectories))
    {
        var path = Path.Combine(target, Path.GetRelativePath(source, file));
        if (!expected.Add(path)) throw new InvalidDataException($"Conflicting output names: {path}");
        byte[] content = File.ReadAllBytes(file);
        if (mask == "*.cs")
        {
            string[] lines = File.ReadAllLines(file);
            content = Encoding.UTF8.GetBytes(string.Join("\n", lines.Select(line => line.TrimEnd())).TrimEnd() + "\n");
        }
        if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(content)) changes.Add((path, content));
    }
    if (!Directory.Exists(target)) return;
    foreach (var path in Directory.EnumerateFiles(target, mask, SearchOption.AllDirectories))
    {
        if (expected.Contains(path)) continue;
        if (mask == "*.cs" && !File.ReadLines(path).Take(5).Any(line => line.Contains("<auto-generated>")))
            throw new InvalidDataException($"Move handwritten code outside the generated directory: {path}");
        changes.Add((path, null));
    }
}
