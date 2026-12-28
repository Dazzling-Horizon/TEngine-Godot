using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;

namespace TEngine;

public sealed class LocalizationModule : Module
{
    private readonly Dictionary<string, Dictionary<string, string>> _locales = new();
    private readonly Dictionary<string, (Font Font, Texture2D Icon)> _skins = new();
    public string Language { get; private set; } = "";
    public event Action? Changed;
    public Font? Font => _skins.GetValueOrDefault(Language).Font;
    public Texture2D? Icon => _skins.GetValueOrDefault(Language).Icon;
    public void Configure(string code, Font font, Texture2D icon, IEnumerable<KeyValuePair<string,string>> entries)
    {
        _skins[code] = (font,icon);
        foreach (var pair in entries) _locales[code].TryAdd(pair.Key,pair.Value);
    }
    public string GetStringFor(string code, string key) => _locales[code].GetValueOrDefault(key, key);
    public void ApplyFont(Control root)
    {
        if (Font == null) return;
        if (root is Button or Label) root.AddThemeFontOverride("font", Font);
        foreach (var child in root.GetChildren())
            if (child is Control control) ApplyFont(control);
    }
    public void LoadLanguage(string language, string path)
    {
        var data = StringMap.Read(Godot.FileAccess.GetFileAsString(path));
        _locales[language] = data;
        if (Language == "") Language = language;
    }
    public bool SetLanguage(string language)
    {
        if (!_locales.ContainsKey(language)) return false;
        if (Language == language) return true;
        Language = language;
        Changed?.Invoke();
        return true;
    }
    public string GetString(string key, string? fallback = null) =>
        _locales.GetValueOrDefault(Language)?.GetValueOrDefault(key) ?? fallback ?? key;
    public override void Shutdown() { Changed = null; _locales.Clear(); _skins.Clear(); }
}
