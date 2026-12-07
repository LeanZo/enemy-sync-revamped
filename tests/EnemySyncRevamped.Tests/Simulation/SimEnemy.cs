using System;
using System.Collections.Generic;
using System.Linq;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Core.Client;
using EnemySyncRevamped.Protocol;

namespace EnemySyncRevamped.Tests.Simulation;

public enum EnemyKind {
    /// <summary>Sleeps until the hero comes close, roars, then attacks; special death sequence with a reward.</summary>
    Boss,
    /// <summary>Normal enemy: idles, chases and bites the hero when close.</summary>
    Grunt,
    /// <summary>Arena enemy: inactive until its wave; plays a hidden spawn intro, then appears.</summary>
    WaveGrunt,
    /// <summary>Summoned by a boss during play.</summary>
    Minion
}

public sealed class EnemySpec {
    public string Key = "";
    public EnemyKind Kind;
    public float X;
    public int Hp = 40;

    /// <summary>The boss summons a minion every few attacks.</summary>
    public bool Summons;

    /// <summary>
    /// Moss Mother style: every other attack slams the ceiling. Rocks fall at random places;
    /// below 75% health, a random number (1-3) of minions drops instead. Each client's game picks
    /// its own random places and count, so screens differ unless the sync reconciles them.
    /// </summary>
    public bool Slams;

    /// <summary>Minions come from a fixed set made in advance (the game's pre-spawned pools).</summary>
    public int PoolSize;

    /// <summary>Slams drop minions instead of rocks below this fraction of health.</summary>
    public float MinionsBelow = 0.75f;

    /// <summary>A minion that drops from the ceiling: hidden dust, then falls, lands and fights.</summary>
    public bool DropsIn;

    /// <summary>
    /// Phantom style: after each pause the boss checks its phase ("Phase?"). Not there yet, it leaves
    /// the state at once. Below this fraction of health, the rest of the state runs: it turns
    /// invincible for its final roar, and back after it. 0: no phases.
    /// </summary>
    public float FinalPhaseAt;

    /// <summary>
    /// Roachkeeper style: immune to nail hits from a player standing below it (a small FSM of its own
    /// checks the hero's place; each game runs it for its own player).
    /// </summary>
    public bool GuardsBelow;

    /// <summary>The floor it stands on (a ledge above the room's floor).</summary>
    public float GroundY;

    /// <summary>
    /// Muckroach style: from its chase it grabs the hero when close, carries it (moves the hero to
    /// itself every frame), then throws it: lets go and hurts it. Its death has no "let go" step.
    /// </summary>
    public bool Grabs;
}

/// <summary>
/// A fake enemy. Its behaviour is a small scripted FSM. Everything that the real mod intercepts
/// with Harmony patches (damage, death, FSM transitions, FSM state entry, spawns) goes through
/// the same client calls here, in the same way.
/// </summary>
public sealed class SimEnemy : IEnemyBody {
    private readonly SimClient _client;
    private readonly SimRoom _room;
    private int _attackCount;

    public readonly EnemySpec Spec;
    /// <summary>Null while the enemy has no network ID (a plain local enemy).</summary>
    public EnemyCore? Core;
    public readonly SimFsm Fsm;

    public int Hp { get; set; }
    public bool Dead { get; private set; }
    public bool IsDead => Dead;
    public bool Active { get; private set; }
    public bool IsActive => Active;
    public float X;
    public float Y;
    public float VX;
    public float VY;
    public float ScaleX = 1f;

    /// <summary>Room walls; a normal body cannot pass them, a kinematic one (physics off) can.</summary>
    public const float WallLeft = -5f, WallRight = 60f;
    public bool Visible = true;
    public bool PuppetPhysics { get; private set; }
    public bool IsRuntime;

    /// <summary>Part of a boss's pre-made set of minions (reused after dying).</summary>
    public bool Pooled;

    private bool _landRaised;

    /// <summary>When this copy was created (for runtime spawns).</summary>
    public double CreatedAt;

    /// <summary>Hits by this client's own hero.</summary>
    public int LocalHeroHits;

    /// <summary>The game's invincibility: hits bounce off (HealthManager.Hit never calls TakeDamage).</summary>
    public bool Invincible;

    /// <summary>Hits that bounced off.</summary>
    public int BlockedHits;

    /// <summary>The guard of <see cref="EnemySpec.GuardsBelow"/>: this game's player stands below it.</summary>
    public bool NailImmune => Spec.GuardsBelow && Active && !Dead && _client.Hero.Y < Y - 5f;

    /// <summary>The boss's own "final phase" flag (an FSM variable).</summary>
    public bool FinalPhase;

    /// <summary>Frames this copy moved this game's hero while carrying it.</summary>
    public int Carried;

    /// <summary>Make the next summon fail on this client only (a copy that misses a spawn).</summary>
    public bool SkipNextSummon;

    public SimEnemy(SimClient client, SimRoom room, EnemySpec spec, bool active) {
        _client = client;
        _room = room;
        Spec = spec;
        Hp = spec.Hp;
        X = spec.X;
        CreatedAt = client.Now;
        Active = active;
        Fsm = new SimFsm(this, StartState(spec));
        if (active) Fsm.Start();
    }

    private static string StartState(EnemySpec spec) => spec.Kind switch {
        EnemyKind.Minion when spec.DropsIn => "Drop",
        EnemyKind.Boss => "Sleep",
        EnemyKind.Grunt => "Idle",
        EnemyKind.WaveGrunt => "Spawn",
        _ => "Chase"
    };

    public string State => Fsm.ActiveState;

    public SimClient Client => _client;

    #region IEnemyBody

    public EnemyPose Pose => new() { X = X, Y = Y, VelX = VX, VelY = VY, ScaleX = ScaleX, ClipHash = Fnv1a.HashInt(State), Visible = Visible, Solid = true };

    private readonly PoseFlagCorrector _flags = new();

    public void SetPuppetPhysics(bool puppet) => PuppetPhysics = puppet;

    public void SnapTo(float x, float y) {
        X = x;
        Y = y;
    }

    public void Die(float? direction, byte attackType, byte nailElement) => GameDie(direction);

    public void TakeHit(DamagePacket hit, float multiplier, ushort attackerId) {
        GameTakeDamage(hit.Amount, multiplier, heroHit: false, teammateHit: true);
    }

    /// <summary>How many times this copy flashed from a hit.</summary>
    public int Flashes;

    /// <summary>The game's hit effects can also send events to the enemy's own FSMs.</summary>
    public string? FlashEvent;

    public void PlayHitEffect(HitEffectPacket hit) {
        Flashes++;
        if (FlashEvent != null) Fsm.SendEvent(FlashEvent);
    }

    /// <summary>How many ticks of a teammate's poison this copy showed or will show.</summary>
    public int ShownPoison;

    public void ShowDamageEffect(uint effect, int ticks) => ShownPoison += ticks;

    /// <summary>Poison or gas of this game's player: hurts now and then, without going through the hit code.</summary>
    public void GamePoison(int ticks, int damage) {
        _client.Sync.ShareDamageEffect(Core, Fnv1a.Hash("Poison"), ticks);
        for (int tick = 1; tick <= ticks; tick++) {
            _client.After(tick, () => {
                if (!Dead) Hp -= damage;
            });
        }
    }

    #endregion

    #region Game behaviour (with the mod's hook points)

    /// <summary>HealthManager.TakeDamage with the mod's prefix/postfix.</summary>
    /// <remarks>An invincible enemy blocks the hit before any of this runs (no damage, nothing sent).</remarks>
    public void GameTakeDamage(int amount, float multiplier, bool heroHit, bool teammateHit = false) {
        if (Invincible && Active && !Dead) {
            BlockedHits++;
            return;
        }
        if (heroHit) LocalHeroHits++;
        var sync = _client.Sync;
        sync.EnterTakeDamage();
        try {
            // The game's nail immunity (checked inside TakeDamage, after the mod's prefix).
            bool blocked = NailImmune && (heroHit || teammateHit && Core != null && sync.NailImmunityBlocksTeammateHit(Core));
            var plan = sync.PlanHit(Core, fromRemoteAvatar: false, heroHit);
            if (plan.RunNative) {
                if (plan.Forward && Core != null && sync.SendsHit(Core, blocked)) sync.SendHit(Core, new DamagePacket { Amount = amount, Multiplier = multiplier, AttackType = 0 });
                if (sync.SharesHitEffect(Core) && !blocked) sync.ShareHitEffect(Core!, new HitEffectPacket(), heroHit);
                if (plan.Scale) multiplier *= sync.ScaleFactor();
                if (blocked) {
                    BlockedHits++;
                } else if (Active && !Dead) {
                    Flashes++;
                    // Stagger: knocked back and up a little (the game's Recoil, patched by the mod).
                    if (sync.AllowKnockback(Core)) {
                        VX = 10f * (_client.Hero.X <= X ? 1 : -1);
                        VY = 4f;
                    }
                    Hp -= Math.Max(1, (int)Math.Round(amount * multiplier));
                    if (Hp <= 0) GameDie(90f);
                }
            }
            sync.AfterHit(Core, plan.Scale);
        } finally {
            sync.ExitTakeDamage();
        }
    }

    /// <summary>HealthManager.Die with the mod's prefix.</summary>
    public void GameDie(float? direction) {
        if (!_client.Sync.AllowDie(Core, direction, 0, 0)) return;
        if (Dead) return;
        Dead = true;
        _client.Record("death:" + Spec.Key);
        _room.Arena?.OnEnemyDied(this);

        if (Spec.Kind == EnemyKind.Boss) {
            // Special death: the boss FSM plays its own death sequence.
            Fsm.SendEvent("ZERO HP");
        } else {
            SetActive(false);
        }
    }

    /// <summary>A pooled object being used again for a new spawn.</summary>
    public void Reuse(float x, float y) {
        Hp = Spec.Hp;
        Dead = false;
        X = x;
        Y = y;
        VX = VY = 0;
        Visible = true;
        CreatedAt = _client.Now;
        LocalHeroHits = 0;
    }

    /// <summary>A runtime spawn appears before it has a network ID (like a pooled enemy being enabled).</summary>
    public void ActivateUnregistered() {
        Active = true;
        Fsm.Start();
    }

    public void SetActive(bool active) {
        if (Active == active) return;
        Active = active;
        if (active) {
            Core?.OnEnabled();
            Fsm.Start();
            _room.OnEnemyEnabled(this);
        } else {
            Core?.OnDisabled();
        }
    }

    /// <summary>Behaviour on entering a state (the FSM's actions).</summary>
    internal void OnStateEntered(string state) {
        var hero = _client.Hero;
        switch (state) {
            case "Spawn":
                // Burrows out of the ground with a hop (an FSM "set velocity" action).
                Visible = false;
                VY = 9f;
                break;
            case "Appear":
                Visible = true;
                break;
            case "Attack":
            case "Bite":
                // A rolling/lunging attack (sets velocity) whose hitbox hits this client's hero if close.
                VX = (State == "Attack" ? 14f : 6f) * (hero.X >= X ? 1 : -1);
                if (!hero.Dead && Math.Abs(hero.X - X) < 2.5f) {
                    // Getting hit by something this player cannot see is the bug being tested.
                    if (!Visible) _client.Record("invisible-hit:" + Spec.Key);
                    if (Spec.Kind == EnemyKind.Minion) _client.Record("minion-hit");
                    hero.TakeDamage(1);
                }
                break;
            case "Slam":
                _room.SlamDrops(this);
                break;
            case "Drop":
                // Dust on the ceiling; the minion itself is not shown yet.
                Visible = false;
                Y = 8f;
                VX = VY = 0;
                break;
            case "Fall":
                Visible = true;
                _landRaised = false;
                break;
            case "Summon":
                if (SkipNextSummon) {
                    SkipNextSummon = false;
                } else {
                    _room.SpawnMinion(this);
                }
                break;
            case "Grab":
                // Sends "HERO GRAB" to the hero's own FSM (gated like Client/HeroGate.RefusesEvent).
                if (hero.Dead || HeroEffectBlocked()) break;
                hero.Grab();
                if (Core != null) _client.Sync.OnLocalHeroGrabbed(Core);
                break;
            case "Throw":
                // "HERO GRAB END" always goes through; the throw itself is gated.
                hero.Release();
                if (hero.Dead || HeroEffectBlocked()) break;
                _client.Record("thrown:" + Spec.Key);
                hero.TakeQuickDamage(1);
                hero.Teleport(X + 6f, hero.Floor);
                break;
            case "Death":
                _client.Record("reward:" + Spec.Key);
                _client.SaveFlags.Add("defeated:" + Spec.Key);
                break;
            case "Gone":
                SetActive(false);
                break;
        }
    }

    public void Update(float dt) {
        if (!Active) return;
        StepPhysics(dt);

        // Native movement only when this copy is actually simulated here.
        var hero = _client.Hero;
        bool follows = Core != null && Core.FollowsRemotePose;
        if (!follows && !Dead) {
            // Native movement only when this copy is actually simulated here.
            bool moves = Spec.Kind == EnemyKind.Boss ? State is "Idle" or "Attack" : State is "Chase" or "Bite";
            if (moves && !hero.Dead) {
                float dx = hero.X - X;
                if (Math.Abs(dx) > 1f) {
                    X += Math.Sign(dx) * Math.Min(Math.Abs(dx), 3f * dt);
                    ScaleX = Math.Sign(dx);
                }
            }
        }

        // Landing (a collision event): raised once when it touches the ground; on a remote copy it is gated.
        if (State == "Fall" && Y <= 0f && !_landRaised) {
            _landRaised = true;
            Fsm.TryTransition("LAND");
        }

        // The grab's "move the hero to me" action (every frame, whether or not the hero is held):
        // runs on every copy, gated like Client/HeroStandIn.cs.
        if (Spec.Grabs && State == "Grab" && !Dead && !hero.Dead && !HeroEffectBlocked()) {
            hero.HoldAt(X, Y);
            Carried++;
        }

        // Perception (an FSM action): runs on every copy; on a remote copy the transition is gated.
        if (!Dead && !hero.Dead && !_client.Cocoon.IsDown &&
            ((State == "Sleep" && Math.Abs(hero.X - X) < 10f) || (State == "Idle" && Spec.Kind == EnemyKind.Grunt && Math.Abs(hero.X - X) < 8f))) {
            Fsm.TryTransition("ALERT");
        }
        if (Spec.Grabs && State == "Chase" && !Dead && !hero.Dead && !hero.Grabbed && !_client.Cocoon.IsDown && Math.Abs(hero.X - X) < 1.5f) {
            Fsm.TryTransition("GRAB HERO", "Grab");
        }

        Fsm.Update(dt);
        Core?.Update();
    }

    public void LateUpdate() {
        if (!Active || Core == null || !Core.FollowsRemotePose) {
            _flags.Reset();
            return;
        }
        var pose = Core.RemotePose;
        if (_flags.FixVisible(Visible, pose.Visible, _client.Now)) Visible = pose.Visible;
        X = pose.X;
        Y = pose.Y;
        ScaleX = pose.ScaleX;
        // Like the mod: a followed copy's own velocity is cleared every frame.
        VX = 0;
        VY = 0;
        Core.SnapNext = false;
    }

    /// <summary>The mod's gate on what a copy may do to the local hero (Client/HeroGate.cs, Client/HeroStandIn.cs).</summary>
    private bool HeroEffectBlocked() {
        if (Core == null || !_client.Sync.BlocksHeroEffects(Core)) return false;
        _client.Sync.NoteHeroEffectBlocked(Core);
        return true;
    }

    private static float Clamp(float value, float max) => Math.Max(-max, Math.Min(max, value));

    /// <summary>
    /// Unity-like physics. A normal body falls, lands on the ground, stops at walls and slows down.
    /// A kinematic body just keeps moving with its velocity: no gravity, no ground, no walls.
    /// </summary>
    private void StepPhysics(float dt) {
        if (PuppetPhysics) {
            X += VX * dt;
            Y += VY * dt;
            return;
        }
        if (State == "Drop") return; // clinging to the ceiling
        VY -= 30f * dt;
        X += VX * dt;
        Y += VY * dt;
        if (Y < Spec.GroundY) {
            Y = Spec.GroundY;
            VY = 0;
        }
        if (X < WallLeft || X > WallRight) {
            X = Math.Max(WallLeft, Math.Min(WallRight, X));
            VX = 0;
        }
        VX = Math.Sign(VX) * Math.Max(0, Math.Abs(VX) - 25f * dt);
    }

    /// <summary>Which state follows when the current one finishes, and after how long.</summary>
    private bool _phaseChecked;

    /// <summary>
    /// A state's actions, run in order when it is entered (like PlayMaker's): each one may leave
    /// the state, and then the rest do not run.
    /// </summary>
    internal IEnumerable<Action> Actions(string state) {
        if (state == "Phase?") {
            // Not the final phase yet: leave right away (like the Phantom's check).
            yield return () => {
                if (FinalPhase || Hp > Spec.Hp * Spec.FinalPhaseAt) Fsm.TryTransition("NOT YET", "Attack");
            };
            // The final phase: invincible during its roar.
            yield return () => {
                FinalPhase = true;
                Invincible = true;
            };
            yield return () => Fsm.TryTransition("FINAL", "FinalRoar");
        } else if (state == "FinalIdle") {
            yield return () => Invincible = false;
        }
    }

    internal (string Next, float Duration)? Script(string state) {
        switch (state) {
            case "Roar": return ("Idle", 1.2f);
            case "Idle" when Spec.Kind == EnemyKind.Boss && Spec.FinalPhaseAt > 0 && !_phaseChecked:
                _phaseChecked = true;
                return ("Phase?", 0.6f);
            case "Phase?": return ("Idle", 0.5f);
            case "FinalRoar": return ("FinalIdle", 1.5f);
            case "FinalIdle": return ("Attack", 0.6f);
            case "Idle" when Spec.Kind == EnemyKind.Boss:
                _phaseChecked = false;
                _attackCount++;
                if (Spec.Slams) return (_attackCount % 2 == 0 ? "Slam" : "Attack", 0.6f);
                return (Spec.Summons && _attackCount % 3 == 0 ? "Summon" : "Attack", 0.6f);
            case "Slam": return ("Idle", 1.2f);
            case "Drop": return ("Fall", 0.5f);
            case "Land": return ("Chase", 0.3f);
            case "Attack": return ("Idle", 0.8f);
            case "Summon": return ("Idle", 0.5f);
            case "Death": return ("Gone", 2.0f);
            case "Spawn": return ("Appear", 0.8f);
            case "Appear": return ("Chase", 0.3f);
            case "Chase" when Spec.Grabs: return null; // until it grabs
            case "Grab": return ("Throw", 2.0f);
            case "Throw": return ("Chase", 0.5f);
            case "Chase": return ("Bite", 1.0f);
            case "Bite": return ("Chase", 0.5f);
            default: return null;
        }
    }

    #endregion

    public override string ToString() => $"{Spec.Key}@{_client.Name}";
}

/// <summary>A fake PlayMaker FSM: timed states, events, and the mod's transition gate.</summary>
public sealed class SimFsm : IFsmHandle {
    private static readonly string[] States = {
        "Sleep", "Roar", "Idle", "Attack", "Summon", "Death", "Gone", "Spawn", "Appear", "Chase", "Bite",
        "Slam", "Drop", "Fall", "Land", "Phase?", "FinalRoar", "FinalIdle", "Grab", "Throw"
    };

    private readonly SimEnemy _enemy;
    private readonly string _startState;
    private float _timeInState;
    private (string Next, float Duration)? _script;

    public FsmSlot Slot = null!;
    public bool Started { get; private set; }
    public string ActiveState { get; private set; } = string.Empty;
    public readonly List<string> History = new();

    public SimFsm(SimEnemy enemy, string startState) {
        _enemy = enemy;
        _startState = startState;
    }

    public string Name => "Control";
    public bool IsReady => _enemy.Active && Started;
    public bool HasState(string state) => States.Contains(state);

    /// <summary>The FSM starts when its object activates: enters the start state directly (no transition).</summary>
    public void Start() {
        Started = true;
        Enter(_startState);
    }

    public void Update(float dt) {
        if (!Started || _script == null) return;
        _timeInState += dt;
        // Like PlayMaker: a state raises FINISHED once. If the mod refuses it, nothing raises it again.
        if (!_finishedRaised && _timeInState >= _script.Value.Duration) {
            _finishedRaised = true;
            TryTransition("FINISHED");
        }
    }

    /// <summary>The state's actions are done and FINISHED was raised (so if it is still here, it was refused).</summary>
    public bool StateFinished => _finishedRaised;

    /// <summary>Fsm.DoTransition with the mod's gate.</summary>
    public bool TryTransition(string eventName, string? toState = null) {
        toState ??= eventName switch {
            "ALERT" => _enemy.Spec.Kind == EnemyKind.Boss ? "Roar" : "Chase",
            "ZERO HP" => "Death",
            "FINISHED" => _script?.Next,
            "LAND" => "Land",
            _ => null
        };
        if (toState == null) return false;
        var core = _enemy.Core;
        if (core != null && _enemy.Client.Sync.ShouldBlockTransition(core.Root, Slot, eventName)) {
            // Like Patches/FsmPatches.cs: a copy's own exit was refused.
            _enemy.Client.StateEnds.OnRefused(this, ActiveState, decidedByHero: false);
            return false;
        }
        Enter(toState);
        return true;
    }

    /// <summary>Fsm.EnterState with the mod's prefix (streamed before the state's actions run).</summary>
    private void Enter(string state) {
        ActiveState = state;
        History.Add(state);
        _timeInState = 0;
        _finishedRaised = false;
        var core = _enemy.Core;
        var sync = _enemy.Client.Sync;
        int entry = ++_entries;
        var ends = _enemy.Client.StateEnds;
        var previous = core != null ? ends.BeginEntering(this) : null;
        uint seed = core != null ? sync.OnFsmEnteringState(core.Root, Slot, state) : 0;
        if (core != null) sync.Random.BeginEntry(Slot, seed);
        try {
            _script = _enemy.Script(state);
            _enemy.OnStateEntered(state);
            // PlayMaker's ActivateActions: stops once the state is left (with the mod: or ended on the owner).
            foreach (var action in _enemy.Actions(state)) {
                action();
                if (_entries != entry || ends.Ended(this, ActiveState)) break;
            }
        } finally {
            if (core != null) ends.EndEntering(previous);
            if (core != null) sync.Random.EndEntry();
        }
    }

    private int _entries;

    private bool _finishedRaised;

    public void EnterMirroredState(string state) => Enter(state);

    public void SendEvent(string eventName) => TryTransition(eventName);
}

