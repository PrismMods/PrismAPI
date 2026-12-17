using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Prism;

/// <summary>
/// Your mod. Subclass this (or <see cref="Mod{TSettings}"/> for auto-saved settings)
/// and override what you need. Everything you set up inside <see cref="OnEnable"/>
/// (event handlers, patches, UI, tweens) is undone for you when the mod is disabled.
/// </summary>
public abstract class Mod {
    /// <summary>The running mod (there is exactly one per mod DLL).</summary>
    public static Mod Instance { get; internal set; }

    public string Id => ModInfo.Id;
    public string Name => ModInfo.Name;
    public string Version => ModInfo.Version;
    /// <summary>Folder for your files (settings, caches...). Created on demand.</summary>
    public string Folder {
        get { Directory.CreateDirectory(Runtime.DataPath); return Runtime.DataPath; }
    }
    public bool Enabled { get; private set; }

    /// <summary>Once, when the game starts. Things set up here live until the game quits.</summary>
    protected virtual void OnLoad() { }
    /// <summary>Mod turned on (also right after OnLoad if it starts enabled).</summary>
    protected virtual void OnEnable() { }
    /// <summary>Mod turned off. Prism already undid your events/patches/UI/tweens.</summary>
    protected virtual void OnDisable() { }
    /// <summary>Every frame while enabled.</summary>
    protected virtual void OnUpdate() { }
    /// <summary>The settings screen (UMM's mod panel, or Prism's Ctrl+F10 window on MelonLoader).
    /// Default: auto-generated from your settings fields. Override to draw your own with GUILayout.</summary>
    protected internal virtual void OnSettingsGUI() { }
    /// <summary>Called when the settings screen closes / the game saves.</summary>
    protected internal virtual void OnSaveSettings() { }

    // ---- lifecycle (driven by the loader) ----
    internal Scope LoadScope = new();
    internal Scope EnableScope;

    internal void Load() {
        using(Scope.Use(LoadScope)) Guard("OnLoad", OnLoad);
    }

    internal void SetEnabled(bool on) {
        if(on == Enabled) return;
        if(on) {
            Enabled = true;
            EnableScope = new Scope();
            using(Scope.Use(EnableScope)) {
                Patches.ApplyAll();
                Guard("OnEnable", OnEnable);
            }
        } else {
            Enabled = false;
            Guard("OnDisable", OnDisable);
            EnableScope?.Dispose();
            EnableScope = null;
            Tween.KillAll();
            UI.Clear();
            OnSaveSettings();
        }
    }

    internal void Update() {
        if(Enabled) Guard("OnUpdate", OnUpdate);
    }

    internal void Unload() {
        SetEnabled(false);
        LoadScope.Dispose();
    }

    internal static void Guard(string where, Action a) {
        try { a(); } catch(Exception e) { Log.Error($"{where} threw: {e}"); }
    }

    internal static Type FindModType() {
        Type[] types;
        try { types = typeof(Mod).Assembly.GetTypes(); }
        catch(ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        return types.FirstOrDefault(t => !t.IsAbstract && typeof(Mod).IsAssignableFrom(t));
    }
}

/// <summary>A mod with a settings object that is loaded from / saved to Settings.json automatically,
/// and shown as an auto-generated settings screen. Just declare public fields on TSettings.</summary>
public abstract class Mod<TSettings> : Mod where TSettings : class, new() {
    public static TSettings Settings { get; private set; }

    protected Mod() => Settings = SettingsFile.Load<TSettings>(SettingsPath);
    string SettingsPath => Path.Combine(Folder, "Settings.json");

    /// <summary>Write settings to disk now (it also happens automatically on disable/quit/panel close).</summary>
    public void SaveSettings() => SettingsFile.Save(SettingsPath, Settings);

    protected internal override void OnSettingsGUI() {
        if(SettingsGUI.Draw(Settings)) SettingsChanged();
    }
    protected internal override void OnSaveSettings() => SaveSettings();
    /// <summary>A value was changed from the settings screen.</summary>
    protected virtual void SettingsChanged() { }
}

/// <summary>Owns cleanup actions. Prism pushes a scope around OnLoad/OnEnable so anything
/// registered while it's current gets undone at the right time.</summary>
public sealed class Scope : IDisposable {
    [ThreadStatic] static Scope current;
    public static Scope Current => current;
    readonly List<Action> undo = new();

    /// <summary>Run <paramref name="cleanup"/> when the current scope ends (e.g. mod disabled).</summary>
    public static void OnEnd(Action cleanup) {
        if(current != null) current.undo.Add(cleanup);
    }

    internal static IDisposable Use(Scope s) {
        Scope prev = current;
        current = s;
        return new Restore(() => current = prev);
    }

    public void Dispose() {
        for(int i = undo.Count - 1; i >= 0; i--) Mod.Guard("cleanup", undo[i]);
        undo.Clear();
    }

    sealed class Restore(Action a) : IDisposable { public void Dispose() => a(); }
}

/// <summary>Logging to the loader's log (the loader already prefixes your mod's name).</summary>
public static class Log {
    public static void Info(object msg) => Runtime.Host?.LogInfo(msg?.ToString());
    public static void Warn(object msg) => Runtime.Host?.LogWarn(msg?.ToString());
    public static void Error(object msg) => Runtime.Host?.LogError(msg?.ToString());
}
