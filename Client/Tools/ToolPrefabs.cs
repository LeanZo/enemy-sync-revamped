using System.Collections.Generic;
using EnemySyncRevamped.Core;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>The game objects that tools are made from.</summary>
internal static class ToolPrefabs {
    private const double ScanInterval = 5;

    /// <summary>Not attacks of a tool in the player's hands, and already shown by SSMP.</summary>
    private static readonly HashSet<string> ShownBySsmp = new() { "Brolly Spike", "Bell Bind" };

    /// <summary>SSMP throws these itself when players can hurt each other.</summary>
    private static readonly HashSet<string> ThrownBySsmp = new() { "Tool Pin", "Tool TriPin", "Fisherpin", "Tool Tack" };

    private static readonly Dictionary<int, bool> IsToolCache = new();
    private static readonly Dictionary<uint, GameObject> ByName = new();
    private static double _nextScan;

    /// <summary>Hash of the name, which is the same in every player's game.</summary>
    public static uint IdOf(GameObject prefab) => Fnv1a.Hash(prefab.name);

    /// <summary>A thrown or placed tool, or one of its attacks.</summary>
    public static bool IsTool(GameObject prefab) {
        int id = prefab.GetInstanceID();
        if (!IsToolCache.TryGetValue(id, out bool isTool)) IsToolCache[id] = isTool = IsPrefab(prefab) && LooksLikeTool(prefab);
        return isTool;
    }

    /// <summary>An original from the game's files, not a copy that exists in the world.</summary>
    public static bool IsPrefab(GameObject obj) => !obj.scene.IsValid();

    public static bool HasPicture(GameObject prefab) => prefab.GetComponentInChildren<Renderer>(true) != null;

    public static bool IsThrownBySsmp(GameObject prefab) => Players.CanHurtEachOther && ThrownBySsmp.Contains(prefab.name);

    public static GameObject? Find(uint id) {
        if (id == HandTools.Id) return HandTools.Original;
        if (ByName.TryGetValue(id, out var prefab) && prefab != null) return prefab;
        if (Time.unscaledTimeAsDouble < _nextScan) return null;
        _nextScan = Time.unscaledTimeAsDouble + ScanInterval;
        Scan();
        return ByName.TryGetValue(id, out prefab) && prefab != null ? prefab : null;
    }

    private static bool LooksLikeTool(GameObject prefab) {
        foreach (var damager in prefab.GetComponentsInChildren<DamageEnemies>(true)) {
            var tool = damager.representingTool;
            if (tool != null && tool.Type != ToolItemType.Skill && !ShownBySsmp.Contains(tool.name)) return true;
        }
        if (prefab.GetComponent<FlintUseEffects>() != null) return true;
        foreach (var tool in ToolItemManager.GetAllTools()) {
            if (tool != null && tool.Usage.ThrowPrefab == prefab) return true;
        }
        return false;
    }

    private static void Scan() {
        foreach (var part in Resources.FindObjectsOfTypeAll<AutoRecycleSelf>()) Add(part);
        foreach (var part in Resources.FindObjectsOfTypeAll<DamageEnemies>()) Add(part);
        foreach (var tool in ToolItemManager.GetAllTools()) {
            var prefab = tool != null ? tool.Usage.ThrowPrefab : null;
            if (prefab != null) ByName[IdOf(prefab)] = prefab;
        }
    }

    private static void Add(Component part) {
        if (part == null || !IsPrefab(part.gameObject)) return;
        var prefab = part.transform.root.gameObject;
        ByName[IdOf(prefab)] = prefab;
    }
}
