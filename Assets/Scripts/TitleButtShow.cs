using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Title-screen "LAND ON YOUR BUTT" show. Replaces the drawn tutorial arrow.
/// Nothing chases or rotates with the dog; every part reacts to one of the
/// three moments of the attract bounce:
///  - SPIN: eight stars orbit the body and a counter ticks x1..x3.
///  - ALWAYS: a cream sticker rim around the whole dog, so it stands out in
///    front of the title logo (which has a dog of its own).
///  - LAST THIRD OF THE FALL: the butt end gets a white outline and a warm
///    glow that swell toward the landing.
///  - LANDING: the whole body flashes white for a moment, a ring runs out
///    across the pan from the butt, "BUTT!" pops beside it, and a beat later
///    "HIGHER!" rises with a burst of lines.
/// Visible only while the attract loop runs. The stars, ring and lines are
/// world objects; the words are labels in the start-screen UI Toolkit tree.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class TitleButtShow : MonoBehaviour
{
    const string ChildPrefix = "butt-show-";

    [Header("Spin stars")]
    [SerializeField] int starCount = 5;
    [Tooltip("Orbit half-widths around the body centre, world units.")]
    [SerializeField] float starOrbitX = 2.3f;
    [SerializeField] float starOrbitY = 1.3f;
    [SerializeField] float starSize = 0.6f;
    [SerializeField] Color[] starColors = { new Color(0.55f, 0.40f, 0.80f), new Color(1f, 0.97f, 0.9f), new Color(1f, 0.70f, 0.28f), new Color(0.85f, 0.78f, 0.95f), new Color(1f, 0.97f, 0.9f) };   // violet, cream, orange, lilac, cream
    [SerializeField] float starTurnsPerSecond = 0.8f;
    [Tooltip("Body rotation speed above which the dog counts as spinning.")]
    [SerializeField] float spinDetectDegPerSec = 200f;
    [Tooltip("The counter ticks once per this many degrees of spin (x1, x2, x3 over one full turn).")]
    [SerializeField] float counterTickDegrees = 120f;
    [SerializeField] int counterMax = 3;

    [Header("Butt highlight")]
    [Tooltip("How much of the body (from the bottom) counts as the butt end.")]
    [SerializeField, Range(0.1f, 0.9f)] float buttPortion = 0.42f;
    [Tooltip("Fraction of the fall after which outline and glow start to swell.")]
    [SerializeField, Range(0f, 0.95f)] float highlightStartsAt = 0.5f;   // mock: 70 % of the fall TIME = ~50 % of the height
    [SerializeField] float highlightDecaySeconds = 0.55f;
    [SerializeField] float outlineThickness = 0.11f;   // world units; drawn as 8 offset silhouettes
    [SerializeField] int outlineCopies = 8;
    [SerializeField] float outlineDepth = 0.05f;      // world z behind the body
    [SerializeField] Color outlineColor = Color.white;
    [Tooltip("Soft halo around the white-hot butt (the mock's warm shadow blur).")]
    [SerializeField] Color glowColor = new Color(1f, 0.88f, 0.65f, 0.5f);
    [Tooltip("How white-hot the butt end itself gets (additive silhouette, like the mock).")]
    [SerializeField, Range(0f, 1f)] float hotStrength = 0.9f;
    [Tooltip("Glow radius at full strength, world units.")]
    [SerializeField] float glowRadius = 0.9f;
    [Tooltip("How far up from the body's bottom edge the glow sits, as a fraction of body height.")]
    [SerializeField, Range(0f, 0.5f)] float glowHeightFraction = 0.14f;
    [SerializeField] float flashSeconds = 0.1f;

    [Header("Sticker rim")]
    [Tooltip("Cream rim around the whole dog while the title shows, like the app icons.")]
    [SerializeField] float stickerThickness = 0.13f;   // world units
    [SerializeField] int stickerCopies = 12;
    [SerializeField] float stickerDepth = 0.06f;       // behind the butt outline, so the white rim wins there
    [SerializeField] Color stickerColor = new Color(1f, 0.97f, 0.9f, 1f);

    [Header("Landing")]
    [SerializeField] float ringSeconds = 0.75f;
    [SerializeField] float higherDelay = 0.3f;
    [SerializeField] float higherSeconds = 0.9f;
    [SerializeField] float higherRise = 2.0f;
    [SerializeField] float higherFontSize = 19f;
    [Tooltip("How long after the landing the control hint stays fully visible before fading.")]
    [SerializeField] float promptHoldSeconds = 0.9f;
    [Tooltip("Fraction of the fall (0 = apex, 1 = touch) at which the control hint starts fading in.")]
    [SerializeField, Range(0f, 1f)] float promptLeadProgress = 0.7f;
    [SerializeField] int burstLines = 9;
    [Tooltip("Pulsing target on the pan under the falling butt (needs one landing to know the spot).")]
    [SerializeField] bool landingTarget = false;
    [SerializeField] float targetRx = 0.9f, targetRy = 0.3f;
    [SerializeField] Color inkFill = new Color(1f, 0.97f, 0.9f, 1f);
    [SerializeField] Color inkOutline = new Color(0.40f, 0.30f, 0.62f, 1f);
    [SerializeField] Color accent = new Color(1f, 0.70f, 0.28f, 1f);
    [SerializeField] int sortingOrder = 400;

    PlayerController _player;
    SpriteRenderer _body;
    Transform _fxRoot;           // non-rotating parent for world-space bits
    Material _unlit, _lineMat, _silhouette, _glowMat;
    LineRenderer _target; SpriteRenderer _targetGlow; bool _hasLanded;
    SpriteRenderer _hot;                                   // additive butt silhouette
    VisualElement _prompt; float _promptAlpha = 1f;                // "hold to rotate" fades in while the dog spins
    readonly List<LineRenderer> _linesBack = new List<LineRenderer>();   // purple under the cream burst lines
    readonly Vector3[] _targetPts = new Vector3[41];

    // butt highlight
    SpriteRenderer _outline, _flash, _glow;
    readonly List<SpriteRenderer> _outlines = new List<SpriteRenderer>();
    readonly List<SpriteRenderer> _sticker = new List<SpriteRenderer>();
    SpriteMask _mask;

    // spin
    readonly List<SpriteRenderer> _stars = new List<SpriteRenderer>();
    float _prevRot;
    bool _spinning;
    float _spinDeg;
    float _starAlpha;
    float _starPhase;

    // fall / landing
    bool _falling;
    float _apexHeight;
    float _sinceLanding = 99f;
    Vector3 _landPos;
    LineRenderer _ring;
    readonly List<LineRenderer> _lines = new List<LineRenderer>();
    readonly List<float> _lineDelay = new List<float>();
    readonly Vector3[] _ringPts = new Vector3[49];

    // UI words
    UIDocument _doc;
    VisualElement _uiParent;
    Label _counter, _butt, _higher;
    int _shownCount = -1;
    float _counterPop;

    float _restHeight;                       // HeightAbovePlaySurface while sitting on the pan
    [SerializeField] float landRingLift = 0.55f;   // sprite has empty space under the butt
    
static Sprite _glowSprite, _starSprite, _squareSprite;

    void Awake()
    {
        _player = GetComponent<PlayerController>();

        // A partner clone arrives carrying the ORIGINAL's children; purge them
        // before creating our own (same trap as the old arrow).
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t != null && t != transform && t.name.StartsWith(ChildPrefix))
                Destroy(t.gameObject);

        // URP 2D: the legacy Sprites/Default shader ignores the per-renderer sprite texture
        // (the stars came out as tiny dogs) — use the pipeline's own unlit sprite shader.
        // Materials live in Resources so WebGL builds keep the shaders.
        _unlit = LoadMat("TitleButtShow/SpriteUnlit", "Universal Render Pipeline/2D/Sprite-Unlit-Default");
        _silhouette = LoadMat("TitleButtShow/Silhouette", "CrazyPanDog/SpriteSilhouette");
        _lineMat = LoadMat("TitleButtShow/Line", "Sprites/Default");
        _glowMat = LoadMat("TitleButtShow/Glow", "CrazyPanDog/SpriteAdditive");   // additive: brightens, never covers
        _body = FindBody();
        if (_body == null) { enabled = false; return; }

        var rootGo = new GameObject(ChildPrefix + "fx");
        rootGo.transform.SetParent(transform, false);
        _fxRoot = rootGo.transform;

        BuildHighlight();
        BuildStars();
        BuildRing();
        BuildLines();
        BuildTarget();
        SetVisible(false);
    }

    SpriteRenderer FindBody()
    {
        SpriteRenderer best = null;
        float bestArea = 0f;
        foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sr == null || !sr.enabled || sr.sprite == null || sr.name.StartsWith(ChildPrefix)) continue;
            float a = sr.bounds.size.x * sr.bounds.size.y;
            if (a > bestArea) { bestArea = a; best = sr; }
        }
        return best;
    }

static Material LoadMat(string resource, string shaderName)
    {
        var m = Resources.Load<Material>(resource);
        if (m != null) return new Material(m);
        var sh = Shader.Find(shaderName);
        if (sh == null) sh = Shader.Find("Sprites/Default");
        return new Material(sh);
    }


    // ── construction ────────────────────────────────────────────────────

    void BuildHighlight()
    {
        Bounds sb = _body.sprite.bounds;          // sprite-local units, inherit the body's scale
        float h = sb.size.y, w = sb.size.x;

        // Mask: covers the lower part of the body. Only the outline listens to it.
        var maskGo = new GameObject(ChildPrefix + "mask");
        maskGo.transform.SetParent(_body.transform, false);
        maskGo.transform.localPosition = new Vector3(sb.center.x, sb.min.y + h * buttPortion * 0.5f, 0f);
        maskGo.transform.localScale = new Vector3(w * 1.5f, h * buttPortion, 1f);
        _mask = maskGo.AddComponent<SpriteMask>();
        _mask.sprite = SquareSprite();
        // Default range (no custom range): with a custom range the copies never showed up
        // under the URP 2D renderer. Only the outline copies opt in via maskInteraction.
        _mask.isCustomRangeActive = false;
        // (no sorting range needed)

        // The outline is the silhouette drawn N times, each shifted a little in a
        // different direction; the body on top leaves only the rim visible.
        for (int i = 0; i < Mathf.Max(1, outlineCopies); i++)
        {
            // Same sorting order as the body (one step lower would fall behind the pan,
            // which the body only beats by z-distance); a hair further back in z instead.
            var o = MakeBodyCopy("outline" + i, _body.sortingOrder, 1f);
            o.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            _outlines.Add(o);
        }
        _outline = _outlines[0];

        // Sticker rim: the same trick over the whole body, unmasked, always on.
        for (int i = 0; i < Mathf.Max(1, stickerCopies); i++)
            _sticker.Add(MakeBodyCopy("sticker" + i, _body.sortingOrder, 1f));

        _flash = MakeBodyCopy("flash", _body.sortingOrder + 1, 1.0f);

        // The butt end itself goes white-hot: the silhouette drawn additively, masked to the butt.
        _hot = MakeBodyCopy("hot", _body.sortingOrder + 1, 1.0f);
        _hot.material = _glowMat;
        _hot.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;

        var glowGo = new GameObject(ChildPrefix + "glow");
        glowGo.transform.SetParent(_body.transform, false);
        glowGo.transform.localPosition = new Vector3(sb.center.x, sb.min.y + h * glowHeightFraction, 0f);
        _glow = glowGo.AddComponent<SpriteRenderer>();
        _glow.sprite = GlowSprite();
        _glow.material = _glowMat;
        _glow.sortingLayerID = _body.sortingLayerID;
        _glow.sortingOrder = _body.sortingOrder + 2;
        _glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
    }

SpriteRenderer MakeBodyCopy(string name, int order, float scale)
    {
        var go = new GameObject(ChildPrefix + name);
        go.transform.SetParent(_body.transform, false);
        go.transform.localScale = Vector3.one * scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = _body.sprite;
        sr.flipX = _body.flipX;
        sr.flipY = _body.flipY;
        sr.material = _silhouette;               // solid tint over the sprite's alpha
        sr.sortingLayerID = _body.sortingLayerID;
        sr.sortingOrder = order;
        sr.color = new Color(1f, 1f, 1f, 0f);
        return sr;
    }

    void BuildStars()
    {
        for (int i = 0; i < starCount; i++)
        {
            var go = new GameObject(ChildPrefix + "star" + i);
            go.transform.SetParent(_fxRoot, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = StarSprite();
            sr.material = _unlit;
            sr.sortingLayerID = _body.sortingLayerID;
            sr.sortingOrder = sortingOrder;
            sr.color = new Color(1f, 1f, 1f, 0f);
            go.transform.localScale = Vector3.one * starSize;
            _stars.Add(sr);
        }
    }

    void BuildRing()
    {
        _ring = MakeLine("ring", _ringPts.Length, 0.12f);
        _ring.loop = true;
    }

void BuildLines()
    {
        for (int i = 0; i < burstLines; i++)
        {
            var back = MakeLine("lineback" + i, 2, 0.07f);   // purple ink under the cream stroke, like the mock
            back.sortingOrder = sortingOrder - 1;
            _linesBack.Add(back);
            _lines.Add(MakeLine("line" + i, 2, 0.04f));
            _lineDelay.Add(0f);
        }
    }

void BuildTarget()
    {
        _target = MakeLine("target", _targetPts.Length, 0.08f);
        _target.loop = true;
        _target.sortingOrder = sortingOrder - 1;
        var go = new GameObject(ChildPrefix + "target-glow");
        go.transform.SetParent(_fxRoot, false);
        _targetGlow = go.AddComponent<SpriteRenderer>();
        _targetGlow.sprite = GlowSprite();
        _targetGlow.material = _glowMat;
        _targetGlow.sortingLayerID = _body.sortingLayerID;
        _targetGlow.sortingOrder = sortingOrder - 2;
        _targetGlow.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
        _targetGlow.enabled = false;
    }


    LineRenderer MakeLine(string name, int positions, float width)
    {
        var go = new GameObject(ChildPrefix + name);
        go.transform.SetParent(_fxRoot, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.positionCount = positions;
        lr.useWorldSpace = true;
        lr.material = _lineMat;
        lr.widthMultiplier = width;
        lr.numCapVertices = 6;
        lr.numCornerVertices = 6;
        lr.sortingLayerID = _body.sortingLayerID;
        lr.sortingOrder = sortingOrder;
        lr.startColor = lr.endColor = new Color(1f, 1f, 1f, 0f);
        lr.enabled = false;
        return lr;
    }

    // ── events ──────────────────────────────────────────────────────────

    void OnEnable()
    {
        GameplayEventBus.ApexReached += OnApex;
        GameplayEventBus.TrampolineLanding += OnLanding;
    }

    void OnDisable()
    {
        GameplayEventBus.ApexReached -= OnApex;
        GameplayEventBus.TrampolineLanding -= OnLanding;
        SetVisible(false);
        RemoveLabels();
    }

    void OnDestroy()
    {
        RemoveLabels();
        if (_fxRoot != null) Destroy(_fxRoot.gameObject);
        foreach (var o in _outlines) if (o != null) Destroy(o.gameObject);
        foreach (var o in _sticker) if (o != null) Destroy(o.gameObject);
        if (_flash != null) Destroy(_flash.gameObject);
        if (_hot != null) Destroy(_hot.gameObject);
        if (_glow != null) Destroy(_glow.gameObject);
        if (_mask != null) Destroy(_mask.gameObject);
    }

    void OnApex()
    {
        if (!Showing()) return;
        _falling = true;
        _apexHeight = Mathf.Max(0.5f, _player.HeightAbovePlaySurface);
    }

void OnLanding(TrampolineLandingInfo info)
    {
        if (!Showing() || info.Dog != _player) return;
        _falling = false;
        _hasLanded = true;
        _sinceLanding = 0f;
        _restHeight = _player.HeightAbovePlaySurface;
        Bounds b = _body.bounds;
        _landPos = new Vector3(b.center.x, b.min.y + landRingLift, b.center.z - 0.5f);
        for (int i = 0; i < _lineDelay.Count; i++) _lineDelay[i] = Random.Range(0f, 0.12f);
    }

    bool Showing() => _player.AttractMode && !CrazyPanDogUIController.GameStarted
                      && !CrazyPanDogUIController.InputBlocked && !_player.ScriptedMotion;

    // ── per frame ───────────────────────────────────────────────────────

    void LateUpdate()
    {
        bool show = Showing();
        SetVisible(show);
        if (!show) { RemoveLabels(); return; }
        float dt = Time.deltaTime;
        _sinceLanding += dt;

        UpdateSpin(dt);
        UpdateHighlight(dt);
        UpdateLanding(dt);
        UpdateWords(dt);
    }

    void UpdateSpin(float dt)
    {
        float rot = _body.transform.eulerAngles.z;
        float d = Mathf.Abs(Mathf.DeltaAngle(_prevRot, rot));
        _prevRot = rot;
        bool spinningNow = dt > 0f && d / dt > spinDetectDegPerSec;
        if (spinningNow && !_spinning) { _spinDeg = 0f; _shownCount = -1; }
        _spinning = spinningNow;
        if (_spinning) _spinDeg += d;

        _starAlpha = Mathf.MoveTowards(_starAlpha, _spinning ? 1f : 0f, dt * (_spinning ? 8f : 4f));
        _starPhase += dt * starTurnsPerSecond * Mathf.PI * 2f;

        Vector3 c = _body.bounds.center;
        for (int i = 0; i < _stars.Count; i++)
        {
            float a = _starPhase + i * Mathf.PI * 2f / Mathf.Max(1, _stars.Count);
            float wob = 1f + 0.08f * Mathf.Sin(_starPhase * 2f + i);
            var t = _stars[i].transform;
            t.position = new Vector3(c.x + Mathf.Cos(a) * starOrbitX * wob, c.y + Mathf.Sin(a) * starOrbitY * wob, c.z - 0.5f);
            t.rotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
            float baseK = 0.8f + 0.45f * ((i * 5) % 8) / 7f;          // fixed size spread per star, like the mock
            float pulse = starSize * baseK * (1f + 0.15f * Mathf.Sin(_starPhase * 2.5f + i * 1.7f));
            t.localScale = Vector3.one * pulse;
            Color col = (starColors != null && starColors.Length > 0) ? starColors[i % starColors.Length] : inkFill;
            col.a = _starAlpha;
            _stars[i].color = col;
        }
    }

float HighlightStrength()
    {
        float post = _sinceLanding < highlightDecaySeconds
            ? 1f - Smooth(_sinceLanding / highlightDecaySeconds) : 0f;
        float pre = _falling
            ? Smooth((FallProgress() - highlightStartsAt) / Mathf.Max(0.01f, 1f - highlightStartsAt))
            : 0f;
        return Mathf.Max(pre, post);
    }

// 0 at the apex, 1 at the resting height. Measured from the resting height, not the
    // pan surface: the body centre sits ~1.7 units above the surface when landed.
    float FallProgress()
    {
        if (!_falling) return 0f;
        float span = Mathf.Max(0.5f, _apexHeight - _restHeight);
        return 1f - Mathf.Clamp01((_player.HeightAbovePlaySurface - _restHeight) / span);
    }


void UpdateHighlight(float dt)
    {
        float k = HighlightStrength();
        if (_outline.sprite != _body.sprite || _outline.flipX != _body.flipX || _outline.flipY != _body.flipY)
        {
            _flash.sprite = _hot.sprite = _body.sprite; _flash.flipX = _hot.flipX = _body.flipX; _flash.flipY = _hot.flipY = _body.flipY;
            foreach (var o in _outlines) { o.sprite = _body.sprite; o.flipX = _body.flipX; o.flipY = _body.flipY; }
            foreach (var o in _sticker) { o.sprite = _body.sprite; o.flipX = _body.flipX; o.flipY = _body.flipY; }
        }

        Vector3 bs = _body.transform.lossyScale;
        float sx = Mathf.Max(0.001f, Mathf.Abs(bs.x)), sy = Mathf.Max(0.001f, Mathf.Abs(bs.y)), sz = Mathf.Max(0.001f, Mathf.Abs(bs.z));

        // white contour: mock = 12 offsets, alpha 0.35 + 0.65k, a punch right at the touch
        var oc = outlineColor; oc.a = k > 0.01f ? outlineColor.a * Mathf.Min(1f, 0.35f + 0.65f * k) : 0f;
        float punch = _sinceLanding < 0.12f ? 1f + 0.5f * (1f - _sinceLanding / 0.12f) : 1f;
        float th = outlineThickness * (0.7f + 0.3f * k) * punch;
        for (int i = 0; i < _outlines.Count; i++)
        {
            float a = i * Mathf.PI * 2f / _outlines.Count;
            _outlines[i].color = oc;
            _outlines[i].transform.localPosition = new Vector3(Mathf.Cos(a) * th / sx, Mathf.Sin(a) * th / sy, outlineDepth / sz);
        }
        for (int i = 0; i < _sticker.Count; i++)
        {
            float a = i * Mathf.PI * 2f / _sticker.Count;
            _sticker[i].color = stickerColor;
            _sticker[i].transform.localPosition = new Vector3(Mathf.Cos(a) * stickerThickness / sx, Mathf.Sin(a) * stickerThickness / sy, stickerDepth / sz);
        }

        // the butt itself goes white-hot (additive silhouette) with a soft halo behind it
        _hot.color = new Color(1f, 1f, 1f, hotStrength * k);
        var gc = glowColor; gc.a = glowColor.a * k;
        _glow.color = gc;
        float r = glowRadius * (0.6f + 0.4f * k) * 2f;
        _glow.transform.localScale = new Vector3(r / sx, r / sy, 1f);

        float f = _sinceLanding < flashSeconds ? 1f - _sinceLanding / flashSeconds : 0f;
        _flash.color = new Color(1f, 1f, 1f, f);
    }

    void UpdateLanding(float dt)
    {
        // pulsing target on the pan while the dog falls: the glowing end goes here
        bool targetOn = landingTarget && _hasLanded && _falling && _target != null;
        if (_target != null) _target.enabled = targetOn;
        if (_targetGlow != null) _targetGlow.enabled = targetOn;
        if (targetOn)
        {
            float k = FallProgress();
            float pulse = 0.7f + 0.3f * Mathf.Sin(Time.time * 9f);
            float a = Mathf.Clamp01(0.3f + 0.7f * k) * pulse;
            float rx = targetRx * (1.2f - 0.2f * k), ry = targetRy * (1.2f - 0.2f * k);
            for (int i = 0; i < _targetPts.Length; i++)
            {
                float ang = i / (float)(_targetPts.Length - 1) * Mathf.PI * 2f;
                _targetPts[i] = new Vector3(_landPos.x + Mathf.Cos(ang) * rx, _landPos.y + Mathf.Sin(ang) * ry, _landPos.z);
            }
            _target.SetPositions(_targetPts);
            var c = glowColor; c.a = a;
            _target.startColor = _target.endColor = c;
            _targetGlow.transform.position = _landPos;
            _targetGlow.transform.localScale = new Vector3(rx * 2.6f, ry * 2.6f, 1f);
            var g = glowColor; g.a = a * 0.6f;
            _targetGlow.color = g;
        }

        // ring running out across the pan from the butt
        bool ringOn = _sinceLanding < ringSeconds;
        _ring.enabled = ringOn;
        if (ringOn)
        {
            float k = _sinceLanding / ringSeconds;
            float rx = 0.5f + 1.8f * k, ry = 0.15f + 0.5f * k;
            for (int i = 0; i < _ringPts.Length; i++)
            {
                float a = i / (float)(_ringPts.Length - 1) * Mathf.PI * 2f;
                _ringPts[i] = new Vector3(_landPos.x + Mathf.Cos(a) * rx, _landPos.y + Mathf.Sin(a) * ry, _landPos.z);
            }
            _ring.SetPositions(_ringPts);
            _ring.widthMultiplier = 0.12f * (1f - k) + 0.02f;
            var c = inkFill; c.a = 1f - k;
            _ring.startColor = _ring.endColor = c;
        }

        // burst lines shooting up right at the touch (mock: purple ink under a cream stroke)
        float t0 = _sinceLanding;
        for (int i = 0; i < _lines.Count; i++)
        {
            float a = (t0 - _lineDelay[i]) / 0.45f;
            bool on = a > 0f && a < 1f;
            _lines[i].enabled = on;
            _linesBack[i].enabled = on;
            if (!on) continue;
            float x = _landPos.x - (burstLines - 1) * 0.2f + i * 0.4f;
            float len = 0.9f + 0.9f * ((i * 7) % 5) / 5f;
            float y0 = _landPos.y + a * 3.0f, y1 = y0 + len * (1f - a);
            _lines[i].SetPosition(0, new Vector3(x, y0, _landPos.z));
            _lines[i].SetPosition(1, new Vector3(x, y1, _landPos.z));
            _linesBack[i].SetPosition(0, new Vector3(x, y0, _landPos.z + 0.01f));
            _linesBack[i].SetPosition(1, new Vector3(x, y1, _landPos.z + 0.01f));
            var c = inkFill; c.a = 1f - a;
            _lines[i].startColor = _lines[i].endColor = c;
            var cb = inkOutline; cb.a = 0.92f * (1f - a);
            _linesBack[i].startColor = _linesBack[i].endColor = cb;
        }
    }

    // ── words (UI Toolkit) ──────────────────────────────────────────────

    bool EnsureUi()
    {
        if (_uiParent != null) return true;
        if (_doc == null)
        {
            var ctrl = FindFirstObjectByType<CrazyPanDogUIController>();
            if (ctrl != null) _doc = ctrl.GetComponent<UIDocument>();
        }
        if (_doc == null || _doc.rootVisualElement == null) return false;
        var start = _doc.rootVisualElement.Q("start-screen");
        _uiParent = start ?? _doc.rootVisualElement;
        _prompt = _doc.rootVisualElement.Q<VisualElement>("play-prompt");
        _counter = MakeLabel("x1", 30f, -6f);
        _butt = MakeLabel("BUTT!", 26f, -7f);
        _higher = MakeLabel("HIGHER!", higherFontSize, -5f);
        return true;
    }

    Label MakeLabel(string text, float size, float tiltDeg)
    {
        var l = new Label(text) { pickingMode = PickingMode.Ignore };
        l.style.position = Position.Absolute;
        l.style.unityFontStyleAndWeight = FontStyle.Bold;
        l.style.fontSize = size;
        l.style.color = inkFill;
        l.style.unityTextOutlineWidth = size * 0.09f;
        l.style.unityTextOutlineColor = inkOutline;
        l.style.letterSpacing = 1.5f;
        l.style.rotate = new Rotate(Angle.Degrees(tiltDeg));
        l.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-50f));
        l.style.opacity = 0f;
        l.style.textShadow = new TextShadow { offset = new Vector2(2f, 3f), blurRadius = 0f, color = new Color(0.24f, 0.10f, 0.35f, 0.55f) };
        _uiParent.Add(l);
        return l;
    }

    void RemoveLabels()
    {
        _counter?.RemoveFromHierarchy();
        _butt?.RemoveFromHierarchy();
        _higher?.RemoveFromHierarchy();
        _counter = _butt = _higher = null;
        if (_prompt != null) _prompt.style.opacity = StyleKeyword.Null;   // hand the prompt back to the controller
        _prompt = null;
        _uiParent = null;
    }

    Vector2 PanelPos(Vector3 world)
    {
        var cam = Camera.main;
        if (cam == null || _doc == null) return Vector2.zero;
        Vector3 sp = cam.WorldToScreenPoint(world);
        return RuntimePanelUtils.ScreenToPanel(_doc.rootVisualElement.panel, new Vector2(sp.x, Screen.height - sp.y));
    }

    static void Place(Label l, Vector2 p, float scale, float opacity)
    {
        l.style.left = p.x;
        l.style.top = p.y;
        l.style.scale = new Scale(Vector3.one * scale);
        l.style.opacity = opacity;
    }

    void UpdateWords(float dt)
    {
        if (!EnsureUi()) return;

        // the control hint fades in shortly before the touch, holds through the landing, fades out on the way up
        if (_prompt != null)
        {
            bool promptOn = (_falling && FallProgress() > promptLeadProgress) || _sinceLanding < promptHoldSeconds;
            _promptAlpha = Mathf.MoveTowards(_promptAlpha, promptOn ? 1f : 0.08f, dt * (promptOn ? 5f : 1.8f));
            // The stamp stays readable the whole time; the beat only swells it.
            // Fading it to 8 % between touches is why nobody saw it.
            _prompt.style.opacity = Mathf.Lerp(0.85f, 1f, _promptAlpha);
            float swell = 1f + 0.08f * _promptAlpha;
            _prompt.style.scale = new Scale(new Vector3(swell, swell, 1f));
        }

        // counter beside the spinning dog
        if (_spinning || _starAlpha > 0.05f)
        {
            int n = Mathf.Clamp(1 + Mathf.FloorToInt(_spinDeg / counterTickDegrees), 1, counterMax);
            if (n != _shownCount) { _shownCount = n; _counter.text = "x" + n; _counterPop = 0.15f; }
            _counterPop = Mathf.Max(0f, _counterPop - dt);
            float pop = 1f + 0.35f * (_counterPop / 0.15f);
            Vector3 c = _body.bounds.center;
            Place(_counter, PanelPos(new Vector3(c.x + 1.9f, c.y + 1.3f, c.z)), pop, _starAlpha);
        }
        else _counter.style.opacity = 0f;

        // BUTT! right at the touch
        if (_sinceLanding < 0.75f)
        {
            float k = _sinceLanding / 0.75f;
            float sc = EaseOutBack(Mathf.Clamp01(k / 0.18f)) * (1f - 0.15f * Smooth((k - 0.6f) / 0.4f));
            Place(_butt, PanelPos(new Vector3(_landPos.x + 2.1f, _landPos.y + 0.45f, _landPos.z)), sc, 1f - Smooth((k - 0.65f) / 0.35f));
        }
        else _butt.style.opacity = 0f;

        // HIGHER! a beat later, rising
        float t0 = _sinceLanding - higherDelay;
        if (t0 >= 0f && t0 < higherSeconds)
        {
            float k = t0 / higherSeconds;
            float sc = 0.7f + 0.3f * EaseOutBack(Mathf.Clamp01(k / 0.25f));   // tops out near 1.0, no big overshoot
            Place(_higher, PanelPos(new Vector3(_landPos.x, _landPos.y + 2.2f + higherRise * k, _landPos.z)), sc, 1f - Smooth((k - 0.6f) / 0.4f));
        }
        else _higher.style.opacity = 0f;
    }

    // ── helpers ─────────────────────────────────────────────────────────

    void SetVisible(bool on)
    {
        foreach (var o in _outlines) if (o != null) o.enabled = on;
        foreach (var o in _sticker) if (o != null) o.enabled = on;
        if (_flash != null) _flash.enabled = on;
        if (_hot != null) _hot.enabled = on;
        if (_glow != null) _glow.enabled = on;
        for (int i = 0; i < _stars.Count; i++) if (_stars[i] != null) _stars[i].enabled = on;
        if (!on)
        {
            if (_ring != null) _ring.enabled = false;
            if (_target != null) _target.enabled = false;
            if (_targetGlow != null) _targetGlow.enabled = false;
            for (int i = 0; i < _lines.Count; i++) if (_lines[i] != null) _lines[i].enabled = false;
            for (int i = 0; i < _linesBack.Count; i++) if (_linesBack[i] != null) _linesBack[i].enabled = false;
        }
    }

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    static float EaseOutBack(float x) { const float c1 = 1.70158f, c3 = c1 + 1f; return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f); }

    static Sprite SquareSprite()
    {
        if (_squareSprite != null) return _squareSprite;
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var px = new Color[16];
        for (int i = 0; i < px.Length; i++) px[i] = Color.white;
        tex.SetPixels(px); tex.Apply();
        _squareSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
        return _squareSprite;
    }

    static Sprite GlowSprite()
    {
        if (_glowSprite != null) return _glowSprite;
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float a = Mathf.Clamp01(1f - r);
                a = a * a * (3f - 2f * a);
                px[y * n + x] = new Color(1f, 1f, 1f, a * a);
            }
        tex.SetPixels(px); tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        _glowSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return _glowSprite;
    }

static Sprite StarSprite()
    {
        if (_starSprite != null) return _starSprite;
        const int n = 96;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color[n * n];
        var ink = new Color(0.40f, 0.30f, 0.62f, 1f);
        // Four-point star polygon like the mock: outer radius 1, inner radius 0.45,
        // filled with a thin ink contour.
        var vx = new Vector2[8];
        for (int k = 0; k < 8; k++)
        {
            float rr = (k % 2 == 1) ? 0.45f : 1f;
            float a = k * Mathf.PI / 4f;
            vx[k] = new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr);
        }
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2(((x + 0.5f) / n - 0.5f) * 2f, ((y + 0.5f) / n - 0.5f) * 2f) / 0.96f;
                if (InPoly(vx, p, 0.84f)) px[y * n + x] = Color.white;
                else if (InPoly(vx, p, 1f)) px[y * n + x] = ink;
                else px[y * n + x] = Color.clear;
            }
        tex.SetPixels(px); tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        _starSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return _starSprite;
    }

static bool InPoly(Vector2[] v, Vector2 p, float scale)
    {
        bool inside = false;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
        {
            Vector2 a = v[i] * scale, b = v[j] * scale;
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

}
