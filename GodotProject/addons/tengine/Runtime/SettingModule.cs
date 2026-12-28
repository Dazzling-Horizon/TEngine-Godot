using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;

namespace TEngine;

public sealed class SettingModule : Module
{
    private Dictionary<string, string> _data = new();
    private string _path = "";
    public override void OnInit() => Load("user://settings.json");
    public void Load(string path)
    {
        if (!path.StartsWith("user://", StringComparison.Ordinal) || path.Contains(".."))
            throw new ArgumentException("Use a user:// settings path.");
        _path = ProjectSettings.GlobalizePath(path);
        _data = new();
        if (!File.Exists(_path)) return;
        try { _data = StringMap.Read(File.ReadAllText(_path)); }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException)
        { GD.PushWarning($"Settings ignored: {ex.Message}"); }
    }
    public string GetString(string key, string fallback = "") => _data.GetValueOrDefault(key) ?? fallback;
    public bool GetBool(string key, bool fallback = false) => bool.TryParse(GetString(key), out var result) ? result : fallback;
    public int GetInt(string key, int fallback = 0) => int.TryParse(GetString(key), out var result) ? result : fallback;
    public void SetString(string key, string value) => _data[key] = value;
    public void SetBool(string key, bool value) => _data[key] = value.ToString();
    public void SetInt(string key, int value) => _data[key] = value.ToString();
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string tmp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(tmp, StringMap.Write(_data));
            File.Move(tmp, _path, true);
        }
        finally { File.Delete(tmp); }
    }
}

internal static class StringMap
{
    internal static Dictionary<string, string> Read(string text)
    {
#if TENGINE_LEANCLR
        using var json = new Json();
        if (json.Parse(text) != Error.Ok || json.Data.VariantType != Variant.Type.Dictionary)
            throw new InvalidDataException("Expected a dictionary of strings.");
        using var entries = json.Data.AsGodotDictionary();
        var result = new Dictionary<string,string>();
        foreach (var pair in entries)
        {
            if (pair.Value.VariantType != Variant.Type.String) throw new InvalidDataException("Expected a string.");
            result.Add(pair.Key.AsString(),pair.Value.AsString());
        }
        return result;
#else
        return JsonSerializer.Deserialize<Dictionary<string,string>>(text) ?? throw new InvalidDataException("Expected a dictionary.");
#endif
    }
    internal static byte[] Write(Dictionary<string, string> data)
    {
#if TENGINE_LEANCLR
        using var entries = new Godot.Collections.Dictionary();
        foreach (var pair in data) entries.Add(pair.Key,pair.Value);
        return System.Text.Encoding.UTF8.GetBytes(Json.Stringify(entries));
#else
        return JsonSerializer.SerializeToUtf8Bytes(data);
#endif
    }
}
