using System;
using System.Collections.Generic;
using EnemySyncRevamped.Core.Client;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EnemySyncRevamped.Client;

/// <summary>
/// A teammate's tool on this screen: only its pictures, particles and sounds. Without hitboxes and
/// the tool's own logic, it cannot hit enemies, levers or the hero.
/// </summary>
internal sealed class ToolCopy : IToolCopy {
    private const int MostSpare = 8;

    private static readonly Dictionary<GameObject, Stack<ToolCopy>> Spare = new();
    private static Transform? _storage;

    private readonly GameObject _prefab;
    private readonly GameObject _object;
    private readonly ToolBody _body;
    private ToolPartLook[]? _look;

    /// <summary>The teammate who holds it, if it stays in their hands.</summary>
    private HandHolder? _holder;

    public static ToolCopy? Create(ushort player, uint prefabId, bool poisoned) {
        var prefab = ToolPrefabs.Find(prefabId);
        if (prefab != null && ToolPrefabs.IsThrownBySsmp(prefab)) return null;
        if (prefab == null) {
            Log.Verbose($"A teammate's tool ({prefabId:X8}) is not known here and cannot be shown");
            return null;
        }
        var copy = TakeSpare(prefab) ?? new ToolCopy(prefab);
        copy._holder = prefabId == HandTools.Id ? new HandHolder(player, prefab.transform) : null;
        foreach (var tint in copy._object.GetComponentsInChildren<PoisonTintBase>(true)) {
            tint.isStateOverridden = true;
            tint.isPoisonOverride = poisoned;
        }
        return copy;
    }

    private ToolCopy(GameObject prefab) {
        _prefab = prefab;
        // Nothing in it may start before the parts that do things are gone.
        var nursery = new GameObject("Enemy Sync Tool");
        nursery.SetActive(false);
        nursery.transform.SetParent(Holder, false);
        _object = Object.Instantiate(prefab, nursery.transform, false);
        _object.SetActive(false);
        Strip(_object);
        foreach (Transform part in _object.transform) {
            if (HandTools.IsLeftOut(part)) part.gameObject.SetActive(false);
        }
        _object.transform.SetParent(Holder, false);
        Object.Destroy(nursery);
        _body = new ToolBody(prefab, _object.transform);
    }

    private static Transform Holder {
        get {
            if (_storage == null) {
                var holder = new GameObject("Enemy Sync Tools");
                Object.DontDestroyOnLoad(holder);
                _storage = holder.transform;
            }
            return _storage;
        }
    }

    private static ToolCopy? TakeSpare(GameObject prefab) {
        if (!Spare.TryGetValue(prefab, out var spare)) return null;
        while (spare.Count > 0) {
            var copy = spare.Pop();
            if (copy._object != null) return copy;
        }
        return null;
    }

    public void Move(in ToolPose pose) {
        if (_object == null) return;
        var t = _object.transform;
        if (_holder != null) {
            _holder.Carry(t);
            return;
        }
        t.localPosition = new Vector3(pose.X, pose.Y, pose.Z);
        t.localEulerAngles = new Vector3(0, 0, pose.Rotation);
        t.localScale = new Vector3(pose.ScaleX, pose.ScaleY, 1);
    }

    public void SetLook(byte[] look) {
        if (_object == null) return;
        if (!_object.activeSelf) {
            _object.SetActive(true);
            // No streak from where it was used before.
            foreach (var trail in _object.GetComponentsInChildren<TrailRenderer>(true)) trail.Clear();
        }
        _look = _body.Show(look, _look);
        if (_holder != null) _holder.Replaced = _body.IsVisible(HandTools.HornetName);
    }

    public void Remove() {
        _holder?.LetGo();
        _holder = null;
        if (_object == null) return;
        _object.SetActive(false);
        _look = null;
        if (!Spare.TryGetValue(_prefab, out var spare)) Spare[_prefab] = spare = new Stack<ToolCopy>();
        if (spare.Count < MostSpare) spare.Push(this);
        else Object.Destroy(_object);
    }

    #region Making it harmless

    private static void Strip(GameObject copy) {
        foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.fireEvents = false;
        foreach (var animator in copy.GetComponentsInChildren<tk2dSpriteAnimator>(true)) {
            animator.playAutomatically = false;
            animator.playAutomaticallyOnEnable = false;
        }

        var remove = new List<Component>();
        foreach (var component in copy.GetComponentsInChildren<Component>(true)) {
            if (component != null && !IsOnlyLook(component)) remove.Add(component);
        }
        // A component another one depends on can only go after that one.
        while (remove.Count > 0) {
            int left = remove.Count;
            for (int i = remove.Count - 1; i >= 0; i--) {
                if (IsNeeded(remove[i], remove)) continue;
                var component = remove[i];
                remove.RemoveAt(i);
                Object.DestroyImmediate(component);
            }
            if (remove.Count == left) break;
        }
        // Two that depend on each other (the game has none today): at least keep them from running.
        foreach (var component in remove) {
            if (component is Behaviour behaviour) behaviour.enabled = false;
        }
    }

    /// <summary>It can be seen or heard, and does nothing else.</summary>
    private static bool IsOnlyLook(Component component) {
        return component is Transform or Renderer or MeshFilter or ParticleSystem or AudioSource or Animator or
                   tk2dBaseSprite or tk2dSpriteAnimator or PoisonTintSpriteRenderer or UnityEngine.Rendering.SortingGroup ||
               component.GetType().Namespace == "TeamCherry.NestedFadeGroup";
    }

    private static bool IsNeeded(Component component, List<Component> others) {
        var type = component.GetType();
        foreach (var other in others) {
            if (ReferenceEquals(other, component) || other == null || other.gameObject != component.gameObject) continue;
            foreach (RequireComponent needs in Attribute.GetCustomAttributes(other.GetType(), typeof(RequireComponent), true)) {
                if (Matches(needs.m_Type0) || Matches(needs.m_Type1) || Matches(needs.m_Type2)) return true;
            }
        }
        return false;

        bool Matches(Type? needed) => needed != null && needed.IsAssignableFrom(type);
    }

    #endregion
}
