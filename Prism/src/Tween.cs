using System;
using System.Collections.Generic;
using UnityEngine.UI;

namespace Prism;

public enum Ease {
    Linear,
    InQuad, OutQuad, InOutQuad,
    InCubic, OutCubic, InOutCubic,
    InSine, OutSine, InOutSine,
    InExpo, OutExpo, InOutExpo,
    InBack, OutBack, InOutBack,
    OutElastic, OutBounce,
}

/// <summary>
/// Animations. One-liners for anything:
/// <code>
/// Tween.To(0, 1, 0.3f, v => myAlpha = v);
/// transform.MoveTo(new Vector3(0, 2), 0.5f, Ease.OutBack);
/// label.FadeIn(0.2f).Then(() => label.FadeOut(0.2f).Delay(1));
/// </code>
/// Uses real time (works while the game is paused). Stops on its own if its object is destroyed,
/// and when your mod is disabled.
/// </summary>
public sealed class Tween {
    static readonly List<Tween> active = new();
    static readonly Dictionary<(UnityEngine.Object, string), Tween> byKey = new();

    readonly Action<float> step;
    float duration, delay, elapsed;
    Ease ease;
    int loops = 1;
    bool yoyo, forward = true, scaled;
    UnityEngine.Object owner;
    bool hasOwner;
    (UnityEngine.Object, string) key;
    Action done;
    Func<Tween> next;

    public bool IsDone { get; private set; }

    Tween(float seconds, Action<float> step, Ease ease) {
        duration = Math.Max(0f, seconds);
        this.step = step;
        this.ease = ease;
        active.Add(this);
        Runner.Ensure();
    }

    /// <summary>Call <paramref name="set"/> with values from → to over <paramref name="seconds"/>.</summary>
    public static Tween To(float from, float to, float seconds, Action<float> set, Ease ease = Ease.OutQuad) =>
        new(seconds, t => set(from + (to - from) * t), ease);
    public static Tween To(Vector3 from, Vector3 to, float seconds, Action<Vector3> set, Ease ease = Ease.OutQuad) =>
        new(seconds, t => set(Vector3.LerpUnclamped(from, to, t)), ease);
    public static Tween To(Color from, Color to, float seconds, Action<Color> set, Ease ease = Ease.OutQuad) =>
        new(seconds, t => set(Color.LerpUnclamped(from, to, t)), ease);
    /// <summary>Raw: <paramref name="step"/> gets the eased progress (0..1, may overshoot for Back/Elastic).</summary>
    public static Tween Run(float seconds, Action<float> step, Ease ease = Ease.Linear) => new(seconds, step, ease);
    /// <summary>Do something after a delay.</summary>
    public static Tween Wait(float seconds, Action then = null) => new Tween(seconds, _ => { }, Ease.Linear).OnDone(then);

    /// <summary>Wait before starting.</summary>
    public Tween Delay(float seconds) { delay = seconds; return this; }
    /// <summary>Repeat. -1 = forever. yoyo = go back and forth.</summary>
    public Tween Loop(int times = -1, bool yoyo = false) { loops = times; this.yoyo = yoyo; return this; }
    /// <summary>Follow game time (slows/pauses with the game) instead of real time.</summary>
    public Tween GameTime() { scaled = true; return this; }
    public Tween OnDone(Action a) { done += a; return this; }
    /// <summary>Start another animation when this one finishes.</summary>
    public Tween Then(Func<Tween> nextTween) { next = nextTween; return this; }
    public Tween Then(Action a) => OnDone(a);
    /// <summary>Stop. complete=true jumps to the end first.</summary>
    public void Kill(bool complete = false) {
        if(IsDone) return;
        if(complete) Apply(forward ? 1f : 0f);
        Finish(runCallbacks: complete);
    }

    /// <summary>Stop automatically if <paramref name="obj"/> is destroyed; a new tween with the
    /// same obj+kind replaces this one (so repeated FadeTo calls don't fight).</summary>
    public Tween For(UnityEngine.Object obj, string kind = null) {
        owner = obj;
        hasOwner = obj != null;
        if(kind != null && obj != null) {
            key = (obj, kind);
            if(byKey.TryGetValue(key, out Tween old) && old != this) old.Kill();
            byKey[key] = this;
        }
        return this;
    }

    internal static void Tick() {
        float real = Time.unscaledDeltaTime, game = Time.deltaTime;
        for(int i = 0; i < active.Count; i++) {
            Tween t = active[i];
            if(t.IsDone) continue;
            if(t.hasOwner && t.owner == null) { t.Finish(false); continue; }
            float dt = t.scaled ? game : real;
            if(t.delay > 0) { t.delay -= dt; continue; }
            t.elapsed += dt;
            float p = t.duration <= 0 ? 1f : Mathf.Clamp01(t.elapsed / t.duration);
            try { t.Apply(t.forward ? p : 1f - p); }
            catch(Exception e) { Log.Error($"tween threw: {e}"); t.Finish(false); continue; }
            if(p < 1f) continue;
            if(t.loops == 1) { t.Finish(true); continue; }
            if(t.loops > 0) t.loops--;
            t.elapsed = 0;
            if(t.yoyo) t.forward = !t.forward;
        }
        active.RemoveAll(t => t.IsDone);
    }

    void Apply(float p) => step(Evaluate(ease, p));

    void Finish(bool runCallbacks) {
        IsDone = true;
        if(key.Item1 != null && byKey.TryGetValue(key, out Tween cur) && cur == this) byKey.Remove(key);
        if(!runCallbacks) return;
        try { done?.Invoke(); next?.Invoke(); } catch(Exception e) { Log.Error($"tween callback threw: {e}"); }
    }

    /// <summary>Stop every running tween (done for you when the mod is disabled).</summary>
    public static void KillAll() {
        foreach(Tween t in active.ToArray()) t.Kill();
        active.Clear();
    }

    /// <summary>Ease curve value for progress t (0..1). Pure (unit-tested).</summary>
    public static float Evaluate(Ease e, float t) {
        const float c1 = 1.70158f, c2 = c1 * 1.525f, c3 = c1 + 1f;
        switch(e) {
            case Ease.Linear: return t;
            case Ease.InQuad: return t * t;
            case Ease.OutQuad: return 1 - (1 - t) * (1 - t);
            case Ease.InOutQuad: return t < 0.5f ? 2 * t * t : 1 - Mathf.Pow(-2 * t + 2, 2) / 2;
            case Ease.InCubic: return t * t * t;
            case Ease.OutCubic: return 1 - Mathf.Pow(1 - t, 3);
            case Ease.InOutCubic: return t < 0.5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2;
            case Ease.InSine: return 1 - Mathf.Cos(t * Mathf.PI / 2);
            case Ease.OutSine: return Mathf.Sin(t * Mathf.PI / 2);
            case Ease.InOutSine: return -(Mathf.Cos(Mathf.PI * t) - 1) / 2;
            case Ease.InExpo: return t <= 0 ? 0 : Mathf.Pow(2, 10 * t - 10);
            case Ease.OutExpo: return t >= 1 ? 1 : 1 - Mathf.Pow(2, -10 * t);
            case Ease.InOutExpo:
                return t <= 0 ? 0 : t >= 1 ? 1 : t < 0.5f ? Mathf.Pow(2, 20 * t - 10) / 2 : (2 - Mathf.Pow(2, -20 * t + 10)) / 2;
            case Ease.InBack: return c3 * t * t * t - c1 * t * t;
            case Ease.OutBack: return 1 + c3 * Mathf.Pow(t - 1, 3) + c1 * Mathf.Pow(t - 1, 2);
            case Ease.InOutBack:
                return t < 0.5f
                    ? Mathf.Pow(2 * t, 2) * ((c2 + 1) * 2 * t - c2) / 2
                    : (Mathf.Pow(2 * t - 2, 2) * ((c2 + 1) * (t * 2 - 2) + c2) + 2) / 2;
            case Ease.OutElastic:
                return t <= 0 ? 0 : t >= 1 ? 1 : Mathf.Pow(2, -10 * t) * Mathf.Sin((t * 10 - 0.75f) * (2 * Mathf.PI / 3)) + 1;
            case Ease.OutBounce:
                const float n1 = 7.5625f, d1 = 2.75f;
                if(t < 1 / d1) return n1 * t * t;
                if(t < 2 / d1) return n1 * (t -= 1.5f / d1) * t + 0.75f;
                if(t < 2.5 / d1) return n1 * (t -= 2.25f / d1) * t + 0.9375f;
                return n1 * (t -= 2.625f / d1) * t + 0.984375f;
            default: return t;
        }
    }
}

/// <summary>Animate any GameObject / Transform / UI graphic in one call.</summary>
public static class TweenExtensions {
    public static Tween MoveTo(this Transform t, Vector3 to, float seconds, Ease ease = Ease.OutQuad) =>
        Tween.To(t.localPosition, to, seconds, v => t.localPosition = v, ease).For(t, "move");
    public static Tween MoveBy(this Transform t, Vector3 by, float seconds, Ease ease = Ease.OutQuad) =>
        t.MoveTo(t.localPosition + by, seconds, ease);
    public static Tween ScaleTo(this Transform t, float to, float seconds, Ease ease = Ease.OutQuad) =>
        Tween.To(t.localScale, Vector3.one * to, seconds, v => t.localScale = v, ease).For(t, "scale");
    public static Tween RotateTo(this Transform t, float degrees, float seconds, Ease ease = Ease.OutQuad) {
        float from = t.localEulerAngles.z;
        return Tween.To(from, degrees, seconds, z => t.localEulerAngles = new Vector3(0, 0, z), ease).For(t, "rotate");
    }
    /// <summary>Quick "pop": scale up then settle back.</summary>
    public static Tween Pop(this Transform t, float amount = 1.2f, float seconds = 0.25f) {
        Vector3 baseScale = Vector3.one;
        return Tween.Run(seconds, p => t.localScale = baseScale * (1 + (amount - 1) * Mathf.Sin(p * Mathf.PI))).For(t, "scale");
    }
    /// <summary>Shake in place (position offset that decays).</summary>
    public static Tween Shake(this Transform t, float strength = 10f, float seconds = 0.3f) {
        Vector3 origin = t.localPosition;
        return Tween.Run(seconds, p => t.localPosition = p >= 1 ? origin : origin + (Vector3)(UnityEngine.Random.insideUnitCircle * strength * (1 - p))).For(t, "move");
    }

    public static Tween FadeTo(this Graphic g, float alpha, float seconds, Ease ease = Ease.OutQuad) {
        Color c = g.color;
        return Tween.To(c.a, alpha, seconds, a => { Color x = g.color; x.a = a; g.color = x; }, ease).For(g, "fade");
    }
    public static Tween FadeTo(this CanvasGroup g, float alpha, float seconds, Ease ease = Ease.OutQuad) =>
        Tween.To(g.alpha, alpha, seconds, a => g.alpha = a, ease).For(g, "fade");
    public static Tween FadeTo(this SpriteRenderer r, float alpha, float seconds, Ease ease = Ease.OutQuad) {
        Color c = r.color;
        return Tween.To(c.a, alpha, seconds, a => { Color x = r.color; x.a = a; r.color = x; }, ease).For(r, "fade");
    }
    public static Tween ColorTo(this Graphic g, Color to, float seconds, Ease ease = Ease.OutQuad) =>
        Tween.To(g.color, to, seconds, c => g.color = c, ease).For(g, "color");
    public static Tween ColorTo(this SpriteRenderer r, Color to, float seconds, Ease ease = Ease.OutQuad) =>
        Tween.To(r.color, to, seconds, c => r.color = c, ease).For(r, "color");
}
