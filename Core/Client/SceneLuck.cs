using System.Runtime.CompilerServices;

namespace EnemySyncRevamped.Core.Client;

/// <summary>
/// The game picks some room layouts (which cages, pillars, traps and spawn points a room shows) with
/// one sequence of random numbers per room. Each pick takes the next numbers, so the order things
/// start in, or one extra pick in one game, changes every later pick. Here every picker gets its own
/// numbers from the shared luck: its room, its place in the room and how many picks it made before.
/// </summary>
public sealed class SceneLuck {
    private sealed class Count {
        public int Value;
    }

    private readonly SharedLuck _luck;
    private readonly ConditionalWeakTable<object, Count> _picks = new();

    public SceneLuck(SharedLuck luck) {
        _luck = luck;
    }

    /// <summary>Random numbers for the next pick of <paramref name="picker"/>. Null: every game has its own luck.</summary>
    /// <param name="picker">The object that picks (counts its picks).</param>
    /// <param name="room">Its room.</param>
    /// <param name="place">Where it is in the room, named the same in every game.</param>
    public System.Random? For(object picker, string room, string place) {
        if (!_luck.Active || string.IsNullOrEmpty(room)) return null;
        int turn = _picks.GetOrCreateValue(picker).Value++;
        return new System.Random(unchecked((int)_luck.Seed("room/" + room + "/" + place, turn)));
    }
}

/// <summary>
/// The Mist: each time a maze room loads, the game links its doors to other rooms by luck. Players
/// who come in the same way get the same links, so they can walk the maze together.
/// </summary>
public static class MazeLuck {
    /// <summary>A seed for the door links of a maze room. 0: every game has its own luck.</summary>
    /// <param name="startRoom">The room at the start or end of the maze: the way in does not matter there.</param>
    /// <param name="cameFrom">The room the player came from.</param>
    /// <param name="leftBy">The door they left that room by.</param>
    /// <param name="enteredBy">The door they came into this room by.</param>
    public static uint Seed(SharedLuck luck, string room, bool startRoom, string? cameFrom, string? leftBy, string? enteredBy) {
        if (!luck.Active || string.IsNullOrEmpty(room)) return 0;
        return luck.Seed(startRoom ? "maze/" + room : "maze/" + room + "/" + cameFrom + "/" + leftBy + "/" + enteredBy);
    }
}
