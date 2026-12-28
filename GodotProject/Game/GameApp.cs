using System.Threading;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using GameConfig;
using TEngine;

namespace GameLogic;

internal sealed class GameApp
{
    internal const string EnergyChanged = IPilotEvents.EnergyChangedId;
    public int Energy { get; private set; }
    public BusinessRules Rules { get; } = new();
    public Station CurrentStation { get; private set; } = null!;
    public bool Orbits { get; private set; } = true;
    public bool IsTraveling { get; private set; }
    private CancellationToken _lifetime;
    internal string TestSettings { get; } = $"user://smoke-{Guid.NewGuid():N}.json";
    public void LoadSettings(bool test)
    {
        var settings = GameModule.Setting;
        if (test) settings.Load(TestSettings);
        var language = GameModule.Localization;
        foreach (var row in ConfigSystem.Instance.Tables.TbLocale.DataList)
        {
            string locale = row.Code;
            language.LoadLanguage(locale, GameModule.Resource.DefaultPackage.ResolvePath($"res://Game/Locale/{locale}.json"));
            language.Configure(locale, Godot.GD.Load<Godot.Font>(row.Font) ?? throw new InvalidOperationException(row.Font),
                Godot.GD.Load<Godot.Texture2D>(row.Icon) ?? throw new InvalidOperationException(row.Icon),
                row.Entries.Select(e => new KeyValuePair<string,string>(e.Key,e.Text)));
        }
        if (!language.SetLanguage(settings.GetString("language", "zh"))) language.SetLanguage("zh");
        Orbits = settings.GetBool("orbits", true);
        GameModule.Audio.Volume = Math.Clamp(settings.GetInt("volume", 75), 0, 100) / 100f;
    }

    public void SaveSettings(bool orbits, int volume, string language)
    {
        var settings = GameModule.Setting;
        settings.SetBool("orbits", orbits);
        settings.SetInt("volume", volume);
        settings.SetString("language", language);
        settings.Save();
        SetOrbits(orbits);
        GameModule.Audio.Volume = volume / 100f;
        GameModule.Localization.SetLanguage(language);
        InterfaceSound.Play();
    }

    public Task Entrance(CancellationToken token)
    {
        _lifetime = token;
        return Travel(false);
    }

    public void Collect()
    {
        Energy = checked(Energy + Rules.Reward(CurrentStation));
        InterfaceSound.Play();
        IPilotEvents.EnergyChanged(Energy);
    }

    public void SetOrbits(bool value)
    {
        Orbits = value;
        if (GameModule.Scene.Instance is OrbitScene world) world.DrawOrbits(value);
    }

    public async Task Travel(bool training)
    {
        if (IsTraveling) return;
        IsTraveling = true;
        try
        {
            // Check both resources before replacing the previous scene.
            var hud = training ? nameof(TrainingUI) : nameof(BattleMainUI);
            var id = training ? ConfigSystem.RangeId : ConfigSystem.HarborId;
            var station = ConfigSystem.Instance.Tables.TbStation.Get(id);
            await GameModule.Resource.LoadAssetAsync<Godot.PackedScene>(hud, _lifetime);
            await GameModule.Scene.LoadSceneAsync(station.Scene, _lifetime);
            CurrentStation = station;
            SetOrbits(Orbits);
            GameModule.UI.CloseUI<SettingsUI>();
            if (training)
            {
                await GameModule.UI.ShowUIAsyncAwait<TrainingUI>(this);
                GameModule.UI.CloseUI<BattleMainUI>();
            }
            else
            {
                await GameModule.UI.ShowUIAsyncAwait<BattleMainUI>(this);
                GameModule.UI.CloseUI<TrainingUI>();
            }
            GameModule.Resource.UnloadUnusedAssets();
            IPilotEvents.Arrived(station.Id, station.Title, Energy);
        }
        finally { IsTraveling = false; }
    }
}
