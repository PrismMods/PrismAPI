using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine.Networking;

namespace Prism;

/// <summary>
/// Auto-update from GitHub releases. Turn it on by adding &lt;ModRepo&gt;owner/repo&lt;/ModRepo&gt;
/// to your .csproj, and attach the dist/&lt;ModId&gt;.zip that the build makes to each release
/// (tag = version, e.g. "1.2.0" or "v1.2.0"). Players get the new DLL on their next launch.
/// Players can opt out by creating a file named "no-auto-update" in the mod's folder.
/// </summary>
public static class Updater {
    /// <summary>Set by the updater when a newer version was installed this session.</summary>
    public static string InstalledVersion { get; private set; }

    internal static void Check() {
        CleanupOld();
        if(string.IsNullOrEmpty(ModInfo.Repo)) return;
        if(File.Exists(Path.Combine(Runtime.DataPath, "no-auto-update"))) return;
        Runner.Run(Run());
    }

    static string DllPath {
        get {
            string loc = typeof(Updater).Assembly.Location;
            return !string.IsNullOrEmpty(loc) && loc.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? loc : Runtime.Host.DllPath;
        }
    }

    static void CleanupOld() {
        try { if(File.Exists(DllPath + ".old")) File.Delete(DllPath + ".old"); } catch { }
    }

    static IEnumerator Run() {
        using var api = UnityWebRequest.Get($"https://api.github.com/repos/{ModInfo.Repo}/releases/latest");
        api.SetRequestHeader("User-Agent", "Prism-ModUpdater");
        api.SetRequestHeader("Accept", "application/vnd.github+json");
        yield return api.SendWebRequest();
        if(api.result != UnityWebRequest.Result.Success) {
            Log.Warn($"update check failed: {api.error}");
            yield break;
        }

        string latest, url;
        try {
            JObject rel = JObject.Parse(api.downloadHandler.text);
            latest = ((string)rel["tag_name"] ?? "").TrimStart('v', 'V');
            url = rel["assets"]?.FirstOrDefault(a => string.Equals((string)a["name"], ModInfo.Id + ".zip", StringComparison.OrdinalIgnoreCase))?["browser_download_url"]?.ToString();
        } catch(Exception e) {
            Log.Warn($"update check: bad response ({e.Message})");
            yield break;
        }
        if(CompareVersions(latest, ModInfo.Version) <= 0) yield break;
        if(url == null) {
            Log.Warn($"v{latest} is out but the release has no {ModInfo.Id}.zip asset");
            yield break;
        }

        Log.Info($"downloading update v{latest}…");
        using var dl = UnityWebRequest.Get(url);
        dl.SetRequestHeader("User-Agent", "Prism-ModUpdater");
        yield return dl.SendWebRequest();
        if(dl.result != UnityWebRequest.Result.Success) {
            Log.Warn($"update download failed: {dl.error}");
            yield break;
        }
        try {
            Install(dl.downloadHandler.data);
            InstalledVersion = latest;
            Log.Info($"updated to v{latest} — restart the game to use it");
            if(Mod.Instance is { Enabled: true }) {
                Label toast = UI.Text($"<b>{ModInfo.Name}</b> updated to v{latest} — restart to apply", 22).At(Anchor.BottomRight, -24, 24);
                toast.FadeIn(0.3f);
                Tween.Wait(6, () => toast.FadeOut(0.5f).OnDone(toast.Destroy));
            }
        } catch(Exception e) {
            Log.Error($"update install failed: {e.Message}");
        }
    }

    static void Install(byte[] zip) {
        using var archive = new ZipArchive(new MemoryStream(zip));
        ZipArchiveEntry dll = archive.Entries.FirstOrDefault(e => string.Equals(e.Name, ModInfo.Id + ".dll", StringComparison.OrdinalIgnoreCase))
            ?? throw new Exception($"{ModInfo.Id}.dll not in the zip");
        string target = DllPath;
        Replace(target, dll);
        ZipArchiveEntry info = archive.Entries.FirstOrDefault(e => e.Name == "Info.json");
        string infoPath = Path.Combine(Path.GetDirectoryName(target), "Info.json");
        if(info != null && File.Exists(infoPath)) Replace(infoPath, info);
    }

    // Write beside, then swap. Renaming a loaded DLL is allowed even on Windows; overwriting isn't.
    static void Replace(string path, ZipArchiveEntry entry) {
        string fresh = path + ".new", old = path + ".old";
        using(Stream s = entry.Open())
        using(FileStream f = File.Create(fresh)) s.CopyTo(f);
        if(File.Exists(old)) File.Delete(old);
        if(File.Exists(path)) File.Move(path, old);
        File.Move(fresh, path);
    }

    /// <summary>&gt;0 if version a is newer than b.</summary>
    public static int CompareVersions(string a, string b) => Pure.CompareVersions(a, b);
}
