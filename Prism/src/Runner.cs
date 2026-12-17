using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;

namespace Prism;

/// <summary>Hidden object that drives Prism every frame (tweens, UI bindings, Game.Update, Mod.OnUpdate).</summary>
internal sealed class Runner : MonoBehaviour {
    internal static Runner I;

    internal static void Ensure() {
        if(I != null) return;
        var go = new GameObject("Prism." + ModInfo.Id);
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        I = go.AddComponent<Runner>();
    }

    internal static Coroutine Run(IEnumerator co) { Ensure(); return I.StartCoroutine(co); }

    void Update() {
        Tween.Tick();
        if(Mod.Instance is { Enabled: true }) Game.Tick();
        Mod.Instance?.Update();
    }

    void OnGUI() => ModMenu.OnGUI();
}

/// <summary>
/// Settings window for MelonLoader (UMM has its own mod panel, Ctrl+F10). Every Prism mod
/// bundles its own Prism, so they share one menu through AppDomain data using only
/// built-in delegate types; the first mod to register draws it. Toggle: Ctrl+F10.
/// </summary>
internal static class ModMenu {
    const string Key = "Prism.ModMenu.v1";
    static bool owner, open;
    static Rect rect = new(40, 40, 520, 600);
    static Vector2 scroll;
    static readonly HashSet<string> expanded = new();

    static string Marker(Mod m) => Path.Combine(m.Folder, "disabled");
    internal static bool SavedEnabled(Mod m) => !File.Exists(Marker(m));

    internal static void Register(Mod m) {
        var list = AppDomain.CurrentDomain.GetData(Key) as ArrayList;
        if(list == null) {
            list = new ArrayList();
            AppDomain.CurrentDomain.SetData(Key, list);
            owner = true;
        }
        list.Add(new object[] {
            m.Name,
            (Func<bool>)(() => m.Enabled),
            (Action<bool>)(on => {
                m.SetEnabled(on);
                try { if(on) File.Delete(Marker(m)); else File.WriteAllText(Marker(m), ""); } catch { }
            }),
            (Action)m.OnSettingsGUI,
            (Action)m.OnSaveSettings,
        });
    }

    internal static void OnGUI() {
        if(!owner) return;
        Event e = Event.current;
        if(e.type == EventType.KeyDown && e.keyCode == KeyCode.F10 && (e.control || e.command)) {
            open = !open;
            if(!open) SaveAll();
            e.Use();
        }
        if(open) rect = GUILayout.Window(Key.GetHashCode(), rect, Window, "Prism mods  (Ctrl+F10)");
    }

    static void Window(int id) {
        var list = AppDomain.CurrentDomain.GetData(Key) as ArrayList;
        scroll = GUILayout.BeginScrollView(scroll);
        foreach(object[] row in list) {
            string name = (string)row[0];
            bool on = ((Func<bool>)row[1])();
            GUILayout.BeginHorizontal();
            bool nowOn = GUILayout.Toggle(on, "", GUILayout.Width(20));
            if(nowOn != on) ((Action<bool>)row[2])(nowOn);
            bool exp = expanded.Contains(name);
            if(GUILayout.Button((exp ? "▼ " : "► ") + name, GUI.skin.label)) {
                if(exp) expanded.Remove(name); else expanded.Add(name);
            }
            GUILayout.EndHorizontal();
            if(exp) {
                GUILayout.BeginVertical(GUI.skin.box);
                try { ((Action)row[3])(); } catch(Exception ex) { GUILayout.Label("settings error: " + ex.Message); }
                GUILayout.EndVertical();
            }
        }
        GUILayout.EndScrollView();
        if(GUILayout.Button("Close")) { open = false; SaveAll(); }
        GUI.DragWindow();
    }

    static void SaveAll() {
        foreach(object[] row in (ArrayList)AppDomain.CurrentDomain.GetData(Key)) {
            try { ((Action)row[4])(); } catch { }
        }
    }
}
