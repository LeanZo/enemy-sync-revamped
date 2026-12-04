using System;
using System.Runtime.CompilerServices;
using EnemySyncRevamped.Core.Client;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>Where the game picks a room's enemies by luck, and how all players get the same ones.</summary>
internal static class RoomLuck {
    private sealed class Count {
        public int Value;
    }

    /// <summary>How often each script has picked (a script that did not like its pick tries again).</summary>
    private static readonly ConditionalWeakTable<Fsm, Count> Picks = new();

    private static SharedLuck Luck => EnemySync.Client.Luck;

    /// <summary>The enemy groups the game picks while the player rests, for the next visit to their rooms.</summary>
    public static void PickGroups() {
        var data = PlayerData.instance;
        if (!EnemySync.Active || !Luck.Active || data == null) return;
        data.pilgrimGroupBonegrave = Luck.Pick(nameof(data.pilgrimGroupBonegrave), 1, 3);
        data.enemyGroupAnt04 = Luck.Pick(nameof(data.enemyGroupAnt04), 1, 3);
        data.mapperFightGroup = Luck.Pick(nameof(data.mapperFightGroup), 1, 2);
        // As likely as in the game.
        int crows = Luck.Pick(nameof(data.halfwayCrowEnemyGroup), 1, 99);
        data.halfwayCrowEnemyGroup = crows <= 60 ? 2 : crows <= 90 ? 1 : 3;
    }

    /// <summary>The game's random numbers for the things it scatters around a room.</summary>
    public static System.Random? ForScene(string? scene) {
        if (!EnemySync.Active || !Luck.Active || string.IsNullOrEmpty(scene)) return null;
        return new System.Random(unchecked((int)Luck.Seed(scene!)));
    }

    /// <summary>Before something picks one of its children. Returns whether <see cref="End"/> must follow.</summary>
    public static bool Begin(Transform parent, Fsm? fsm) {
        try {
            if (!EnemySync.Active || !Luck.Active || EnemySync.Client.Random.InSeededState) return false;
            // Only what decides about enemies. The rest is decoration and loot.
            if (parent.GetComponentInChildren<HealthManager>(true) == null || parent.GetComponentInParent<HealthManager>(true) != null) return false;
            string what = EnemyRegistry.BuildKey(parent.gameObject.scene.name, parent, null, null);
            int turn = fsm == null ? 0 : Picks.GetOrCreateValue(fsm).Value++;
            EnemySync.Client.Random.BeginEntry(null, Luck.Seed(what, turn));
            return true;
        } catch (Exception e) {
            Log.ErrorOnce("room-luck", e);
            return false;
        }
    }

    public static void End() => EnemySync.Client.Random.EndEntry();
}

/// <summary>
/// The Skull Tyrant's attack on Bone Bottom. After the first fight, the game decides by luck
/// (30%, each time the player rests) whether he is there on the next visit.
/// </summary>
internal sealed class SkullTyrant : IVisitor {
    private const string Room = "Bonetown";
    private const string EndsIt = "Soul Snare";

    public bool Possible {
        get {
            var data = PlayerData.instance;
            if (data == null || !data.skullKingDefeated || data.skullKingKilled || data.blackThreadWorld) return false;
            if (data.skullKingInvaded) return true;
            var quest = QuestManager.GetQuest(EndsIt);
            return quest == null || !quest.IsAccepted;
        }
    }

    public bool Coming {
        get {
            var data = PlayerData.instance;
            return data != null && (data.skullKingWillInvade || data.skullKingInvaded);
        }
        set {
            var data = PlayerData.instance;
            if (data == null) return;
            data.skullKingWillInvade = value;
            Log.Info(value ? "The Skull Tyrant comes in a teammate's game, so he comes here too" : "The Skull Tyrant no longer comes");
        }
    }

    public bool Started => PlayerData.instance is { skullKingInvaded: true };

    public bool InHisRoom {
        get {
            var game = GameManager.instance;
            if (game == null) return false;
            string room = game.IsInSceneTransition && !string.IsNullOrEmpty(game.nextSceneName) ? game.nextSceneName : game.GetSceneNameString();
            return string.Equals(room, Room, StringComparison.OrdinalIgnoreCase);
        }
    }
}
