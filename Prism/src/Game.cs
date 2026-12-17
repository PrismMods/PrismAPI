using System;
using System.Collections;
using UnityEngine.SceneManagement;

namespace Prism;

/// <summary>One hit, passed to <see cref="Game.Hit"/>.</summary>
public readonly struct HitInfo {
    public readonly Judgement Judgement;
    /// <summary>The game's own value, e.g. "XPerfect" or "PerfectPlus" on newer versions.</summary>
    public readonly string RawName;
    /// <summary>Tile index that was hit.</summary>
    public readonly int Floor;
    public HitInfo(Judgement j, string raw, int floor) { Judgement = j; RawName = raw; Floor = floor; }
    public bool IsPerfect => Judgement is Judgement.Perfect or Judgement.EarlyPerfect or Judgement.LatePerfect;
    public bool IsPurePerfect => Judgement == Judgement.Perfect;
    public bool IsMiss => Judgement is Judgement.TooEarly or Judgement.TooLate or Judgement.Miss or Judgement.Overload;
    public override string ToString() => $"{Judgement} on tile {Floor}";

    public static Judgement Map(string gameName) => Pure.Judge(gameName);
}

/// <summary>
/// The game, without decompiling it. Subscribe with += anywhere (handlers added in OnEnable
/// are removed for you on disable). Everything is looked up by name, so it keeps working
/// when the game renames things.
/// </summary>
public static class Game {
    // ---------------- events ----------------
    /// <summary>A tile was judged (any judgement, incl. misses).</summary>
    public static event Action<HitInfo> Hit { add => hit.Add(value); remove => hit.Remove(value); }
    /// <summary>A level started playing (fresh start or restart).</summary>
    public static event Action LevelStart { add => levelStart.Add(value); remove => levelStart.Remove(value); }
    /// <summary>Leaving the level (to menu, next level, editor...).</summary>
    public static event Action LevelEnd { add => levelEnd.Add(value); remove => levelEnd.Remove(value); }
    /// <summary>Level cleared.</summary>
    public static event Action Complete { add => complete.Add(value); remove => complete.Remove(value); }
    /// <summary>Player died.</summary>
    public static event Action Death { add => death.Add(value); remove => death.Remove(value); }
    /// <summary>A checkpoint was reached.</summary>
    public static event Action Checkpoint { add => checkpoint.Add(value); remove => checkpoint.Remove(value); }
    /// <summary>Paused (true) / resumed (false).</summary>
    public static event Action<bool> Pause { add => pause.Add(value); remove => pause.Remove(value); }
    /// <summary>A Unity scene finished loading. Gets the scene name.</summary>
    public static event Action<string> SceneLoaded { add => scene.Add(value); remove => scene.Remove(value); }
    /// <summary>Every frame.</summary>
    public static event Action Update { add => update.Add(value); remove => update.Remove(value); }

    // ---------------- state ----------------
    public static scrController Controller => Reflect.Static<scrController>("ADOBase", "controller") ?? Reflect.Static<scrController>("scrController", "instance");
    public static scrConductor Conductor => Reflect.Static<scrConductor>("ADOBase", "conductor") ?? Reflect.Static<scrConductor>("scrConductor", "instance");
    public static scnEditor Editor => Reflect.Static<scnEditor>("ADOBase", "editor") ?? Reflect.Static<scnEditor>("scnEditor", "instance");

    /// <summary>In a level (gameplay world), playing or not.</summary>
    public static bool InLevel => Controller is { } c && c.Get<bool>("gameworld");
    /// <summary>Level editor is open.</summary>
    public static bool InEditor => Reflect.Static<bool>("ADOBase", "isLevelEditor") || Editor != null;
    public static bool Paused => Controller is { } c && c.Get<bool>("paused");
    /// <summary>Actually playing right now (in a level, not paused, not dead/won).</summary>
    public static bool Playing { get { EnsureHooks(); return InLevel && !Paused && state == "PlayerControl"; } }
    /// <summary>Current tile index.</summary>
    public static int Floor => Controller?.Get<object>("currFloor")?.Get<int>("seqID") ?? 0;
    /// <summary>Number of tiles in the level.</summary>
    public static int FloorCount => (Reflect.Static<object>("scrLevelMaker", "instance")?.Get<IList>("listFloors"))?.Count ?? 0;
    /// <summary>Level progress 0..1.</summary>
    public static float Progress => Controller?.Get<float>("percentComplete") ?? 0f;
    /// <summary>Accuracy 0..1 (1 = 100%).</summary>
    public static float Accuracy => Tracker?.Get<float>("percentAcc") ?? 1f;
    /// <summary>X-Accuracy 0..1.</summary>
    public static float XAccuracy => Tracker?.Get<float>("percentXAcc") ?? 1f;
    public static float Bpm => Conductor?.Get<float>("bpm") ?? 0f;
    /// <summary>Song pitch / speed multiplier (1 = normal).</summary>
    public static float Pitch => Conductor?.Get<AudioSource>("song")?.pitch ?? 1f;
    /// <summary>Current Unity scene name.</summary>
    public static string Scene => SceneManager.GetActiveScene().name;

    /// <summary>Game release number (e.g. 130). 0 if unknown.</summary>
    public static int Release => release ??= Reflect.Static<int>("Releases|GCNS", "releaseNumber");
    static int? release;

    static object Tracker {
        get {
            object c = Controller;
            if(c == null) return null;
            object t = c.Get<object>("mistakesManager");
            if(t != null) return t;
            // Newer versions: per-player margin trackers.
            object pm = Reflect.Static<object>("ADOBase", "playerManager");
            IList players = pm?.Get<IList>("players");
            return players != null && players.Count > 0 ? players[0]?.Get<object>("marginTracker") : null;
        }
    }

    // ---------------- hooks (installed once, on first use) ----------------
    static readonly Channel<HitInfo> hit = new();
    static readonly Channel levelStart = new(), levelEnd = new(), complete = new(), death = new(), checkpoint = new(), update = new();
    static readonly Channel<bool> pause = new();
    static readonly Channel<string> scene = new();
    static string state = "";
    static int lastStartFrame = -1;
    static HarmonyLib.Harmony hooks;

    internal static void Tick() => update.Raise();

    internal static void EnsureHooks() {
        if(hooks != null) return;
        hooks = new HarmonyLib.Harmony("prism." + ModInfo.Id + ".game");
        Hook("scrMarginTracker.AddHit|scrMistakesManager.AddHit", nameof(OnAddHit));
        Hook("scnGame.Play", nameof(OnStart));
        Hook("scrController.Start", nameof(OnControllerStart));
        Hook("scrController.StartLoadingScene", nameof(OnLoadingScene));
        Hook("MonsterLove.StateMachine.StateBehaviour.ChangeState", nameof(OnChangeState), new[] { typeof(Enum) });
        Hook("scrController.TogglePauseGame", nameof(OnTogglePause));
        Hook("scrMarginTracker.MarkCheckpoint|scrMistakesManager.MarkCheckpoint", nameof(OnCheckpoint));
        SceneManager.sceneLoaded += (s, _) => scene.Raise(s.name);
    }

    static void Hook(string target, string postfix, Type[] args = null) {
        var original = Reflect.Method(target, args);
        if(original == null) { Log.Warn($"game hook '{target}' missing in this version — that event won't fire"); return; }
        try { hooks.Patch(original, postfix: new HarmonyLib.HarmonyMethod(typeof(Game).GetMethod(postfix, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic))); }
        catch(Exception e) { Log.Warn($"game hook '{target}' failed: {e.Message}"); }
    }

    static void OnAddHit(object[] __args) {
        if(__args.Length == 0 || __args[0] is not Enum margin) return;
        string name = margin.ToString();
        hit.Raise(new HitInfo(HitInfo.Map(name), name, Floor));
    }
    static void OnStart() {
        if(lastStartFrame == Time.frameCount) return;
        lastStartFrame = Time.frameCount;
        levelStart.Raise();
    }
    static void OnControllerStart(object __instance) {
        if(__instance.Get<bool>("gameworld")) OnStart();
    }
    static void OnLoadingScene() => levelEnd.Raise();
    static void OnChangeState(object[] __args) {
        if(__args.Length == 0 || __args[0] is not Enum e || e.GetType().Name != "States") return;
        string prev = state, next = e.ToString();
        state = next;
        bool wasDead = prev is "Fail" or "Fail2";
        if(next is "Fail" or "Fail2" && !wasDead) death.Raise();
        else if(next == "Won" && prev != "Won") complete.Raise();
    }
    static void OnTogglePause() => pause.Raise(Paused);
    static void OnCheckpoint() => checkpoint.Raise();

    // ---------------- handler lists ----------------
    sealed class Channel<T> {
        Action<T>[] handlers = Array.Empty<Action<T>>();
        public void Add(Action<T> h) {
            if(h == null) return;
            EnsureHooks();
            handlers = [.. handlers, h];
            Scope.OnEnd(() => Remove(h));
        }
        public void Remove(Action<T> h) => handlers = Array.FindAll(handlers, x => x != h);
        public void Raise(T v) {
            if(Mod.Instance is not { Enabled: true }) return;
            foreach(Action<T> h in handlers) {
                try { h(v); } catch(Exception e) { Log.Error($"event handler threw: {e}"); }
            }
        }
    }

    sealed class Channel {
        readonly Channel<bool> inner = new();
        readonly System.Collections.Generic.Dictionary<Action, Action<bool>> map = new();
        public void Add(Action h) { if(h == null) return; Action<bool> w = _ => h(); map[h] = w; inner.Add(w); }
        public void Remove(Action h) { if(h != null && map.TryGetValue(h, out var w)) { inner.Remove(w); map.Remove(h); } }
        public void Raise() => inner.Raise(false);
    }
}
