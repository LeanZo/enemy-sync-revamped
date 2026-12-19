using System;
using System.Collections;
using System.Reflection;

namespace EnemySyncRevamped.Core;

/// <summary>
/// Calls into the game that must keep working when a game update changes a method's parameters.
///
/// A call compiled against one game version stops working when an update adds a parameter (even
/// an optional one) or changes a parameter's type: the method the call names no longer exists, and
/// the game throws instead. Game 1.1 did both to the hero's damage and death functions, so giving
/// up while downed silently did nothing. These find the method by its shape instead.
/// </summary>
public static class GameCalls {
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// The instance method called <paramref name="name"/> whose first parameters take
    /// <paramref name="leading"/> and whose other parameters are all optional (the one with the
    /// fewest of them). Null if there is none.
    /// </summary>
    public static MethodInfo? WithOptionalRest(Type type, string name, params Type[] leading) {
        MethodInfo? best = null;
        foreach (var method in type.GetMethods(Instance)) {
            if (method.Name != name || method.IsGenericMethodDefinition) continue;
            var parameters = method.GetParameters();
            if (parameters.Length < leading.Length) continue;
            bool fits = true;
            for (int i = 0; i < parameters.Length && fits; i++) {
                fits = i < leading.Length ? Accepts(parameters[i].ParameterType, leading[i]) : parameters[i].HasDefaultValue;
            }
            if (fits && (best == null || parameters.Length < best.GetParameters().Length)) best = method;
        }
        return best;
    }

    /// <summary>The arguments for <paramref name="method"/>: <paramref name="leading"/>, then every optional parameter at its default.</summary>
    public static object?[] ArgsWithDefaults(MethodInfo method, params object?[] leading) {
        var parameters = method.GetParameters();
        var args = new object?[parameters.Length];
        for (int i = 0; i < parameters.Length; i++) {
            args[i] = i < leading.Length ? leading[i] : DefaultOf(parameters[i]);
        }
        return args;
    }

    /// <summary>
    /// The hero's death routine (HeroController.Die): (bool nonLethal, bool frostDeath) up to game
    /// 1.0, (bool nonLethal, DeathTypes deathType) since 1.1. Null if neither shape is there.
    /// </summary>
    public static MethodInfo? DeathRoutine(Type hero) {
        foreach (var method in hero.GetMethods(Instance)) {
            if (method.Name != "Die" || !typeof(IEnumerator).IsAssignableFrom(method.ReturnType)) continue;
            var parameters = method.GetParameters();
            if (parameters.Length != 2 || parameters[0].ParameterType != typeof(bool)) continue;
            var kind = parameters[1].ParameterType;
            if (kind == typeof(bool) || kind.IsEnum) return method;
        }
        return null;
    }

    /// <summary>The arguments for an ordinary, lethal death with <see cref="DeathRoutine"/>.</summary>
    public static object[] OrdinaryDeathArgs(MethodInfo deathRoutine) {
        var kind = deathRoutine.GetParameters()[1].ParameterType;
        object how = kind == typeof(bool) ? false : OrdinaryValue(kind);
        return new[] { false, how };
    }

    private static object OrdinaryValue(Type kind) {
        return Enum.IsDefined(kind, "Normal") ? Enum.Parse(kind, "Normal") : Enum.ToObject(kind, 0);
    }

    private static bool Accepts(Type parameter, Type argument) {
        if (parameter.IsByRef) return false;
        return parameter == argument || (!argument.IsValueType && parameter.IsAssignableFrom(argument));
    }

    private static object? DefaultOf(ParameterInfo parameter) {
        object? value = parameter.DefaultValue;
        var type = parameter.ParameterType;
        if (value == null || value is DBNull || value is Missing) return type.IsValueType ? Activator.CreateInstance(type) : null;
        // Enum defaults can come back as their number.
        if (type.IsEnum && value.GetType() != type) return Enum.ToObject(type, value);
        return value;
    }
}
