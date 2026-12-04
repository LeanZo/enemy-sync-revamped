using System.Collections.Generic;
using EnemySyncRevamped.Core.Client;
using GlobalSettings;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>Notices the tools the local player's game puts into the world.</summary>
internal static class LocalTools {
    private sealed class Source : IToolSource {
        private readonly GameObject _object;
        private readonly GameObject _prefab;
        private ToolBody? _body;

        public readonly int SpawnedFrame = Time.frameCount;

        /// <summary>The game uses the same object again for the next throw.</summary>
        public bool Replaced;

        public Source(GameObject obj, GameObject prefab) {
            _object = obj;
            _prefab = prefab;
        }

        public bool ThrownBySsmp => ToolPrefabs.IsThrownBySsmp(_prefab);

        public bool IsActive => !Replaced && _object != null && _object.activeInHierarchy;

        public ToolPose Pose {
            get {
                var t = _object.transform;
                var position = t.position;
                var scale = t.lossyScale;
                return new ToolPose {
                    X = position.x, Y = position.y, Z = position.z, Rotation = t.eulerAngles.z, ScaleX = scale.x, ScaleY = scale.y
                };
            }
        }

        public byte[] Look => (_body ??= new ToolBody(_prefab, _object.transform)).Read();
    }

    private static readonly Dictionary<GameObject, Source> Active = new();
    private static readonly List<GameObject> Finished = new();

    /// <summary>The script on Hornet that uses the tools.</summary>
    private const string ToolScript = "Tool Attacks";

    /// <summary>Tools being made right now, one inside the other.</summary>
    private static int _making;

    /// <summary>The player's tools are poisoned.</summary>
    public static bool Poisoned => Gameplay.PoisonPouchTool.IsEquipped && !ToolItemManager.IsCustomToolOverride;

    public static void OnSpawned(GameObject prefab, GameObject obj) {
        if (!ToolPrefabs.IsTool(prefab) && !IsMadeByTool(prefab)) return;
        if (Active.TryGetValue(obj, out var old)) {
            // One spawn can pass through here twice.
            if (old.SpawnedFrame == Time.frameCount) return;
            old.Replaced = true;
        }
        ForgetFinished();
        var source = new Source(obj, prefab);
        Active[obj] = source;
        EnemySync.Client.Tools.Track(source, ToolPrefabs.IdOf(prefab), Poisoned);
    }

    /// <summary>Before the game makes an object. A tool's first sound plays while it is made. Returns whether <see cref="EndMaking"/> must follow.</summary>
    public static bool BeginMaking(GameObject prefab) {
        if (!ToolPrefabs.IsTool(prefab) || ToolPrefabs.IsThrownBySsmp(prefab)) return false;
        _making++;
        return true;
    }

    public static void EndMaking() => _making--;

    /// <summary>The game plays a sound. Teammates hear it too if one of this player's tools makes it.</summary>
    public static void OnSound(AudioSource source, AudioClip clip, float volume) {
        if (!EnemySync.Client.HasAudience || ToolSounds.Playing || !IsToolSound(source)) return;
        var position = source.transform.position;
        EnemySync.Client.Tools.SendSound(ToolSounds.IdOf(clip), position.x, position.y, source.pitch, source.volume * volume);
    }

    private static bool IsToolSound(AudioSource source) {
        if (_making > 0) return true;
        var fsm = FsmExecutionStack.ExecutingFsm;
        if (fsm != null && fsm.GameObject != null && fsm.Name == ToolScript && fsm.GameObject == Players.HeroObject) return true;
        if (Active.Count == 0) return false;
        return IsPartOfTool(source.transform) || fsm != null && fsm.GameObject != null && IsPartOfTool(fsm.GameObject.transform) ||
               IsWhereAToolIs(source.transform.position);
    }

    private static bool IsPartOfTool(Transform part) {
        for (var t = part; t != null; t = t.parent) {
            if (Active.TryGetValue(t.gameObject, out var tool)) return !tool.ThrownBySsmp;
        }
        return false;
    }

    /// <summary>A tool's own logic plays its sounds exactly where it is.</summary>
    private static bool IsWhereAToolIs(Vector2 position) {
        foreach (var entry in Active) {
            if (entry.Key == null || entry.Value.Replaced || entry.Value.ThrownBySsmp) continue;
            if (((Vector2)entry.Key.transform.position - position).sqrMagnitude < 0.000001f) return true;
        }
        return false;
    }

    /// <summary>What a tool leaves behind, such as a bomb's cloud.</summary>
    private static bool IsMadeByTool(GameObject prefab) {
        if (Active.Count == 0) return false;
        var fsm = FsmExecutionStack.ExecutingFsm;
        if (fsm == null || fsm.GameObject == null || !ToolPrefabs.IsPrefab(prefab) || !ToolPrefabs.HasPicture(prefab)) return false;
        for (var t = fsm.GameObject.transform; t != null; t = t.parent) {
            if (Active.ContainsKey(t.gameObject)) return true;
        }
        return false;
    }

    private static void ForgetFinished() {
        foreach (var entry in Active) {
            if (!entry.Value.IsActive) Finished.Add(entry.Key);
        }
        foreach (var obj in Finished) Active.Remove(obj);
        Finished.Clear();
    }
}
