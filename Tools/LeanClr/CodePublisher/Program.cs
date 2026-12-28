using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using TEngine.Lean;

try
{
    if (args.Length < 4) throw new ArgumentException("bind <base> <product> <policy> <url> <public.pem> [fallback] | stage <base> <product> <work> <candidate> | restore <base> <product> <work>");
    string original = Path.GetFullPath(args[1]), product = args[2], target = Path.GetFullPath(args[3]);
    var identity = LeanBase.Inspect(original);
    var channel = identity.Channel(product);
    using var basis = new LeanCodePack(Path.Combine(original, "TEngineGodot.pck"), identity.Pack);
    var before = basis.Read(LeanCodePack.Gameplay);
    basis.Validate(before, basis.Read(LeanCodePack.Manifest));
    VerifyPublication(original, before);
    if (args[0] == "bind" && args.Length is 6 or 7)
    {
        var pem = File.ReadAllText(args[5]);
        if (!pem.Contains("-----BEGIN PUBLIC KEY-----") || pem.Contains("PRIVATE KEY"))
            throw new InvalidDataException("Supply the public key only.");
        using var key = ECDsa.Create();
        key.ImportFromPem(pem);
        var policy = new
        {
            Product = product,
            Url = Endpoint(args[4]),
            PublicKey = key.ExportSubjectPublicKeyInfoPem(),
            Lean = identity,
            Fallback = args.Length == 7 ? Endpoint(args[6]) : null
        };
        using var output = new FileStream(target, FileMode.CreateNew);
        JsonSerializer.Serialize(output, policy);
    }
    else if (args is ["stage", _, _, _, _] or ["restore", _, _, _])
    {
        var code = before;
        var manifest = basis.Read(LeanCodePack.Manifest);
        if (args[0] == "stage")
        {
            var candidate = Path.GetFullPath(args[4]);
            var next = LeanBase.Inspect(candidate);
            if (next.Executable != identity.Executable) throw new InvalidDataException("Native player changed. Rebuild the base client.");
            using var update = new LeanCodePack(Path.Combine(candidate, "TEngineGodot.pck"), next.Pack);
            code = update.Read(LeanCodePack.Gameplay);
            manifest = update.Read(LeanCodePack.Manifest);
            VerifyPublication(candidate, code);
            if (before.AsSpan().SequenceEqual(code))
                throw new InvalidDataException("Gameplay has not changed. Use -RestoreBase to deliberately restore the original logic.");
        }
        Directory.CreateDirectory(target);
        basis.Compose(original, target, identity, code, manifest);
        await Preflight(target);
        string content = Path.Combine(target, "content");
        if (Directory.Exists(content)) throw new IOException("Use a fresh staging folder.");
        Directory.CreateDirectory(content);
        File.WriteAllBytes(Path.Combine(content, LeanCodePack.Gameplay), code);
        File.WriteAllBytes(Path.Combine(content, LeanCodePack.Manifest), manifest);
        Console.WriteLine($"LEAN_CODE_READY bytes={code.Length + manifest.Length} gameplay={LeanCodePack.Digest(code)}");
    }
    else throw new ArgumentException("Invalid command or argument count.");
    Console.WriteLine($"CHANNEL {channel}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

static string Endpoint(string input)
{
    var uri = new Uri(input, UriKind.Absolute);
    if ((uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
        !uri.AbsolutePath.EndsWith('/') || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
        throw new ArgumentException("Use an HTTPS directory URL ending in /, or loopback HTTP in tests.");
    return uri.AbsoluteUri;
}

static void VerifyPublication(string root, byte[] code)
{
    using var report = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "compatibility.json")));
    var check = report.RootElement;
    if (check.GetProperty("status").GetString() is not ("experimental-pending" or "validated-fixture") ||
        check.GetProperty("unsupported").GetArrayLength() != 0)
        throw new InvalidDataException("LeanCLR publication did not pass the upstream checks.");
    using var receipt = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "publication.json")));
    var expected = receipt.RootElement.GetProperty("assemblies").EnumerateArray()
        .Single(x => x.GetProperty("name").GetString() == "Gameplay").GetProperty("sha256").GetString();
    if (expected != LeanCodePack.Digest(code)) throw new InvalidDataException("Publication receipt does not match Gameplay.");
}

// Run the exact composition against the original host before the signing tool sees any files.
static async Task Preflight(string original)
{
    var start = new ProcessStartInfo(Path.Combine(original, "TEngineGodot.exe"))
    {
        WorkingDirectory = original,
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    foreach (var arg in new[] { "--headless", "--quit-after", "3000", "--", "--smoke-test" })
        start.ArgumentList.Add(arg);
    using var process = Process.Start(start) ?? throw new IOException("Cannot start LeanCLR client.");
    var output = process.StandardOutput.ReadToEndAsync();
    var errors = process.StandardError.ReadToEndAsync();
    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    try { await process.WaitForExitAsync(deadline.Token); }
    catch (OperationCanceledException) { process.Kill(true); await process.WaitForExitAsync(); throw; }
    string log = await output + await errors;
    if (process.ExitCode != 0 || !log.Contains("LEANCLR_GODOT_READY backend=LeanCLR") ||
        !log.Contains("TENGINE_SMOKE_PASS") || log.Contains("ERROR:") || log.Contains("WARNING:") ||
        log.Contains("LEANCLR_GODOT_FATAL"))
        throw new InvalidDataException($"Refusing to publish. LeanCLR check exited {process.ExitCode}.\n{log}");
    foreach (var line in log.Split('\n'))
        if (line.StartsWith("[Rules]") || line.StartsWith("TENGINE_SMOKE_PASS")) Console.WriteLine(line.TrimEnd());
}
