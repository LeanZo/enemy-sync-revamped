using System;
using System.Linq;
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

    /// <summary>The game's room numbers, put back after one pick.</summary>
    internal sealed class Swap {
        public System.Random? Original;
    }

    /// <summary>
    /// Before something picks with the game's room numbers (<see cref="GameManager.SceneSeededRandom"/>).
    /// Returns what <see cref="EndScenePick"/> puts back (null when nothing changed).
    /// </summary>
    public static Swap? BeginScenePick(object picker, Transform? place) {
        try {
            var game = GameManager.instance;
            if (!EnemySync.Active || game == null || place == null) return null;
            var at = place.position;
            string where = EnemyRegistry.BuildKey(string.Empty, place, null, null)
                           + "@" + Mathf.RoundToInt(at.x * 10f) + "," + Mathf.RoundToInt(at.y * 10f);
            var random = EnemySync.Client.SceneLuck.For(picker, place.gameObject.scene.name, where);
            if (random == null) return null;
            var swap = new Swap { Original = game.SceneSeededRandom };
            game.SceneSeededRandom = random;
            return swap;
        } catch (Exception e) {
            Log.ErrorOnce("scene-luck", e);
            return null;
        }
    }

    public static void EndScenePick(Swap? swap) {
        if (swap == null) return;
        var game = GameManager.instance;
        if (game != null) game.SceneSeededRandom = swap.Original;
    }

    /// <summary>
    /// Before a room of the Mist links its doors (<see cref="MazeController.Activate"/>). Returns
    /// whether <see cref="End"/> must follow.
    /// </summary>
    public static bool BeginMaze(MazeController maze) {
        try {
            var data = PlayerData.instance;
            if (!EnemySync.Active || maze == null || maze.isActive || data == null) return false;
            var scene = maze.gameObject.scene;
            uint seed = MazeLuck.Seed(Luck, scene.name, maze.isCapScene, data.PreviousMazeScene, data.PreviousMazeDoor, data.PreviousMazeTargetDoor);
            if (seed == 0) return false;
            if (!maze.isCapScene && maze.entryDoors != null && maze.entryDoors.Count == 0 && TransitionPoint.TransitionPoints != null) {
                // The game takes the room's doors in the order they started: the same order in every game.
                maze.entryDoors = TransitionPoint.TransitionPoints
                    .Where(door => door != null && door.gameObject.scene == scene)
                    .OrderBy(door => door.name, StringComparer.Ordinal)
                    .ThenBy(door => door.transform.position.x)
                    .ThenBy(door => door.transform.position.y)
                    .ToList();
            }
            EnemySync.Client.Random.BeginEntry(null, seed);
            // With the Needolin the game draws one more number first (the door the silkflies show).
            if (!data.hasNeedolin) _ = UnityEngine.Random.value;
            return true;
        } catch (Exception e) {
            Log.ErrorOnce("maze-luck", e);
            return false;
        }
    }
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
