using System;
using System.IO;
using TEngine;
using TEngine.Generated;

namespace GameLogic;

[Window(UILayer.Top, hideTimeToClose: 10)]
internal sealed class SettingsUI : UIWindow
{
    private bool _draft;
    private int _volume;
    private string _language = "";
    private SettingsUIBindings _ui = null!;
    private readonly UITransition _transition = new();
    private GameApp App => (GameApp)UserDatas[0];

    protected override void BindMemberProperty() => _ui = new(Panel);
    protected override void OnCreate()
    {
        _draft = App.Orbits;
        _volume = (int)Math.Round(GameModule.Audio.Volume * 100);
        _language = GameModule.Localization.Language;
        GameModule.Localization.ApplyFont(Panel);
        _ui.Card.AddThemeStyleboxOverride("panel", Style.Box("111f32", 22, "304861"));
        Style.Button(_ui.Card_Toggle);
        Style.Button(_ui.Card_Volume);
        Style.Button(_ui.Card_Language);
        Style.Button(_ui.Card_Save, true);
        Style.Button(_ui.Card_Hide);
        Style.Button(_ui.Card_Close);
        Bind(_ui.Card_Toggle, () => { _draft = !_draft; OnRefresh(); });
        Bind(_ui.Card_Volume, () => { _volume = _volume >= 100 ? 0 : Math.Min(100, _volume + 25); OnRefresh(); });
        Bind(_ui.Card_Language, () => { _language = _language == "zh" ? "en" : "zh"; OnRefresh(); });
        Bind(_ui.Card_Hide, () => GameModule.UI.HideUI<SettingsUI>());
        Bind(_ui.Card_Close, () => GameModule.UI.CloseUI<SettingsUI>());
        Bind(_ui.Card_Save, Save);
        _ui.Card_Save.GrabFocus();
        _transition.Fade(_ui.Card, 0.65f, 1, 0.14);
    }
    protected override void OnDestroy() => _transition.Dispose();
    private void Save()
    {
        try { App.SaveSettings(_draft, _volume, _language); GameModule.UI.CloseUI<SettingsUI>(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _ui.Card_Hint.Text = GameModule.Localization.GetString("saveFailed");
            Godot.GD.PushWarning(error.Message);
        }
    }
    protected override void OnRefresh()
    {
        var loc = GameModule.Localization;
        _ui.Card_Title.Text = loc.GetString("title");
        _ui.Card_Orbit.Text = loc.GetString("orbit");
        _ui.Card_Sound.Text = loc.GetString("sound");
        _ui.Card_Locale.Text = loc.GetString("locale");
        _ui.Card_Toggle.Text = loc.GetString(_draft ? "on" : "off");
        _ui.Card_Language.Text = loc.GetStringFor(_language, "language.name");
        _ui.Card_Language.Icon = loc.Icon;
        _ui.Card_Volume.Text = $"{_volume}%";
        _ui.Card_Hint.Text = loc.GetString("hint");
        _ui.Card_Hide.Text = loc.GetString("hide");
        _ui.Card_Save.Text = loc.GetString("save");
    }
}
