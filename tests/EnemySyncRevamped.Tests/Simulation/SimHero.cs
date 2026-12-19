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
        if (Protected && !_client.Cocoon.KillInProgress) return;
        TakeHealthInternal(amount);
        if (!Dead) InvulnerableUntil = _client.Now + 1.0;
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
    }

    public void Update(float dt) {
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
        X = x;
        Y = y;
    }

    public void SetFrozen(bool frozen) {
        Frozen = frozen;
        if (frozen) VelY = 0;
    }

    public void HoldAt(float x, float y) {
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
