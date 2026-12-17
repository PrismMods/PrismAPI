using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace Prism;

/// <summary>Base for [Prefix]/[Postfix]. Target is "Type.Method"; '|' separates alternatives
/// ("scrController.Hit|scrPlayer.Hit"), and renames are found automatically.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public abstract class PatchAttribute : Attribute {
    public string Target { get; }
    /// <summary>Pick an overload by parameter types. Leave null for "the obvious one".</summary>
    public Type[] Args { get; set; }
    /// <summary>Lower runs earlier among mods patching the same method. Default 400 (Harmony normal).</summary>
    public int Priority { get; set; } = -1;
    protected PatchAttribute(string target) => Target = target;
    protected PatchAttribute(Type type, string method) => Target = type.FullName + "." + method;
}

/// <summary>Runs BEFORE the game method. Return false (from a bool method) to skip the original.
/// Harmony parameters work: __instance, __result, __0, ___privateField, ref args...</summary>
public sealed class PrefixAttribute : PatchAttribute {
    public PrefixAttribute(string target) : base(target) { }
    public PrefixAttribute(Type type, string method) : base(type, method) { }
}

/// <summary>Runs AFTER the game method. Take `ref T __result` to change its return value.</summary>
public sealed class PostfixAttribute : PatchAttribute {
    public PostfixAttribute(string target) : base(target) { }
    public PostfixAttribute(Type type, string method) : base(type, method) { }
}

/// <summary>
/// Patching. Normally you never call this: every static [Prefix]/[Postfix] method and every
/// Harmony [HarmonyPatch] class in your mod is applied when the mod enables and removed when
/// it disables. A patch whose target doesn't exist in this game version is skipped with a warning.
/// </summary>
public static class Patches {
    static HarmonyLib.Harmony harmony;
    /// <summary>Your mod's Harmony instance, if you want raw Harmony.</summary>
    public static HarmonyLib.Harmony Harmony => harmony ??= new HarmonyLib.Harmony("prism." + ModInfo.Id);

    /// <summary>Patch at runtime: Patches.Prefix("scrController.Hit", MyStaticMethod).</summary>
    public static bool Prefix(string target, Delegate staticMethod) => Apply(target, null, staticMethod.Method, true, -1);
    public static bool Postfix(string target, Delegate staticMethod) => Apply(target, null, staticMethod.Method, false, -1);

    internal static void ApplyAll() {
        int ok = 0, failed = 0;
        foreach(Type t in Reflect.SafeTypes(typeof(Patches).Assembly)) {
            if(t.Namespace == "Prism" || t.Namespace?.StartsWith("Prism.") == true) continue;
            if(t.IsDefined(typeof(HarmonyPatch), false)) {
                try { Harmony.CreateClassProcessor(t).Patch(); ok++; }
                catch(Exception e) { failed++; Log.Warn($"skipped patch class {t.Name}: {e.InnerException?.Message ?? e.Message}"); }
                continue;
            }
            foreach(MethodInfo m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) {
                foreach(PatchAttribute a in m.GetCustomAttributes<PatchAttribute>()) {
                    if(Apply(a.Target, a.Args, m, a is PrefixAttribute, a.Priority)) ok++;
                    else failed++;
                }
            }
        }
        if(ok + failed > 0) Log.Info($"patches: {ok} applied" + (failed > 0 ? $", {failed} skipped (see warnings)" : ""));
        Scope.OnEnd(() => Unpatch(Harmony));
    }

    static bool Apply(string target, Type[] args, MethodInfo patch, bool prefix, int priority) {
        if(!patch.IsStatic) {
            Log.Warn($"patch {patch.Name} must be static");
            return false;
        }
        MethodBase original = Reflect.Method(target, args);
        if(original == null) {
            Log.Warn($"patch {patch.DeclaringType?.Name}.{patch.Name}: '{target}' doesn't exist in this game version — skipped");
            return false;
        }
        try {
            var hm = new HarmonyMethod(patch);
            if(priority >= 0) hm.priority = priority;
            if(prefix) Harmony.Patch(original, prefix: hm);
            else Harmony.Patch(original, postfix: hm);
            return true;
        } catch(Exception e) {
            Log.Warn($"patch {patch.Name} → {original.DeclaringType?.Name}.{original.Name} failed: {e.InnerException?.Message ?? e.Message}");
            return false;
        }
    }

    // UnpatchSelf (newer HarmonyX) vs UnpatchAll(id) (older): call whichever exists.
    internal static void Unpatch(HarmonyLib.Harmony h) {
        if(h == null) return;
        MethodInfo self = typeof(HarmonyLib.Harmony).GetMethod("UnpatchSelf", Type.EmptyTypes);
        if(self != null) self.Invoke(h, null);
        else typeof(HarmonyLib.Harmony).GetMethod("UnpatchAll", new[] { typeof(string) })?.Invoke(h, new object[] { h.Id });
    }
}
