using UnityEngine;

/// <summary>
/// A backdrop that can never run out. The scene's painted art stops at roughly
/// 1300 world units; past that the screen fell to black. This draws a
/// camera-locked gradient quad behind everything, coloured by altitude, so the
/// world always has a sky — at 300 m, at 3000 m, at 300000 m.
///
/// Fully procedural: the gradient texture is generated at runtime, so no art
/// needs to exist for any altitude. Above the last named zone the palette keeps
/// cycling through deep-space hues, which means the climb never visually ends.
/// </summary>
[DefaultExecutionOrder(-50)]
public class InfiniteSkyBackdrop : MonoBehaviour
{
    [System.Serializable]
    public struct SkyZone
    {
        public string name;
        [Tooltip("Altitude (world units above the pan) where this zone is fully reached.")]
        public float altitude;
        public Color top;
        public Color bottom;
    }

    [SerializeField] Camera targetCamera;

    [Tooltip("Named zones, ascending. Above the last one the palette cycles endlessly.")]
    [SerializeField]
    SkyZone[] zones =
    {
        new SkyZone { name = "Kitchen",    altitude = 0f,    top = new Color(0.86f, 0.94f, 0.72f), bottom = new Color(0.95f, 0.97f, 0.90f) },
        new SkyZone { name = "Low sky",    altitude = 120f,  top = new Color(0.55f, 0.85f, 0.95f), bottom = new Color(0.83f, 0.95f, 0.88f) },
        new SkyZone { name = "High sky",   altitude = 400f,  top = new Color(0.18f, 0.45f, 0.85f), bottom = new Color(0.55f, 0.80f, 0.97f) },
        new SkyZone { name = "Stratos",    altitude = 900f,  top = new Color(0.09f, 0.13f, 0.42f), bottom = new Color(0.30f, 0.36f, 0.78f) },
        new SkyZone { name = "Space",      altitude = 1800f, top = new Color(0.02f, 0.02f, 0.08f), bottom = new Color(0.12f, 0.06f, 0.30f) },
        new SkyZone { name = "Deep space", altitude = 3500f, top = new Color(0.024f, 0.012f, 0.051f), bottom = new Color(0.078f, 0.039f, 0.118f) },
        new SkyZone { name = "Void",       altitude = 5200f, top = new Color(0.016f, 0.008f, 0.039f), bottom = new Color(0.039f, 0.020f, 0.078f) },
    };

    [Header("Endless region")]
    [Tooltip("Altitude span of one colour cycle once past the last named zone.")]
    [SerializeField] float cycleAltitude = 4000f;
    [Range(0f, 1f)]
    [Tooltip("How strongly the endless region tints away from deep space.")]
    [SerializeField] float cycleIntensity = 0.45f;

    const int GradientSteps = 64;

    Transform _quad;
    SpriteRenderer _renderer;
    Texture2D _texture;
    Sprite _sprite;

    // Dissolves the painted sky art's straight top edge into the procedural
    // backdrop instead of letting it end as a hard line across the screen.
    Transform _fade;
    SpriteRenderer _fadeRenderer;
    Texture2D _fadeTexture;
    Sprite _fadeSprite;
    Renderer _paintedSky;

    // Where the painted sky ends, for the space art that has to sit in front
    // of it (InfiniteParallaxLayer). NaN until the painting has been found.
    public static float PaintedSkyTop { get; private set; } = float.NaN;
    public static float PaintedSkyFadeSpan { get; private set; }
    public static float PaintedSkyZ { get; private set; }
    public static int PaintedSkySortingOrder { get; private set; }
    public static int PaintedSkySortingLayer { get; private set; }
    [Header("Painted-art blend")]
    [Tooltip("Height of the band (world units) over which the painted sky art dissolves into the procedural backdrop at its top edge.")]
    [SerializeField] float artFadeSpan = 130f;

    void Awake()
    {
        if (targetCamera == null) targetCamera = Camera.main;
        BuildQuad();
    }

    void OnDestroy()
    {
        if (_sprite != null) Destroy(_sprite);
        if (_texture != null) Destroy(_texture);
        if (_fadeSprite != null) Destroy(_fadeSprite);
        if (_fadeTexture != null) Destroy(_fadeTexture);
    }

    void BuildQuad()
    {
        if (targetCamera == null) return;

        var go = new GameObject("InfiniteSkyQuad");
        go.transform.SetParent(targetCamera.transform, false);
        _quad = go.transform;

        _texture = new Texture2D(1, GradientSteps, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        _sprite = Sprite.Create(_texture, new Rect(0, 0, 1, GradientSteps), new Vector2(0.5f, 0.5f), 1f);

        _renderer = go.AddComponent<SpriteRenderer>();
        _renderer.sprite = _sprite;
        _renderer.sortingOrder = short.MinValue;   // behind every piece of art
        _renderer.material = new Material(Shader.Find("Sprites/Default"));
    }

    [Header("Close-up cameras")]
    [Tooltip("The magnifying-lens cameras deliberately clip away the distant backdrop art, which left them on a flat black field. Painting their clear colour with the sky at this altitude gives the lens a proper background without letting planets drift into the close-up.")]
    [SerializeField] bool paintCloseCamBackground = true;
    [SerializeField] string closeCamName = "CloseCam";

    readonly System.Collections.Generic.List<Camera> _closeCams = new();
    float _closeCamRescanAt;
    Transform _playSurface;

    public static InfiniteSkyBackdrop Instance { get; private set; }

    void OnEnable() { Instance = this; }
    void OnDisable() { if (Instance == this) Instance = null; }

    /// <summary>
    /// Sky colour at a world height — the lens director paints every band of a
    /// fused bubble with ONE colour (the host's), because bands coloured by
    /// their own dogs' altitudes differ just enough to draw a line between
    /// them.
    /// </summary>
    void EnsurePlaySurface()
    {
        if (_playSurface != null) return;
        var pan = GameObject.Find("trampoline");
        if (pan != null) _playSurface = pan.transform;
    }

    public Color SkyColorAtWorldY(float worldY)
    {
        float altitude = _playSurface != null ? worldY - _playSurface.position.y : worldY;
        GetZoneColors(altitude, out Color top, out Color bottom);
        return Color.Lerp(bottom, top, 0.5f);
    }

    void LateUpdate()
    {
        if (_quad == null || targetCamera == null || !targetCamera.orthographic) return;

        float altitude = GameplayEventBus.HeightAbovePlaySurface;
        EnsurePlaySurface();

        // The quad is coloured by what the CAMERA shows, not by how high the
        // leader is. The two diverge constantly now that the camera rides the
        // landing dog down while someone else climbs on — and a deep-space sky
        // painted behind the sunlit cloud-deck art drew a hard line across the
        // screen right where the painted art ends.
        float camAltitude = _playSurface != null
            ? targetCamera.transform.position.y - _playSurface.position.y
            : altitude;
        PaintGradient(camAltitude);
        PaintCloseCams(altitude);
        UpdateArtFade();

        // Sit just in front of the far plane and cover the whole frustum, with
        // margin so camera shake or a rect change never exposes an edge.
        float halfH = targetCamera.orthographicSize;
        float halfW = halfH * Mathf.Max(0.1f, targetCamera.aspect);
        _quad.localPosition = new Vector3(0f, 0f, 60f);
        _quad.localRotation = Quaternion.identity;
        _quad.localScale = new Vector3(halfW * 2.4f, halfH * 2.4f / GradientSteps, 1f);
    }

    /// <summary>
    /// Give every close-up camera the sky's own colour as its background.
    /// Partner lenses are spawned mid-run, so the list is refreshed
    /// periodically rather than cached once.
    /// </summary>
    void PaintCloseCams(float altitude)
    {
        if (!paintCloseCamBackground) return;

        if (Time.unscaledTime >= _closeCamRescanAt)
        {
            _closeCamRescanAt = Time.unscaledTime + 1f;
            _closeCams.Clear();
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (cam != null && cam.gameObject.name == closeCamName)
                    _closeCams.Add(cam);
        }

        // Each camera gets the sky at ITS OWN dog's altitude. One global
        // colour painted a night-sky bubble onto a daytime screen whenever the
        // leader was far above the dog the lens was actually showing.
        EnsurePlaySurface();

        for (int i = 0; i < _closeCams.Count; i++)
        {
            var cam = _closeCams[i];
            if (cam == null) continue;
            // Banded cameras (rect height < 1) belong to a fused group; the
            // lens director paints those with one shared colour.
            if (cam.rect.height < 0.999f) continue;
            float camAltitude = _playSurface != null
                ? cam.transform.position.y - _playSurface.position.y
                : altitude;
            GetZoneColors(camAltitude, out Color top, out Color bottom);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.Lerp(bottom, top, 0.5f);
        }
    }

    /// <summary>
    /// World-anchored: every row of the gradient is painted with the sky
    /// colour of ITS OWN world altitude (camera altitude ± half the quad).
    /// Zone transitions therefore sit at fixed world heights and scroll past
    /// with the world instead of the whole sky flipping with the leader — and
    /// the colour at any painted art edge always matches what surrounds it.
    /// Uses the same colour function as the lens glass, so bubbles and sky
    /// agree by construction.
    /// </summary>
    /// <summary>
    /// The painted sky art ends in a straight horizontal edge; above it the
    /// procedural backdrop (and the space art's dark underside) begin without
    /// ceremony — a hard line straight across the screen. This band sits in
    /// FRONT of the painted sky, coloured per row with the backdrop's own sky
    /// colour and fading from transparent (art shows) to opaque exactly at
    /// the art's top edge, so the painting dissolves into the sky.
    /// </summary>
    void UpdateArtFade()
    {
        if (_paintedSky == null)
        {
            // Several objects share the name "Sky", and the painted sheet is
            // not a SpriteRenderer — take whichever renderer of that name
            // reaches highest.
            float bestTop = float.NegativeInfinity;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || r.gameObject.name != "Sky") continue;
                if (r.bounds.max.y > bestTop) { bestTop = r.bounds.max.y; _paintedSky = r; }
            }
            if (_paintedSky == null) return;
        }

        if (_fade == null)
        {
            var go = new GameObject("PaintedSkyFade");
            _fade = go.transform;
            _fadeTexture = new Texture2D(1, GradientSteps, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            _fadeSprite = Sprite.Create(_fadeTexture, new Rect(0, 0, 1, GradientSteps), new Vector2(0.5f, 0.5f), 1f);
            _fadeRenderer = go.AddComponent<SpriteRenderer>();
            _fadeRenderer.sprite = _fadeSprite;
            _fadeRenderer.material = new Material(Shader.Find("Sprites/Default"));
        }

        float top = _paintedSky.bounds.max.y;
        float bottom = top - artFadeSpan;
        PaintedSkyTop = top;
        PaintedSkyFadeSpan = artFadeSpan;
        PaintedSkyZ = _paintedSky.transform.position.z;
        PaintedSkySortingOrder = _paintedSky.sortingOrder;
        PaintedSkySortingLayer = _paintedSky.sortingLayerID;

        for (int i = 0; i < GradientSteps; i++)
        {
            float t = i / (float)(GradientSteps - 1);
            Color c = SkyColorAtWorldY(Mathf.Lerp(bottom, top, t));
            c.a = Mathf.SmoothStep(0f, 1f, t);
            _fadeTexture.SetPixel(0, i, c);
        }
        _fadeTexture.Apply(false);

        float halfW = targetCamera.orthographicSize * Mathf.Max(0.1f, targetCamera.aspect);
        _fade.position = new Vector3(
            targetCamera.transform.position.x,
            (top + bottom) * 0.5f,
            _paintedSky.transform.position.z - 1f);   // just in front of the painting
        _fade.localScale = new Vector3(halfW * 2.4f, artFadeSpan / GradientSteps, 1f);
    }

    void PaintGradient(float camAltitude)
    {
        float span = targetCamera.orthographicSize * 2.4f;   // the quad's world height
        for (int i = 0; i < GradientSteps; i++)
        {
            float t = i / (float)(GradientSteps - 1);
            float a = camAltitude + (t - 0.5f) * span;
            GetZoneColors(a, out Color top, out Color bottom);
            _texture.SetPixel(0, i, Color.Lerp(bottom, top, 0.5f));
        }
        _texture.Apply(false);
    }

    void GetZoneColors(float altitude, out Color top, out Color bottom)
    {
        if (zones == null || zones.Length == 0)
        {
            top = bottom = Color.black;
            return;
        }

        // Below / within the named zones: interpolate between neighbours.
        if (altitude <= zones[0].altitude)
        {
            top = zones[0].top; bottom = zones[0].bottom; return;
        }

        for (int i = 1; i < zones.Length; i++)
        {
            if (altitude > zones[i].altitude) continue;
            float u = Mathf.InverseLerp(zones[i - 1].altitude, zones[i].altitude, altitude);
            top = Color.Lerp(zones[i - 1].top, zones[i].top, u);
            bottom = Color.Lerp(zones[i - 1].bottom, zones[i].bottom, u);
            return;
        }

        // Past the last zone: space. Black, endless, honest — the stars and
        // planets carry the visuals from here on.
        var last = zones[zones.Length - 1];
        top = last.top;
        bottom = last.bottom;
    }
}
