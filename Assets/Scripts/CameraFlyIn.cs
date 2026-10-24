using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Opening shot when the app starts: the camera begins high up in space and
/// falls down to the pan, with height stamps rushing past, so the very first
/// thing a player sees is how high this game goes. Then the title pops in.
/// Once per app launch; a tap skips it. Three variants for now (prototype):
///   0 Sturzflug  — tight frame, accelerating dive, hard brake at the pan
///   1 Panorama   — starts zoomed far out over everything, then glides in
///   2 Mit Hund   — the camera rides along with the dog falling from space
///   3 Möwe       — the gull carries the dog over the broken wall, drops
///                  him ("Oops!"), and he falls through the kitchen (default)
/// Added by <see cref="CrazyPanDogUIController"/> on the title screen.
/// </summary>
public class CameraFlyIn : MonoBehaviour
{
    public const string VariantPref = "FlyInVariant";
    public static bool Played;

    const float StartHeight = 1800f;   // metres above the pan
    static readonly int[] Marks = { 1500, 1000, 500, 200, 100, 50, 25 };

    CameraHeightZoom _cam;
    PlayerController _dog;
    Rigidbody2D _dogRb;
    VisualElement _root, _startScreen;
    readonly Label[] _marks = new Label[Marks.Length];
    int _variant;
    float _t, _duration;
    float _endCentre, _endOrtho, _panY;
    bool _done;

    public static bool ShouldPlay => !Played;

    public void Begin(CameraHeightZoom cam, PlayerController dog, VisualElement uiRoot)
    {
        _cam = cam;
        _dog = dog;
        _dogRb = dog != null ? dog.GetComponent<Rigidbody2D>() : null;
        _root = uiRoot;
        _startScreen = uiRoot != null ? uiRoot.Q<VisualElement>("start-screen") : null;
        _variant = Mathf.Clamp(PlayerPrefs.GetInt(VariantPref, 3), 0, 3);
        _duration = _variant == 1 ? 4.2f : _variant == 2 ? 4.0f : _variant == 3 ? GullTotal : 3.4f;
        Played = true;

        _cam.RestingFrame(out _endCentre, out _endOrtho);
        _panY = _cam.PanY;
        CameraHeightZoom.OverrideActive = true;
        Place(0f);

        if (_startScreen != null) _startScreen.style.opacity = 0f;
        CrazyPanDogUIController.InputBlocked = true;

        for (int i = 0; i < Marks.Length; i++)
        {
            var l = new Label(Marks[i] + " m") { pickingMode = PickingMode.Ignore };
            l.AddToClassList("flyin-mark");
            l.style.display = DisplayStyle.None;
            _root?.Add(l);
            _marks[i] = l;
        }

        if ((_variant == 2 || _variant == 3) && _dogRb != null)
        {
            // Back over the middle of the pan: the title show may have him
            // anywhere, and from there he would miss the pan at the end.
            _dog.RecenterToSpawn();
            _dogRb.bodyType = RigidbodyType2D.Kinematic;
            _dogRb.linearVelocity = Vector2.zero;
        }
        if (_variant == 3) { BuildGull(); _dog.ScriptedMotion = true; }
    }

    // ── 3 Möwe ────────────────────────────────────────────────────────────────
    // Beats, in seconds: the gull flies in over the wall edge carrying the dog,
    // says "Oops!" and lets go, the dog tumbles down through the kitchen with
    // the camera riding along, and drops into the pan for real at the end.
    const float GullHeight = 66f;      // metres above the pan: the broken wall edge
    // Beats (s): the gull crosses in, hovers and says "Oops!", the dog falls
    // the whole way in a still wide shot, then the camera zooms in on the pan.
    // The zoom happens during the last part of the fall, so the dog lands
    // in the final frame and the logo pops at that very moment.
    const float GullIn = 2.4f, GullOops = 3.0f, GullFallEnd = 5.0f, GullTotal = 5.05f, GullCameraHandOver = 3.3f;
    Transform _gull;
    Label _oops;
    float _dogX, _gullWidth, _wideCentre, _wideOrtho;
    bool _released, _impacted;
    float _fallClock, _releasedAt, _baseFixed;
    const float SlowFrom = 0.78f, SlowScale = 0.3f;

    void SetTimeScale(float s)
    {
        if (Mathf.Approximately(Time.timeScale, s)) return;
        if (_baseFixed <= 0f) _baseFixed = Time.fixedDeltaTime / Mathf.Max(0.0001f, Time.timeScale);
        Time.timeScale = s;
        Time.fixedDeltaTime = _baseFixed * Mathf.Max(s, 0.05f);
    }

    void BuildGull()
    {
        var sprite = Resources.Load<Sprite>("Opening/Gull");
        if (sprite == null || _dog == null) return;
        var go = new GameObject("Opening Gull");
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.flipX = true;   // the art looks left; this gull flies right
        sr.sortingOrder = 2;
        _gullWidth = 14f;
        float scale = _gullWidth / Mathf.Max(0.01f, sprite.bounds.size.x);
        go.transform.localScale = new Vector3(scale, scale, 1f);
        _gull = go.transform;
        _dogX = _dogRb != null ? _dogRb.position.x : _dog.transform.position.x;

        // One still frame that holds the whole fall: the pan at the bottom,
        // the wall edge and the gull at the top.
        float bottom = _endCentre - _endOrtho;
        float top = _panY + GullHeight + 9f;
        _wideOrtho = (top - bottom) * 0.5f;
        _wideCentre = (top + bottom) * 0.5f;

        _oops = new Label("Oh no!") { pickingMode = PickingMode.Ignore };
        _oops.AddToClassList("flyin-oops");
        _oops.style.display = DisplayStyle.None;
        _root?.Add(_oops);
    }

    void PlaceGullStory(out float centre, out float ortho)
    {
        float t = _t;
        float gullY = _panY + GullHeight;

        // the gull: glides in from the left, hovers over the pan, then flaps off
        float halfW = _wideOrtho * (Camera.main != null ? Camera.main.aspect : 0.46f);
        float gx = t < GullIn
            ? Mathf.Lerp(_dogX - halfW - _gullWidth, _dogX - 0.8f, Ease3(t / GullIn))
            : _dogX - 0.8f + Mathf.Max(0f, t - GullOops) * Mathf.Max(0f, t - GullOops) * 4f;
        float gy = gullY + Mathf.Sin(t * 6f) * 0.5f + Mathf.Max(0f, t - GullOops) * Mathf.Max(0f, t - GullOops) * 3f;
        if (_gull != null) _gull.position = new Vector3(gx, gy, -5f);

        // the dog: hangs from the beak, then falls like a stone, tumbling
        float hang = gullY - 2.2f;
        if (_dogRb != null && !_released)
        {
            if (t < GullOops)
            {
                _dogRb.position = new Vector2(gx + 0.8f, hang + Mathf.Sin(t * 6f) * 0.5f);
                _dogRb.rotation = -8f + Mathf.Sin(t * 3f) * 6f;
            }
            else
            {
                // The fall runs on its own clock: full speed most of the way,
                // then slow motion for the last stretch above the pan, with
                // the whole world (and the camera) slowed down with it.
                float fPrev = Mathf.Clamp01(_fallClock / (GullFallEnd - GullOops));
                float slow = fPrev > SlowFrom ? SlowScale : 1f;
                SetTimeScale(slow);
                _fallClock += Time.unscaledDeltaTime * slow;
                float f = Mathf.Clamp01(_fallClock / (GullFallEnd - GullOops));
                _dogRb.position = new Vector2(Mathf.Lerp(gx + 0.8f, _dogX, Mathf.Clamp01(f * 3f)), Mathf.Lerp(hang, _panY + 2f, f * f));
                // two full turns that end butt-down, so the hand-over has no snap
                _dogRb.rotation = 720f * (1f - (1f - f) * (1f - f));
                if (f >= 1f) ReleaseDog();
            }
        }

        // "Oops!" pops beside the gull as he lets go
        if (_oops != null)
        {
            bool on = t > GullOops - 0.35f && t < GullOops + 1.1f;
            _oops.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (on && Camera.main != null && _root?.panel != null)
            {
                Vector3 sp = Camera.main.WorldToScreenPoint(new Vector3(gx - 4f, gy + 4f, 0f));
                Vector2 p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Screen.height - sp.y));
                _oops.style.left = p.x;
                _oops.style.top = p.y;
                float pop = Mathf.Clamp01((t - (GullOops - 0.35f)) / 0.15f);
                float sc = Mathf.Lerp(1.6f, 1f, pop);
                _oops.style.scale = new Scale(new Vector3(sc, sc, 1f));
            }
        }

        // The camera holds the wide still shot while the gull flies in. Soon
        // after the drop the game's own camera takes over: it frames the pan
        // at the bottom and the falling dog at the top, so it closes in on
        // the fall by itself and simply carries on into the title screen.
        // A hand-over at the end of a scripted zoom was the visible seam.
        ortho = _wideOrtho;
        centre = _wideCentre;
        if (t >= GullCameraHandOver && CameraHeightZoom.OverrideActive)
        {
            CameraHeightZoom.OverrideActive = false;
            CameraHeightZoom.ContractSpeedOverride = 2.6f;
        }
    }

    void ReleaseDog()
    {
        if (_released || _dogRb == null) return;
        _released = true;
        _releasedAt = Time.unscaledTime;
        GameplayEventBus.TrampolineLanding += OnDogLanded;
        _dog.ScriptedMotion = false;
        _dog.ResetSessionScores();
        _dogRb.rotation = Mathf.Round(_dogRb.rotation / 360f) * 360f;
        _dogRb.bodyType = RigidbodyType2D.Dynamic;
        _dogRb.linearVelocity = new Vector2(0f, -8f);
    }

    void OnDogLanded(TrampolineLandingInfo info)
    {
        if (info.Dog == _dog) Impact();
    }

    // ── the landing: hit-stop, flash, ring, stars, shake — then the title ──
    void Impact()
    {
        if (_impacted) return;
        _impacted = true;
        GameplayEventBus.TrampolineLanding -= OnDogLanded;
        StartCoroutine(ImpactRoutine());
    }

    System.Collections.IEnumerator ImpactRoutine()
    {
        // A beat of stillness sells the hit.
        SetTimeScale(0f);
        Vector2 at = Vector2.zero;
        var cam = Camera.main;
        if (cam != null && _root?.panel != null && _dog != null)
        {
            Vector3 sp = cam.WorldToScreenPoint(_dog.transform.position);
            at = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Screen.height - sp.y));
        }

        var flash = new VisualElement { pickingMode = PickingMode.Ignore };
        flash.AddToClassList("flyin-flash");
        var ring = new VisualElement { pickingMode = PickingMode.Ignore };
        ring.AddToClassList("flyin-ring");
        _root?.Add(ring);
        _root?.Add(flash);
        var stars = new System.Collections.Generic.List<VisualElement>();
        for (int i = 0; i < 8; i++)
        {
            var st = new VisualElement { pickingMode = PickingMode.Ignore };
            st.AddToClassList("flyin-star");
            st.generateVisualContent += CrazyPanDogUIController.DrawStar;
            _root?.Add(st);
            stars.Add(st);
        }

        yield return new WaitForSecondsRealtime(0.09f);
        SetTimeScale(1f);
        _cam.TriggerShake(0.7f, 0.35f);
        Finish();   // the logo pops right on the hit

        float t = 0f;
        while (t < 0.6f)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / 0.6f);
            flash.style.opacity = Mathf.Clamp01(1f - t / 0.22f) * 0.85f;
            float rs = Mathf.Lerp(0.2f, 3.2f, 1f - (1f - u) * (1f - u));
            ring.style.left = at.x; ring.style.top = at.y;
            ring.style.scale = new Scale(new Vector3(rs, rs * 0.45f, 1f));
            ring.style.opacity = 1f - u;
            for (int i = 0; i < stars.Count; i++)
            {
                float a = i * Mathf.PI * 2f / stars.Count + 0.4f;
                float r = Mathf.Lerp(10f, 150f, 1f - (1f - u) * (1f - u));
                stars[i].style.left = at.x + Mathf.Cos(a) * r;
                stars[i].style.top = at.y + Mathf.Sin(a) * r * 0.7f - u * 40f;
                stars[i].style.rotate = new Rotate(u * 220f);
                stars[i].style.opacity = 1f - u * u;
            }
            yield return null;
        }
        flash.RemoveFromHierarchy();
        ring.RemoveFromHierarchy();
        foreach (var st in stars) st.RemoveFromHierarchy();
    }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    static float Ease3(float u) => 1f - Mathf.Pow(1f - Mathf.Clamp01(u), 3f);

    void Update()
    {
        if (_cam == null || _done) return;
        _t += Time.unscaledDeltaTime;

        var pointer = UnityEngine.InputSystem.Pointer.current;
        bool skip = _t > 0.3f && pointer != null && pointer.press.wasPressedThisFrame;
        if (_variant == 3)
        {
            if (skip) { SetTimeScale(1f); Finish(); return; }
            Place(0f);
            if (_released && !_impacted && Time.unscaledTime - _releasedAt > 0.6f) Impact();   // safety net
            return;
        }
        float u = skip ? 1f : Mathf.Clamp01(_t / _duration);
        Place(u);
        PlaceMarks();
        if (u >= 1f) Finish();
    }

    // Camera centre and size along the fly-in, u = 0..1.
    void Place(float u)
    {
        float top = _panY + StartHeight;
        float centre, ortho;
        switch (_variant)
        {
            case 3:
                PlaceGullStory(out centre, out ortho);
                break;
            case 1:
            {
                // Panorama: hold wide over the whole climb, then glide in.
                float hold = 0.18f;
                float g = Mathf.Clamp01((u - hold) / (1f - hold));
                float e = g * g * (3f - 2f * g);
                float wideOrtho = 260f;
                float wideCentre = _panY + StartHeight * 0.55f;
                ortho = Mathf.Exp(Mathf.Lerp(Mathf.Log(wideOrtho), Mathf.Log(_endOrtho), e));
                centre = Mathf.Lerp(wideCentre, _endCentre, e);
                break;
            }
            case 2:
            {
                // With the dog: a steady fall that brakes late, frame a little wider.
                float e = 1f - Mathf.Pow(1f - u, 2.6f);
                ortho = Mathf.Lerp(_endOrtho * 2.2f, _endOrtho, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, u)));
                centre = Mathf.Lerp(top, _endCentre, e);
                if (_dogRb != null && u < 0.97f)
                {
                    float dogY = Mathf.Max(_panY + 6f, centre - ortho * 0.15f);
                    _dogRb.position = new Vector2(_dogRb.position.x, dogY);
                    _dogRb.rotation += 720f * Time.unscaledDeltaTime;
                }
                break;
            }
            default:
            {
                // Dive: accelerate, then brake hard on the pan.
                float e = u < 0.7f
                    ? 0.85f * Mathf.Pow(u / 0.7f, 2f)
                    : 0.85f + 0.15f * (1f - Mathf.Pow(1f - (u - 0.7f) / 0.3f, 3f));
                ortho = Mathf.Lerp(_endOrtho * 1.8f, _endOrtho, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, u)));
                centre = Mathf.Lerp(top, _endCentre, e);
                break;
            }
        }
        CameraHeightZoom.OverrideCentreY = centre;
        CameraHeightZoom.OverrideOrtho = ortho;
    }

    // Height stamps sit at the right edge at their world height and rush past.
    void PlaceMarks()
    {
        var cam = Camera.main;
        if (cam == null || _root == null || _root.panel == null) return;
        for (int i = 0; i < Marks.Length; i++)
        {
            var l = _marks[i];
            Vector3 sp = cam.WorldToScreenPoint(new Vector3(0f, _panY + Marks[i], 0f));
            bool on = sp.y > -40f && sp.y < Screen.height + 40f && _variant != 3;
            l.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) continue;
            Vector2 p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(0f, Screen.height - sp.y));
            l.style.top = p.y;
        }
    }

    void Finish()
    {
        _done = true;
        CameraHeightZoom.OverrideActive = false;
        CrazyPanDogUIController.InputBlocked = false;
        foreach (var l in _marks) l?.RemoveFromHierarchy();
        _oops?.RemoveFromHierarchy();
        if (_gull != null) StartCoroutine(GullOff());

        if (_variant == 3) ReleaseDog();
        else if (_variant == 2 && _dogRb != null)
        {
            // Let him drop the last bit into the pan for real.
            _dogRb.rotation = Mathf.Round(_dogRb.rotation / 360f) * 360f;
            _dogRb.bodyType = RigidbodyType2D.Dynamic;
            _dogRb.linearVelocity = new Vector2(0f, -18f);
        }

        if (_variant == 3 && _startScreen != null)
        {
            // The launch intro's own hand-over: the logo pops big in the
            // middle and glides up into its spot, the rest fades in under it.
            GetComponent<CrazyPanDogUIController>()?.PlayLogoOverScene();
            StartCoroutine(FadeInStartScreen());
        }
        else if (_startScreen != null) StartCoroutine(PopTitle());
        else if (_gull == null) Destroy(this);
    }

    // The title pieces arrive one after another rather than in one fade:
    // the tag drops in, the player chip slides from the right, the buttons
    // rise from below, the hold stamp pops last.
    System.Collections.IEnumerator FadeInStartScreen()
    {
        var tag = _startScreen.Q("tutorial-hint");
        var chip = _startScreen.Q("btn-profile");
        var bar = _startScreen.Q(className: "start-bottom-bar");
        var prompt = _startScreen.Q("play-prompt");
        var pieces = new (VisualElement el, float at, Vector2 from)[]
        {
            (tag, 0.45f, new Vector2(0f, -80f)),
            (chip, 0.6f, new Vector2(160f, 0f)),
            (bar, 0.8f, new Vector2(0f, 120f)),
            (prompt, 1.0f, Vector2.zero),
        };
        foreach (var p in pieces) if (p.el != null) p.el.style.opacity = 0f;
        _startScreen.style.opacity = StyleKeyword.Null;

        float t = 0f;
        while (t < 1.4f)
        {
            t += Time.unscaledDeltaTime;
            foreach (var p in pieces)
            {
                if (p.el == null) continue;
                float u = Mathf.Clamp01((t - p.at) / 0.3f);
                float e = EaseOutBack(u);
                p.el.style.opacity = u > 0f ? 1f : 0f;
                if (p.from == Vector2.zero)
                {
                    float sc = Mathf.LerpUnclamped(0.3f, 1f, e);
                    p.el.style.scale = new Scale(new Vector3(sc, sc, 1f));
                }
                else p.el.style.translate = new Translate(Mathf.LerpUnclamped(p.from.x, 0f, e), Mathf.LerpUnclamped(p.from.y, 0f, e));
            }
            yield return null;
        }
        foreach (var p in pieces)
        {
            if (p.el == null) continue;
            p.el.style.opacity = StyleKeyword.Null;
            p.el.style.translate = StyleKeyword.Null;
            p.el.style.scale = StyleKeyword.Null;
        }
        yield return new WaitForSecondsRealtime(1.2f);
        CameraHeightZoom.ContractSpeedOverride = 0f;
        while (_gull != null) yield return null;
        Destroy(this);
    }

    // The gull carries on up and out of the picture, then is gone.
    System.Collections.IEnumerator GullOff()
    {
        float t = 0f;
        while (t < 2.5f && _gull != null)
        {
            t += Time.unscaledDeltaTime;
            _gull.position += new Vector3(14f, 8f, 0f) * Time.unscaledDeltaTime;
            yield return null;
        }
        if (_gull != null) Destroy(_gull.gameObject);
        _gull = null;
    }

    System.Collections.IEnumerator PopTitle()
    {
        float t = 0f;
        while (t < 0.35f)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / 0.35f);
            _startScreen.style.opacity = u;
            float s = Mathf.Lerp(1.15f, 1f, 1f - Mathf.Pow(1f - u, 3f));
            _startScreen.style.scale = new Scale(new Vector3(s, s, 1f));
            yield return null;
        }
        _startScreen.style.opacity = StyleKeyword.Null;
        _startScreen.style.scale = StyleKeyword.Null;
        while (_gull != null) yield return null;
        Destroy(this);
    }

    void OnDestroy()
    {
        GameplayEventBus.TrampolineLanding -= OnDogLanded;
        if (Time.timeScale < 1f && Time.timeScale > 0f || Time.timeScale == 0f && _impacted) SetTimeScale(1f);
        CameraHeightZoom.ContractSpeedOverride = 0f;
        if (_dog != null) _dog.ScriptedMotion = false;
        if (_gull != null) Destroy(_gull.gameObject);
        _oops?.RemoveFromHierarchy();
        if (!_done)
        {
            CameraHeightZoom.OverrideActive = false;
            CrazyPanDogUIController.InputBlocked = false;
        }
    }
}
