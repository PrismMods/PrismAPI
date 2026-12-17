namespace ComboCounter;

// Settings: just public fields. Saved to Settings.json and shown in the mod's settings screen.
public class Config {
    public bool ShowCombo = true;
    [Range(16, 120)] public int Size = 56;
    [Tooltip("Break the combo on Early/Late too, not just misses")]
    public bool StrictMode = false;
    public KeyCode ToggleWindow = KeyCode.F7;
}

public class ComboMod : Mod<Config> {
    static int combo, best;
    Label label;
    Window window;

    protected override void OnEnable() {
        // On-screen counter that updates itself.
        label = UI.Text("", Settings.Size).At(Anchor.TopRight, -40, -40).Outline();
        label.Bind(() => Settings.ShowCombo && Game.InLevel ? $"<b>{combo}</b>x" : "");

        // Game events: no decompiling, no patching.
        Game.Hit += hit => {
            bool breaks = hit.IsMiss || (Settings.StrictMode && !hit.IsPurePerfect);
            if(breaks) { combo = 0; label.Shake(12); return; }
            if(!hit.IsPerfect) return;
            combo++;
            best = Math.Max(best, combo);
            label.Pop(1.15f, 0.15f);
        };
        Game.LevelStart += () => combo = 0;
        Game.Death += () => { combo = 0; label.Shake(20, 0.4f); };
        Game.Complete += () => Log.Info($"cleared! best combo {best}");

        // A small window, toggled with a key.
        window = UI.Window("Combo Counter");
        window.Text("Live stats");
        window.Text("").Bind(() => $"Combo {combo}   Best {best}   Acc {Game.XAccuracy:P2}");
        window.Toggle("Show combo", () => Settings.ShowCombo, v => Settings.ShowCombo = v);
        window.Slider("Size", 16, 120, () => Settings.Size, v => { Settings.Size = (int)v; label.Tmp.fontSize = v; }, wholeNumbers: true);
        window.Button("Reset best", () => best = 0);
        window.Hide();
    }

    protected override void OnUpdate() {
        if(Input.GetKeyDown(Settings.ToggleWindow)) {
            if(window.Visible) window.FadeOut(0.15f); else window.FadeIn(0.15f);
        }
    }

    protected override void SettingsChanged() {
        if(label != null) label.Tmp.fontSize = Settings.Size;
    }

    // A custom patch when no ready-made event exists. Target by name; renames are handled.
    [Postfix("scrController.TogglePauseGame")]
    static void AfterPause() => Log.Info($"paused: {Game.Paused}, combo {combo}");
}
