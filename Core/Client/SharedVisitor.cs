using EnemySyncRevamped.Protocol;

namespace EnemySyncRevamped.Core.Client;

/// <summary>A boss that only turns up in a room by luck, as the game sees it.</summary>
public interface IVisitor {
    /// <summary>The story allows the fight in this game.</summary>
    bool Possible { get; }

    /// <summary>He will be there on the next visit to his room.</summary>
    bool Coming { get; set; }

    /// <summary>He was there before and comes back until he is beaten.</summary>
    bool Started { get; }

    /// <summary>The local player is in his room: it is too late to change anything on this visit.</summary>
    bool InHisRoom { get; }
}

/// <summary>
/// Each game rolls on its own whether such a boss comes. When he comes in one player's game, he comes
/// in everyone's, so nobody is left out of the fight.
/// </summary>
public sealed class SharedVisitor {
    private readonly EnemySyncClient _client;
    private readonly IVisitor _visitor;

    /// <summary>He only comes because he comes in a teammate's game.</summary>
    private bool _borrowed;
    private bool _teammateHasHim;
    private bool _told;
    private ushort _sentSeq;
    private ushort _heardSeq;

    public SharedVisitor(EnemySyncClient client, IVisitor visitor) {
        _client = client;
        _visitor = visitor;
    }

    /// <summary>The connection starts or ends.</summary>
    public void Reset() {
        // If he is still coming, he stays. From now on this game decides alone.
        _borrowed = false;
        _teammateHasHim = false;
        _told = false;
        _sentSeq = 0;
        _heardSeq = 0;
    }

    /// <summary>The game rolled again (it does when the player rests, for example).</summary>
    public void OnRolled() {
        _borrowed = false;
        Update();
    }

    public void OnTeammates(VisitorPacket packet) {
        if ((short)(packet.Seq - _heardSeq) <= 0) return;
        _heardSeq = packet.Seq;
        _teammateHasHim = packet.Coming;
        Update();
    }

    public void Update() {
        if (!_client.Active) return;
        bool possible = _visitor.Possible;

        if (possible && !_visitor.InHisRoom) {
            if (_teammateHasHim && !_visitor.Coming) {
                _visitor.Coming = true;
                _borrowed = true;
            } else if (!_teammateHasHim && _borrowed && !_visitor.Started) {
                _visitor.Coming = false;
                _borrowed = false;
            }
        }

        // In his room he is really there, whoever rolled him: a teammate who follows must see him too.
        bool tell = possible && (_visitor.Started || _visitor.Coming && (!_borrowed || _visitor.InHisRoom));
        if (tell == _told) return;
        _told = tell;
        _client.Host.Send(PacketId.Visitor, new VisitorPacket { Seq = ++_sentSeq, Coming = tell });
    }
}
