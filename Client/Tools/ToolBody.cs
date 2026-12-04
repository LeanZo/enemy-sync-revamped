using System.Collections.Generic;
using EnemySyncRevamped.Core.Client;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>
/// The parts of a tool, taken from its prefab so both games list the same ones in the same order.
/// </summary>
internal sealed class ToolShape {
    private static readonly Dictionary<GameObject, ToolShape> Cache = new();

    public readonly List<ToolPart> Parts = new();

    /// <summary>Place and name of each part among its siblings.</summary>
    private readonly List<(int Sibling, string Name)> _places = new();

    /// <summary>The usual place and size of each part.</summary>
    private readonly List<(Vector3 Position, Vector3 Scale)> _usual = new();

    public (Vector3 Position, Vector3 Scale) Usual(int part) => _usual[part];

    public static ToolShape Of(GameObject prefab) {
        if (!Cache.TryGetValue(prefab, out var shape)) {
            Cache[prefab] = shape = new ToolShape();
            shape.Add(prefab.transform, -1, animated: false, moves: prefab == HandTools.Original);
        }
        return shape;
    }

    /// <summary>The parts of one instance, in the same order. A part it does not have is null.</summary>
    public Transform?[] Find(Transform instance) {
        var found = new Transform?[Parts.Count];
        found[0] = instance;
        for (int i = 1; i < found.Length; i++) {
            var parent = found[Parts[i].Parent];
            var (sibling, name) = _places[i];
            if (parent == null) continue;
            var child = sibling < parent.childCount ? parent.GetChild(sibling) : null;
            // The game takes some parts out for a while, which moves up the ones after them.
            found[i] = child != null && child.name == name ? child : parent.Find(name);
        }
        return found;
    }

    private void Add(Transform part, int parent, bool animated, bool moves) {
        int index = Parts.Count;
        var kind = ToolPartKind.None;
        foreach (var component in part.GetComponents<Component>()) {
            switch (component) {
                case ParticleSystem: kind |= ToolPartKind.Particles; break;
                case ParticleSystemRenderer: break;
                case Renderer: kind |= ToolPartKind.Picture; break;
                case AudioSource: kind |= ToolPartKind.Sound; break;
                case Animator: kind |= ToolPartKind.Animator; break;
                case tk2dSpriteAnimator: kind |= ToolPartKind.Clips; break;
                case tk2dSprite: kind |= ToolPartKind.Tinted; break;
            }
        }
        animated |= (kind & ToolPartKind.Animator) != 0;
        if (parent >= 0 && !animated && (kind & ToolPartKind.Particles) == 0) kind |= ToolPartKind.Turns;
        if (parent >= 0 && !animated && moves) kind |= ToolPartKind.Moves;
        Parts.Add(new ToolPart(parent, kind));
        _places.Add((part.GetSiblingIndex(), part.name));
        _usual.Add((part.localPosition, part.localScale));
        for (int i = 0; i < part.childCount; i++) {
            if (!HandTools.IsLeftOut(part.GetChild(i))) Add(part.GetChild(i), index, animated, moves);
        }
    }
}

/// <summary>Reads and changes how one tool object looks.</summary>
internal sealed class ToolBody {
    private sealed class Part {
        public Transform Transform = null!;
        public Renderer? Picture;
        public ParticleSystem? Particles;
        public AudioSource? Sound;
        public tk2dSpriteAnimator? Clips;
        public tk2dSprite? Sprite;
        public Animator? Animator;

        /// <summary>The sprite's own colour, while it is tinted.</summary>
        public Color? Untinted;
    }

    private const string Recolour = "RECOLOUR";
    private const string CanHueShift = "CAN_HUESHIFT";

    private readonly ToolShape _shape;
    private readonly Part?[] _parts;

    public ToolBody(GameObject prefab, Transform instance) {
        _shape = ToolShape.Of(prefab);
        var transforms = _shape.Find(instance);
        _parts = new Part?[transforms.Length];
        for (int i = 0; i < transforms.Length; i++) {
            var transform = transforms[i];
            if (transform == null) continue;
            var kind = _shape.Parts[i];
            _parts[i] = new Part {
                Transform = transform,
                Picture = kind.Is(ToolPartKind.Picture) ? FindPicture(transform) : null,
                Particles = kind.Is(ToolPartKind.Particles) ? transform.GetComponent<ParticleSystem>() : null,
                Sound = kind.Is(ToolPartKind.Sound) ? transform.GetComponent<AudioSource>() : null,
                Clips = kind.Is(ToolPartKind.Clips) ? transform.GetComponent<tk2dSpriteAnimator>() : null,
                Sprite = kind.Is(ToolPartKind.Tinted) ? transform.GetComponent<tk2dSprite>() : null,
                Animator = kind.Is(ToolPartKind.Animator) ? transform.GetComponent<Animator>() : null
            };
        }
    }

    private static Renderer? FindPicture(Transform part) {
        foreach (var renderer in part.GetComponents<Renderer>()) {
            if (renderer is not ParticleSystemRenderer) return renderer;
        }
        return null;
    }

    #region Reading

    /// <summary>The part with this name is shown.</summary>
    public bool IsVisible(string name) {
        foreach (var part in _parts) {
            if (part == null || part.Transform == null || part.Transform.name != name) continue;
            return part.Transform.gameObject.activeInHierarchy && part.Picture != null && part.Picture.enabled;
        }
        return false;
    }

    /// <summary>At least one part can be seen or heard.</summary>
    public bool ShowsAnything() {
        foreach (var part in _parts) {
            if (part == null || part.Transform == null || !part.Transform.gameObject.activeInHierarchy) continue;
            if (part.Picture != null && part.Picture.enabled) return true;
            if (part.Particles != null && (part.Particles.isEmitting || part.Particles.particleCount > 0)) return true;
            if (part.Sound != null && part.Sound.isPlaying) return true;
        }
        return false;
    }

    public byte[] Read() {
        var looks = new ToolPartLook[_parts.Length];
        for (int i = 0; i < looks.Length; i++) {
            var part = _parts[i];
            if (part != null && part.Transform != null) looks[i] = Read(part, i);
        }
        return ToolLook.Encode(_shape.Parts, looks);
    }

    private ToolPartLook Read(Part part, int index) {
        var kind = _shape.Parts[index];
        var look = new ToolPartLook { Active = part.Transform.gameObject.activeSelf };
        if (!look.Active) return look;
        look.Visible = part.Picture != null && part.Picture.enabled;
        look.Emitting = part.Particles != null && (part.Particles.isEmitting || !part.Particles.main.loop && part.Particles.particleCount > 0);
        look.Sounding = part.Sound != null && part.Sound.isPlaying;
        if (part.Clips != null && part.Clips.CurrentClip != null) {
            look.Clip = (ushort)(part.Clips.Library.GetClipIdByName(part.Clips.CurrentClip) + 1);
        }
        if (part.Animator != null && part.Animator.isActiveAndEnabled && part.Animator.runtimeAnimatorController != null) {
            look.AnimatorState = part.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        }
        if (part.Sprite != null) ReadTint(part.Sprite, ref look);
        if (kind.Is(ToolPartKind.Turns)) look.Turn = (byte)(Mathf.RoundToInt(part.Transform.localEulerAngles.z / 360f * 256f) & 255);
        if (kind.Is(ToolPartKind.Moves)) ReadPlace(part.Transform, _shape.Usual(index), ref look);
        return look;
    }

    private static void ReadPlace(Transform part, (Vector3 Position, Vector3 Scale) usual, ref ToolPartLook look) {
        var position = part.localPosition;
        var scale = part.localScale;
        look.Moved = Vector2.Distance(position, usual.Position) > 0.02f || Vector2.Distance(scale, usual.Scale) > 0.02f;
        if (!look.Moved) return;
        look.X = Hundredths(position.x);
        look.Y = Hundredths(position.y);
        look.ScaleX = Hundredths(scale.x);
        look.ScaleY = Hundredths(scale.y);
    }

    private static short Hundredths(float value) => (short)Mathf.Clamp(Mathf.RoundToInt(value * 100), short.MinValue, short.MaxValue);

    private static void ReadTint(tk2dSprite sprite, ref ToolPartLook look) {
        if (sprite.HasKeyword(CanHueShift)) {
            float shift = 0;
            sprite.materialFloats?.TryGetValue(PoisonTintBase.HueShiftPropId, out shift);
            look.Tint = ToolTint.HueShift;
            look.TintValue = Mathf.RoundToInt((shift + 1) * 1000);
        } else if (sprite.HasKeyword(Recolour)) {
            Color32 colour = sprite.color;
            look.Tint = ToolTint.Colour;
            look.TintValue = colour.r << 16 | colour.g << 8 | colour.b;
        }
    }

    #endregion

    #region Changing

    /// <param name="before">How it looked until now (null: just appeared).</param>
    /// <returns>How it looks now.</returns>
    public ToolPartLook[]? Show(byte[] bytes, ToolPartLook[]? before) {
        var looks = new ToolPartLook[_parts.Length];
        if (!ToolLook.TryDecode(_shape.Parts, bytes, looks)) return before;
        for (int i = 0; i < looks.Length; i++) {
            var part = _parts[i];
            if (part == null || part.Transform == null) continue;
            // What was off starts over when it comes back on.
            bool wasOn = before != null && before[i].Active;
            if (i > 0 && part.Transform.gameObject.activeSelf != looks[i].Active) part.Transform.gameObject.SetActive(looks[i].Active);
            if (looks[i].Active) Show(part, i, looks[i], wasOn ? before![i] : null);
        }
        return looks;
    }

    private void Show(Part part, int index, in ToolPartLook look, ToolPartLook? before) {
        var kind = _shape.Parts[index];
        // First its place, so what starts now starts there.
        if (kind.Is(ToolPartKind.Moves)) ShowPlace(part.Transform, _shape.Usual(index), look);
        if (part.Picture != null) part.Picture.enabled = look.Visible;
        if (part.Particles != null && look.Emitting != (before?.Emitting ?? !look.Emitting)) {
            if (look.Emitting) part.Particles.Play(false);
            else if (before == null) part.Particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            else part.Particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
        if (part.Sound != null && look.Sounding != (before?.Sounding ?? !look.Sounding)) {
            if (!look.Sounding) part.Sound.Stop();
            else if (part.Sound.clip != null && !part.Sound.isPlaying) part.Sound.Play();
        }
        if (part.Clips != null && look.Clip != 0 && look.Clip != before?.Clip) {
            var clip = part.Clips.Library.GetClipById(look.Clip - 1);
            if (clip != null) {
                part.Clips.Play(clip);
                part.Clips.PlayFromFrame(0);
            }
        }
        if (part.Animator != null && look.AnimatorState != 0 && look.AnimatorState != before?.AnimatorState) {
            part.Animator.Play(look.AnimatorState, 0, 0);
        }
        if (part.Sprite != null && (before == null || look.Tint != before.Value.Tint || look.TintValue != before.Value.TintValue)) ShowTint(part, look);
        if (kind.Is(ToolPartKind.Turns) && look.Turn != before?.Turn) {
            var angles = part.Transform.localEulerAngles;
            part.Transform.localEulerAngles = new Vector3(angles.x, angles.y, look.Turn * 360f / 256f);
        }
    }

    private static void ShowPlace(Transform part, (Vector3 Position, Vector3 Scale) usual, in ToolPartLook look) {
        part.localPosition = look.Moved ? new Vector3(look.X / 100f, look.Y / 100f, usual.Position.z) : usual.Position;
        part.localScale = look.Moved ? new Vector3(look.ScaleX / 100f, look.ScaleY / 100f, usual.Scale.z) : usual.Scale;
    }

    private static void ShowTint(Part part, in ToolPartLook look) {
        var sprite = part.Sprite!;
        if (part.Untinted is { } own) {
            sprite.DisableKeyword(CanHueShift);
            sprite.DisableKeyword(Recolour);
            sprite.color = own;
            part.Untinted = null;
        }
        if (look.Tint == ToolTint.None) return;

        part.Untinted = sprite.color;
        if (look.Tint == ToolTint.HueShift) {
            sprite.EnableKeyword(CanHueShift);
            sprite.SetFloat(PoisonTintBase.HueShiftPropId, look.TintValue / 1000f - 1);
        } else {
            sprite.EnableKeyword(Recolour);
            sprite.color = new Color32((byte)(look.TintValue >> 16), (byte)(look.TintValue >> 8), (byte)look.TintValue, 255);
        }
    }

    #endregion
}
