using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace TEngine.Lean;

// Identity is embedded in the launcher. Different base exports have disjoint feeds and journals.
internal sealed record LeanBase(string Executable, string Pack)
{
    public const string Platform = "LeanCLR-Windows-x64";
    public string Channel(string product)
    {
        if (product.Length is < 1 or > 30 || product.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))
            throw new InvalidDataException("Invalid product ID. Use 1-30 ASCII letters, digits, '-' or '_'.");
        return product + "-LC-" + Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(Executable + Pack)));
    }
    public static LeanBase Inspect(string folder)
    {
        using var exe = File.OpenRead(Path.Combine(folder, "TEngineGodot.exe"));
        using var pck = File.OpenRead(Path.Combine(folder, "TEngineGodot.pck"));
        return new(Convert.ToHexString(SHA256.HashData(exe)), Convert.ToHexString(SHA256.HashData(pck)));
    }
}

// Only the two named entries of the pinned, unencrypted Godot 4.7.2 export may be replaced.
// Preserve the original pack. The new one lives beside an unchanged copy of the native player.
internal sealed class LeanCodePack : IDisposable
{
    public const string Gameplay = "Gameplay.dll.bytes";
    public const string Manifest = "manifest.json";
    public const int CodeLimit = 64 << 20, ManifestLimit = 512 << 10;
    private const string Prefix = ".leanclr/";
    private readonly FileStream _file;
    private readonly long _base, _directory;
    private readonly record struct Entry(long Header, long Offset, int Length);
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public LeanCodePack(string file, string? expectedHash = null)
    {
        _file = File.OpenRead(file);
        try
        {
            if (expectedHash != null && Convert.ToHexString(SHA256.HashData(_file)) != expectedHash)
                throw new InvalidDataException("Installed PCK differs from the launcher baseline.");
            _file.Position = 0;
            using var read = new BinaryReader(_file, Encoding.UTF8, leaveOpen: true);
            if (read.ReadUInt32() != 0x43504447 || read.ReadUInt32() != 4 || read.ReadUInt32() != 4 ||
                read.ReadUInt32() != 7 || read.ReadUInt32() != 2 || read.ReadUInt32() != 2)
                throw new InvalidDataException("Requires standalone Godot 4.7.2 PCK v4 without encryption or deltas.");
            _base = read.ReadInt64();
            _directory = read.ReadInt64();
            if (_base < 104 || _base > _directory || _directory > _file.Length - 4 || _file.Length - _directory > (32 << 20))
                throw new InvalidDataException("Invalid PCK directory.");
            _file.Position = _directory;
            int count = read.ReadInt32();
            if (count is < 1 or > 200000) throw new InvalidDataException("Unexpected PCK entry count.");
            for (int i = 0; i < count; i++)
            {
                int length = read.ReadInt32();
                if (length is < 1 or > 16384) throw new InvalidDataException("Bad PCK entry name.");
                string name = Encoding.UTF8.GetString(read.ReadBytes(length)).TrimEnd('\0');
                long header = _file.Position - _directory;
                long offset = checked(_base + read.ReadInt64()), size = read.ReadInt64();
                _file.Position += 16; // Godot file checksum. Authentication uses the signed SHA-256 digest.
                if (read.ReadUInt32() != 0 || offset < _base || size < 0 || size > _directory - offset)
                    throw new InvalidDataException("Unsupported PCK entry.");
                if (name.StartsWith(Prefix, StringComparison.Ordinal) &&
                    !_entries.TryAdd(name[Prefix.Length..], new(header, offset, checked((int)size))))
                    throw new InvalidDataException("Duplicate LeanCLR payload.");
            }
            if (_file.Position != _file.Length) throw new InvalidDataException("Unexpected PCK trailer.");
        }
        catch { _file.Dispose(); throw; }
    }

    public byte[] Read(string name)
    {
        if (!_entries.TryGetValue(name, out var entry) || entry.Length < 1 ||
            entry.Length > (name == Manifest ? ManifestLimit : CodeLimit))
            throw new InvalidDataException($"Missing or oversized LeanCLR file: {name}");
        var data = new byte[entry.Length];
        _file.Position = entry.Offset;
        _file.ReadExactly(data);
        return data;
    }

    public static string Digest(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static JsonObject CheckManifest(byte[] manifest, byte[] gameplay,
        out HashSet<(string Namespace, string Name, string Attribute)> scripts)
    {
        if (gameplay.Length is < 1 or > CodeLimit || manifest.Length is < 1 or > ManifestLimit)
            throw new InvalidDataException("Unexpected code or manifest size.");
        var document = JsonNode.Parse(manifest)?.AsObject() ?? throw new InvalidDataException("Empty manifest.");
        if (document["target"]?.GetValue<string>() != "native" || document["runtime_ready"]?.GetValue<bool>() != true ||
            document["pointer_bits"]?.GetValue<int>() != 64 || document["real_bits"]?.GetValue<int>() != 32)
            throw new InvalidDataException("Incompatible LeanCLR target.");
        var files = document["files"]?.AsArray() ?? throw new InvalidDataException("Missing payload list.");
        var entry = files.SingleOrDefault(n => n?["source"]?.GetValue<string>() == Gameplay)
            ?? throw new InvalidDataException("No unique Gameplay assembly.");
        if (entry["path"]?.GetValue<string>() != "res://" + Prefix + Gameplay ||
            entry["sha256"]?.GetValue<string>() != Digest(gameplay))
            throw new InvalidDataException("Gameplay digest or path mismatch.");
        using var pe = new PEReader(new MemoryStream(gameplay, writable: false));
        if (!pe.HasMetadata) throw new InvalidDataException("Expected a managed assembly.");
        var metadata = pe.GetMetadataReader();
        if (!metadata.IsAssembly || metadata.GetString(metadata.GetAssemblyDefinition().Name) != "Gameplay")
            throw new InvalidDataException("Unexpected gameplay assembly identity.");
        var available = files.Select(f => f!["source"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        foreach (var handle in metadata.AssemblyReferences)
        {
            string name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
            if (!available.Contains(name + ".dll.bytes"))
                throw new InvalidDataException($"Missing dependency in LeanCLR runtime: {name}");
        }
        // Read the Godot binding attributes as metadata. Never load an update into the launcher CLR.
        scripts = new();
        foreach (var handle in metadata.CustomAttributes)
        {
            var attribute = metadata.GetCustomAttribute(handle);
            if (attribute.Parent.Kind != HandleKind.TypeDefinition ||
                attribute.Constructor.Kind != HandleKind.MemberReference) continue;
            var owner = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
            if (owner.Kind != HandleKind.TypeReference) continue;
            var kind = metadata.GetTypeReference((TypeReferenceHandle)owner);
            if (!metadata.StringComparer.Equals(kind.Namespace, "Godot") ||
                !metadata.StringComparer.Equals(kind.Name, "ScriptPathAttribute")) continue;
            var type = metadata.GetTypeDefinition((TypeDefinitionHandle)attribute.Parent);
            scripts.Add((metadata.GetString(type.Namespace), metadata.GetString(type.Name),
                Convert.ToHexString(metadata.GetBlobBytes(attribute.Value))));
        }
        if (scripts.Count == 0) throw new InvalidDataException("Missing Godot script bindings.");
        return document;
    }

    public void Validate(byte[] gameplay, byte[] manifest)
    {
        var baseline = CheckManifest(Read(Manifest), Read(Gameplay), out var sourceScripts);
        var release = CheckManifest(manifest, gameplay, out var nextScripts);
        // This permits exactly the Gameplay digest to change, not the native bridge,
        // bootstrap/registration, BCL, platform, file paths, or any other dependency.
        var item = baseline["files"]!.AsArray().Single(n => n!["source"]!.GetValue<string>() == Gameplay)!;
        item["sha256"] = Digest(gameplay);
        if (!sourceScripts.SetEquals(nextScripts) || !JsonNode.DeepEquals(baseline, release))
            throw new InvalidDataException("LeanCLR runtime, dependencies or script registration changed. Publish a new base client.");
    }

    public void Compose(string original, string folder, LeanBase identity, byte[] gameplay, byte[] manifest)
    {
        Validate(gameplay, manifest);
        string path = Path.Combine(folder, "TEngineGodot.pck");
        string player = Path.Combine(folder, "TEngineGodot.exe");
        File.Copy(Path.Combine(original, "TEngineGodot.exe"), player, overwrite: false);
        using var native = File.OpenRead(player);
        if (Convert.ToHexString(SHA256.HashData(native)) != identity.Executable)
            throw new InvalidDataException("Native host does not match the pinned base.");
        _file.Position = _directory;
        var directory = new byte[checked((int)(_file.Length - _directory))];
        _file.ReadExactly(directory);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var header = new BinaryWriter(new MemoryStream(directory, writable: true));
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        _file.Position = 0;
        var buffer = new byte[131072];
        while (_file.Position < _directory)
        {
            int amount = (int)Math.Min(buffer.Length, _directory - _file.Position);
            _file.ReadExactly(buffer.AsSpan(0, amount));
            output.Write(buffer, 0, amount);
        }
        void Append(string key, byte[] bytes)
        {
            header.BaseStream.Position = _entries[key].Header;
            header.Write(output.Position - _base);
            header.Write((long)bytes.Length);
            header.Write(MD5.HashData(bytes)); // PCK v4 directory field required by Godot, not the signature.
            output.Write(bytes);
            while ((output.Position & 15) != 0) output.WriteByte(0);
        }
        Append(Gameplay, gameplay);
        Append(Manifest, manifest);
        long offset = output.Position;
        output.Write(directory);
        output.Position = 32;
        writer.Write(offset);
        output.Flush(true);
    }
    public void Dispose() => _file.Dispose();
}
