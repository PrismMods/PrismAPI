using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Prism;

public enum Anchor { TopLeft, Top, TopRight, Left, Center, Right, BottomLeft, Bottom, BottomRight }

/// <summary>
/// Build on-screen UI in plain code. No GameObjects, no prefabs.
/// <code>
/// var combo = UI.Text("0x", 48).At(Anchor.TopRight, -30, -30);
/// combo.Bind(() => $"{count}x");                       // updates itself every frame
///
/// var win = UI.Window("My Mod");
/// win.Toggle("Show combo", () => on, v => on = v);
/// win.Slider("Size", 10, 100, () => size, v => size = v);
/// win.Button("Reset", () => count = 0);
/// </code>
/// Everything is removed automatically when your mod is disabled.
/// </summary>
public static class UI {
    // ---- theme (change before building UI if you like) ----
    public static Color Background = new(0.08f, 0.08f, 0.1f, 0.92f);
    public static Color Surface = new(0.18f, 0.18f, 0.22f, 1f);
    public static Color Accent = new(0.45f, 0.55f, 1f, 1f);
    public static Color TextColor = Color.white;
    public static float FontSize = 24;

    static TMP_FontAsset font;
    /// <summary>Font used for new text. Defaults to one of the game's own fonts.</summary>
    public static TMP_FontAsset Font { get => font ??= FindFont(); set => font = value; }

    static Canvas canvas;
    static Panel screen;

    /// <summary>The whole screen. Put free-floating elements here (the shortcuts below do).</summary>
    public static Panel Screen {
        get {
            if(screen != null && screen.GameObject != null) return screen;
            var go = new GameObject("Prism.UI." + ModInfo.Id);
            UnityEngine.Object.DontDestroyOnLoad(go);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10000;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            if(EventSystem.current == null && UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null) {
                // Only until the game makes its own (two active EventSystems fight over input).
                var es = new GameObject("Prism.EventSystem", typeof(EventSystem), typeof(StandaloneInputModule), typeof(YieldToGameEventSystem));
                UnityEngine.Object.DontDestroyOnLoad(es);
            }
            screen = new Panel(go.transform, Layout.None);
            screen.Rect.anchorMin = Vector2.zero;
            screen.Rect.anchorMax = Vector2.one;
            screen.Rect.sizeDelta = Vector2.zero;
            return screen;
        }
    }

    /// <summary>Remove all of this mod's UI (done for you on disable).</summary>
    public static void Clear() {
        if(canvas != null) UnityEngine.Object.Destroy(canvas.gameObject);
        canvas = null;
        screen = null;
    }

    // ---- shortcuts: free-floating elements on the screen ----
    public static Label Text(string text, float size = 0) => Screen.Text(text, size).At(Anchor.Center);
    public static Box Box(Color color, float width, float height) => Screen.Box(color, width, height).At(Anchor.Center);
    public static Panel Panel(Layout layout = Layout.Vertical) => Screen.Section(layout).At(Anchor.Center);
    /// <summary>A draggable window with a title bar and close button.</summary>
    public static Window Window(string title, float width = 460) {
        var w = new Window(Screen.Rect, title, width);
        w.At(Anchor.Center);
        return w;
    }

    /// <summary>Load a PNG/JPG (absolute, or relative to your mod folder).</summary>
    public static Texture2D LoadTexture(string path) {
        if(!Path.IsPathRooted(path)) path = Path.Combine(Mod.Instance.Folder, path);
        var tex = new Texture2D(2, 2);
        tex.LoadImage(File.ReadAllBytes(path));
        return tex;
    }

    static TMP_FontAsset FindFont() {
        TMP_FontAsset f = null;
        try { f = TMP_Settings.defaultFontAsset; } catch { }
        if(f != null) return f;
        TMP_FontAsset[] all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        return all.FirstOrDefault(x => x.name.IndexOf("Godo", StringComparison.OrdinalIgnoreCase) >= 0)
            ?? all.FirstOrDefault(x => x.name.IndexOf("Liberation", StringComparison.OrdinalIgnoreCase) >= 0)
            ?? all.FirstOrDefault();
    }

    internal static RectTransform NewRect(string name, Transform parent) {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }
}

public enum Layout { Vertical, Horizontal, None }

/// <summary>Anything on screen. Has a GameObject/RectTransform if you need raw Unity.</summary>
public class Element {
    public GameObject GameObject { get; }
    public RectTransform Rect { get; }
    CanvasGroup group;

    protected Element(Transform parent, string name) {
        Rect = UI.NewRect(name, parent);
        GameObject = Rect.gameObject;
    }

    /// <summary>For fading/hiding the element and its children together.</summary>
    public CanvasGroup Group => group ??= GameObject.GetComponent<CanvasGroup>() ?? GameObject.AddComponent<CanvasGroup>();
    public bool Visible { get => GameObject != null && GameObject.activeSelf; set { if(GameObject) GameObject.SetActive(value); } }
    public float Alpha { get => Group.alpha; set => Group.alpha = value; }
    public void Show() => Visible = true;
    public void Hide() => Visible = false;
    public void ToggleVisible() => Visible = !Visible;
    public void Destroy() { if(GameObject) UnityEngine.Object.Destroy(GameObject); }
    public bool Alive => GameObject != null;

    /// <summary>Run every frame while this element exists.</summary>
    public void OnUpdate(Action a) {
        var t = GameObject.GetComponent<Ticker>() ?? GameObject.AddComponent<Ticker>();
        t.Actions += a;
    }

    // ---- animations ----
    public Tween FadeIn(float seconds = 0.2f) { Show(); Alpha = 0; return Group.FadeTo(1, seconds); }
    public Tween FadeOut(float seconds = 0.2f, bool hide = true) => Group.FadeTo(0, seconds).OnDone(() => { if(hide) Hide(); });
    public Tween FadeTo(float alpha, float seconds = 0.2f) => Group.FadeTo(alpha, seconds);
    public Tween Pop(float amount = 1.2f, float seconds = 0.25f) => Rect.Pop(amount, seconds);
    public Tween ScaleTo(float scale, float seconds = 0.2f, Ease ease = Ease.OutQuad) => Rect.ScaleTo(scale, seconds, ease);
    public Tween Shake(float strength = 10, float seconds = 0.3f) => Rect.Shake(strength, seconds);
    /// <summary>Animate to an offset from the current anchor.</summary>
    public Tween MoveTo(float x, float y, float seconds = 0.3f, Ease ease = Ease.OutQuad) =>
        Tween.To((Vector3)Rect.anchoredPosition, new Vector3(x, y), seconds, v => Rect.anchoredPosition = v, ease).For(Rect, "move");

    internal sealed class Ticker : MonoBehaviour {
        public Action Actions;
        void Update() {
            try { Actions?.Invoke(); } catch(Exception e) { Log.Error(e); Actions = null; }
        }
    }
}

/// <summary>Fluent helpers usable on every element type (they return the same type).</summary>
public static class ElementExtensions {
    /// <summary>Pin to a screen/parent corner with an offset in pixels (1080p reference).</summary>
    public static T At<T>(this T e, Anchor anchor, float x = 0, float y = 0) where T : Element {
        Vector2 a = anchor switch {
            Anchor.TopLeft => new(0, 1), Anchor.Top => new(0.5f, 1), Anchor.TopRight => new(1, 1),
            Anchor.Left => new(0, 0.5f), Anchor.Center => new(0.5f, 0.5f), Anchor.Right => new(1, 0.5f),
            Anchor.BottomLeft => new(0, 0), Anchor.Bottom => new(0.5f, 0), _ => new(1, 0),
        };
        e.Rect.anchorMin = e.Rect.anchorMax = e.Rect.pivot = a;
        e.Rect.anchoredPosition = new Vector2(x, y);
        return e;
    }
    /// <summary>Fixed size. Inside a layout this sets the preferred size.</summary>
    public static T Size<T>(this T e, float width, float height) where T : Element {
        e.Rect.sizeDelta = new Vector2(width, height);
        var le = e.GameObject.GetComponent<LayoutElement>() ?? e.GameObject.AddComponent<LayoutElement>();
        if(width > 0) le.preferredWidth = le.minWidth = width;
        if(height > 0) le.preferredHeight = le.minHeight = height;
        var fit = e.GameObject.GetComponent<ContentSizeFitter>();
        if(fit) {
            if(width > 0) fit.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            if(height > 0) fit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        }
        return e;
    }
    public static T Scale<T>(this T e, float scale) where T : Element { e.Rect.localScale = Vector3.one * scale; return e; }
    public static T Opacity<T>(this T e, float alpha) where T : Element { e.Alpha = alpha; return e; }
    public static T Hidden<T>(this T e) where T : Element { e.Hide(); return e; }
    /// <summary>Let the player drag it around with the mouse.</summary>
    public static T Draggable<T>(this T e) where T : Element {
        var d = e.GameObject.GetComponent<Drag>() ?? e.GameObject.AddComponent<Drag>();
        d.Target = e.Rect;
        if(!e.GameObject.GetComponent<Graphic>()) e.GameObject.AddComponent<Image>().color = Color.clear;
        return e;
    }
}

internal sealed class YieldToGameEventSystem : MonoBehaviour {
    void Update() {
        if(Time.frameCount % 30 != 0) return;
        foreach(EventSystem e in FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
            if(e.gameObject != gameObject) { Destroy(gameObject); return; }
    }
}

internal sealed class Drag : MonoBehaviour, IDragHandler {
    public RectTransform Target;
    public void OnDrag(PointerEventData e) {
        if(Target == null) return;
        Canvas c = Target.GetComponentInParent<Canvas>();
        Target.anchoredPosition += e.delta / (c ? c.scaleFactor : 1f);
    }
}

/// <summary>Text. Supports TMP rich text (&lt;b&gt;, &lt;color=red&gt;...).</summary>
public sealed class Label : Element {
    public TextMeshProUGUI Tmp { get; }
    internal Label(Transform parent, string text, float size) : base(parent, "Label") {
        Tmp = GameObject.AddComponent<TextMeshProUGUI>();
        if(UI.Font) Tmp.font = UI.Font;
        Tmp.fontSize = size > 0 ? size : UI.FontSize;
        Tmp.color = UI.TextColor;
        Tmp.raycastTarget = false;
        Tmp.text = text;
        var fit = GameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }
    public string Text { get => Tmp.text; set { if(Tmp.text != value) Tmp.text = value; } }
    public Color Color { get => Tmp.color; set => Tmp.color = value; }
    /// <summary>Keep the text in sync with a value every frame.</summary>
    public Label Bind(Func<string> text) { OnUpdate(() => Text = text()); return this; }
    public Label SetColor(Color c) { Tmp.color = c; return this; }
    public Label Bold() { Tmp.fontStyle |= FontStyles.Bold; return this; }
    public Label Align(TextAlignmentOptions a) { Tmp.alignment = a; return this; }
    public Label Outline(float width = 0.2f, Color? color = null) {
        Tmp.outlineWidth = width;
        Tmp.outlineColor = color ?? Color.black;
        return this;
    }
    public Tween ColorTo(Color c, float seconds = 0.2f) => Tmp.ColorTo(c, seconds);
}

/// <summary>A solid colored rectangle (or an image).</summary>
public sealed class Box : Element {
    public Image Image { get; }
    internal Box(Transform parent, Color color, float w, float h) : base(parent, "Box") {
        Image = GameObject.AddComponent<Image>();
        Image.color = color;
        Image.raycastTarget = false;
        this.Size(w, h);
    }
    public Color Color { get => Image.color; set => Image.color = value; }
    public Tween ColorTo(Color c, float seconds = 0.2f) => Image.ColorTo(c, seconds);
}

/// <summary>A container that stacks its children (vertical or horizontal).</summary>
public class Panel : Element {
    public Image Background { get; private set; }

    internal Panel(Transform parent, Layout layout) : base(parent, "Panel") {
        if(layout == Layout.None) return;
        HorizontalOrVerticalLayoutGroup g = layout == Layout.Vertical
            ? GameObject.AddComponent<VerticalLayoutGroup>()
            : GameObject.AddComponent<HorizontalLayoutGroup>();
        g.spacing = 6;
        g.childControlWidth = g.childControlHeight = true;
        g.childForceExpandWidth = layout == Layout.Vertical;
        g.childForceExpandHeight = false;
        g.childAlignment = layout == Layout.Vertical ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
        var fit = GameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    /// <summary>Give the panel a background color and inner padding.</summary>
    public Panel Fill(Color color, int padding = 12) {
        Background ??= GameObject.GetComponent<Image>() ?? GameObject.AddComponent<Image>();
        Background.color = color;
        if(GameObject.GetComponent<LayoutGroup>() is { } g) g.padding = new RectOffset(padding, padding, padding, padding);
        return this;
    }
    public Panel Spacing(float px) {
        if(GameObject.GetComponent<HorizontalOrVerticalLayoutGroup>() is { } g) g.spacing = px;
        return this;
    }

    protected virtual Transform Content => Rect;

    // ---- building blocks ----
    public Label Text(string text, float size = 0) => new(Content, text, size);
    public Box Box(Color color, float width, float height) => new(Content, color, width, height);
    /// <summary>A nested container.</summary>
    public Panel Section(Layout layout = Layout.Vertical) => new(Content, layout);
    public Panel Row(Action<Panel> build = null) { var p = Section(Layout.Horizontal); build?.Invoke(p); return p; }
    public Panel Column(Action<Panel> build = null) { var p = Section(Layout.Vertical); build?.Invoke(p); return p; }
    public Panel Space(float px = 12) { Box(Color.clear, px, px); return this; }

    public Button Button(string text, Action onClick) => new(Content, text, onClick);
    public Toggle Toggle(string text, Func<bool> get, Action<bool> set) => new(Content, text, get, set);
    public Slider Slider(string text, float min, float max, Func<float> get, Action<float> set, bool wholeNumbers = false) =>
        new(Content, text, min, max, get, set, wholeNumbers);

    public Image Image(Texture2D tex, float width = 0, float height = 0) {
        var r = UI.NewRect("Image", Content);
        var img = r.gameObject.AddComponent<Image>();
        img.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        img.raycastTarget = false;
        var le = r.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = width > 0 ? width : tex.width;
        le.preferredHeight = height > 0 ? height : tex.height;
        r.sizeDelta = new Vector2(le.preferredWidth, le.preferredHeight);
        return img;
    }
}

/// <summary>Draggable window with a title bar.</summary>
public sealed class Window : Panel {
    readonly Panel body;
    public Label Title { get; }
    protected override Transform Content => body != null ? body.Rect : Rect;

    internal Window(Transform parent, string title, float width) : base(parent, Layout.Vertical) {
        Fill(UI.Background, 0).Spacing(0);
        this.Size(width, 0);
        Panel bar = Row().Fill(UI.Surface, 8);
        Title = bar.Text($"<b>{title}</b>");
        var grow = Title.GameObject.AddComponent<LayoutElement>();
        grow.flexibleWidth = 1;
        bar.Button("✕", Hide).Size(36, 30);
        this.Draggable();
        body = Section().Fill(Color.clear, 14).Spacing(8);
    }
}

public sealed class Button : Element {
    public UnityEngine.UI.Button Component { get; }
    public Label Label { get; }
    internal Button(Transform parent, string text, Action onClick) : base(parent, "Button") {
        var img = GameObject.AddComponent<Image>();
        img.color = Color.white;
        Component = GameObject.AddComponent<UnityEngine.UI.Button>();
        Component.targetGraphic = img;
        ColorBlock cb = Component.colors;
        cb.normalColor = UI.Surface;
        cb.highlightedColor = Color.Lerp(UI.Surface, UI.Accent, 0.4f);
        cb.pressedColor = UI.Accent;
        cb.selectedColor = UI.Surface;
        Component.colors = cb;
        Component.onClick.AddListener(() => { try { onClick?.Invoke(); } catch(Exception e) { Log.Error(e); } });
        var le = GameObject.AddComponent<LayoutElement>();
        le.minHeight = 36;
        le.minWidth = 80;
        var h = GameObject.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(14, 14, 6, 6);
        h.childAlignment = TextAnchor.MiddleCenter;
        h.childControlWidth = h.childControlHeight = true;
        Label = new Label(Rect, text, 0);
        Label.Tmp.alignment = TextAlignmentOptions.Center;
    }
}

public sealed class Toggle : Element {
    internal Toggle(Transform parent, string text, Func<bool> get, Action<bool> set) : base(parent, "Toggle") {
        var h = GameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 10;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = h.childForceExpandHeight = false;
        GameObject.AddComponent<Image>().color = Color.clear; // click area
        var button = GameObject.AddComponent<UnityEngine.UI.Button>();
        button.transition = Selectable.Transition.None;

        var box = new Box(Rect, UI.Surface, 26, 26);
        var check = new Box(box.Rect, UI.Accent, 16, 16).At(Anchor.Center);
        new Label(Rect, text, 0);
        button.onClick.AddListener(() => { try { set(!get()); } catch(Exception e) { Log.Error(e); } });
        OnUpdate(() => check.Visible = get());
    }
}

public sealed class Slider : Element {
    public UnityEngine.UI.Slider Component { get; }
    internal Slider(Transform parent, string text, float min, float max, Func<float> get, Action<float> set, bool whole) : base(parent, "Slider") {
        var h = GameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 10;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = h.childForceExpandHeight = false;

        var name = new Label(Rect, text, 0);
        name.GameObject.AddComponent<LayoutElement>().preferredWidth = 170;

        RectTransform root = UI.NewRect("Track", Rect);
        var le = root.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = 22;
        le.flexibleWidth = 1;
        le.minWidth = 140;
        RectTransform bg = UI.NewRect("Bg", root);
        StretchRect(bg, 0, 6);
        bg.gameObject.AddComponent<Image>().color = UI.Surface;
        RectTransform fillArea = UI.NewRect("FillArea", root);
        StretchRect(fillArea, 0, 6);
        RectTransform fill = UI.NewRect("Fill", fillArea);
        fill.gameObject.AddComponent<Image>().color = UI.Accent;
        fill.sizeDelta = Vector2.zero;
        RectTransform handleArea = UI.NewRect("HandleArea", root);
        StretchRect(handleArea, 10, 0);
        RectTransform handle = UI.NewRect("Handle", handleArea);
        handle.sizeDelta = new Vector2(20, 0);
        var handleImg = handle.gameObject.AddComponent<Image>();
        handleImg.color = Color.white;

        Component = root.gameObject.AddComponent<UnityEngine.UI.Slider>();
        Component.fillRect = fill;
        Component.handleRect = handle;
        Component.targetGraphic = handleImg;
        Component.minValue = min;
        Component.maxValue = max;
        Component.wholeNumbers = whole;
        Component.SetValueWithoutNotify(get());

        var value = new Label(Rect, "", 0);
        value.GameObject.AddComponent<LayoutElement>().preferredWidth = 60;
        Component.onValueChanged.AddListener(v => { try { set(v); } catch(Exception e) { Log.Error(e); } });
        OnUpdate(() => {
            float v = get();
            if(!Mathf.Approximately(Component.value, v)) Component.SetValueWithoutNotify(v);
            value.Text = whole ? ((int)v).ToString() : v.ToString("0.##");
        });
    }

    static void StretchRect(RectTransform r, float x, float y) {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(x, y);
        r.offsetMax = new Vector2(-x, -y);
    }
}
