using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The end of the gull opening: the dog hangs at the top of his bounce in
/// exactly the pose of the logo's own dog, and the logo assembles around him.
/// CRAZY, PAN and DOG bang in one after another (huge, squeeze small, spring
/// to size), the yellow streak swooshes out with them, then a little comet
/// runs up the streak and drops the three stars one by one, leaving a trail
/// of twinkling glitter. Finally the logo's dog takes over from the real one.
///
/// Built from pieces of Title.png (Resources/Opening/Logo) as children of the
/// <see cref="TitleLogoSprite"/>, so every piece sits exactly where the title
/// logo draws it and the real dog stays in front. Positions below are pixels
/// of Title.png (1045 × 984, y down), the same numbers as the mock.
/// </summary>
public class OpeningLogoBuild : MonoBehaviour
{
    const float TexW = 1045f, TexH = 984f;
    const string Folder = "Opening/Logo/";

    // Seconds after the dog reaches the top (scaled time, so slow motion applies).
    static readonly (string name, float at)[] Bangs = { ("crazy", 0.1f), ("pan", 0.32f), ("dogword", 0.54f) };
    const float BangSeconds = 0.45f;
    const float StreakFrom = 0.08f, StreakTo = 0.4f;
    const float CometFrom = 0.65f;
    static readonly float[] StarAt = { 0.85f, 1.02f, 1.19f };
    public const float SwapAt = 2.2f;

    // The logo's own dog: centre of its body and its tilt (clockwise from upright).
    static readonly Vector2 LogoDogPx = new Vector2(793.9f, 434.3f);
    const float LogoDogTilt = 40.2f;

    // Where each piece's crop sits in Title.png, and the point it pops around.
    static readonly Dictionary<string, (Vector2 crop, Vector2 pivot)> Layout = new()
    {
        { "crazy", (new Vector2(29, 18), new Vector2(281, 148)) },
        { "pan", (new Vector2(46, 214), new Vector2(360, 427)) },
        { "dogword", (new Vector2(18, 232), new Vector2(371, 761)) },
        { "streak", (new Vector2(878, 134), new Vector2(1021, 322)) },
        { "star1", (new Vector2(911, 65), new Vector2(971, 125)) },
        { "star2", (new Vector2(973, 436), new Vector2(1006, 482)) },
        { "star3", (new Vector2(877, 734), new Vector2(926, 784)) },
        { "dog", (new Vector2(613, 218), LogoDogPx) },
    };

    // The streak, from its tail at the bottom to its head next to star 1.
    static readonly Vector2 StreakTail = new Vector2(1021, 322), StreakCtrl = new Vector2(999, 209), StreakHead = new Vector2(884, 141);
    static readonly string[] Colours = { "gold", "cream", "light", "orange" };

    // Mock sizes were phone pixels; one phone pixel is ~4 logo pixels.
    const float PhonePx = TexW / 258f;

    readonly Dictionary<string, Transform> _pivots = new();
    Transform _streakStretch;
    readonly List<Transform> _streakSparks = new();
    readonly List<(Transform t, SpriteRenderer r)> _trail = new();
    Transform _head;
    SpriteRenderer _headRenderer;
    Material _material;

    /// <summary>World position and z rotation the real dog needs to cover the logo's dog.</summary>
    public Vector3 LogoDogWorld => transform.TransformPoint(Local(LogoDogPx));
    public float LogoDogRotation => transform.eulerAngles.z - LogoDogTilt;

    /// <summary>The logo's dog on screen (viewport, y up), whatever the camera does.</summary>
    public bool TryLogoDogViewport(out Vector2 viewport)
    {
        viewport = default;
        var logo = GetComponent<TitleLogoSprite>();
        return logo != null && logo.TryImagePixelToViewport(LogoDogPx, new Vector2(TexW, TexH), out viewport);
    }

    public static OpeningLogoBuild Create(TitleLogoSprite logo, Material material)
    {
        var build = logo.gameObject.AddComponent<OpeningLogoBuild>();
        build._material = material;
        build.Build();
        build.Tick(-1f);
        return build;
    }

    static Vector3 Local(Vector2 px, float z = 0f) => new Vector3((px.x - TexW * 0.5f) / 100f, (TexH * 0.5f - px.y) / 100f, z);

    SpriteRenderer MakeRenderer(string file, Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var sr = go.AddComponent<SpriteRenderer>();
        var sprite = Resources.Load<Sprite>(Folder + file);
        sr.sprite = sprite;
        if (_material != null) sr.sharedMaterial = _material;
        return sr;
    }

    void Build()
    {
        // Depth order inside the logo: words, then streak, stars, glitter, comet.
        // Everything stays far behind the dog (z -5).
        foreach (var kv in Layout)
        {
            float z = kv.Key == "streak" ? -0.04f : kv.Key.StartsWith("star") ? -0.05f : kv.Key == "dog" ? -0.03f : -0.01f;
            var pivot = new GameObject("logo-" + kv.Key).transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = Local(kv.Value.pivot, z);
            _pivots[kv.Key] = pivot;

            Transform holder = pivot;
            if (kv.Key == "streak")
            {
                // Stretched along its own length from the tail: the swoosh.
                Vector2 d = StreakHead - StreakTail;
                float angle = Mathf.Atan2(-d.y, d.x) * Mathf.Rad2Deg;   // y down in the texture
                var axis = new GameObject("streak-axis").transform;
                axis.SetParent(pivot, false);
                axis.localRotation = Quaternion.Euler(0f, 0f, angle);
                _streakStretch = new GameObject("streak-stretch").transform;
                _streakStretch.SetParent(axis, false);
                holder = new GameObject("streak-unrotate").transform;
                holder.SetParent(_streakStretch, false);
                holder.localRotation = Quaternion.Euler(0f, 0f, -angle);
            }

            var sr = MakeRenderer(kv.Key, holder, kv.Key);
            if (sr.sprite == null) continue;
            Vector2 size = sr.sprite.rect.size;
            Vector2 centre = kv.Value.crop + size * 0.5f;
            Vector3 offset = Local(centre) - Local(kv.Value.pivot);
            sr.transform.localPosition = new Vector3(offset.x, offset.y, 0f);
        }

        for (int k = 0; k < 6; k++)
            _streakSparks.Add(MakeRenderer("spark_" + (k % 2 == 1 ? "cream" : "gold"), transform, "streak-spark").transform);
        for (int k = 0; k < 34; k++)
        {
            var sr = MakeRenderer(k % 2 == 1 ? "spark_" + Colours[k % 4] : "dot_" + Colours[(k + 2) % 4], transform, "trail");
            _trail.Add((sr.transform, sr));
        }
        _headRenderer = MakeRenderer("spark_cream", transform, "comet");
        _head = _headRenderer.transform;
    }

    // ── easing, as in the mock ──
    static float Seg(float t, float a, float b) => Mathf.Clamp01((t - a) / (b - a));
    static float Sm(float u) => u * u * (3f - 2f * u);
    static float Back(float u, float c = 1.9f) => 1f + (c + 1f) * Mathf.Pow(u - 1f, 3f) + c * Mathf.Pow(u - 1f, 2f);
    static float Rnd(int i, int k) { float x = Mathf.Sin(i * 127.1f + k * 311.7f) * 43758.5453f; return x - Mathf.Floor(x); }

    static Vector2 StreakPoint(float u)
    {
        float a = (1f - u) * (1f - u), b = 2f * u * (1f - u), c = u * u;
        return a * StreakTail + b * StreakCtrl + c * StreakHead;
    }

    static Vector2 Star(int i) => Layout["star" + (i + 1)].pivot;

    /// <summary>The comet's position in logo pixels, or null when it is not out.</summary>
    static Vector2? CometAt(float t)
    {
        if (t < CometFrom) return null;
        if (t < StarAt[0])
        {
            // up the streak, then a little hop onto star 1
            float u = Seg(t, CometFrom, StarAt[0]);
            if (u < 0.7f) return StreakPoint(Sm(u / 0.7f));
            float v = Sm((u - 0.7f) / 0.3f);
            Vector2 a = StreakPoint(1f), s = Star(0);
            return new Vector2(Mathf.Lerp(a.x, s.x, v), Mathf.Lerp(a.y, s.y, v) - Mathf.Sin(v * Mathf.PI) * 8f * PhonePx);
        }
        for (int i = 1; i < 3; i++)
            if (t < StarAt[i])
            {
                float v = Sm(Seg(t, StarAt[i - 1], StarAt[i]));
                Vector2 a = Star(i - 1), b = Star(i);
                return new Vector2(Mathf.Lerp(a.x, b.x, v) + Mathf.Sin(v * Mathf.PI) * 26f * PhonePx, Mathf.Lerp(a.y, b.y, v));
            }
        return null;
    }

    void Place(Transform t, Vector2 px, float z, float sizePhonePx, float alpha, float rotCw, float scale = 1f)
    {
        var sr = t.GetComponent<SpriteRenderer>();
        sr.enabled = alpha > 0.001f;
        if (!sr.enabled) return;
        t.localPosition = Local(px, z);
        float s = sizePhonePx * PhonePx / Mathf.Max(1f, sr.sprite.rect.width) * scale;
        t.localScale = new Vector3(s, s, 1f);
        t.localRotation = Quaternion.Euler(0f, 0f, -rotCw);
        sr.color = new Color(1f, 1f, 1f, alpha);
    }

    static void Show(Transform pivot, bool on)
    {
        foreach (var r in pivot.GetComponentsInChildren<SpriteRenderer>(true)) r.enabled = on;
    }

    /// <summary>Lay out every piece for <paramref name="t"/> seconds after the dog reached the top.</summary>
    public void Tick(float t)
    {
        foreach (var (name, at) in Bangs)
        {
            var p = _pivots[name];
            Show(p, t >= at);
            float u = Seg(t, at, at + BangSeconds);
            float k = u < 0.35f ? Mathf.Lerp(2.2f, 0.82f, Sm(u / 0.35f))
                : u < 0.7f ? Mathf.Lerp(0.82f, 1.08f, Sm((u - 0.35f) / 0.35f))
                : Mathf.Lerp(1.08f, 1f, Sm((u - 0.7f) / 0.3f));
            float rot = u < 0.35f ? Mathf.Lerp(-10f, 3f, u / 0.35f) : Mathf.Lerp(3f, 0f, Seg(u, 0.35f, 1f));
            p.localScale = new Vector3(k, k, 1f);
            p.localRotation = Quaternion.Euler(0f, 0f, -rot);
        }

        // the streak grows out of its tail together with CRAZY, then gives a little kick
        float su = Seg(t, StreakFrom, StreakTo);
        float reach = 1f - Mathf.Pow(1f - su, 2.2f);
        Show(_pivots["streak"], t >= StreakFrom);
        float kick = 1f + Mathf.Sin(Seg(t, StreakTo, StreakTo + 0.3f) * Mathf.PI) * 0.12f;
        _streakStretch.localScale = new Vector3(Mathf.Max(0.02f, reach) * kick, 1f, 1f);
        for (int k = 0; k < _streakSparks.Count; k++)
        {
            float life = Seg(t, StreakFrom + k * 0.03f, StreakTo + 0.25f);
            Vector2 pt = StreakPoint(Mathf.Clamp01(reach - k * 0.06f));
            pt += new Vector2((k % 2 == 1 ? 7f : -6f) * life, k * 3f * life) * PhonePx;
            Place(_streakSparks[k], pt, -0.06f, 12f, t >= StreakFrom && life < 1f ? 1f - life : 0f, t * 300f + k * 40f, Mathf.Lerp(1.1f, 0.4f, life));
        }

        // stars pop where the comet drops them
        for (int i = 0; i < 3; i++)
        {
            var p = _pivots["star" + (i + 1)];
            Show(p, t >= StarAt[i]);
            float u = Seg(t, StarAt[i], StarAt[i] + 0.5f);
            float k = u < 0.3f ? Mathf.Lerp(0f, 1.4f, Sm(u / 0.3f)) : Mathf.LerpUnclamped(1.4f, 1f, Back(Seg(u, 0.3f, 1f)));
            p.localScale = new Vector3(k, k, 1f);
        }

        var head = CometAt(t);
        if (head.HasValue) Place(_head, head.Value, -0.08f, 22f, 1f, t * 400f, 1f + 0.15f * Mathf.Sin(t * 40f));
        else _headRenderer.enabled = false;

        // the trail: dropped along the comet's route, each speck twinkles on its own beat and sinks
        for (int k = 0; k < _trail.Count; k++)
        {
            float born = CometFrom + (float)k / _trail.Count * (StarAt[2] - CometFrom);
            float age = t - born, life = 0.9f + Rnd(k, 7) * 0.5f;
            var p0 = CometAt(born);
            if (age < 0f || age > life || !p0.HasValue) { _trail[k].r.enabled = false; continue; }
            float tw = 0.5f + 0.5f * Mathf.Sin(age * (10f + Rnd(k, 8) * 8f) + k);
            Vector2 pt = p0.Value + new Vector2((Rnd(k, 9) - 0.5f) * 12f, (Rnd(k, 10) - 0.5f) * 8f + age * 14f) * PhonePx;
            Place(_trail[k].t, pt, -0.07f, k % 2 == 1 ? 14f : 9f, Mathf.Clamp01((life - age) / 0.3f), age * 90f + k * 20f, Mathf.Lerp(0.3f, 1f, tw));
        }

        Show(_pivots["dog"], t >= SwapAt);
    }

    /// <summary>Removes every piece; the title logo draws the whole picture again.</summary>
    public void Finish()
    {
        for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
        Destroy(this);
    }
}
