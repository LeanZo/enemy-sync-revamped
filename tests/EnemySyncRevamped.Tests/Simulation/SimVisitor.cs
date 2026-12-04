using System.Collections.Generic;
using EnemySyncRevamped.Core.Client;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// The Skull Tyrant's attack on Bone Bottom, with the game's own rules: after the first fight, each
/// rest away from there rolls (30%) whether he is there on the next visit. Once he was there he stays
/// until he is beaten.
/// </summary>
public sealed class SimVisitor : IVisitor {
    public const string HisRoom = "Bonetown";

    private readonly SimClient _client;

    public bool FirstFightWon = true;
    public bool WillInvade;
    public bool Invaded;
    public bool Killed;

    /// <summary>Whether he was there, for each visit to his room.</summary>
    public readonly List<bool> Visits = new();

    public SimVisitor(SimClient client) {
        _client = client;
    }

    public bool Possible => FirstFightWon && !Killed;
    public bool Coming { get => WillInvade || Invaded; set => WillInvade = value; }
    public bool Started => Invaded;
    public bool InHisRoom => _client.Room?.Name == HisRoom;

    /// <summary>The game's TimePasses.</summary>
    public void Rest(bool? lucky = null) {
        WillInvade = FirstFightWon && !InHisRoom && (lucky ?? _client.Random.Next(1, 100) <= 30);
        _client.Sync.Visitor.OnRolled();
    }

    public void OnRoomLoaded(string room) {
        if (room == HisRoom) Visits.Add(!Killed && (WillInvade || Invaded));
    }

    /// <summary>He starts to wreck the place.</summary>
    public void StartFight() => Invaded = true;

    public void Beat() {
        Killed = true;
        WillInvade = Invaded = false;
    }
}
