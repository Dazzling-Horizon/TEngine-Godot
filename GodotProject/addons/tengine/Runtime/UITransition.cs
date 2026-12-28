using Godot;
using System;

namespace TEngine;

/// <summary>One active transition per controller. Close cancels any pending animation.</summary>
public sealed class UITransition : IDisposable
{
    private Tween? _tween;
    public void Fade(Control control, float from, float to, double seconds, Action? complete = null)
    {
        Dispose();
        var color = control.Modulate;
        color.A = from;
        control.Modulate = color;
        _tween = control.CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetIgnoreTimeScale(true);
        using var property = _tween.TweenProperty(control, "modulate:a", to, seconds);
        property.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        if (complete != null)
        {
            using var callback = _tween.TweenCallback(Callable.From(complete));
        }
    }
    public void Dispose()
    {
        if (_tween != null && _tween.IsValid()) _tween.Kill();
        _tween?.Dispose();
        _tween = null;
    }
}
