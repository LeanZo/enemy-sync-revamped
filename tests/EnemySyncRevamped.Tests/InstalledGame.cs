using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace EnemySyncRevamped.Tests;

/// <summary>
/// The game installed on this computer and the built addon, loaded side by side as in the game.
///
/// The game folder is the default Steam one, or the folder in the SILKSONG_MANAGED environment
/// variable. The addon is bin/Release/netstandard2.1/EnemySyncRevamped.dll (build it first), or
/// the file in ENEMYSYNC_DLL. There is no engine in a test, so Unity's calls into it are replaced, in
/// memory, by ones that do nothing.
/// </summary>
internal static class InstalledGame {
    /// <summary>The folder with the game's code, or null if the game is not installed.</summary>
    public static readonly string? Managed = FindManaged();

    /// <summary>The built addon's file, or null if it is not built.</summary>
    public static readonly string? AddonFile = FindAddon();

    private static readonly Together Context = new();
    private static readonly Lazy<Assembly?> GameCode = new(() =>
        Managed == null ? null : Context.LoadFromAssemblyPath(Path.Combine(Managed, "Assembly-CSharp.dll")));

    private static readonly Lazy<Assembly?> AddonCode = new(() =>
        Managed == null || AddonFile == null ? null : Context.LoadFromStream(WithGameAccess(AddonFile)));

    private sealed class Together : AssemblyLoadContext {
        public Together() : base("installed-game") { }

        protected override Assembly? Load(AssemblyName name) {
            // The mod loader uses Unity too, so it belongs with the game and not with the tests.
            if (name.Name == "BepInEx") return LoadFromAssemblyPath(Path.Combine(AppContext.BaseDirectory, "BepInEx.dll"));
            if (Managed == null || !name.Name!.StartsWith("UnityEngine", StringComparison.Ordinal)) return null;
            string path = Path.Combine(Managed, name.Name + ".dll");
            if (!File.Exists(path)) return null;
            return name.Name.EndsWith("Module", StringComparison.Ordinal) ? LoadFromStream(WithoutEngine(path)) : LoadFromAssemblyPath(path);
        }
    }

    static InstalledGame() {
        // What neither the tests nor .NET itself bring: the game's own libraries.
        Context.Resolving += (context, name) => {
            string path = Path.Combine(Managed ?? "", name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
    }

    public static Assembly? Code => GameCode.Value;
    public static Assembly? Addon => AddonCode.Value;

    private static string? FindManaged() {
        string? folder = Environment.GetEnvironmentVariable("SILKSONG_MANAGED");
        if (string.IsNullOrEmpty(folder)) {
            folder = @"C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong\Hollow Knight Silksong_Data\Managed";
        }
        return File.Exists(Path.Combine(folder, "Assembly-CSharp.dll")) ? folder : null;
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

    /// <summary>
    /// The addon reads some private fields of the game directly. The game's runtime (Mono) lets it, and
    /// .NET does too when the addon carries this attribute. (Read from memory: the file stays free for the next build.)
    /// </summary>
    private static Stream WithGameAccess(string path) {
        using var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(path)));
        var text = module.TypeSystem.String;
        var attribute = new TypeDefinition("System.Runtime.CompilerServices", "IgnoresAccessChecksToAttribute",
            Mono.Cecil.TypeAttributes.Class | Mono.Cecil.TypeAttributes.NotPublic, module.ImportReference(typeof(Attribute)));
        var constructor = new MethodDefinition(".ctor", Mono.Cecil.MethodAttributes.Public | Mono.Cecil.MethodAttributes.HideBySig
            | Mono.Cecil.MethodAttributes.SpecialName | Mono.Cecil.MethodAttributes.RTSpecialName, module.TypeSystem.Void);
        constructor.Parameters.Add(new ParameterDefinition("assembly", Mono.Cecil.ParameterAttributes.None, text));
        constructor.Body.GetILProcessor().Emit(OpCodes.Ret);
        attribute.Methods.Add(constructor);
        module.Types.Add(attribute);
        foreach (string game in new[] { "Assembly-CSharp", "PlayMaker" }) {
            module.Assembly.CustomAttributes.Add(new CustomAttribute(constructor) { ConstructorArguments = { new CustomAttributeArgument(text, game) } });
        }
        return Written(module);
    }

    /// <summary>Every call into the engine returns nothing (0, false, null).</summary>
    private static Stream WithoutEngine(string path) {
        using var module = ModuleDefinition.ReadModule(path);
        foreach (var method in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.IsInternalCall).ToList()) {
            method.ImplAttributes = Mono.Cecil.MethodImplAttributes.IL | Mono.Cecil.MethodImplAttributes.Managed;
            var body = method.Body = new Mono.Cecil.Cil.MethodBody(method) { InitLocals = true };
            var il = body.GetILProcessor();
            if (method.ReturnType.FullName != "System.Void") {
                body.Variables.Add(new VariableDefinition(method.ReturnType));
                il.Emit(OpCodes.Ldloc_0);
            }
            il.Emit(OpCodes.Ret);
        }
        return Written(module);
    }

    private static Stream Written(ModuleDefinition module) {
        var stream = new MemoryStream();
        module.Write(stream);
        stream.Position = 0;
        return stream;
    }
}
