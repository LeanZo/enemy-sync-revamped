using System;
using EnemySyncRevamped.Core.Client;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// A fake Hornet. Health changes only through the paths the game has (damage, heal, take health),
/// each passing through the same hook points the mod patches, and <see cref="DisplayedHealth"/>
/// models the health display: it only updates when the game's own functions run.
/// </summary>
public sealed class SimHero : IHeroBody {
    private readonly SimClient _client;

    public SimHero(SimClient client) {
        _client = client;
    }

    public bool Exists => true;
    public bool Dead { get; private set; }
    public float X { get; private set; }
    public float Y { get; private set; }
    public float VelY;
    /// <summary>The floor the hero stands on (0: the room's floor; higher: a ledge).</summary>
    public float Floor;

    public bool OnGround => Y <= Floor;
    public bool InHazard;
    public bool OnSafeGround => OnGround && !InHazard && !Dead;

    public double InvulnerableUntil = -1;
    public bool Protected => _client.Now < InvulnerableUntil;

    /// <summary>The Fractured Mask: equipped, and whole (1) or broken (0). A bench or a death repairs it.</summary>
    public bool MaskEquipped;
    public int MaskLeft = 1;
    public bool MaskWillSave => MaskEquipped && MaskLeft > 0;

    /// <summary>An enemy holds the hero: the game hides it, stops its animation and turns its gravity off.</summary>
    public bool Grabbed { get; private set; }
    public bool HiddenByGame { get; private set; }
    public bool AnimationStopped { get; private set; }
    public bool Gravity { get; private set; } = true;

    /// <summary>The camera stopped following the hero.</summary>
    public bool CameraHeld;

    /// <summary>A hazard hit the hero and waits for the game to bring the hero back before it works again.</summary>
    public bool HazardWaiting { get; private set; }

    /// <summary>The game runs something of its own with the hero (a hazard's return, a boss's scene).</summary>
    public bool InGameScene { get; private set; }

    /// <summary>How often the addon moved, froze or released the hero in the middle of that.</summary>
    public int SceneDisturbed { get; private set; }

    /// <summary>Since game 1.1, standing in salt water: at 1 it takes all the health.</summary>
    public bool InSaltWater;
    public float Salt;
    public const float SaltPerSecond = 0.5f;

    /// <summary>What other players and the camera see.</summary>
    public bool Visible => !SpriteHidden && !HiddenByGame;

    public int Health { get; private set; } = 5;
    public int BlueHealth => 0;
    public int MaxHealth { get; set; } = 5;

    /// <summary>What the masks on screen show.</summary>
    public int DisplayedHealth { get; private set; } = 5;

    public bool AcceptingInput { get; private set; } = true;
    public bool Frozen { get; private set; }
    public bool SpriteHidden { get; private set; }
    public bool CocoonVisible { get; private set; }
    public int StrikeFeedbackCount { get; private set; }
    public int BreakFeedbackCount { get; private set; }
    public int CocoonPunches { get; private set; }

    /// <summary>The game's damage entry (HeroController.TakeDamage), including the mod's hooks.</summary>
    public void TakeDamage(int amount, bool terrainHazard = false) {
        if (Dead) return;
        if (_client.Cocoon.BlockHeroDamage(terrainHazard, amount)) return;
        // Like the game: spikes and the like hurt through the invulnerability of an earlier hit.
        if (Protected && !terrainHazard && !_client.Cocoon.KillInProgress) return;
        TakeHealthInternal(amount);
        if (Dead) return;
        InvulnerableUntil = _client.Now + 1.0;
        if (terrainHazard) ReturnFromHazard();
    }

    /// <summary>
    /// The game brings a hero who survived a hazard back to safe ground (HeroController.DieFromHazard
    /// and HazardRespawn): it stops the camera, fades out, moves the hero and gives everything back.
    /// </summary>
    public void ReturnFromHazard() {
        InGameScene = true;
        CameraHeld = true;
        AcceptingInput = false;
        _client.After(2.0, () => {
            InGameScene = false;
            if (Dead) return;
            X = Y = 0;
            CameraHeld = false;
            HazardWaiting = false;
            Salt = 0;
            RegainControl();
        });
    }

    /// <summary>A hazard that stops until the hero is back (the Understore's grinders, a cog).</summary>
    public void Grind() {
        HazardWaiting = true;
        TakeDamage(1, terrainHazard: true);
    }

    /// <summary>
    /// The sand worms of the Sands of Karak (the reported case) and the void tendrils of the Abyss: they
    /// bite, stop the camera, drag the hero away and then deal a hazard hit, after which the game
    /// brings the hero back.
    /// </summary>
    public void DraggedAway(double seconds = 0.6) {
        HazardWaiting = true;
        CameraHeld = true;
        TakeQuickDamage(1);
        if (seconds <= 0) TakeDamage(1, terrainHazard: true);
        else _client.After(seconds, () => TakeDamage(1, terrainHazard: true));
    }

    /// <summary>A boss's scene with the hero in it (the Blue Angel's grab), until <see cref="EndScene"/>.</summary>
    public void StartScene() {
        InGameScene = true;
        AcceptingInput = false;
    }

    public void EndScene() {
        InGameScene = false;
        RegainControl();
    }

    private void Touch() {
        if (InGameScene) SceneDisturbed++;
    }

    /// <summary>The game's health loss (PlayerData.TakeHealth), including the mod's hook.</summary>
    private void TakeHealthInternal(int amount, bool allowMaskBreak = true) {
        if (_client.Cocoon.InterceptHealthLoss(amount)) return;
        // Like PlayerData.TakeHealth: the mask leaves 1 health (and breaks, except in the middle of a chain of hits).
        if (Health - amount <= 0 && MaskWillSave) {
            if (allowMaskBreak) MaskLeft = 0;
            amount = Health - 1;
        }
        Health = Math.Max(0, Health - amount);
        DisplayedHealth = Health;
        if (Health == 0) Die();
    }

    private void Die() {
        if (Dead) return;
        Dead = true;
        AcceptingInput = false;
        _client.OnHeroDied();
    }

    /// <summary>Like HeroController.TakeQuickDamage (grabs, chains of hits): straight to the health, no shields.</summary>
    public void TakeQuickDamage(int amount, bool allowMaskBreak = false) {
        if (Dead) return;
        TakeHealthInternal(amount, allowMaskBreak);
    }

    /// <summary>An enemy grabs the hero (the hero FSM's "Hero Grab" state).</summary>
    public void Grab() {
        Grabbed = true;
        HiddenByGame = true;
        AnimationStopped = true;
        Gravity = false;
        AcceptingInput = false;
    }

    /// <summary>The enemy lets go ("Hero Grab Release").</summary>
    public void Release() {
        if (!Grabbed) return;
        Grabbed = false;
        HiddenByGame = false;
        AnimationStopped = false;
        Gravity = true;
        RegainControl();
    }

    /// <summary>The game hides the hero for its own reasons (a hazard's fade-out, a cutscene).</summary>
    public void HideByGame() => HiddenByGame = true;

    /// <summary>Resting at a bench repairs the tools.</summary>
    public void Rest() => MaskLeft = 1;

    public void Respawn() {
        Dead = false;
        Health = MaxHealth;
        DisplayedHealth = Health;
        AcceptingInput = true;
        Frozen = false;
        SpriteHidden = false;
        InvulnerableUntil = -1;
        Y = 0;
        MaskLeft = 1;
        Grabbed = HiddenByGame = AnimationStopped = false;
        Gravity = true;
        CameraHeld = HazardWaiting = InGameScene = false;
        Salt = 0;
    }

    public void Update(float dt) {
        if (InSaltWater && !Dead) {
            Salt = Math.Min(1f, Salt + SaltPerSecond * dt);
            // Like HeroController.TickSaltEffect: every frame while it is full.
            if (Salt >= 1f) TakeHealthInternal(Health);
        }
        if (Dead || Frozen || OnGround || !Gravity) return;
        VelY -= 30f * dt;
        Y = Math.Max(Floor, Y + VelY * dt);
        if (OnGround) VelY = 0;
    }

    #region IHeroBody

    public void RelinquishControl() => AcceptingInput = false;

    public void RegainControl() {
        // The mod refuses this while cocooned (HeroController.RegainControl patch).
        if (_client.Cocoon.BlocksRegainControl) return;
        AcceptingInput = true;
    }

    public void AddHealth(int amount) {
        Health = Math.Min(MaxHealth, Health + amount);
        DisplayedHealth = Health;
    }

    public void TakeHealth(int amount) => TakeHealthInternal(amount);

    public void Teleport(float x, float y) {
        Touch();
        X = x;
        Y = y;
    }

    public void SetFrozen(bool frozen) {
        if (frozen) Touch();
        Frozen = frozen;
        if (frozen) VelY = 0;
    }

    public void HoldAt(float x, float y) {
        Touch();
        X = x;
        Y = y;
    }

    public void SetSpriteHidden(bool hidden) => SpriteHidden = hidden;
    public void ShowCocoon() => CocoonVisible = true;
    public void RemoveCocoon(bool burst) => CocoonVisible = false;
    public void CocoonStruck(float direction, float healthFraction) => CocoonPunches++;
    public void PlayStrikeFeedback(float direction) => StrikeFeedbackCount++;
    public void PlayBreakFeedback() => BreakFeedbackCount++;

    /// <summary>The game refuses the normal death call, as game 1.1 did to the addon built for 1.0.</summary>
    public bool KillRefused;

    /// <summary>The game refuses the direct death call too.</summary>
    public bool ForceDeathRefused;

    public int ForceDeathCalls { get; private set; }

    public void Kill() {
        if (KillRefused) throw new MissingMethodException("HeroController", "TakeDamage");
        TakeDamage(999);
    }

    public void ForceDeath() {
        ForceDeathCalls++;
        if (ForceDeathRefused) throw new InvalidOperationException("the hero's death routine was not found");
        Health = 0;
        DisplayedHealth = 0;
        Die();
    }

    public void ReleaseGrab() => Release();

    public void FreeCamera() => CameraHeld = false;

    public void EndHazard() => HazardWaiting = false;

    public void ClearExposure() => Salt = 0;

    public void RestoreBody() {
        Release();
        HiddenByGame = false;
        AnimationStopped = false;
        Gravity = true;
    }

    public bool TryGetHazardRespawn(out float x, out float y) {
        x = 0;
        y = 0;
        return true;
    }

    #endregion

    public void SetHealth(int health) {
        Health = health;
        DisplayedHealth = health;
    }

    public void SetMaxHealth(int max) {
        MaxHealth = max;
        SetHealth(max);
    }
}
