using UnityEngine;

/// <summary>
/// Camera-locked star/dust field that recycles itself, so it covers the view at
/// any altitude and any zoom level. Together with <see cref="InfiniteSkyBackdrop"/>
/// this replaces the finite painted art once the player climbs past it.
///
/// The classic recycling trick: points live in a fixed-size cell grid around the
/// camera; when the camera moves a whole cell, points wrap to the other side, so
/// a small fixed pool covers unlimited distance. Parallax factor &lt; 1 makes the
/// field drift slower than the camera, which reads as depth.
///
/// Fades in with altitude, so the painted kitchen art owns the low region and
/// the star field only takes over where that art runs out.
/// </summary>
[DefaultExecutionOrder(-40)]
public class InfiniteParallaxLayer : MonoBehaviour
{
    [SerializeField] Camera targetCamera;
    [Tooltip("Sprites to recycle. Left empty, the field harvests the scene's existing space art (planets, stars, UFO) so the endless region keeps the hand-painted look.")]
    [SerializeField] Sprite[] sprites;
    [Tooltip("Name fragments used to harvest sprites from the scene when the list above is empty.")]
    [SerializeField] string[] harvestNameContains = { "planet", "stars-in-space" };
    [SerializeField] int pointCount = 120;
    [Range(0f, 1f)]
    [Tooltip("0 = pinned to camera (infinitely far), 1 = fixed in world (no parallax).")]
    [SerializeField] float parallaxFactor = 0.12f;
    [Tooltip("Sprite height as a fraction of the visible screen height — keeps apparent size constant at any zoom.")]
    [SerializeField] float minSize = 0.04f, maxSize = 0.22f;
    [Tooltip("Altitude where the field starts to appear.")]
    [SerializeField] float fadeInStart = 900f;
    [Tooltip("Altitude where the field is fully visible.")]
    [SerializeField] float fadeInEnd = 1400f;
    [Tooltip("Field extent as a multiple of the camera's half-size — >1 keeps edges off-screen.")]
    [SerializeField] float coverage = 1.35f;
    [SerializeField] Color tint = new Color(1f, 1f, 1f, 1f);

    Transform _root;
    Transform[] _points;
    SpriteRenderer[] _renderers;
    Vector2[] _cell;          // normalised position inside the field, 0..1
    float[] _sizeJitter;

    void Awake()
    {
        if (targetCamera == null) targetCamera = Camera.main;
        Build();
    }

    /// <summary>
    /// Collects the sprites the endless region will reuse. Reading them straight
    /// out of the scene means the infinite part is drawn with the same painted
    /// planets and stars as the authored climb — no stylistic seam.
    /// </summary>
    struct PoolEntry
    {
        public Sprite Sprite;
        public float Weight;       // relative Haeufigkeit
        public float SizeMulMin;   // Groessen-Spanne (Multiplikator auf minSize..maxSize)
        public float SizeMulMax;
    }

    /// <summary>
    /// Per-Asset-Verhalten ueber den DATEINAMEN — kein Inspector-Gefummel:
    ///   "selten"/"rare"  im Namen -> taucht nur selten auf (Gewicht 0.12)
    ///   "gross"/"big"    im Namen -> ~1.6x groesser
    ///   "klein"/"small"  im Namen -> ~0.6x kleiner
    /// Beispiel: "ufo-selten-gross.png". Das UFO bekommt seine Seltenheit
    /// auch ohne Umbenennen, weil "ufo" fest verdrahtet selten ist.
    /// </summary>
    static PoolEntry MakeEntry(Sprite sp)
    {
        string n = sp.name.ToLowerInvariant();
        var e = new PoolEntry { Sprite = sp, Weight = 1f, SizeMulMin = 1f, SizeMulMax = 1f };
        // Planeten: seltener, dafuer GROSS und mit grosser Spannweite — mal
        // Murmel am Horizont, mal halber Bildschirm.
        // Wenige, aber stattliche Planeten: kleine Monde in Massen lenken nur ab.
        if (n.Contains("planet")) { e.Weight = 0.25f; e.SizeMulMin = 2.2f; e.SizeMulMax = 3.6f; }
        if (n.Contains("selten") || n.Contains("rare") || n.Contains("ufo")) e.Weight = 0.12f;
        if (n.Contains("gross") || n.Contains("big")) { e.SizeMulMin *= 1.6f; e.SizeMulMax *= 1.6f; }
        if (n.Contains("klein") || n.Contains("small")) { e.SizeMulMin *= 0.6f; e.SizeMulMax *= 0.6f; }
        return e;
    }

    Sprite[] ResolveSprites()
    {
        var merged = new System.Collections.Generic.List<Sprite>();
        var seen = new System.Collections.Generic.HashSet<string>();
        void Add(Sprite sp) { if (sp != null && seen.Add(sp.name)) merged.Add(sp); }

        if (sprites != null)
            foreach (var sp in sprites) Add(sp);

        // Drop-in folder: ANY sprite placed in Resources/SpaceSpawns joins the
        // endless region automatically — draw something, drop the PNG into the
        // folder, done. No wiring, no inspector work.
        foreach (var sp in Resources.LoadAll<Sprite>("SpaceSpawns")) Add(sp);

        // An explicitly assigned list replaces the scene harvest; otherwise the
        // hand-painted space art (planets, stars, UFO) is collected as before.
        if (sprites != null && sprites.Length > 0) return merged.ToArray();

        var all = FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var r in all)
        {
            if (r == null || r.sprite == null) continue;
            string n = r.sprite.name;
            for (int i = 0; i < harvestNameContains.Length; i++)
            {
                if (n.IndexOf(harvestNameContains[i], System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                Add(r.sprite);
                break;
            }
        }
        return merged.ToArray();
    }

    void Build()
    {
        if (targetCamera == null) return;

        var raw = ResolveSprites();
        if (raw.Length == 0) return;   // nothing to recycle — stay silent
        var pool = new PoolEntry[raw.Length];
        float totalWeight = 0f;
        for (int i = 0; i < raw.Length; i++) { pool[i] = MakeEntry(raw[i]); totalWeight += pool[i].Weight; }

        var rootGo = new GameObject("InfiniteParallaxLayer");
        rootGo.transform.SetParent(transform, false);
        _root = rootGo.transform;

        _points = new Transform[pointCount];
        _renderers = new SpriteRenderer[pointCount];
        _cell = new Vector2[pointCount];
        _sizeJitter = new float[pointCount];

        for (int i = 0; i < pointCount; i++)
        {
            var go = new GameObject("bg" + i);
            go.transform.SetParent(_root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            // Gewichtete Auswahl: seltene Assets (UFO & Co.) bleiben besonders.
            var entry = pool[0];
            float pick = Random.value * totalWeight;
            for (int p = 0; p < pool.Length; p++)
            {
                pick -= pool[p].Weight;
                if (pick <= 0f) { entry = pool[p]; break; }
            }
            sr.sprite = entry.Sprite;
            sr.color = tint;
            sr.sortingOrder = short.MinValue + 1;   // just above the sky quad
            _points[i] = go.transform;
            _renderers[i] = sr;
            _cell[i] = new Vector2(Random.value, Random.value);
            _sizeJitter[i] = Random.Range(minSize, maxSize) * Random.Range(entry.SizeMulMin, entry.SizeMulMax);
        }
    }

    void LateUpdate()
    {
        if (_root == null || targetCamera == null || !targetCamera.orthographic) return;

        // During the opening fly-in the camera is up in space while the dog
        // still sits in the pan: the camera's height is what counts then.
        float altitude = CameraHeightZoom.OverrideActive
            ? CameraHeightZoom.OverrideAltitude
            : GameplayEventBus.HeightAbovePlaySurface;
        float alpha = Mathf.InverseLerp(fadeInStart, fadeInEnd, altitude);
        bool visible = alpha > 0.01f;

        _root.gameObject.SetActive(visible);
        if (!visible) return;

        Vector3 camPos = targetCamera.transform.position;
        float halfH = targetCamera.orthographicSize * coverage;
        float halfW = halfH * Mathf.Max(0.1f, targetCamera.aspect);
        float fieldW = halfW * 2f, fieldH = halfH * 2f;

        // Parallax anchor: the field drifts slower than the camera, and wraps
        // within the field size — this is what makes a fixed pool infinite.
        float ax = camPos.x * parallaxFactor;
        float ay = camPos.y * parallaxFactor;

        for (int i = 0; i < _points.Length; i++)
        {
            float wx = Mathf.Repeat(_cell[i].x * fieldW - ax, fieldW) - halfW;
            float wy = Mathf.Repeat(_cell[i].y * fieldH - ay, fieldH) - halfH;

            // In front of the painted sky: behind it, the painting's top edge
            // cut planets in half with a hard horizontal line. Below that edge
            // they dissolve instead, so they never sit on the kitchen art.
            bool overSky = !float.IsNaN(InfiniteSkyBackdrop.PaintedSkyTop);
            float z = overSky ? InfiniteSkyBackdrop.PaintedSkyZ - 2f : camPos.z + 55f;
            _points[i].position = new Vector3(camPos.x + wx, camPos.y + wy, z);
            if (overSky)
            {
                _renderers[i].sortingLayerID = InfiniteSkyBackdrop.PaintedSkySortingLayer;
                _renderers[i].sortingOrder = InfiniteSkyBackdrop.PaintedSkySortingOrder;
            }

            // Constant apparent size regardless of zoom. Divided by the sprite's
            // own height so a big planet and a small star both land on the
            // requested fraction of the screen.
            var sp = _renderers[i].sprite;
            float spriteH = sp != null ? Mathf.Max(0.01f, sp.bounds.size.y) : 1f;
            float s = _sizeJitter[i] * targetCamera.orthographicSize * 2f / spriteH;
            _points[i].localScale = new Vector3(s, s, 1f);

            var c = tint;
            float edge = 1f;
            if (overSky)
            {
                float top = InfiniteSkyBackdrop.PaintedSkyTop;
                edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(
                    top - InfiniteSkyBackdrop.PaintedSkyFadeSpan, top, _points[i].position.y));
            }
            c.a = tint.a * alpha * edge;
            _renderers[i].color = c;
        }
    }
}
