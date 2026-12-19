using System.Collections;
using System.Reflection;
using EnemySyncRevamped.Core;
using Xunit;

namespace EnemySyncRevamped.Tests;

/// <summary>
/// The hero's damage and death functions as game 1.0 and game 1.1 declare them (see
/// <see cref="GameCalls"/>). Game 1.1 added an optional parameter to TakeDamage and changed Die's
/// second parameter from a bool to an enum, so the calls the addon made before found nothing.
/// </summary>
public class GameCallsTests {
    public sealed class FakeGameObject {
    }

    public enum CollisionSide { top, left, right, bottom, other }

    public enum HazardType { NON_HAZARD, ENEMY, SPIKES }

    [System.Flags]
    public enum DamagePropertyFlags { None = 0, Flame = 1, NonLethal = 2 }

    public sealed class Hero10 {
        public object?[]? Hit;
        public object?[]? Died;

        public void TakeDamage(FakeGameObject go, CollisionSide damageSide, int damageAmount, HazardType hazardType, DamagePropertyFlags damagePropertyFlags = DamagePropertyFlags.None) {
            Hit = new object?[] { go, damageSide, damageAmount, hazardType, damagePropertyFlags };
        }

        private IEnumerator Die(bool nonLethal, bool frostDeath) {
            Died = new object?[] { nonLethal, frostDeath };
            yield break;
        }
    }

    public sealed class Hero11 {
        private enum DeathTypes { Normal, Frost, Salt }

        public object?[]? Hit;
        public object?[]? Died;
        public bool Checked;

        public void TakeDamage(FakeGameObject go, CollisionSide damageSide, int damageAmount, HazardType hazardType, DamagePropertyFlags damagePropertyFlags = DamagePropertyFlags.None, bool playWoundAudio = true) {
            Hit = new object?[] { go, damageSide, damageAmount, hazardType, damagePropertyFlags, playWoundAudio };
        }

        private IEnumerator Die(bool nonLethal, DeathTypes deathTypes) {
            Died = new object?[] { nonLethal, deathTypes.ToString() };
            yield break;
        }

        public void CheckDeathCatch() => Checked = true;
    }

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly System.Type[] KillHit = { typeof(FakeGameObject), typeof(CollisionSide), typeof(int), typeof(HazardType) };

    [Fact]
    public void TheCallsTheAddonMadeBefore_FindNothingInGame11() {
        // What LocalCocoon looked up and called before: these are why giving up did nothing.
        Assert.Null(typeof(Hero11).GetMethod("Die", Any, null, new[] { typeof(bool), typeof(bool) }, null));
        Assert.Null(typeof(Hero11).GetMethod("TakeDamage", Any, null, new[] { typeof(FakeGameObject), typeof(CollisionSide), typeof(int), typeof(HazardType), typeof(DamagePropertyFlags) }, null));
        Assert.NotNull(typeof(Hero10).GetMethod("Die", Any, null, new[] { typeof(bool), typeof(bool) }, null));
    }

    [Fact]
    public void TheDeathRoutine_IsFoundAndStartsAnOrdinaryDeath_InBothVersions() {
        var old = new Hero10();
        var die10 = GameCalls.DeathRoutine(typeof(Hero10));
        Assert.NotNull(die10);
        Run(die10!.Invoke(old, GameCalls.OrdinaryDeathArgs(die10)));
        Assert.Equal(new object?[] { false, false }, old.Died);

        var current = new Hero11();
        var die11 = GameCalls.DeathRoutine(typeof(Hero11));
        Assert.NotNull(die11);
        Run(die11!.Invoke(current, GameCalls.OrdinaryDeathArgs(die11)));
        Assert.Equal(new object?[] { false, "Normal" }, current.Died);
    }

    [Fact]
    public void TheKillHit_IsFoundAndGivesEveryOptionalParameterItsDefault_InBothVersions() {
        var source = new FakeGameObject();

        var old = new Hero10();
        var hit10 = GameCalls.WithOptionalRest(typeof(Hero10), "TakeDamage", KillHit);
        Assert.NotNull(hit10);
        hit10!.Invoke(old, GameCalls.ArgsWithDefaults(hit10, source, CollisionSide.other, 999, HazardType.NON_HAZARD));
        Assert.Equal(new object?[] { source, CollisionSide.other, 999, HazardType.NON_HAZARD, DamagePropertyFlags.None }, old.Hit);

        var current = new Hero11();
        var hit11 = GameCalls.WithOptionalRest(typeof(Hero11), "TakeDamage", KillHit);
        Assert.NotNull(hit11);
        hit11!.Invoke(current, GameCalls.ArgsWithDefaults(hit11, source, CollisionSide.other, 999, HazardType.NON_HAZARD));
        Assert.Equal(new object?[] { source, CollisionSide.other, 999, HazardType.NON_HAZARD, DamagePropertyFlags.None, true }, current.Hit);
    }

    [Fact]
    public void TheLastWayToDie_ExistsOnlySinceGame11() {
        Assert.Null(GameCalls.WithOptionalRest(typeof(Hero10), "CheckDeathCatch"));
        var check = GameCalls.WithOptionalRest(typeof(Hero11), "CheckDeathCatch");
        Assert.NotNull(check);
        var hero = new Hero11();
        check!.Invoke(hero, System.Array.Empty<object>());
        Assert.True(hero.Checked);
    }

    public sealed class Overloads {
        public string? Called;

        public void Do(int a, string b) => Called = "required b";
        public void Do(int a, bool b = true, bool c = false) => Called = "two optional";
        public void Do(int a, bool b = true) => Called = "one optional";
        public void Do(ref int a) => Called = "by ref";
        public void Pick(int a, DamagePropertyFlags flags = DamagePropertyFlags.Flame) => Called = "flags " + flags;
    }

    [Fact]
    public void OnlyMethodsWhoseOtherParametersAreOptional_AreChosen_TheShortestFirst() {
        var target = new Overloads();
        var method = GameCalls.WithOptionalRest(typeof(Overloads), "Do", typeof(int));
        Assert.NotNull(method);
        method!.Invoke(target, GameCalls.ArgsWithDefaults(method, 5));
        Assert.Equal("one optional", target.Called);

        Assert.Null(GameCalls.WithOptionalRest(typeof(Overloads), "Do", typeof(long)));
        Assert.Null(GameCalls.WithOptionalRest(typeof(Overloads), "Missing", typeof(int)));

        var pick = GameCalls.WithOptionalRest(typeof(Overloads), "Pick", typeof(int))!;
        pick.Invoke(target, GameCalls.ArgsWithDefaults(pick, 1));
        Assert.Equal("flags Flame", target.Called);
    }

    private static void Run(object? routine) {
        var enumerator = Assert.IsAssignableFrom<IEnumerator>(routine);
        while (enumerator.MoveNext()) {
        }
    }
}
