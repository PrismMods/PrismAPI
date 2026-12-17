# Prism

Make A Dance of Fire and Ice mods without decompiling anything.

- **One DLL runs on both UnityModManager and MelonLoader.**
- **Bundled:** Prism compiles into your mod, so players install nothing extra.
- **Survives game updates:** game members are looked up by name, with automatic rename detection.
- **Auto-cleanup:** everything you set up in `OnEnable` is undone when the mod is disabled.
- **Ready-made game events, a UI builder, animations, auto settings and auto-update.**

## 1. Make a mod (2 files)

`MyMod.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <ModId>MyMod</ModId>
    <ModName>My Mod</ModName>
    <Version>1.0.0</Version>
    <Authors>you</Authors>
    <ModRepo>you/my-mod</ModRepo>  <!-- optional: auto-update from GitHub releases -->
  </PropertyGroup>
  <Import Project="path/to/Prism/Prism.targets" />
</Project>
```

`MyMod.cs`:

```csharp
public class MyMod : Mod {
    protected override void OnEnable() {
        Game.Hit += hit => Log.Info(hit);   // "Perfect on tile 12"
    }
}
```

`dotnet build` gives you:

- `dist/MyMod.zip`, ready to share
- an auto-install into your game (see below)

Prism finds the game on its own by reading your Steam library list, so a game on another drive or an external volume works too. It also checks the `ADOFAI_PATH` environment variable. To force a path, set `<GamePath>` in the csproj or in `Directory.Build.props` (copy `Directory.Build.example.props`).

Auto-install picks the folder for your loader:

- **UnityModManager:** `Mods/MyMod/`, with `Info.json`
- **MelonLoader:** `Mods/MyMod.dll`

Set `<Install>false</Install>` to turn it off, or `<InstallDir>` to choose the folder yourself.

**Installing a built mod:**

- **UMM:** unzip into `Mods/`.
- **MelonLoader:** put `MyMod.dll` in `Mods/`.

## 2. Cheat sheet

### Lifecycle (override what you need)

| | |
|---|---|
| `OnLoad()` | once at game start |
| `OnEnable()` | mod turned on; set up here, it's undone automatically |
| `OnDisable()` | mod turned off |
| `OnUpdate()` | every frame while on |
| `Log.Info / Warn / Error` | write to the loader log |

### Settings: public fields, auto-saved, auto settings screen

```csharp
public class Config {
    public bool ShowCombo = true;
    [Range(16, 120)] public int Size = 56;            // slider
    [Tooltip("hover text")] public KeyCode Key = KeyCode.F7; // "press a key" button
    [Header("Colors")] public Color Tint = Color.white;
    [Label("Nicer name")] public float Speed = 1;
    [Hidden] public int SavedButNotShown;
}
public class MyMod : Mod<Config> {
    // Settings.ShowCombo ...  (loaded from Settings.json, saved on close/disable/quit)
    protected override void SettingsChanged() { }   // something was edited
}
```

The settings screen is UMM's mod panel (Ctrl+F10). On MelonLoader, Prism opens its own window with Ctrl+F10, which lists all Prism mods with on/off toggles.

### Game events and state

```csharp
Game.Hit         += h => Log.Info($"{h.Judgement} {h.IsPerfect} {h.IsMiss} tile {h.Floor}");
Game.LevelStart  += () => ...;
Game.LevelEnd    += () => ...;
Game.Complete    += () => ...;
Game.Death       += () => ...;
Game.Checkpoint  += () => ...;
Game.Pause       += paused => ...;
Game.SceneLoaded += name => ...;
Game.Update      += () => ...;

Game.InLevel  Game.InEditor  Game.Playing  Game.Paused
Game.Floor  Game.FloorCount  Game.Progress   // 0..1
Game.Accuracy  Game.XAccuracy  Game.Bpm  Game.Pitch  Game.Scene  Game.Release
Game.Controller  Game.Conductor  Game.Editor   // raw game objects
```

`Judgement` is Prism's own stable enum. The game renumbers its `HitMargin` between versions (`XPerfect`, `PerfectPlus`...), and Prism maps it by name.

### Patching game code

```csharp
[Prefix("scrController.TogglePauseGame")]
static bool BeforePause() => !blockPause;            // return false = skip the original

[Postfix("scrPlanet.MoveToNextFloor|scrPlanet.Move")]  // '|' = alternatives
static void AfterMove(scrPlanet __instance) { }       // normal Harmony params all work

[Postfix(typeof(scrConductor), "Update")]
static void AfterUpdate(ref float ___bpm) { }       // ___field = any (private) field
```

- Patches are applied on enable and removed on disable.
- A target missing in the player's game version is skipped with a warning. It never crashes.
- Plain Harmony `[HarmonyPatch]` classes work too and get the same safety.

### Reading game internals (no decompiling)

```csharp
var floor = Game.Controller.Get<object>("currFloor");
int id    = floor.Get<int>("seqID");
Game.Controller.Set("paused", true);
Game.Controller.Call("TogglePauseGame");
float cal = Reflect.Static<float>("scrConductor", "calibration_i");
Type t    = Reflect.Type("scrMarginTracker|scrMistakesManager");
```

**Renames, backwards and forwards.** Say the game renames `scrMarginTracker` to `scrTrackerMargin`, or `AddHit` to `AddHits`. Prism still finds the right one. It checks in this order:

1. the exact name
2. your `|` alternatives
3. the same words in any order
4. a tiny spelling change (names of 6+ letters only)

It only takes a single unambiguous match and logs a one-time warning saying what it matched.

### UI (no GameObjects)

```csharp
var combo = UI.Text("0x", 48).At(Anchor.TopRight, -30, -30).Outline();
combo.Bind(() => $"{count}x");                 // auto-updates
combo.Pop();  combo.Shake();  combo.FadeOut();

var win = UI.Window("My Mod");                  // draggable, has a close button
win.Text("Hello <b>world</b>");
win.Toggle("Enabled", () => on, v => on = v);
win.Slider("Size", 10, 100, () => size, v => size = v);
win.Button("Reset", () => count = 0);
win.Row(r => { r.Button("A", A); r.Button("B", B); });
win.Image(UI.LoadTexture("icon.png"), 64, 64);
win.Hide(); win.Show(); win.FadeIn();

var hud = UI.Panel().Fill(UI.Background).At(Anchor.BottomLeft, 20, 20).Draggable();
hud.Text("").Bind(() => $"Acc {Game.XAccuracy:P2}");
```

- Theme: `UI.Accent`, `UI.Background`, `UI.Surface`, `UI.TextColor`, `UI.FontSize`, `UI.Font`.
- Text uses the game's own font. Raw Unity access is always there: `.GameObject`, `.Rect`, `.Tmp`.

### Animation

```csharp
Tween.To(0, 1, 0.3f, v => x = v, Ease.OutBack);
Tween.Wait(2, () => Log.Info("2s later"));
transform.MoveTo(new Vector3(0, 2), 0.5f);  transform.ScaleTo(1.5f, 0.2f);
transform.RotateTo(90, 0.3f);  transform.Pop();  transform.Shake();
spriteRenderer.FadeTo(0, 0.5f);  image.ColorTo(Color.red, 0.2f);
label.FadeIn(0.2f).Then(() => label.FadeOut(0.2f).Delay(1));
Tween.Run(1, p => ..., Ease.InOutSine).Loop(-1, yoyo: true);
```

- Tweens run in real time, so they keep going while the game is paused. Add `.GameTime()` to follow game time instead.
- A tween stops on its own if its object is destroyed or the mod is disabled.
- A new tween on the same object and property replaces the old one.

### Auto-update

1. Add `<ModRepo>owner/repo</ModRepo>` to your csproj.
2. Publish a GitHub release tagged with the version (`1.2.0` or `v1.2.0`).
3. Attach `dist/<ModId>.zip` to that release.

On launch, players' copies download the update, and it applies on their next start. A player can opt out by creating an empty `no-auto-update` file in the mod's folder.

## Example

`examples/ComboCounter` (sources in `src/`) is a full mod in about 60 lines:

- combo overlay with pop/shake animations
- settings
- a key-toggled window
- a custom patch

## Layout

```
Prism/Prism.targets   build glue a mod imports
Prism/src/*.cs        the API (compiled into each mod)
Prism/lib/            loader + Harmony reference DLLs
examples/             example mods
tests/Prism.Tests     unit tests for the pure logic: dotnet run --project tests/Prism.Tests
```
