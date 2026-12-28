using Godot;

namespace TEngine;

public sealed class DebuggerModule(Node owner) : Module, IUpdateModule
{
    private readonly CanvasLayer _canvas = new() { Layer = 90, Visible = false };
    private readonly Label _labels = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _values = new() { MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Right };
    private float _delay;
    private YooAsset.PackageInspector? _inspector;
    private RichTextLabel? _console;
    private int _page;
    public void ToggleConsole()
    {
        if (_console == null)
        {
            _console = new RichTextLabel { Position = new(28,125), Size = new(780,430), Visible = false,
                SelectionEnabled = true, ScrollFollowing = true };
            _console.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color("081123fa"),
                ContentMarginLeft = 20, ContentMarginTop = 20, ContentMarginRight = 20 });
            _canvas.AddChild(_console);
            _inspector = new YooAsset.PackageInspector { Visible = false };
            owner.AddChild(_inspector);
            _inspector.Watch(GameModule.Resource.DefaultPackage);
        }
        _page = (_page + 1) % 3;
        _inspector!.Visible = _page == 2;
        _console.Visible = _page == 1;
        Visible = _page != 0;
    }
    public bool Visible
    {
        get => _canvas.Visible;
        set { _canvas.Visible = value; _delay = 0; }
    }
    public override void OnInit()
    {
        owner.AddChild(_canvas);
        var panel = new Panel
        {
            AnchorLeft = 1, AnchorRight = 1, OffsetLeft = -380, OffsetRight = -26,
            OffsetTop = 116, OffsetBottom = 421, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var style = new StyleBoxFlat { BgColor = new Color("09172bf5"), BorderColor = new Color("354961") };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(16);
        panel.AddThemeStyleboxOverride("panel", style);
        _canvas.AddChild(panel);
        var title = new Label { Text = "F3     /     RUNTIME", Position = new(23, 18), MouseFilter = Control.MouseFilterEnum.Ignore };
        title.AddThemeColorOverride("font_color", new Color("70ecdb"));
        panel.AddChild(title);
        panel.AddChild(new ColorRect { Position = new(23, 54), Size = new(308, 1), Color = new Color("354961"), MouseFilter = Control.MouseFilterEnum.Ignore });
        foreach (var label in new[] { _labels, _values })
        {
            panel.AddChild(label);
            label.Position = new(23, 66);
            label.Size = new(308, 226);
            label.AddThemeFontSizeOverride("font_size", 15);
            label.AddThemeConstantOverride("line_spacing", 8);
        }
        _labels.AddThemeColorOverride("font_color", new Color("adc2d7"));
        _labels.Text = "Frame rate\nScene / Windows\nPackage / Cached\nHandles / Requests\nTimers / Events\nPool active / Idle\nAudio players\nManaged memory";
    }
    public void Update(float delta, float realDelta)
    {
        if (!Visible || (_delay -= realDelta) > 0) return;
        _delay = 0.25f;
        if (_console?.Visible == true)
        {
            var entries = GameModule.Logger.Snapshot();
            var text = "F4    /    LOGS     →     ASSETS     →     CLOSE\n\n" +
                string.Join("\n", System.Array.ConvertAll(entries, r => $"[{r.Time:HH:mm:ss}] {r.Level}    {r.Message}"));
            if (_console.Text != text) _console.Text = text;
        }
        var pkg = GameModule.Resource.DefaultPackage;
        var pool = GameModule.ObjectPool;
        var fps = Time.GetTicksMsec() < 1000 ? "…" : $"{Engine.GetFramesPerSecond():0} FPS";
        _values.Text = $"{fps}\n{GameModule.Scene.Current}  /  {GameModule.UI.Count}\n" +
            $"v{pkg.PackageVersion}  /  {pkg.CachedCount}\n{pkg.HandleCount}  /  {pkg.PendingCount}\n" +
            $"{GameModule.Timer.Count}  /  {GameEvent.ListenerCount}\n{pool.InUseCount}  /  {pool.IdleCount}\n" +
            $"{GameModule.Audio.PlayingCount}\n{System.GC.GetTotalMemory(false) / 1048576f:0.0} MiB";
    }
    public override void Shutdown()
    {
        if (GodotObject.IsInstanceValid(_inspector)) _inspector!.QueueFree();
        if (GodotObject.IsInstanceValid(_canvas)) _canvas.QueueFree();
    }
}
