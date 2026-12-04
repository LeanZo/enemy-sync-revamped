namespace EnemySyncRevamped.Core.Client;

/// <summary>
/// Some rooms pick their enemies by luck. All players get the same number from the server, so their
/// games pick the same ones.
/// </summary>
public sealed class SharedLuck {
    private uint _number;

    /// <summary>The players' games agree on their luck.</summary>
    public bool Active => _number != 0;

    /// <param name="number">From the server. 0: every game has its own luck.</param>
    public void Set(uint number) => _number = number;

    /// <summary>A seed for one lucky pick, the same on every game. Never 0.</summary>
    /// <param name="what">What is picked, named the same on every game.</param>
    /// <param name="turn">How many picks it made before.</param>
    public uint Seed(string what, int turn = 0) {
        uint seed = Mix(Fnv1a.Hash(what) ^ Mix(_number) ^ Mix((uint)turn + 0x9E3779B9u));
        return seed == 0 ? 1 : seed;
    }

    /// <summary>A number from <paramref name="min"/> up to and including <paramref name="max"/>.</summary>
    public int Pick(string what, int min, int max) => min + (int)(Seed(what) % (uint)(max - min + 1));

    /// <summary>Spreads a small difference over all bits.</summary>
    private static uint Mix(uint x) {
        unchecked {
            x ^= x >> 16;
            x *= 0x85EBCA6Bu;
            x ^= x >> 13;
            x *= 0xC2B2AE35u;
            return x ^ (x >> 16);
        }
    }
}
