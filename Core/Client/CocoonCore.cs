using System;
using EnemySyncRevamped.Protocol;

namespace EnemySyncRevamped.Core.Client;

/// <summary>The local hero, as the cocoon logic sees it.</summary>
public interface IHeroBody {
    bool Exists { get; }
    bool Dead { get; }
    bool OnGround { get; }

    /// <summary>Standing on normal ground (not in a hazard, respawning or changing rooms).</summary>
    bool OnSafeGround { get; }

    /// <summary>The game would ignore damage right now (invulnerability frames, parry, no-damage mode).</summary>
    bool Protected { get; }

    /// <summary>
    /// The Fractured Mask is equipped and whole: the game itself saves the hero from the next lethal
    /// hit (it breaks and leaves 1 health). Only a bench or a real death repairs it.
    /// </summary>
    bool MaskWillSave { get; }

    int Health { get; }
    int BlueHealth { get; }
    int MaxHealth { get; }
    bool AcceptingInput { get; }
    float X { get; }
    float Y { get; }

    void RelinquishControl();
    void RegainControl();

    /// <summary>The game's own heal (updates the health display).</summary>
    void AddHealth(int amount);

    /// <summary>The game's own health loss (updates the health display).</summary>
    void TakeHealth(int amount);

    void Teleport(float x, float y);

    /// <summary>Physics off (true) or back on (false).</summary>
    void SetFrozen(bool frozen);

    /// <summary>Keeps a frozen hero exactly here (called every late update).</summary>
    void HoldAt(float x, float y);

    void SetSpriteHidden(bool hidden);
    void ShowCocoon();
    void RemoveCocoon(bool burst);
    void CocoonStruck(float direction, float healthFraction);
    void PlayStrikeFeedback(float direction);
    void PlayBreakFeedback();

    /// <summary>Normal death through the game's damage code.</summary>
    void Kill();

    /// <summary>Starts the death sequence directly (when the normal death did not happen).</summary>
    void ForceDeath();

    bool TryGetHazardRespawn(out float x, out float y);

    /// <summary>An enemy is holding the hero (a grab hides it and turns off its gravity): let go.</summary>
    void ReleaseGrab();

    /// <summary>After a revive: the hero is shown, animated and falls again, whatever happened while it was down.</summary>
    void RestoreBody();

    /// <summary>
    /// The game is doing something of its own with the hero, and must finish it: washing it back
    /// from a deadly current, returning it from a hazard, or a boss's scene with the hero in it.
    /// Moving or freezing the hero now would leave the screen black or the scene stuck.
    /// </summary>
    bool InGameScene { get; }

    /// <summary>Whatever took the camera when the hero went down (some hazards and grabs do): it follows the hero again.</summary>
    void FreeCamera();

    /// <summary>
    /// The hazard's hit was cancelled, so the game will never announce the hero's return from it:
    /// hazards that wait for that start working again.
    /// </summary>
    void EndHazard();

    /// <summary>What builds up on the hero until it hurts (cold, salt water) goes back to zero.</summary>
    void ClearExposure();
}

public interface ICocoonHost {
    double Now { get; }
    bool Active { get; }
    SyncSettings Settings { get; }

    /// <summary>Teammates in the room who are standing (not downed or dead).</summary>
    int OtherStandingPlayers { get; }

    float GiveUpHoldSeconds { get; }
    bool GiveUpPressed { get; }
    void SendStatus(CocoonStatus status, ushort hp, ushort maxHp, uint seq);
    void ReleaseAllOwnedEnemies();
    void Log(string message);
}

/// <summary>
/// The local player's downed state.
///
/// A lethal hit is cancelled before any health is lost (so the health display always shows the
/// real health), the hero is frozen in a cocoon, and teammates strike the cocoon to revive.
/// On revive, health is set with the game's own heal/damage functions so the display and the
/// low-health effect match. If nobody is left standing, or the player holds the give-up key,
/// the hero dies normally.
/// </summary>
public sealed class CocoonCore {
    private enum Phase {
        None,
        Pending,
        Settling,
        Locked
    }

    public const float SettleTimeout = 1.5f;
    public const float ReviveInvulnerability = 2f;
    public const float KillFallbackDelay = 0.75f;
    public const float KillGiveUpDelay = 6f;

    /// <summary>The longest wait for the game to finish its own scene with the hero (they take under 4 seconds).</summary>
    public const float GameSceneLimit = 8f;

    private readonly ICocoonHost _host;
    private readonly IHeroBody _hero;
    private readonly CocoonHealth _health = new();
    private readonly TeamWipeDetector _teamWipe = new(1f);
    private HoldTimer _giveUp = new(1.5f);

    private Phase _phase = Phase.None;
    private double _settleStart;
    private float _lockX, _lockY;
    private float _safeX, _safeY;
    private bool _hasSafeGround;
    private bool _allowRegainControl;
    private double _reviveInvulnerableUntil = -100;
    private bool _killInProgress;
    private double _killStartedAt;
    private bool _killFallbackUsed;
    private bool _deathReported;
    private bool _enterInHazard;
    private bool _hazardToEnd;
    private double _gameSceneSince = -1;
    private bool _spriteHidden;

    public CocoonCore(ICocoonHost host, IHeroBody hero) {
        _host = host;
        _hero = hero;
    }

    public bool IsDown => _phase != Phase.None;
    public bool IsCocooned => _phase == Phase.Settling || _phase == Phase.Locked;
    public bool IsLocked => _phase == Phase.Locked;
    public bool KillInProgress => _killInProgress;
    public int CurrentHp => _health.Current;
    public int MaxHp => _health.Max;
    public float GiveUpProgress => _giveUp.Progress;

    /// <summary>The game's RegainControl is refused while cocooned, except for our own revive.</summary>
    public bool BlocksRegainControl => IsCocooned && !_allowRegainControl;

    /// <summary>A lethal hit now would down the player instead of killing them (or they are down already).</summary>
    public bool CatchesDeath {
        get {
            if (!_host.Active || _killInProgress || !_hero.Exists || _hero.Dead) return false;
            return IsDown || (!_hero.MaskWillSave && CocoonRules.ShouldCocoon(_host.Settings.CocoonEnabled, _host.OtherStandingPlayers));
        }
    }

    #region Hooks

    /// <summary>The game is about to take health from the hero. True = cancel it.</summary>
    public bool InterceptHealthLoss(int amount) {
        if (!_host.Active || _killInProgress) return false;
        if (IsDown) return true;
        if (!_hero.Exists || _hero.Dead) return false;
        // The game's own save: the mask breaks and the hero keeps 1 health.
        if (_hero.MaskWillSave) return false;
        if (!CocoonRules.IsLethal(_hero.Health, _hero.BlueHealth, amount)) return false;
        if (!CocoonRules.ShouldCocoon(_host.Settings.CocoonEnabled, _host.OtherStandingPlayers)) return false;

        // Entered at the end of the frame, after the game finishes processing this hit.
        _phase = Phase.Pending;
        _enterInHazard = false;
        return true;
    }

    /// <summary>The hero is about to be damaged. True = ignore the damage completely.</summary>
    public bool BlockHeroDamage(bool terrainHazard, int damageAmount) {
        if (!_host.Active || _killInProgress) return false;
        if (_phase == Phase.Pending) {
            // The hit that downed the hero came first (a hazard that bites, then drags the hero in).
            if (terrainHazard) _enterInHazard = true;
            return true;
        }
        if (IsCocooned) {
            // Unless the game is already bringing the hero back itself.
            if (terrainHazard && !GameHasHero()) MoveToSafety();
            return true;
        }
        if (_host.Now < _reviveInvulnerableUntil && !terrainHazard) return true;

        // Catch a lethal hit before the game processes it at all (in case it decides death before
        // taking health). Health loss is still guarded too, for damage changed by the game on the way.
        if (!_hero.Exists || _hero.Dead) return false;
        // Respect the game's own protection: a hit the game would ignore must not down the player.
        if (_hero.Protected) return false;
        if (_hero.MaskWillSave) return false;
        if (!CocoonRules.IsLethal(_hero.Health, _hero.BlueHealth, damageAmount)) return false;
        if (!CocoonRules.ShouldCocoon(_host.Settings.CocoonEnabled, _host.OtherStandingPlayers)) return false;
        _phase = Phase.Pending;
        _enterInHazard = terrainHazard;
        return true;
    }

    /// <summary>A teammate's strike reached us.</summary>
    public void OnStrike(CocoonHitPacket packet) {
        if (!IsCocooned) return;
        bool broke = _health.ApplyStrike(packet.Damage);
        _hero.CocoonStruck(packet.Direction, _health.Fraction);
        _hero.PlayStrikeFeedback(packet.Direction);
        // While the game moves the hero itself, the revive waits for it (see Update).
        if (broke && !GameHasHero()) Revive();
        else SendStatus(CocoonStatus.Cocooned);
    }

    #endregion

    #region Frame updates

    public void Update(float deltaTime) {
        double now = _host.Now;
        if (_killInProgress) UpdateKill(now);
        if (!_host.Active || !_hero.Exists) return;

        ReportDeathStatus();

        if (_phase == Phase.None) {
            _gameSceneSince = -1;
            if (_hero.OnSafeGround) {
                _safeX = _hero.X;
                _safeY = _hero.Y;
                _hasSafeGround = true;
            }
            return;
        }
        if (_phase == Phase.Pending) return;

        if (_hero.Dead) {
            ForceReset("hero died", regainControl: false);
            return;
        }

        if (_hero.AcceptingInput) _hero.RelinquishControl();
        if (_spriteHidden) _hero.SetSpriteHidden(true);
        // The cold and the salt must not keep hurting a downed player, nor down them again right after the revive.
        _hero.ClearExposure();

        if (GameHasHero()) {
            // A current swept the cocoon away: let the game wash it back, then settle where that ends.
            if (_phase == Phase.Locked) _hero.SetFrozen(false);
            _phase = Phase.Settling;
            _settleStart = now;
            return;
        }
        if (_health.IsBroken) {
            Revive();
            return;
        }

        if (_phase == Phase.Settling && (_hero.OnGround || now - _settleStart > SettleTimeout)) {
            if (!_hero.OnGround && _hasSafeGround) _hero.Teleport(_safeX, _safeY);
            Lock();
        }

        if (_giveUp.Update(_host.GiveUpPressed, deltaTime)) {
            Kill("gave up");
            return;
        }
        if (_teamWipe.Update(true, _host.OtherStandingPlayers, now)) {
            Kill("everyone in the room is down");
        }
    }

    public void LateUpdate() {
        if (!_hero.Exists) return;
        if (_phase == Phase.Pending) {
            // The cocoon appears once the game has finished its own scene with the hero.
            if (!_hero.Dead && GameHasHero()) return;
            Enter();
        } else if (_phase == Phase.Locked) {
            _hero.HoldAt(_lockX, _lockY);
        }
        if (!_hazardToEnd) return;
        // Here and not at the hit itself, which the hazard's own script may still be in the middle of.
        _hazardToEnd = false;
        if (IsCocooned) _hero.EndHazard();
    }

    /// <summary>The game is moving the hero itself (see <see cref="IHeroBody.InGameScene"/>); never for longer than the limit.</summary>
    private bool GameHasHero() {
        if (!_hero.InGameScene) {
            _gameSceneSince = -1;
            return false;
        }
        if (_gameSceneSince < 0) _gameSceneSince = _host.Now;
        return _host.Now - _gameSceneSince < GameSceneLimit;
    }

    private void ReportDeathStatus() {
        bool dead = _hero.Dead;
        if (dead == _deathReported) return;
        _deathReported = dead;
        SendStatus(dead ? CocoonStatus.Dead : CocoonStatus.Standing);
    }

    #endregion

    #region Enter, revive, exit

    private void Enter() {
        if (_hero.Dead) {
            _phase = Phase.None;
            return;
        }

        _health.Reset(_host.Settings.CocoonHealth);
        _teamWipe.Reset();
        _giveUp = new HoldTimer(Math.Max(0.2f, _host.GiveUpHoldSeconds));
        _settleStart = _host.Now;
        _phase = Phase.Settling;

        // An enemy we simulate would keep chasing a hero who cannot fight: hand them over.
        _host.ReleaseAllOwnedEnemies();
        // A grab would keep the hero hidden and floating.
        _hero.ReleaseGrab();

        _hero.RelinquishControl();
        _hero.SetSpriteHidden(true);
        _spriteHidden = true;
        _hero.ShowCocoon();
        if (_enterInHazard) MoveToSafety();
        SendStatus(CocoonStatus.Cocooned);
        _host.Log("Downed: waiting for a teammate to strike the cocoon");
    }

    private void Lock() {
        _phase = Phase.Locked;
        _lockX = _hero.X;
        _lockY = _hero.Y;
        _hero.SetFrozen(true);
    }

    /// <summary>Hazards while downed: move the cocoon to the last safe ground instead of hurting it.</summary>
    private void MoveToSafety() {
        if (_hasSafeGround) {
            _hero.Teleport(_safeX, _safeY);
        } else if (_hero.TryGetHazardRespawn(out float x, out float y)) {
            _hero.Teleport(x, y);
        }
        // Some hazards freeze the camera while they hold the hero. The game frees it when it brings
        // the hero back, which does not happen for a cancelled hit.
        _hero.FreeCamera();
        _hazardToEnd = true;
        Lock();
    }

    private void Revive() {
        _hero.RemoveCocoon(burst: true);
        Exit(regainControl: true);
        _hero.RestoreBody();
        _hero.PlayBreakFeedback();

        // Set health through the game so the health display and low-health effect match reality.
        int target = CocoonRules.ReviveHealth(_hero.MaxHealth, _host.Settings.ReviveHealth);
        int current = _hero.Health;
        try {
            if (current < target) _hero.AddHealth(target - current);
            else if (current > target) _hero.TakeHealth(current - target);
        } catch (Exception e) {
            _host.Log($"Could not set health on revive: {e.Message}");
        }

        _reviveInvulnerableUntil = _host.Now + ReviveInvulnerability;
        _host.Log($"Revived with {_hero.Health} health");
    }

    /// <summary>
    /// Leaves the downed state without changing health (disconnect, room change, hero died).
    /// Control is only handed back when the game will not do it itself (not during a death or a
    /// room transition).
    /// </summary>
    public void ForceReset(string reason, bool regainControl) {
        if (_phase == Phase.None) return;
        _host.Log($"Cocoon cleared: {reason}");
        if (_phase == Phase.Pending) {
            // Nothing was done to the hero yet, and the game may be in the middle of its own scene with it.
            _phase = Phase.None;
            return;
        }
        _hero.RemoveCocoon(burst: false);
        Exit(regainControl && _hero.Exists);
    }

    private void Exit(bool regainControl) {
        _phase = Phase.None;
        _teamWipe.Reset();
        _giveUp.Reset();

        if (_hero.Exists) {
            if (_spriteHidden) _hero.SetSpriteHidden(false);
            _hero.SetFrozen(false);
            if (regainControl) {
                _hero.FreeCamera();
                _allowRegainControl = true;
                try {
                    _hero.RegainControl();
                } catch (Exception e) {
                    _host.Log($"Could not give control back: {e.Message}");
                } finally {
                    _allowRegainControl = false;
                }
            }
        }
        _spriteHidden = false;
        SendStatus(CocoonStatus.Standing);
    }

    #endregion

    #region Giving up and team wipe

    /// <summary>Real death through the game's own damage, so it plays exactly like dying alone.</summary>
    private void Kill(string reason) {
        _host.Log($"Dying: {reason}");
        _hero.RemoveCocoon(burst: false);
        Exit(regainControl: true);

        _killInProgress = true;
        _killStartedAt = _host.Now;
        _killFallbackUsed = false;
        try {
            _hero.Kill();
        } catch (Exception e) {
            // The game refused the call (a game update can change it): no point waiting for the hit.
            _host.Log($"Normal death failed, using fallback: {e.Message}");
            ForceDeath();
        }
    }

    private void UpdateKill(double now) {
        if (!_hero.Exists || _hero.Dead || now - _killStartedAt > KillGiveUpDelay) {
            _killInProgress = false;
            return;
        }
        if (_killFallbackUsed || now - _killStartedAt < KillFallbackDelay) return;

        // The hit did not land (e.g. invulnerability frames): start the death sequence directly.
        ForceDeath();
    }

    /// <summary>
    /// Starts the death sequence directly. If the game refuses that too, the player stays standing,
    /// with control: a later lethal hit downs them again as usual, or kills them if nobody can help.
    /// </summary>
    private void ForceDeath() {
        _killFallbackUsed = true;
        try {
            _hero.ForceDeath();
        } catch (Exception e) {
            _host.Log($"Could not kill the hero: {e.Message}");
            _killInProgress = false;
        }
    }

    #endregion

    private uint _statusSeq;

    private void SendStatus(CocoonStatus status) {
        if (!_host.Active) return;
        // Numbered, so the server can ignore an older status that arrives after a newer one.
        _host.SendStatus(status,
            (ushort)Math.Max(0, Math.Min(ushort.MaxValue, _health.Current)),
            (ushort)Math.Max(0, Math.Min(ushort.MaxValue, _health.Max)),
            ++_statusSeq);
    }
}

/// <summary>
/// Teammates' cocoon status as reported by the server. Updates are numbered by the server;
/// older numbers are late duplicates and ignored.
/// </summary>
public sealed class CocoonStatusTracker {
    public enum Change {
        Ignored,
        StoodUp,
        Downed,
        Struck,
        Updated
    }

    private readonly System.Collections.Generic.Dictionary<ushort, (CocoonStatus Status, ushort Hp, ushort MaxHp)> _states = new();
    private readonly System.Collections.Generic.Dictionary<ushort, uint> _lastSeq = new();

    public Change Apply(CocoonStatePacket packet, ushort localId) {
        ushort id = packet.PlayerId;
        if (id == localId || id == ProtocolInfo.NoPlayer) return Change.Ignored;
        // The same number again is allowed: the server resends a teammate's current status when we
        // re-enter their room, and applying it twice is harmless.
        if (_lastSeq.TryGetValue(id, out uint last) && packet.Seq < last) return Change.Ignored;
        _lastSeq[id] = packet.Seq;

        bool had = _states.TryGetValue(id, out var previous);
        if (packet.Status == CocoonStatus.Standing) {
            _states.Remove(id);
            return had ? Change.StoodUp : Change.Updated;
        }

        _states[id] = (packet.Status, packet.Hp, packet.MaxHp);
        if (packet.Status != CocoonStatus.Cocooned) return Change.Updated;
        if (!had || previous.Status != CocoonStatus.Cocooned) return Change.Downed;
        return packet.Hp < previous.Hp ? Change.Struck : Change.Updated;
    }

    public CocoonStatus GetStatus(ushort id) => _states.TryGetValue(id, out var s) ? s.Status : CocoonStatus.Standing;

    public bool TryGetCocoon(ushort id, out ushort hp, out ushort maxHp) {
        hp = maxHp = 0;
        if (!_states.TryGetValue(id, out var s) || s.Status != CocoonStatus.Cocooned) return false;
        hp = s.Hp;
        maxHp = s.MaxHp;
        return true;
    }

    public System.Collections.Generic.IEnumerable<ushort> CocoonedPlayers {
        get {
            foreach (var pair in _states) {
                if (pair.Value.Status == CocoonStatus.Cocooned) yield return pair.Key;
            }
        }
    }

    public int CocoonedCount {
        get {
            int count = 0;
            foreach (var pair in _states) {
                if (pair.Value.Status == CocoonStatus.Cocooned) count++;
            }
            return count;
        }
    }

    /// <summary>A teammate left our room or disconnected.</summary>
    public void Forget(ushort id) => _states.Remove(id);

    /// <summary>We changed rooms: the server resends the status of everyone in the new room.</summary>
    public void ClearStates() => _states.Clear();

    /// <summary>Disconnected: the next server may number its updates from scratch.</summary>
    public void ForgetSequences() => _lastSeq.Clear();
}
