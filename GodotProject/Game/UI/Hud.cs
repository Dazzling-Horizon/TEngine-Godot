using System;
using Godot;
using TEngine;

namespace GameLogic;

[Window(UILayer.UI, fullScreen: true)]
internal sealed class BattleMainUI : Hud { }

[Window(UILayer.UI, fullScreen: true)]
internal sealed class TrainingUI : Hud { }

internal abstract class Hud : UIWindow
{
    private GameApp App => (GameApp)UserDatas[0];
    private TEngine.Generated.HudBindings _ui = null!;
    internal int Refreshes { get; private set; }

    protected override void BindMemberProperty() => _ui = new(Panel);
    protected override void OnCreate()
    {
        Style.Button(_ui.Settings);
        Style.Button(_ui.Collect, true);
        Style.Button(_ui.Travel);
        GameModule.Localization.Changed += Translate;
        Translate();
        Bind(_ui.Collect, App.Collect);
        Bind(_ui.Settings, () => GameModule.UI.ShowUIAsync<SettingsUI>(App));
        Bind(_ui.Travel, () => Switch(this is not TrainingUI));
        CreateWidget<EnergyWidget>("Energy").Update(App.Energy);
    }

    private void Translate()
    {
        var loc = GameModule.Localization;
        loc.ApplyFont(Panel);
        var station = App.CurrentStation;
        _ui.Settings.Text = loc.GetString("settings");
        _ui.Connection.Text = loc.GetString("offline");
        _ui.Area.Text = station.Area;
        _ui.Title.Text = loc.GetString($"{station.Id}.title", station.Title);
        _ui.Description.Text = loc.GetString($"{station.Id}.description", station.Description);
        _ui.Travel.Text = loc.GetString($"{station.Id}.travel", station.TravelLabel) + "   →";
        _ui.Collect.Text = $"{loc.GetString("collect")}   +{App.Rules.Reward(station)}";
        _ui.Energy_Unit.Text = loc.GetString("energy");
        _ui.Status.Text = loc.GetString(this is TrainingUI ? "arrived" : "ready");
    }

    protected override void OnDestroy() => GameModule.Localization.Changed -= Translate;
    protected override void RegisterEvent() => AddUIEvent<int>(GameApp.EnergyChanged, OnEnergy);

    private void OnEnergy(int energy)
    {
        Refreshes++;
        _ui.Status.Text = string.Format(GameModule.Localization.GetString("gained"), App.Rules.Reward(App.CurrentStation), energy);
    }

    private async void Switch(bool training)
    {
        _ui.Travel.Disabled = true;
        try { await App.Travel(training); }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            if (!IsDestroyed) _ui.Status.Text = GameModule.Localization.GetString("failed");
        }
        finally { if (!IsDestroyed) _ui.Travel.Disabled = false; }
    }

    internal sealed class EnergyWidget : UIWidget
    {
        private Label _text = null!;
        private ProgressBar _meter = null!;
        private Label _unit = null!;

        protected override void OnCreate()
        {
            _text = FindChildComponent<Label>("Value");
            _meter = FindChildComponent<ProgressBar>("Meter");
            _unit = FindChildComponent<Label>("Unit");
            _meter.AddThemeStyleboxOverride("background", Style.Box("24384c", 3));
            _meter.AddThemeStyleboxOverride("fill", Style.Box("55e4cf", 3));
            AddUIEvent<int>(GameApp.EnergyChanged, Update);
        }

        public void Update(int value)
        {
            _text.Text = value.ToString("D3");
            _unit.Position = new Vector2(Math.Max(118, _text.GetMinimumSize().X + 20), 21);
            _meter.Value = value == 0 ? 0 : (value - 1) % 10 + 1;
        }
    }
}

internal static class Style
{
    private static readonly System.Collections.Generic.Dictionary<(string,int,string?),StyleBoxFlat> Boxes = new();
    public static void Clear()
    {
        foreach (var box in Boxes.Values) box.Dispose();
        Boxes.Clear();
    }

    public static StyleBoxFlat Box(string color, int radius, string? border = null)
    {
        if (Boxes.TryGetValue((color,radius,border), out var cached)) return cached;
        var box = new StyleBoxFlat { BgColor = new Color(color) };
        box.SetCornerRadiusAll(radius);
        if (border != null)
        {
            box.BorderColor = new Color(border);
            box.SetBorderWidthAll(1);
        }
        return Boxes[(color,radius,border)] = box;
    }

    public static void Button(Button button, bool primary = false)
    {
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.AddThemeStyleboxOverride("normal", primary ? Box("5fe6cd", 12) : Box("142437", 12, "3a516b"));
        button.AddThemeStyleboxOverride("hover", primary ? Box("88f7df", 12) : Box("213c50", 12, "64a79f"));
        button.AddThemeStyleboxOverride("pressed", primary ? Box("40bca9", 12) : Box("0b1b2b", 12, "4fcbbb"));
        button.AddThemeStyleboxOverride("focus", Box("00000000", 12, "b3ffee"));
        foreach (var key in new[] { "font_hover_color", "font_focus_color", "font_pressed_color" })
            button.AddThemeColorOverride(key, new Color(primary ? "092028" : "ecfcff"));
    }
}
