using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;

namespace Prism;

/// <summary>Nicer name for a settings field on the auto settings screen.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class LabelAttribute(string text) : Attribute { public string Text { get; } = text; }

/// <summary>Hide a public settings field from the auto settings screen (still saved).</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class HiddenAttribute : Attribute { }

internal static class SettingsFile {
    static readonly JsonSerializerSettings Json = new() {
        Formatting = Formatting.Indented,
        ObjectCreationHandling = ObjectCreationHandling.Replace, // lists/arrays from the file replace defaults
        Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() },
    };

    public static T Load<T>(string path) where T : class, new() {
        try {
            if(File.Exists(path)) return JsonConvert.DeserializeObject<T>(File.ReadAllText(path), Json) ?? new T();
        } catch(Exception e) {
            Log.Warn($"Settings.json unreadable, using defaults ({e.Message}); old file kept as Settings.json.bad");
            try { File.Copy(path, path + ".bad", true); } catch { }
        }
        return new T();
    }

    public static void Save(string path, object value) {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(value, Json));
            if(File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        } catch(Exception e) {
            Log.Error($"couldn't save settings: {e.Message}");
        }
    }
}

/// <summary>
/// Draws any settings object with IMGUI from its public fields:
/// bool → toggle, number + [Range] → slider, number → text box, string → text box,
/// enum → buttons, KeyCode → "press a key", Color → RGBA sliders. Use [Header], [Tooltip],
/// [Label], [Hidden] to shape it. Returns true if anything changed.
/// </summary>
public static class SettingsGUI {
    static string listening; // field currently waiting for a key press

    public static bool Draw(object settings) {
        if(settings == null) return false;
        bool changed = false;
        foreach(FieldInfo f in settings.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)) {
            if(f.IsDefined(typeof(HiddenAttribute)) || f.IsInitOnly) continue;
            if(f.GetCustomAttribute<HeaderAttribute>() is { } h) {
                GUILayout.Space(8);
                GUILayout.Label($"<b>{h.header}</b>");
            }
            string label = f.GetCustomAttribute<LabelAttribute>()?.Text ?? Pretty(f.Name);
            string tip = f.GetCustomAttribute<TooltipAttribute>()?.tooltip;
            object before = f.GetValue(settings);
            object after = Field(f, label, tip, before);
            if(!Equals(before, after)) { f.SetValue(settings, after); changed = true; }
        }
        return changed;
    }

    static object Field(FieldInfo f, string label, string tip, object v) {
        Type t = f.FieldType;
        var content = new GUIContent(label, tip);
        RangeAttribute range = f.GetCustomAttribute<RangeAttribute>();

        if(t == typeof(bool)) return GUILayout.Toggle((bool)v, " " + label);

        GUILayout.BeginHorizontal();
        GUILayout.Label(content, GUILayout.Width(200));
        object result = v;
        if(t == typeof(KeyCode)) {
            string id = f.DeclaringType.FullName + f.Name;
            bool waiting = listening == id;
            if(GUILayout.Button(waiting ? "press a key…" : v.ToString(), GUILayout.Width(160))) listening = waiting ? null : id;
            if(waiting && Event.current.isKey && Event.current.type == EventType.KeyDown) {
                result = Event.current.keyCode == KeyCode.Escape ? KeyCode.None : Event.current.keyCode;
                listening = null;
            }
        } else if(t.IsEnum) {
            string[] names = Enum.GetNames(t);
            int i = Array.IndexOf(names, v.ToString());
            int n = GUILayout.SelectionGrid(i, names, Math.Min(names.Length, 4));
            if(n != i) result = Enum.Parse(t, names[n]);
        } else if((t == typeof(float) || t == typeof(int) || t == typeof(double)) && range != null) {
            float cur = Convert.ToSingle(v);
            float nv = GUILayout.HorizontalSlider(cur, range.min, range.max, GUILayout.Width(200));
            GUILayout.Label(t == typeof(int) ? ((int)Math.Round(nv)).ToString() : nv.ToString("0.##"), GUILayout.Width(50));
            if(nv != cur) result = t == typeof(int) ? (object)(int)Math.Round(nv) : t == typeof(double) ? (double)nv : nv;
        } else if(t == typeof(float) || t == typeof(int) || t == typeof(double) || t == typeof(string)) {
            string s = GUILayout.TextField(v?.ToString() ?? "", GUILayout.Width(200));
            if(s != (v?.ToString() ?? "")) {
                if(t == typeof(string)) result = s;
                else if(t == typeof(int) && int.TryParse(s, out int iv)) result = iv;
                else if(t == typeof(float) && float.TryParse(s, out float fv)) result = fv;
                else if(t == typeof(double) && double.TryParse(s, out double dv)) result = dv;
            }
        } else if(t == typeof(Color)) {
            Color c = (Color)v;
            GUILayout.BeginVertical();
            c.r = GUILayout.HorizontalSlider(c.r, 0, 1, GUILayout.Width(200));
            c.g = GUILayout.HorizontalSlider(c.g, 0, 1, GUILayout.Width(200));
            c.b = GUILayout.HorizontalSlider(c.b, 0, 1, GUILayout.Width(200));
            c.a = GUILayout.HorizontalSlider(c.a, 0, 1, GUILayout.Width(200));
            GUILayout.EndVertical();
            result = c;
        } else {
            GUILayout.Label($"({t.Name}: edit Settings.json)");
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        return result;
    }

    /// <summary>"showComboText" → "Show Combo Text".</summary>
    public static string Pretty(string name) {
        var sb = new System.Text.StringBuilder();
        for(int i = 0; i < name.Length; i++) {
            char c = name[i];
            if(c == '_') { sb.Append(' '); continue; }
            if(i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1]) && name[i - 1] != '_') sb.Append(' ');
            sb.Append(i == 0 ? char.ToUpperInvariant(c) : c);
        }
        return sb.ToString();
    }
}
