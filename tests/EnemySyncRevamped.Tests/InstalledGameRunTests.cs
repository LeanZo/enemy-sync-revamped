using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;
using Xunit.Abstractions;

namespace EnemySyncRevamped.Tests;

/// <summary>
/// Runs the built addon's own code against the installed game's own code, for the fixes that depend
/// on what the game does (see <see cref="InstalledGame"/>).
/// </summary>
public class InstalledGameRunTests {
    private readonly ITestOutputHelper _output;

    public InstalledGameRunTests(ITestOutputHelper output) {
        _output = output;
    }

    private bool Running(out Assembly game, out Assembly addon) {
        game = InstalledGame.Code!;
        addon = InstalledGame.Addon!;
        if (game != null && addon != null) return true;
        _output.WriteLine("Silksong is not installed here, or the addon is not built: nothing checked.");
        return false;
    }

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>A game object's script without the engine behind it, which counts as alive.</summary>
    private static object Script(Assembly game, string type) {
        object script = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(game.GetType(type, throwOnError: true)!);
        var pointer = script.GetType();
        while (pointer.GetField("m_CachedPtr", Any) == null) pointer = pointer.BaseType!;
        pointer.GetField("m_CachedPtr", Any)!.SetValue(script, (IntPtr)1);
        return script;
    }

    private static void Set(object target, string name, object? value) {
        for (var type = target.GetType(); type != null; type = type.BaseType) {
            var field = type.GetField(name, Any) ?? type.GetField($"<{name}>k__BackingField", Any);
            if (field == null) continue;
            field.SetValue(target, field.FieldType.IsEnum && value is string s ? Enum.Parse(field.FieldType, s) : value);
            return;
        }
        throw new MissingFieldException(target.GetType().Name, name);
    }

    private static string? Get(object target, string name) {
        for (var type = target.GetType(); type != null; type = type.BaseType) {
            var field = type.GetField(name, Any) ?? type.GetField($"<{name}>k__BackingField", Any);
            if (field != null) return field.GetValue(target)?.ToString();
        }
        throw new MissingFieldException(target.GetType().Name, name);
    }

    private static void Call(Assembly addon, string type, string method, params object?[] args) {
        addon.GetType("EnemySyncRevamped.Client." + type, throwOnError: true)!.GetMethod(method, Any)!.Invoke(null, args);
    }

    private static (object Game, object Camera, object Target) Cameras(Assembly game) {
        object manager = Script(game, "GameManager"), camera = Script(game, "CameraController"), target = Script(game, "CameraTarget");
        Set(manager, "cameraCtrl", camera);
        Set(manager, "GameState", "PLAYING");
        Set(camera, "camTarget", target);
        Set(target, "cameraCtrl", camera);
        manager.GetType().GetField("_instance", Any)!.SetValue(null, manager);
        return (manager, camera, target);
    }

    /// <summary>
    /// What the addon looks up by name, because the game keeps it private or only has it since game
    /// 1.1, is found by the addon's own lookups. A wrong name would silently do nothing in the game.
    /// </summary>
    [Fact]
    public void EveryLookupByName_FindsSomething() {
        if (!Running(out _, out var addon)) return;
        const BindingFlags own = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var missing = new List<string>();
        int lookups = 0, patches = 0;
        foreach (var type in addon.GetTypes().Where(t => !t.ContainsGenericParameters)) {
            foreach (var field in type.GetFields(own)) {
                var kind = field.FieldType;
                bool lazy = kind.IsGenericType && kind.GetGenericTypeDefinition() == typeof(Lazy<>);
                if (!typeof(MemberInfo).IsAssignableFrom(lazy ? kind.GetGenericArguments()[0] : kind)) continue;
                lookups++;
                object? found = field.GetValue(null);
                if (lazy) found = kind.GetProperty("Value")!.GetValue(found);
                if (found == null) missing.Add($"{type.Name}.{field.Name}");
            }
            // The patches that are left out on a game without what they patch.
            var prepare = type.GetMethod("Prepare", own, null, Type.EmptyTypes, null);
            if (prepare == null) continue;
            patches++;
            if (prepare.Invoke(null, null) is not true) missing.Add($"the patch {type.Name}");
        }
        _output.WriteLine($"{lookups} lookups, {patches} optional patches");
        Assert.True(missing.Count == 0, "not found in the game: " + string.Join(", ", missing));
        Assert.True(lookups >= 12 && patches >= 8, "the check found too little to be real");
    }

    /// <summary>
    /// The sand worm's own call (CameraController.FreezeInPlace) stops the game's real camera, and the
    /// addon's real code gets it to follow the hero again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheGamesCamera_FollowsTheHeroAgain(bool freezeTarget) {
        if (!Running(out var game, out var addon)) return;
        var (_, camera, target) = Cameras(game);
        camera.GetType().GetMethod("FreezeInPlace")!.Invoke(camera, new object[] { freezeTarget });
        target.GetType().GetMethod("StartCamRising")!.Invoke(target, new object[] { 3f, 50f });
        Assert.Equal("FROZEN", Get(camera, "mode"));
        Assert.Equal(freezeTarget ? "FREE" : "FOLLOW_HERO", Get(target, "mode"));

        Call(addon, "HeroCamera", "Release");

        Assert.Equal("FOLLOWING", Get(camera, "mode"));
        Assert.Equal("FOLLOW_HERO", Get(target, "mode"));
        Assert.Equal("False", Get(target, "camRising"));
    }

    [Fact]
    public void TheGamesCamera_IsLeftAlone_WhenNobodyStoppedIt_OrTheRoomEnds() {
        if (!Running(out var game, out var addon)) return;
        var (manager, camera, _) = Cameras(game);
        Set(camera, "mode", "LOCKED");
        Call(addon, "HeroCamera", "Release");
        Assert.Equal("LOCKED", Get(camera, "mode"));

        Set(camera, "mode", "FROZEN");
        Set(manager, "GameState", "EXITING_LEVEL");
        Call(addon, "HeroCamera", "Release");
        Assert.Equal("FROZEN", Get(camera, "mode"));
    }

    [Fact]
    public void TheGamesSaltAndCold_AreWashedOff() {
        if (!Running(out var game, out var addon)) return;
        object hero = Script(game, "HeroController");
        Set(hero, "saltAmount", 1f);
        Set(hero, "frostAmount", 1f);
        Call(addon, "Exposure", "Clear", hero);
        Assert.Equal("0", Get(hero, "saltAmount"));
        Assert.Equal("0", Get(hero, "frostAmount"));
    }

    [Fact]
    public void TheGamesCog_TurnsAgain() {
        if (!Running(out var game, out var addon)) return;
        string kind = game.GetTypes().First(t => !t.IsAbstract && t.IsSubclassOf(game.GetType("VectorCurveAnimator")!)).FullName!;
        object cog = Script(game, "CogMultiHitter"), animator = Script(game, kind);
        Set(cog, "cogAnimator", animator);
        var frozen = animator.GetType().GetProperty("FreezePosition", Any)!;
        frozen.SetValue(animator, true);
        Call(addon, "Hazards", "StartCog", cog);
        Assert.Equal(false, frozen.GetValue(animator));
    }

    /// <summary>
    /// The health a hit will take, as the cocoon works it out (LocalCocoon.GameDamage), on the game's own
    /// hero. The expected numbers follow the game's HeroController.TakeDamage of 1.1.33404. Too low, and
    /// the cocoon comes in late; too high, and a player who would live goes down.
    /// </summary>
    [Theory]
    [InlineData("ENEMY", "None", 2, 2)]
    [InlineData("NON_HAZARD", "None", 3, 3)]
    [InlineData("SINK", "None", 1, 1)] // sand worms, void tendrils
    [InlineData("SPIKES", "None", 3, 1)]
    [InlineData("ACID", "None", 3, 1)]
    [InlineData("LAVA", "None", 1, 2)]
    [InlineData("STEAM", "None", 1, 2)]
    [InlineData("RESPAWN_PIT", "None", 1, 0)]
    [InlineData("ENEMY", "Flame", 1, 2)]
    [InlineData("ENEMY", "Void", 1, 2)]
    [InlineData("SPIKES", "HazardDamageOverride", 3, 3)]
    [InlineData("LAVA", "HazardDamageOverride", 1, 1)]
    [InlineData("LAVA", "None", 1, 1, "bell")]
    [InlineData("ENEMY", "None", 2, 1, "pearl")]
    [InlineData("ENEMY", "None", 1, 0, "pearl")]
    [InlineData("ENEMY", "None", 2, 0, "blocked")]
    [InlineData("ENEMY", "None", 2, 0, "parrying")]
    [InlineData("SPIKES", "None", 1, 1, "parrying")]
    public void TheDamageOfAHit_IsWhatTheGameTakes(string hazard, string flags, int damage, int expected, string hero = "") {
        if (!Running(out var game, out var addon)) return;
        Cameras(game); // a game manager
        object body = Script(game, "HeroController");
        object state = Activator.CreateInstance(game.GetType("HeroControllerStates", throwOnError: true)!)!;
        Set(body, "cState", state);
        Set(body, "lastHazardRespawnTime", -10.0);
        Set(body, "blockDamage", hero == "blocked");
        Set(state, "parrying", hero == "parrying");
        var tools = game.GetType("ToolItemManager", throwOnError: true)!;
        // No tool counts as equipped, except those set below.
        SetStatic(tools, "_activeState", "Disabled");
        object settings = Script(game, "GlobalSettings.Gameplay");
        SetStatic(settings.GetType().BaseType!, "_instance", settings);
        SetStatic(settings.GetType().BaseType!, "_foundInstance", true);
        foreach (string tool in new[] { "barbedWireTool", "luckyDiceTool", "lavaBellTool", "deepPearlTool" }) {
            object item = Script(game, "ToolItemBasic");
            object status = Activator.CreateInstance(tools.GetNestedType("ToolStatus", Any)!, item)!;
            Set(status, "version", tools.GetProperty("Version", Any)?.GetValue(null) ?? tools.GetField("Version", Any)!.GetValue(null));
            Set(status, "isEquipped", tool == "lavaBellTool" && hero == "bell" || tool == "deepPearlTool" && hero == "pearl");
            Set(item, "status", status);
            Set(settings, tool, item);
        }

        var rule = addon.GetType("EnemySyncRevamped.Client.LocalCocoon", throwOnError: true)!.GetMethod("GameDamage", Any)!;
        var kinds = rule.GetParameters().Select(p => p.ParameterType).ToArray();
        object? taken = rule.Invoke(null, new[] { body, null, Enum.Parse(kinds[2], hazard), damage, Enum.Parse(kinds[4], flags) });
        Assert.Equal(expected, taken);
    }

    /// <summary>
    /// When the cocoon must wait for the game: while it brings the hero back from a hazard, and in a
    /// boss's scene, which protects the hero by itself. Not during a strong hit, where the hero's own
    /// script ("Roar and Wound States") does the protecting: waiting there would leave the hero hanging.
    /// </summary>
    [Theory]
    [InlineData("", false, "Idle", false)]
    [InlineData("hazardDeath", false, "Idle", true)]
    [InlineData("hazardRespawning", false, "Idle", true)]
    [InlineData("", true, "Idle", true)]
    [InlineData("", true, "Wound Start", false)]
    [InlineData("", true, "Hero Grab", false)]
    [InlineData("dead", true, "Idle", false)]
    public void TheGamesOwnScenes_AreRecognised(string state, bool invincible, string script, bool expected) {
        if (!Running(out var game, out var addon)) return;
        object hero = Script(game, "HeroController");
        object flags = Activator.CreateInstance(game.GetType("HeroControllerStates", throwOnError: true)!)!;
        object data = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(game.GetType("PlayerData", throwOnError: true)!);
        Set(data, "isInvincible", invincible);
        Set(hero, "cState", flags);
        Set(hero, "playerData", data);
        if (state != "") Set(flags, state, true);
        SetStatic(hero.GetType(), "_instance", hero);

        var wound = addon.GetType("EnemySyncRevamped.Client.HeroWound", throwOnError: true)!.GetField("_fsm", Any)!;
        var playMaker = wound.FieldType.Assembly;
        object fsm = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(playMaker.GetType("HutongGames.PlayMaker.Fsm", throwOnError: true)!);
        object active = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(playMaker.GetType("HutongGames.PlayMaker.FsmState", throwOnError: true)!);
        Set(active, "name", script);
        Set(fsm, "activeState", active);
        object component = Script(playMaker, "PlayMakerFSM");
        Set(component, "fsm", fsm);
        wound.SetValue(null, component);
        Assert.Equal(script, wound.FieldType.GetProperty("ActiveStateName")!.GetValue(component));

        var body = addon.GetType("EnemySyncRevamped.Client.LocalCocoon", throwOnError: true)!.GetField("Hero", Any)!.GetValue(null)!;
        Assert.Equal(expected, body.GetType().GetProperty("InGameScene")!.GetValue(body));
    }

    private static void SetStatic(Type type, string name, object value) {
        var field = type.GetField(name, Any) ?? throw new MissingFieldException(type.Name, name);
        field.SetValue(null, field.FieldType.IsEnum ? Enum.Parse(field.FieldType, (string)value) : value);
    }
}
