using System.Collections.Generic;
using EnemySyncRevamped.Core;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>
/// Poison, zap and gas on enemies. They hurt an enemy only in the game of the player who caused them;
/// teammates' copies just look like it.
/// </summary>
internal static class DamageEffects {
    private static readonly Dictionary<uint, DamageTag> ByName = new();

    /// <summary>Being shown for a teammate right now.</summary>
    private static bool _showing;

    /// <summary>The one that is hurting (or pretending to hurt) its enemy right now.</summary>
    private static DamageTag? _hitting;

    public static void Show(SyncedEnemy enemy, uint effect, int ticks) {
        var taker = enemy.Hm.tagDamageTaker;
        var tag = Find(effect);
        if (taker == null || tag == null) return;
        // The local player's own effect already shows, and must keep hurting.
        if (taker.TaggedDamage.ContainsKey(tag) && !enemy.ShownEffects.Contains(tag)) return;
        enemy.ShownEffects.Add(tag);
        _showing = true;
        try {
            taker.AddDamageTagToStack(tag, ticks);
        } finally {
            _showing = false;
        }
    }

    /// <summary>An effect starts (or goes on) in this game.</summary>
    public static void OnAdded(TagDamageTaker taker, DamageTag tag) {
        if (_showing || EnemyOf(taker.owner) is not { } enemy) return;
        enemy.ShownEffects.Remove(tag);
        // Without a fixed length it lasts while the enemy is inside it: its ticks are shared one by one.
        if (taker.TaggedDamage.TryGetValue(tag, out var info) && info.HitsLeft > 0) Share(enemy, tag, info.HitsLeft);
    }

    public static void BeforeHit(DamageTag tag, ITagDamageTakerOwner owner) {
        _hitting = tag;
        if (tag.TotalHitLimit > 0 || EnemyOf(owner) is not { } enemy || enemy.ShownEffects.Contains(tag)) return;
        Share(enemy, tag, 1);
    }

    public static void AfterHit() => _hitting = null;

    /// <summary>This tick only looks like damage.</summary>
    public static bool IsOnlyShown(HealthManager hm) {
        return _hitting != null && EnemyRegistry.Get(hm) is { } enemy && enemy.ShownEffects.Contains(_hitting);
    }

    private static SyncedEnemy? EnemyOf(ITagDamageTakerOwner? owner) {
        return EnemySync.Active && owner is HealthManager hm && hm != null ? EnemyRegistry.Get(hm) : null;
    }

    private static void Share(SyncedEnemy enemy, DamageTag tag, int ticks) {
        EnemySync.Client.ShareDamageEffect(enemy.Core, Fnv1a.Hash(tag.name), ticks);
    }

    private static DamageTag? Find(uint effect) {
        if (ByName.TryGetValue(effect, out var tag) && tag != null) return tag;
        foreach (var loaded in Resources.FindObjectsOfTypeAll<DamageTag>()) ByName[Fnv1a.Hash(loaded.name)] = loaded;
        return ByName.TryGetValue(effect, out tag) && tag != null ? tag : null;
    }
}
