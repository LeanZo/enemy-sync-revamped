using System.Collections.Generic;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Protocol;
using TMPro;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>
/// Bosses chase the players in turn. A boss's game only knows its own hero, in every check it makes,
/// so a boss chases whoever runs it; now and then the owner hands it to the nearest other player
/// (see <see cref="EnemySyncClient.UpdateBossTurn"/>). Everyone shows the chased player's name in red.
/// </summary>
internal static class BossTargeting {
    private static readonly List<ushort> Candidates = new();

    private static ushort _taggedPlayer = ProtocolInfo.NoPlayer;
    private static TextMeshPro? _taggedText;
    private static Color _taggedOriginalColor;
    private static float _nextTagUpdate;

    /// <summary>Another player must be this close to the boss to take it over (the server hands it over up to 30).</summary>
    private const float TakeOverDistance = 28f;

    public static void UpdateOwner(SyncedEnemy root) {
        var core = root.Core;
        if (core == null) return;
        int othersNear = 0;
        if (core.IsLarge && EnemySync.Settings.BossTargetRotation && root.gameObject.activeInHierarchy) {
            Players.FightCandidates(Candidates);
            var at = root.transform.position;
            foreach (ushort id in Candidates) {
                if (id == Players.LocalId) continue;
                var player = Players.GetPlayerObject(id);
                if (player != null && Vector2.Distance(player.transform.position, at) < TakeOverDistance) othersNear++;
            }
        }
        EnemySync.Client.UpdateBossTurn(core, othersNear, HeroFree());
    }

    /// <summary>Not held, stunned or in a cutscene.</summary>
    private static bool HeroFree() {
        var hero = Players.Hero;
        return hero != null && hero.acceptingInput && !hero.controlReqlinquished && Players.LocalHeroCanFight;
    }

    /// <summary>This client stopped running the boss: its turn is over.</summary>
    public static void Restore(SyncedEnemy root) {
        if (root.Core == null) return;
        root.Core.TargetId = ProtocolInfo.NoPlayer;
        root.Core.TurnEndsAt = 0;
    }

    /// <summary>Shows the name of whoever the boss in this room is chasing in red.</summary>
    public static void UpdateNametags() {
        if (!EnemySync.Active) return;
        float now = Time.unscaledTime;
        if (now < _nextTagUpdate) return;
        _nextTagUpdate = now + 0.25f;

        ushort target = ProtocolInfo.NoPlayer;
        foreach (var root in EnemySync.Client.Roots) {
            if (!root.IsLarge || root.IsDeadNet || !root.Body.IsActive) continue;
            ushort id = root.EffectiveRole == GroupRole.Owner ? root.TargetId
                : root.EffectiveRole == GroupRole.Puppet ? root.RemoteTargetId
                : ProtocolInfo.NoPlayer;
            if (id != ProtocolInfo.NoPlayer) {
                target = id;
                break;
            }
        }

        if (target == _taggedPlayer && (target == ProtocolInfo.NoPlayer || _taggedText != null)) return;
        ClearTag();
        if (target == ProtocolInfo.NoPlayer) return;

        var text = FindNameTag(target);
        if (text == null) return;
        _taggedPlayer = target;
        _taggedText = text;
        _taggedOriginalColor = text.color;
        text.color = Color.red;
    }

    private static TextMeshPro? FindNameTag(ushort playerId) {
        GameObject? owner = playerId == Players.LocalId ? Players.HeroObject : Players.GetRemote(playerId)?.PlayerContainer;
        if (owner == null) return null;
        foreach (var text in owner.GetComponentsInChildren<TextMeshPro>(true)) {
            if (text != null && text.gameObject.name == "Username") return text;
        }
        return null;
    }

    private static void ClearTag() {
        if (_taggedText != null && _taggedText.color == Color.red) _taggedText.color = _taggedOriginalColor;
        _taggedText = null;
        _taggedPlayer = ProtocolInfo.NoPlayer;
    }

    public static void Reset() {
        ClearTag();
    }
}
