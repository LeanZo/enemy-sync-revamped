using System.Collections.Generic;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Protocol;
using GlobalSettings;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>Plays the sounds of teammates' tools.</summary>
internal static class ToolSounds {
    private const double ScanInterval = 5;

    private static readonly Dictionary<uint, AudioClip> ByName = new();
    private static readonly Dictionary<AudioClip, uint> Ids = new();
    private static double _nextScan;

    /// <summary>A teammate's sound is being played: not one of this player's.</summary>
    public static bool Playing { get; private set; }

    /// <summary>Hash of the name, which is the same in every player's game.</summary>
    public static uint IdOf(AudioClip clip) {
        if (!Ids.TryGetValue(clip, out uint id)) Ids[clip] = id = Fnv1a.Hash(clip.name);
        return id;
    }

    public static void Play(ToolSoundPacket sound) {
        var clip = Find(sound.Clip);
        var prefab = Audio.DefaultAudioSourcePrefab;
        if (clip == null || prefab == null) return;
        // The player's own tools are at a depth of zero too.
        var position = new Vector3(sound.X, sound.Y, 0);
        if (!AudioEventManager.TryPlayAudioClip(clip, prefab, position)) return;
        Playing = true;
        try {
            var source = prefab.Spawn(position);
            source.priority = AudioSourcePriority.SPAWNED_ACTOR_PRIORITY;
            source.pitch = Mathf.Clamp(sound.Pitch, -3, 3);
            source.volume = Mathf.Clamp01(sound.Volume);
            source.PlayOneShot(clip);
        } finally {
            Playing = false;
        }
    }

    private static AudioClip? Find(uint id) {
        if (ByName.TryGetValue(id, out var clip) && clip != null) return clip;
        if (Time.unscaledTimeAsDouble < _nextScan) return null;
        _nextScan = Time.unscaledTimeAsDouble + ScanInterval;
        foreach (var loaded in Resources.FindObjectsOfTypeAll<AudioClip>()) {
            if (loaded != null) ByName[Fnv1a.Hash(loaded.name)] = loaded;
        }
        return ByName.TryGetValue(id, out clip) && clip != null ? clip : null;
    }
}
