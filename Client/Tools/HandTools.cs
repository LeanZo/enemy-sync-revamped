using EnemySyncRevamped.Core;
using EnemySyncRevamped.Core.Client;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>
/// Tools that stay in Hornet's hands (a drill, a syringe, a gun). Their pictures and sounds are all
/// below one part of Hornet, which is treated like one tool that appears while any of them is used.
/// </summary>
internal static class HandTools {
    private const string EffectsName = "Tool Effects";

    /// <summary>Hornet using the tool. The game shows it instead of her usual picture.</summary>
    public const string HornetName = "Tool Hornet";

    public static readonly uint Id = Fnv1a.Hash("Hornet's hands");

    /// <summary>One use of such a tool. Over once nothing of it can be seen or heard any more.</summary>
    private sealed class Use : IToolSource {
        private readonly ToolBody _body;
        private bool _over;

        public Use(ToolBody body) {
            _body = body;
        }

        public bool IsActive => !_over && !(_over = !_body.ShowsAnything());

        /// <summary>It is always where its player is.</summary>
        public ToolPose Pose => default;

        public byte[] Look => _body.Read();

        public void End() => _over = true;
    }

    private static Transform? _effects;
    private static ToolBody? _body;
    private static Use? _use;

    /// <summary>The untouched original of Hornet's tool effects, the same in every player's game.</summary>
    public static GameObject? Original {
        get {
            var game = GameManager.instance;
            if (game == null || !game.heroPrefabHandle.IsValid() || !game.heroPrefabHandle.IsDone) return null;
            var hornet = game.heroPrefabHandle.Result;
            var effects = hornet != null ? hornet.transform.Find(EffectsName) : null;
            return effects != null ? effects.gameObject : null;
        }
    }

    /// <summary>Every frame: notices when the local player uses one.</summary>
    public static void Update() {
        var hero = Players.HeroObject;
        if (hero == null || !EnemySync.Active || !EnemySync.Client.HasAudience) {
            _use?.End();
            _use = null;
            return;
        }
        if (_body == null || _effects == null || _effects.parent != hero.transform) {
            _body = null;
            _effects = hero.transform.Find(EffectsName);
            var original = Original;
            if (_effects != null && original != null) _body = new ToolBody(original, _effects);
        }
        if (_body == null || _use is { IsActive: true } || !_body.ShowsAnything()) return;
        _use = new Use(_body);
        EnemySync.Client.Tools.Track(_use, Id, LocalTools.Poisoned);
    }

    /// <summary>Shown by SSMP, or always there.</summary>
    public static bool IsLeftOut(Transform part) {
        if (part.parent == null || !part.parent.name.StartsWith(EffectsName, System.StringComparison.Ordinal)) return false;
        return part.name == "Bell Bind" || part.name == "Craft Silk";
    }
}
