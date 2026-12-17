using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Prism;

/// <summary>
/// Reach into the game by name — no decompiling, no version checks.
/// Every name accepts alternatives separated by '|' ("scrMarginTracker|scrMistakesManager"),
/// and if none exist Prism looks for the closest rename ("scrTrackerMargin", "AddHits"...).
/// A fuzzy match logs a one-time warning so you know the game renamed something.
/// </summary>
public static class Reflect {
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    const BindingFlags Declared = All | BindingFlags.DeclaredOnly;

    // ---------------- types ----------------
    static Dictionary<string, Type> typeIndex;
    static readonly Dictionary<string, Type> typeCache = new();

    /// <summary>A game type by (short or full) name, e.g. "scrController" or "ADOFAI.LevelEvent". Null if gone.</summary>
    public static Type Type(string names) {
        if(typeCache.TryGetValue(names, out Type hit)) return hit;
        BuildTypeIndex();
        Type found = null;
        foreach(string n in Split(names)) if(typeIndex.TryGetValue(n, out found)) break;
        if(found == null) {
            string wanted = Split(names).First();
            string best = NameMatch.Best(typeIndex.Keys.Where(k => k.IndexOf('.') < 0), ShortName(wanted));
            if(best != null) {
                found = typeIndex[best];
                Log.Warn($"type '{wanted}' not found; using '{best}' (renamed in this game version?)");
            }
        }
        return typeCache[names] = found;
    }

    static void BuildTypeIndex() {
        if(typeIndex != null) return;
        typeIndex = new Dictionary<string, Type>();
        foreach(Assembly a in AppDomain.CurrentDomain.GetAssemblies()) {
            string an = a.GetName().Name;
            bool game = an.StartsWith("Assembly-CSharp") || an == "RDTools" || an.StartsWith("SkyHook") || an.StartsWith("Unity") || an == "DOTween";
            if(!game) continue;
            foreach(Type t in SafeTypes(a)) {
                if(t.FullName == null || t.FullName.IndexOf('<') >= 0) continue;
                typeIndex[t.FullName.Replace('+', '.')] = t;
                if(!typeIndex.ContainsKey(t.Name) || an.StartsWith("Assembly-CSharp")) typeIndex[t.Name] = t;
            }
        }
    }

    // ---------------- fields / properties ----------------
    /// <summary>Read a field or property. Works on instances, and on types for statics: Reflect.Get(typeof(X), "name").</summary>
    public static object Get(object target, string names) {
        Member m = FindMember(target, names);
        return m?.Get(target is Type ? null : target);
    }
    public static T Get<T>(this object target, string names) => Convert<T>(Get(target, names));
    /// <summary>Static member of a game type by names: Reflect.Static&lt;float&gt;("scrConductor", "calibration_i").</summary>
    public static T Static<T>(string typeNames, string memberNames) {
        Type t = Type(typeNames);
        return t == null ? default : Get<T>(t, memberNames);
    }
    public static void Set(this object target, string names, object value) {
        Member m = FindMember(target, names);
        m?.Set(target is Type ? null : target, value);
    }
    /// <summary>Does the member exist (under any alias / rename)?</summary>
    public static bool Has(object target, string names) => FindMember(target, names) != null;

    // ---------------- methods ----------------
    /// <summary>Call a method by name: controller.Call("TogglePauseGame").</summary>
    public static object Call(this object target, string names, params object[] args) {
        Type t = target as Type ?? target?.GetType();
        MethodInfo m = Method(t, names, args.Length);
        if(m == null) return null;
        ParameterInfo[] ps = m.GetParameters();
        object[] full = new object[ps.Length];
        for(int i = 0; i < ps.Length; i++) full[i] = i < args.Length ? args[i] : ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
        return m.Invoke(m.IsStatic ? null : target, full);
    }
    public static T Call<T>(this object target, string names, params object[] args) => Convert<T>(Call(target, names, args));

    static readonly Dictionary<(Type, string, int), MethodInfo> methodCache = new();

    /// <summary>Find a method. paramCount -1 = any; prefers exact count, then the fewest params.</summary>
    public static MethodInfo Method(Type type, string names, int paramCount = -1) {
        if(type == null) return null;
        var key = (type, names, paramCount);
        if(methodCache.TryGetValue(key, out MethodInfo hit)) return hit;
        List<MethodInfo> all = Hierarchy(type).SelectMany(t => t.GetMethods(Declared)).ToList();
        bool Fits(MethodInfo m) => paramCount < 0 || m.GetParameters().Length == paramCount;
        MethodInfo found = null;
        foreach(string n in Split(names)) {
            found = all.Where(m => m.Name == n).OrderBy(m => Fits(m) ? 0 : 1).ThenBy(m => m.GetParameters().Length).FirstOrDefault();
            if(found != null && Fits(found)) break;
            if(found != null && paramCount < 0) break;
        }
        if(found == null) {
            string wanted = Split(names).First();
            string best = NameMatch.Best(all.Where(Fits).Select(m => m.Name).Distinct(), wanted);
            if(best != null) {
                found = all.First(m => m.Name == best && Fits(m));
                Log.Warn($"method '{type.Name}.{wanted}' not found; using '{best}' (renamed in this game version?)");
            }
        }
        return methodCache[key] = found;
    }

    /// <summary>"Type.Method" (with '|' alternatives for either side or the whole thing).</summary>
    public static MethodInfo Method(string target, Type[] args = null) {
        foreach(string whole in Split(target)) {
            int dot = whole.LastIndexOf('.');
            if(dot <= 0) continue;
            Type t = Type(whole.Substring(0, dot));
            if(t == null) continue;
            string name = whole.Substring(dot + 1);
            MethodInfo m = args == null ? Method(t, name) : ExactMethod(t, name, args);
            if(m != null) return m;
        }
        return null;
    }

    static MethodInfo ExactMethod(Type t, string names, Type[] args) {
        foreach(string n in Split(names)) {
            foreach(Type h in Hierarchy(t)) {
                MethodInfo m = h.GetMethod(n, Declared, null, args, null);
                if(m != null) return m;
            }
        }
        return Method(t, names, args.Length);
    }

    // ---------------- internals ----------------
    sealed class Member {
        public FieldInfo F;
        public PropertyInfo P;
        public object Get(object o) {
            try { return F != null ? F.GetValue(o) : P.CanRead ? P.GetValue(o) : null; }
            catch { return null; }
        }
        public void Set(object o, object v) {
            Type want = F?.FieldType ?? P.PropertyType;
            if(v != null && !want.IsInstanceOfType(v)) v = ConvertTo(v, want);
            if(F != null) F.SetValue(o, v);
            else if(P.CanWrite) P.SetValue(o, v);
        }
    }

    static readonly Dictionary<(Type, string), Member> memberCache = new();

    static Member FindMember(object target, string names) {
        Type type = target as Type ?? target?.GetType();
        if(type == null) return null;
        var key = (type, names);
        if(memberCache.TryGetValue(key, out Member hit)) return hit;
        Member found = null;
        foreach(string n in Split(names)) if((found = Exact(type, n)) != null) break;
        if(found == null) {
            string wanted = Split(names).First();
            var candidates = Hierarchy(type).SelectMany(t =>
                t.GetFields(Declared).Select(f => f.Name).Concat(t.GetProperties(Declared).Select(p => p.Name)))
                .Where(n => n.IndexOf('<') < 0).Distinct();
            string best = NameMatch.Best(candidates, wanted);
            if(best != null) {
                found = Exact(type, best);
                Log.Warn($"member '{type.Name}.{wanted}' not found; using '{best}' (renamed in this game version?)");
            }
        }
        return memberCache[key] = found;
    }

    static Member Exact(Type type, string name) {
        foreach(Type t in Hierarchy(type)) {
            FieldInfo f = t.GetField(name, Declared);
            if(f != null) return new Member { F = f };
            PropertyInfo p = t.GetProperties(Declared).FirstOrDefault(x => x.Name == name && x.GetIndexParameters().Length == 0);
            if(p != null) return new Member { P = p };
        }
        return null;
    }

    static IEnumerable<Type> Hierarchy(Type t) {
        for(; t != null; t = t.BaseType) yield return t;
    }

    internal static IEnumerable<Type> SafeTypes(Assembly a) {
        try { return a.GetTypes(); }
        catch(ReflectionTypeLoadException e) { return e.Types.Where(t => t != null); }
        catch { return Array.Empty<Type>(); }
    }

    internal static string[] Split(string names) =>
        names.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray();

    static string ShortName(string n) => n.Substring(n.LastIndexOf('.') + 1);

    internal static T Convert<T>(object v) {
        if(v is T t) return t;
        if(v == null) return default;
        object c = ConvertTo(v, typeof(T));
        return c is T ok ? ok : default;
    }

    /// <summary>Enums convert by NAME (game enums get renumbered between versions); numbers convert normally.</summary>
    internal static object ConvertTo(object v, Type want) {
        try {
            if(want.IsEnum) {
                string name = v is Enum ? v.ToString() : null;
                if(name != null && Enum.IsDefined(want, name)) return Enum.Parse(want, name);
                return Enum.ToObject(want, System.Convert.ToInt64(v));
            }
            if(v is Enum && want == typeof(string)) return v.ToString();
            return System.Convert.ChangeType(v, want);
        } catch { return null; }
    }
}
