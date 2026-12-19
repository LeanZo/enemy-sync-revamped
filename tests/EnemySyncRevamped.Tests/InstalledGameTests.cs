using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using EnemySyncRevamped.Core;
using Mono.Cecil;
using Xunit;
using Xunit.Abstractions;

namespace EnemySyncRevamped.Tests;

/// <summary>
/// Checks the addon against the game installed on this computer, so a game update that breaks it
/// shows up here instead of in someone's game. Where the game (or the built addon) is not found,
/// for example on a build server, these tests say so in their output and check nothing.
///
/// The game folder is the default Steam one, or the folder in the SILKSONG_MANAGED environment
/// variable. The addon is bin/Release/netstandard2.1/EnemySyncRevamped.dll (build it first), or
/// the file in ENEMYSYNC_DLL.
/// </summary>
public class InstalledGameTests {
    private readonly ITestOutputHelper _output;

    public InstalledGameTests(ITestOutputHelper output) {
        _output = output;
    }

    private static readonly string? Managed = FindManaged();
    private static readonly Lazy<Assembly?> GameCode = new(LoadGameCode);

    private static string? FindManaged() {
        string? folder = Environment.GetEnvironmentVariable("SILKSONG_MANAGED");
        if (string.IsNullOrEmpty(folder)) {
            folder = @"C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong\Hollow Knight Silksong_Data\Managed";
        }
        return File.Exists(Path.Combine(folder, "Assembly-CSharp.dll")) ? folder : null;
    }

    private static Assembly? LoadGameCode() {
        if (Managed == null) return null;
        var context = new AssemblyLoadContext("installed-game");
        context.Resolving += (ctx, name) => {
            string path = Path.Combine(Managed, name.Name + ".dll");
            return File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
        };
        return context.LoadFromAssemblyPath(Path.Combine(Managed, "Assembly-CSharp.dll"));
    }

    private Assembly? Game() {
        var game = GameCode.Value;
        if (game == null) _output.WriteLine("Silksong is not installed here: nothing checked.");
        return game;
    }

    private static Type GameType(Assembly game, string name) => game.GetType(name, throwOnError: true)!;

    [Fact]
    public void TheHerosDeathRoutine_IsFound() {
        var game = Game();
        if (game == null) return;
        var hero = GameType(game, "HeroController");
        var die = GameCalls.DeathRoutine(hero);
        Assert.NotNull(die);
        var args = GameCalls.OrdinaryDeathArgs(die!);
        var parameters = die!.GetParameters();
        Assert.Equal(parameters.Length, args.Length);
        for (int i = 0; i < args.Length; i++) Assert.IsType(parameters[i].ParameterType, args[i]);
        _output.WriteLine($"{die} with ({string.Join(", ", args)})");
    }

    [Fact]
    public void TheKillHit_IsFound() {
        var game = Game();
        if (game == null) return;
        var hero = GameType(game, "HeroController");
        var gameObject = hero.GetMethod("get_gameObject")!.ReturnType;
        var side = GameType(game, "GlobalEnums.CollisionSide");
        var hazard = GameType(game, "GlobalEnums.HazardType");
        var hit = GameCalls.WithOptionalRest(hero, "TakeDamage", gameObject, side, typeof(int), hazard);
        Assert.NotNull(hit);
        var args = GameCalls.ArgsWithDefaults(hit!, null, Enum.Parse(side, "other"), 999, Enum.Parse(hazard, "NON_HAZARD"));
        var parameters = hit!.GetParameters();
        Assert.Equal(parameters.Length, args.Length);
        for (int i = 1; i < args.Length; i++) Assert.IsType(parameters[i].ParameterType, args[i]);
        _output.WriteLine($"{hit} with ({string.Join(", ", args.Skip(1))})");
    }

    [Fact]
    public void EveryDirectHitAction_IsStoppedForCopies() {
        var game = Game();
        if (game == null) return;
        var action = GameType(game, "HutongGames.PlayMaker.Actions.DamageHeroDirectly").BaseType!;
        Assert.Equal("FsmStateAction", action.Name);
        var stopped = game.GetTypes().Where(t => action.IsAssignableFrom(t) && HeroAttacks.IsDirectHeroDamage(t.Name)).ToList();
        _output.WriteLine(string.Join(", ", stopped.Select(t => t.Name)));
        Assert.Contains(stopped, t => t.Name == "DamageHeroDirectlyV3");
        foreach (var type in stopped) {
            Assert.NotNull(type.GetMethod("OnEnter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
        }
        // Nothing else in the game hurts the hero "directly" under another name that a copy could still use.
        var others = game.GetTypes().Where(t => action.IsAssignableFrom(t) && !HeroAttacks.IsDirectHeroDamage(t.Name)
                                                && t.Name.Contains("DamageHero", StringComparison.Ordinal) && t.Name.Contains("Direct", StringComparison.Ordinal));
        Assert.Empty(others);
    }

    /// <summary>
    /// What the addon finds by name since game 1.1 (so it still runs on older games) is there, with
    /// the type the addon expects. A wrong name here would silently do nothing in the game.
    /// </summary>
    [Fact]
    public void EveryNameTheAddonLooksUpForGame11_IsFound() {
        var game = Game();
        if (game == null) return;
        var hero = GameType(game, "HeroController");
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // LocalCocoon's damage rules.
        Assert.Equal(typeof(bool), hero.GetField("blockDamage", any)?.FieldType);
        var pearl = GameCalls.WithOptionalRest(hero, "IsDeepPearlActive");
        Assert.Equal(typeof(bool), pearl?.ReturnType);
        Assert.True(Enum.IsDefined(GameType(game, "GlobalEnums.DamagePropertyFlags"), "HazardDamageOverride"));
        Assert.NotNull(GameCalls.WithOptionalRest(hero, "CheckDeathCatch"));

        // The revive's motion reset (private in the game).
        Assert.NotNull(GameCalls.WithOptionalRest(hero, "ResetMotion"));

        // The ignore-block setting carried with teammates' hits.
        Assert.Equal(typeof(bool), GameType(game, "HitInstance").GetField("IgnoreBlock")?.FieldType);

        // The bench revival stopped while teammates are in the room.
        var respawn = game.GetType("RespawnEnemyInScene");
        Assert.NotNull(respawn);
        Assert.NotNull(respawn!.GetMethod("Respawn", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null));

        // Hero setters a copy must not use on the local hero (Patches/HeroGatePatches.cs): the
        // prefixes take the game's parameters by name.
        var gameObject = hero.GetMethod("get_gameObject")!.ReturnType;
        AssertParameters(hero.GetMethod("SetBlockDamage", any, null, new[] { typeof(bool) }, null), "block");
        AssertParameters(hero.GetMethod("SetHeroDeathPrefabOverride", any, null, new[] { gameObject }, null), "prefab");
        var doors = game.GetType("HutongGames.PlayMaker.Actions.SetHeroSceneTransitionBlock");
        Assert.NotNull(doors);
        foreach (var field in new[] { "setBlocked", "resetOnExit" }) {
            Assert.Equal("FsmBool", doors!.GetField(field, any | BindingFlags.DeclaredOnly)?.FieldType.Name);
        }
        Assert.NotNull(doors!.GetMethod("OnEnter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
        Assert.NotNull(doors.GetMethod("OnExit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
        var invincible = game.GetType("HutongGames.PlayMaker.Actions.SetHeroInvincibilityV2");
        Assert.NotNull(invincible);
        Assert.Equal("FsmBool", invincible!.GetField("Invincible", any | BindingFlags.DeclaredOnly)?.FieldType.Name);
        Assert.NotNull(invincible.GetMethod("OnEnter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));

        // The new child picker whose choice is shared.
        var picker = game.GetType("HutongGames.PlayMaker.Actions.GetRandomFromChildList");
        Assert.NotNull(picker);
        Assert.Equal("FsmOwnerDefault", picker!.GetField("Target", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)?.FieldType.Name);
        Assert.NotNull(picker.GetMethod("OnEnter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
    }

    private static void AssertParameters(MethodInfo? method, params string[] names) {
        Assert.NotNull(method);
        Assert.Equal(names, method!.GetParameters().Select(p => p.Name).ToArray());
    }

    /// <summary>
    /// Every game type, method and field the built addon uses is still there, and every Harmony
    /// patch still finds exactly one game method whose parameters match the patch's.
    /// </summary>
    [Fact]
    public void TheAddon_OnlyUsesWhatTheInstalledGameHas() {
        if (Managed == null) {
            _output.WriteLine("Silksong is not installed here: nothing checked.");
            return;
        }
        string? dll = FindAddon();
        if (dll == null) {
            _output.WriteLine("The addon is not built (bin/Release/netstandard2.1/EnemySyncRevamped.dll): nothing checked.");
            return;
        }
        var problems = AddonCheck.Run(Managed, dll, out int members, out int patches);
        _output.WriteLine($"{dll}: {members} game members used, {patches} patches checked");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(members > 100 && patches > 30, "the check found too little to be real");
    }

    private static string? FindAddon() {
        string? path = Environment.GetEnvironmentVariable("ENEMYSYNC_DLL");
        if (!string.IsNullOrEmpty(path)) return File.Exists(path) ? path : null;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "EnemySyncRevamped.csproj"))) dir = dir.Parent;
        if (dir == null) return null;
        path = Path.Combine(dir.FullName, "bin", "Release", "netstandard2.1", "EnemySyncRevamped.dll");
        return File.Exists(path) ? path : null;
    }
}

/// <summary>Reads the built addon with Mono.Cecil and checks it against the game's assemblies.</summary>
internal static class AddonCheck {
    public static List<string> Run(string managed, string addonPath, out int members, out int patches) {
        var problems = new List<string>();
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(managed);
        resolver.AddSearchDirectory(Path.GetDirectoryName(addonPath)!);
        var repo = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(addonPath)!, "..", "..", ".."));
        if (Directory.Exists(Path.Combine(repo, "lib"))) resolver.AddSearchDirectory(Path.Combine(repo, "lib"));
        using var addon = ModuleDefinition.ReadModule(addonPath, new ReaderParameters { AssemblyResolver = resolver });

        bool IsGame(TypeReference type) {
            while (type.DeclaringType != null) type = type.DeclaringType;
            type = type.GetElementType();
            string name = type.Scope is AssemblyNameReference a ? a.Name : type.Scope?.Name ?? "";
            if (name is "mscorlib" or "netstandard" || name.StartsWith("System") || name.StartsWith("Microsoft")) return false;
            return File.Exists(Path.Combine(managed, name + ".dll"));
        }

        foreach (var type in addon.GetTypeReferences()) {
            if (IsGame(type) && type.Resolve() == null) problems.Add("missing type " + type.FullName);
        }
        members = 0;
        foreach (var member in addon.GetMemberReferences()) {
            if (member.DeclaringType == null || !IsGame(member.DeclaringType)) continue;
            members++;
            object? found = member switch {
                MethodReference m => m.Resolve(),
                FieldReference f => f.Resolve(),
                _ => member
            };
            if (found == null) problems.Add("missing " + member.FullName);
        }

        patches = 0;
        foreach (var type in addon.GetTypes()) {
            var attributes = type.CustomAttributes.Where(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch").ToList();
            if (attributes.Count == 0) continue;
            if (type.Methods.Any(m => m.Name is "TargetMethods" or "TargetMethod")) continue; // found at run time
            var classTarget = Target(attributes);
            var patchMethods = type.Methods.Where(m => m.Name is "Prefix" or "Postfix" or "Finalizer" || m.CustomAttributes.Any(a => a.AttributeType.Name is "HarmonyPrefix" or "HarmonyPostfix")).ToList();
            foreach (var patch in patchMethods) {
                var target = Target(patch.CustomAttributes.Where(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch").ToList(), classTarget);
                patches++;
                string where = $"{type.Name}.{patch.Name}";
                var declaring = target.Type?.Resolve();
                if (declaring == null) {
                    problems.Add($"{where}: target type {target.Type?.FullName} not found");
                    continue;
                }
                var candidates = Candidates(declaring, target);
                if (candidates.Count != 1) {
                    problems.Add($"{where}: {declaring.Name}.{target.Name} matches {candidates.Count} methods");
                    continue;
                }
                CheckParameters(where, patch, candidates[0], problems);
            }
        }
        return problems;
    }

    private record struct PatchTarget(TypeReference? Type, string? Name, List<TypeReference>? Args, int Kind);

    private static PatchTarget Target(List<CustomAttribute> attributes, PatchTarget inherited = default) {
        var target = inherited;
        foreach (var attribute in attributes) {
            foreach (var argument in attribute.ConstructorArguments) {
                switch (argument.Value) {
                    case TypeReference t: target.Type = t; break;
                    case string s: target.Name = s; break;
                    case CustomAttributeArgument[] list when list.All(x => x.Value is TypeReference):
                        target.Args = list.Select(x => (TypeReference)x.Value).ToList();
                        break;
                    case int i when argument.Type.FullName == "HarmonyLib.MethodType": target.Kind = i; break;
                }
            }
        }
        return target;
    }

    private static IEnumerable<TypeDefinition> SelfAndBases(TypeDefinition? type) {
        while (type != null) {
            yield return type;
            type = type.BaseType?.Resolve();
        }
    }

    private static List<MethodDefinition> Candidates(TypeDefinition declaring, PatchTarget target) {
        List<MethodDefinition> found;
        if (target.Kind is 1 or 2) {
            found = SelfAndBases(declaring).SelectMany(t => t.Properties).Where(p => p.Name == target.Name)
                .Select(p => target.Kind == 1 ? p.GetMethod : p.SetMethod).Where(m => m != null).Take(1).ToList()!;
        } else if (target.Kind is 3 or 4) {
            found = declaring.Methods.Where(m => m.IsConstructor && m.IsStatic == (target.Kind == 4)).ToList();
        } else {
            found = new List<MethodDefinition>();
            foreach (var type in SelfAndBases(declaring)) {
                found = type.Methods.Where(m => m.Name == target.Name).ToList();
                if (found.Count > 0) break;
            }
        }
        if (target.Args != null) {
            found = found.Where(m => m.Parameters.Count == target.Args.Count &&
                                     m.Parameters.Select((p, i) => p.ParameterType.GetElementType().FullName == target.Args[i].GetElementType().FullName).All(x => x)).ToList();
        }
        return found;
    }

    private static void CheckParameters(string where, MethodDefinition patch, MethodDefinition target, List<string> problems) {
        foreach (var parameter in patch.Parameters) {
            string name = parameter.Name;
            if (name is "__state" or "__args" or "__originalMethod" or "__runOriginal" or "__exception" or "__result") continue;
            if (name == "__instance") {
                if (target.IsStatic) problems.Add($"{where}: __instance on a static method");
                continue;
            }
            if (name.StartsWith("___")) {
                string field = name.Substring(3);
                if (!SelfAndBases(target.DeclaringType).Any(t => t.Fields.Any(f => f.Name == field))) problems.Add($"{where}: no field {field}");
                continue;
            }
            if (name.StartsWith("__") && int.TryParse(name.Substring(2), out int index)) {
                if (index >= target.Parameters.Count) problems.Add($"{where}: {name} out of range");
                continue;
            }
            var match = target.Parameters.FirstOrDefault(p => p.Name == name);
            if (match == null) {
                problems.Add($"{where}: the game's {target.DeclaringType.Name}.{target.Name} has no parameter '{name}'");
                continue;
            }
            string want = match.ParameterType.GetElementType().FullName, have = parameter.ParameterType.GetElementType().FullName;
            if (want != have && have != "System.Object") problems.Add($"{where}: '{name}' is {have}, the game has {want}");
        }
    }
}
