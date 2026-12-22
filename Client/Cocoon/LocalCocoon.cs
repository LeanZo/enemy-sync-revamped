using System;
using System.Collections;
using System.Reflection;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Core.Client;
using EnemySyncRevamped.Protocol;
using GlobalEnums;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EnemySyncRevamped.Client;

/// <summary>Unity entry point to the local player's downed state (<see cref="CocoonCore"/>).</summary>
internal static class LocalCocoon {
    private static readonly UnityHero Hero = new();
    private static readonly CocoonHost Host = new();
    private static readonly CocoonCore Core = new(Host, Hero);

    public static bool IsDown => Core.IsDown;
    public static bool IsCocooned => Core.IsCocooned;
    public static int CurrentHp => Core.CurrentHp;
    public static int MaxHp => Core.MaxHp;
    public static float GiveUpProgress => Core.GiveUpProgress;
    public static bool BlocksRegainControl => Core.BlocksRegainControl;

    /// <summary>A lethal hit now would down the player, not kill them.</summary>
    public static bool CatchesDeath => Core.CatchesDeath;

    public static bool InterceptHealthLoss(int amount) => Core.InterceptHealthLoss(amount);

    public static bool BlockHeroDamage(HeroController hero, GameObject? source, HazardType hazard, int damageAmount, DamagePropertyFlags flags) {
        int damage;
        try {
            damage = GameDamage(hero, source, hazard, damageAmount, flags);
        } catch (Exception e) {
            // Unsure: let the game decide; the health hook still catches a lethal hit.
            Log.ErrorOnce("cocoon-damage", e);
            damage = 0;
        }
        bool terrain = IsTerrainHazard(hazard);
        if (terrain) Hero.HazardSource = source;
        return Core.BlockHeroDamage(terrain, damage);
    }

    /// <summary>
    /// The health the game will really take for this hit, by its own rules (HeroController.TakeDamage).
    /// 0 when it takes none, or when one of the hero's shields may stop the hit (parry, evade, bell,
    /// dice and the like): then the game decides, and the health hook still catches a lethal hit.
    /// </summary>
    private static int GameDamage(HeroController hero, GameObject? source, HazardType hazard, int damage, DamagePropertyFlags flags) {
        if (damage <= 0) return 0;
        if ((flags & DamagePropertyFlags.Self) != 0 && InteractManager.BlockingInteractable != null) return 0;
        bool flame = (flags & DamagePropertyFlags.Flame) != 0;
        // Since game 1.1 a hit can keep its own damage on any hazard.
        if ((flags & SinceGame11.HazardDamageOverride) == 0) {
            switch (hazard) {
                case HazardType.SPIKES:
                case HazardType.ACID:
                case HazardType.COAL:
                case HazardType.COAL_SPIKES:
                case HazardType.ZAP:
                    damage = 1;
                    break;
                case HazardType.LAVA:
                case HazardType.STEAM:
                    damage = 2;
                    break;
                case HazardType.RESPAWN_PIT:
                    return 0;
                default:
                    if (flame || (flags & DamagePropertyFlags.Void) != 0) damage = 2;
                    break;
            }
        }
        if (BossSceneController.IsBossScene && BossSceneController.Instance != null) {
            int level = BossSceneController.Instance.BossLevel;
            if (level == 1) damage *= 2;
            else if (level == 2) damage = 9999;
        }

        var state = hero.cState;
        bool fromEnemy = hazard == HazardType.ENEMY || hazard == HazardType.EXPLOSION;
        // Just back from a hazard: the game sends the hero back again, without damage.
        if (!fromEnemy && hazard != HazardType.NON_HAZARD && !state.hazardDeath && Time.timeAsDouble - hero.lastHazardRespawnTime <= 0.5) return 0;
        if (fromEnemy) {
            if (hero.damageMode == DamageMode.HAZARD_ONLY || state.shadowDashing || state.evading || state.whipLashing
                || state.downspikeInvulnerabilitySteps > 0 || hero.parryInvulnTimer > 0f || state.parrying || state.parryAttack
                || hero.WillDoBellBindHit()) {
                return 0;
            }
        }
        var wire = GlobalSettings.Gameplay.BarbedWireTool;
        if (wire != null && wire.IsEquipped) damage = Mathf.FloorToInt(damage * GlobalSettings.Gameplay.BarbedWireDamageTakenMultiplier);
        if ((hazard == HazardType.SPIKES || hazard == HazardType.COAL_SPIKES) && state.downTravelling) return 0;
        // Since game 1.1 a scene can make the hero take no damage at all.
        if (SinceGame11.BlocksDamage(hero)) return 0;
        // Luck decides whether the dice block it.
        var dice = GlobalSettings.Gameplay.LuckyDiceTool;
        if (hazard == HazardType.ENEMY && dice != null && dice.IsEquipped) return 0;
        if ((hazard == HazardType.LAVA || flame) && damage > 1 && hero.IsLavaBellActive()) damage /= 2;
        // Since game 1.1 the Deep Pearl takes one off a hit when it is charged.
        if (damage > 0 && SinceGame11.DeepPearlReady(hero)) damage--;
        if (hero.takeNoDamage || ToolItemManager.ActiveState == ToolsActiveStates.Cutscene) return 0;
        if (CheatManager.Invincibility != CheatManager.InvincibilityStates.Off && CheatManager.Invincibility != CheatManager.InvincibilityStates.PreventDeath) return 0;
        var game = GameManager.instance;
        if (game != null && game.sm != null && game.sm.HeroKeepHealth) return 0;
        return damage;
    }

    /// <summary>
    /// Parts of the game's damage rules that game 1.1 added. Found by name, so the addon still runs
    /// against either game version; on a game without them they never apply.
    /// </summary>
    private static class SinceGame11 {
        public static readonly DamagePropertyFlags HazardDamageOverride =
            Enum.TryParse("HazardDamageOverride", out DamagePropertyFlags flag) ? flag : 0;

        private static readonly FieldInfo? BlockDamage = typeof(HeroController).GetField("blockDamage", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo? DeepPearl = GameCalls.WithOptionalRest(typeof(HeroController), "IsDeepPearlActive");

        public static bool BlocksDamage(HeroController hero) => BlockDamage?.GetValue(hero) is true;

        public static bool DeepPearlReady(HeroController hero) => DeepPearl != null && DeepPearl.Invoke(hero, Array.Empty<object>()) is true;
    }

    private static bool IsTerrainHazard(HazardType hazard) {
        return hazard != HazardType.NON_HAZARD && hazard != HazardType.ENEMY && hazard != HazardType.EXPLOSION;
    }

    public static void OnStrike(CocoonHitPacket packet) => Core.OnStrike(packet);

    public static void ForceReset(string reason, bool regainControl) => Core.ForceReset(reason, regainControl);

    public static void Update() => Core.Update(Time.unscaledDeltaTime);

    public static void LateUpdate() => Core.LateUpdate();

    private sealed class CocoonHost : ICocoonHost {
        private bool _legacyInputWorks = true;

        public double Now => Time.unscaledTimeAsDouble;
        public bool Active => EnemySync.Active;
        public SyncSettings Settings => EnemySync.Settings;
        public int OtherStandingPlayers => Players.OtherStandingCount();
        public float GiveUpHoldSeconds => ModConfig.GiveUpHoldSeconds?.Value ?? 1.5f;

        public bool GiveUpPressed {
            get {
                try {
                    var actions = InputHandler.Instance != null ? InputHandler.Instance.inputActions : null;
                    if (actions != null && actions.QuickMap != null && actions.QuickMap.IsPressed) return true;
                } catch {
                    // Input system not ready.
                }
                if (!_legacyInputWorks) return false;
                try {
                    return Input.GetKey(KeyCode.Tab);
                } catch {
                    _legacyInputWorks = false;
                    return false;
                }
            }
        }

        public void SendStatus(CocoonStatus status, ushort hp, ushort maxHp, uint seq) {
            Net.Send(PacketId.CocoonState, new CocoonStatePacket { Status = status, Hp = hp, MaxHp = maxHp, Seq = seq });
        }

        public void ReleaseAllOwnedEnemies() => EnemySync.Client.ReleaseAllOwned();

        public void Log(string message) => global::EnemySyncRevamped.Client.Log.Info(message);
    }

    /// <summary>The real hero (HeroController) as seen by <see cref="CocoonCore"/>.</summary>
    private sealed class UnityHero : IHeroBody {
        private CocoonVisual? _visual;
        private Renderer? _hiddenRenderer;
        private bool _frozen;
        private GameObject? _killSource;

        /// <summary>What dealt the last terrain hazard hit.</summary>
        public GameObject? HazardSource;

        private static HeroController? Hc => Players.Hero;

        public bool Exists => Hc != null;
        public bool Dead => Hc is { } hero && hero.cState != null && hero.cState.dead;
        public bool OnGround => Hc is { } hero && hero.cState != null && hero.cState.onGround;

        public bool OnSafeGround {
            get {
                var state = Hc?.cState;
                return state != null && !state.dead && state.onGround && !state.hazardRespawning
                       && !state.hazardDeath && !state.transitioning;
            }
        }

        public bool Protected => Hc is { } hero && (hero.cState.invulnerable || !hero.CanTakeDamage());

        public bool MaskWillSave {
            get {
                try {
                    var mask = GlobalSettings.Gameplay.FracturedMaskTool;
                    return mask != null && mask.IsEquipped && mask.SavedData.AmountLeft > 0;
                } catch {
                    return false;
                }
            }
        }
        public int Health => Hc?.playerData.health ?? 0;
        public int BlueHealth => Hc?.playerData.healthBlue ?? 0;
        public int MaxHealth => Hc?.playerData.CurrentMaxHealth ?? 1;
        public bool AcceptingInput => Hc is { } hero && hero.acceptingInput;
        public float X => Hc != null ? Hc.transform.position.x : 0f;
        public float Y => Hc != null ? Hc.transform.position.y : 0f;

        public bool InGameScene {
            get {
                var hero = Hc;
                var state = hero != null ? hero.cState : null;
                if (hero == null || state == null || state.dead) return false;
                // Swept away by a deadly current, or on the way back from a hazard.
                if (state.hazardDeath || state.hazardRespawning) return true;
                // A boss's scene (the Blue Angel's grab): it hides, moves and protects the hero, and
                // undoes that at its end. The hero's own script also protects it during any strong
                // hit, but that one needs no waiting.
                return hero.playerData.isInvincible && HeroWound.IsIdle;
            }
        }

        public void FreeCamera() => HeroCamera.Release();

        public void EndHazard() => Hazards.End(HazardSource);

        public void ClearExposure() => Exposure.Clear(Hc);

        public void RelinquishControl() => Hc?.RelinquishControl();
        public void RegainControl() => Hc?.RegainControl();
        public void AddHealth(int amount) => Hc?.AddHealth(amount);
        public void TakeHealth(int amount) => Hc?.TakeHealth(amount);

        public void Teleport(float x, float y) {
            var hero = Hc;
            if (hero == null) return;
            hero.transform.position = new Vector3(x, y, hero.transform.position.z);
        }

        public void SetFrozen(bool frozen) {
            var body = Hc != null ? Hc.GetComponent<Rigidbody2D>() : null;
            if (body == null) {
                _frozen = false;
                return;
            }
            if (frozen) {
                _frozen = true;
                body.bodyType = RigidbodyType2D.Kinematic;
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
            } else if (_frozen) {
                _frozen = false;
                // A living hero always has its physics on, as the game's own respawns set it. It must not
                // get back what it had when it went down: a grab may have turned physics off then, and
                // the revived hero would float through the ground. A dead hero's body is the game's.
                if (!Dead) body.bodyType = RigidbodyType2D.Dynamic;
            }
        }

        public void HoldAt(float x, float y) {
            var hero = Hc;
            if (hero == null) return;
            var position = new Vector3(x, y, hero.transform.position.z);
            hero.transform.position = position;
            var body = hero.GetComponent<Rigidbody2D>();
            if (body != null) {
                body.position = position;
                body.linearVelocity = Vector2.zero;
            }
        }

        /// <summary>
        /// Hides only Hornet's own sprite (on the hero root). Child effects are left alone: hiding
        /// and later re-enabling them could leave a transient effect stuck on screen.
        /// </summary>
        public void SetSpriteHidden(bool hidden) {
            if (hidden) {
                var renderer = Hc != null ? Hc.GetComponent<Renderer>() : null;
                if (renderer == null) return;
                if (renderer.enabled) {
                    renderer.enabled = false;
                    _hiddenRenderer = renderer;
                }
            } else {
                if (_hiddenRenderer != null) _hiddenRenderer.enabled = true;
                _hiddenRenderer = null;
            }
        }

        public void ShowCocoon() {
            var hero = Hc;
            if (hero == null || _visual != null) return;
            _visual = CocoonVisual.Create("EnemySync Local Cocoon", hero.transform, new Vector3(0f, 0.5f, -0.05f), hero.GetComponent<Renderer>());
        }

        public void RemoveCocoon(bool burst) {
            if (_visual == null) return;
            if (burst) _visual.Burst();
            Object.Destroy(_visual.gameObject);
            _visual = null;
        }

        public void CocoonStruck(float direction, float healthFraction) {
            if (_visual == null) return;
            _visual.SetHealth(healthFraction);
            _visual.Punch(1f, direction);
        }

        public void PlayStrikeFeedback(float direction) => CocoonFeedback.Strike(new Vector3(X, Y + 0.5f, 0f), direction);

        public void PlayBreakFeedback() => CocoonFeedback.Break(new Vector3(X, Y + 0.5f, 0f));

        public void Kill() {
            var hero = Hc;
            if (hero == null) return;
            hero.cState.invulnerable = false;
            hero.SetDamageMode(DamageMode.FULL_DAMAGE);
            if (_killSource == null) {
                _killSource = new GameObject("EnemySync Team Defeat");
                Object.DontDestroyOnLoad(_killSource);
            }
            _killSource.transform.position = hero.transform.position;
            // Through reflection: game updates add parameters to TakeDamage (see GameCalls).
            var takeDamage = TakeDamageCall.Value ?? throw new InvalidOperationException("the hero's damage function was not found");
            takeDamage.Invoke(hero, GameCalls.ArgsWithDefaults(takeDamage, _killSource, CollisionSide.other, 999, HazardType.NON_HAZARD));
        }

        public void ForceDeath() {
            var hero = Hc;
            if (hero == null) return;
            // HeroController.Die is private, and game 1.1 changed its parameters (see GameCalls).
            var die = DeathRoutine.Value;
            if (die != null && die.Invoke(hero, GameCalls.OrdinaryDeathArgs(die)) is IEnumerator routine) {
                hero.playerData.health = 0;
                hero.StartCoroutine(routine);
                return;
            }
            // Last way: since game 1.1, the game's own check for a hero left with no health.
            var check = DeathCheck.Value ?? throw new InvalidOperationException("the hero's death routine was not found");
            hero.playerData.health = 0;
            check.Invoke(hero, Array.Empty<object>());
        }

        private static readonly Lazy<MethodInfo?> TakeDamageCall = new(() => GameCalls.WithOptionalRest(typeof(HeroController), "TakeDamage",
            typeof(GameObject), typeof(CollisionSide), typeof(int), typeof(HazardType)));

        private static readonly Lazy<MethodInfo?> DeathRoutine = new(() => GameCalls.DeathRoutine(typeof(HeroController)));

        private static readonly Lazy<MethodInfo?> DeathCheck = new(() => GameCalls.WithOptionalRest(typeof(HeroController), "CheckDeathCatch"));

        private static readonly Lazy<MethodInfo?> ResetMotionCall = new(() => GameCalls.WithOptionalRest(typeof(HeroController), "ResetMotion"));

        public void ReleaseGrab() => HeroWound.ForceRelease();

        /// <summary>
        /// What the game itself resets when it brings the hero back (HeroController.HazardRespawnReset
        /// and Respawn): whatever grabbed, carried or hid the hero when it went down may have left any
        /// of it behind, and then the revived hero floats through the ground or cannot move.
        /// </summary>
        public void RestoreBody() {
            var hero = Hc;
            if (hero == null || Dead) return;
            Step("grab", ReleaseGrab);
            Step("locks", () => {
                // An enemy's grab can lock the hero's gravity, control or animation until it lets go.
                if (hero.HeroLockState != HeroLockStates.None) hero.RemoveLockStates(hero.HeroLockState);
            });
            Step("body", () => {
                var body = hero.GetComponent<Rigidbody2D>();
                if (body == null) return;
                body.simulated = true;
                body.bodyType = RigidbodyType2D.Dynamic;
            });
            Step("collider", () => {
                var collider = hero.GetComponent<Collider2D>();
                if (collider != null) collider.enabled = true;
            });
            Step("layer", () => hero.gameObject.layer = (int)PhysLayers.PLAYER);
            Step("hitbox", () => {
                HeroBox.Inactive = false;
                if (hero.heroBox != null) hero.heroBox.HeroBoxNormal();
            });
            Step("stun", () => hero.IsStunned = false);
            // Stops any dash, jump or bounce that was going on, zeroes the speed and sets gravity back to normal.
            Step("motion", () => {
                // Private in the game: called by reflection.
                var reset = ResetMotionCall.Value;
                if (reset != null) reset.Invoke(hero, GameCalls.ArgsWithDefaults(reset));
            });
            Step("look", () => {
                hero.EnableRenderer();
                hero.StartAnimationControl();
            });
            Step("gravity", () => {
                hero.AffectedByGravity(true);
                // Turning gravity back on restores the value saved when it was turned off, which is 0
                // if something else had already set it to 0: then the hero would float.
                var body = hero.GetComponent<Rigidbody2D>();
                if (body != null && body.gravityScale <= Mathf.Epsilon) hero.ResetGravity();
            });
        }

        /// <summary>One part of <see cref="RestoreBody"/>: a failure must not stop the others.</summary>
        private static void Step(string what, Action step) {
            try {
                step();
            } catch (Exception e) {
                global::EnemySyncRevamped.Client.Log.WarnOnce("restore-" + what, $"Could not restore the hero's {what} after a revive: {e.Message}");
            }
        }

        public bool TryGetHazardRespawn(out float x, out float y) {
            x = y = 0;
            try {
                var respawn = Hc?.playerData.GetVector3("hazardRespawnLocation") ?? Vector3.zero;
                if (respawn == Vector3.zero) return false;
                x = respawn.x;
                y = respawn.y;
                return true;
            } catch {
                return false;
            }
        }
    }
}
