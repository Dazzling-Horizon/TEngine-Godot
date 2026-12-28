using System;
using System.Collections.Generic;
using Godot;

namespace TEngine;

public enum AudioGroup { Effects, Music, Voice }

public sealed class AudioModule(Node owner) : Module, IUpdateModule
{
    private const string Pool = "TEngine.Audio";
    private sealed class Voice(AudioStreamPlayer player, AudioGroup group, bool loop)
    {
        public readonly AudioStreamPlayer Player = player;
        public readonly AudioGroup Group = group;
        public bool Loop = loop;
        public float Gain = 1, Start, Target = 1, Elapsed, Duration;
    }
    private readonly List<Voice> _playing = new();
    private readonly float[] _gain = { 1, 1, 1 };
    private readonly List<string> _ownBuses = new();
    public int PlayingCount => _playing.Count;
    public float Volume { get => GetVolume(AudioGroup.Effects); set => SetVolume(AudioGroup.Effects, value); }
    public float GetVolume(AudioGroup group) => _gain[(int)group];
    private static string Bus(AudioGroup group) => "TEngine." + group;
    public void SetVolume(AudioGroup group, float level)
    {
        if (!float.IsFinite(level)) throw new ArgumentOutOfRangeException(nameof(level));
        var gain = _gain[(int)group] = Math.Clamp(level, 0, 1);
        int bus = AudioServer.GetBusIndex(Bus(group));
        AudioServer.SetBusMute(bus, gain == 0);
        AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(Math.Max(gain, 0.0001f)));
    }
    public override int Priority => 10;
    public override void OnInit()
    {
        foreach (var group in Enum.GetValues<AudioGroup>())
        {
            var name = Bus(group);
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            AudioServer.AddBus();
            AudioServer.SetBusName(AudioServer.BusCount - 1, name);
            _ownBuses.Add(name);
        }
        GameModule.ObjectPool.Register(Pool, () =>
        {
            var player = new AudioStreamPlayer();
            player.Finished += () =>
            {
                var voice = _playing.Find(v => v.Player == player);
                if (voice?.Loop == true) player.Play();
                else Stop(player);
            };
            return player;
        }, 12);
        GameModule.ObjectPool.Prewarm(Pool, 2);
    }

    public AudioStreamPlayer? Play(string location) => Play(GameModule.Resource.LoadAsset<AudioStream>(location));
    public AudioStreamPlayer? PlayMusic(string location, float fadeSeconds = 0.4f) =>
        Play(GameModule.Resource.LoadAsset<AudioStream>(location), AudioGroup.Music, true, fadeSeconds);

    public AudioStreamPlayer? Play(AudioStream clip, AudioGroup group = AudioGroup.Effects, bool loop = false, float fadeSeconds = 0)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (GetVolume(group) <= 0 && !loop) return null;
        if (group == AudioGroup.Music) StopGroup(group, fadeSeconds);
        int limit = group == AudioGroup.Effects ? 8 : 2;
        if (_playing.FindAll(v => v.Group == group).Count >= limit) Stop(_playing.Find(v => v.Group == group)!.Player);
        var player = (AudioStreamPlayer)GameModule.ObjectPool.Spawn(Pool, owner);
        player.Stream = clip;
        player.Bus = Bus(group);
        player.PitchScale = 1;
        player.StreamPaused = false;
        var voice = new Voice(player, group, loop) { Duration = fadeSeconds, Gain = fadeSeconds > 0 ? 0 : 1 };
        player.VolumeLinear = voice.Gain;
        _playing.Add(voice);
        player.Play();
        return player;
    }
    public void StopGroup(AudioGroup group, float fadeSeconds = 0)
    {
        for (int i = _playing.Count - 1; i >= 0; i--)
        {
            var v = _playing[i];
            if (v.Group != group) continue;
            if (fadeSeconds <= 0) { Stop(v.Player); continue; }
            v.Start = v.Gain;
            v.Duration = fadeSeconds;
            v.Elapsed = v.Target = 0;
            v.Loop = false;
        }
    }
    public void Update(float delta, float realDelta)
    {
        for (int i = _playing.Count - 1; i >= 0; --i)
        {
            var v = _playing[i];
            if (v.Duration <= 0) continue;
            v.Elapsed += realDelta;
            v.Player.VolumeLinear = v.Gain = Mathf.Lerp(v.Start, v.Target, Math.Min(v.Elapsed / v.Duration, 1));
            if (v.Elapsed < v.Duration) continue;
            v.Duration = 0;
            if (v.Target == 0) Stop(v.Player);
        }
    }
    public void Stop(AudioStreamPlayer player)
    {
        int index = _playing.FindIndex(v => v.Player == player);
        if (index < 0) return;
        _playing.RemoveAt(index);
        player.Stop();
        player.Stream = null;
        GameModule.ObjectPool.Unspawn(player);
    }
    public void StopAll()
    {
        while (_playing.Count > 0) Stop(_playing[^1].Player);
    }
    public override void Shutdown()
    {
        StopAll();
        foreach (var name in _ownBuses)
            if (AudioServer.GetBusIndex(name) is int index && index > 0) AudioServer.RemoveBus(index);
    }
}
