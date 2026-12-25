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
///                  him ("Oh no!"), he falls into the pan and bounces up into
///                  the logo, which assembles around him (default)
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

    // While the opening runs, a tap belongs to it (skip) and must not also reach
    // the title's "tap anywhere to start". The skip frame itself is swallowed too,
    // because the title may read the same press after this script handled it.
    static bool s_holdsTaps;
    static int s_swallowUntilFrame = -1;
    public static bool SwallowsTaps => s_holdsTaps || Time.frameCount <= s_swallowUntilFrame;
    /// <summary>A control on the title handled this frame's press: the title must not also read it as "start".</summary>
    public static void SwallowTap() => s_swallowUntilFrame = Time.frameCount + 1;

    public void Begin(CameraHeightZoom cam, PlayerController dog, VisualElement uiRoot)
    {
        _cam = cam;
        _dog = dog;
        _dogRb = dog != null ? dog.GetComponent<Rigidbody2D>() : null;
        _root = uiRoot;
        _startScreen = uiRoot != null ? uiRoot.Q<VisualElement>("start-screen") : null;
        _variant = Mathf.Clamp(PlayerPrefs.GetInt(VariantPref, 3), 0, 3);
        _duration = _variant == 1 ? 4.2f : _variant == 2 ? 4.0f : _variant == 3 ? 0f : 3.4f;
        Played = true;

        _cam.RestingFrame(out _endCentre, out _endOrtho);
        _panY = _cam.PanY;
        if (_variant != 3)
        {
            CameraHeightZoom.OverrideActive = true;
            Place(0f);
        }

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
        if (_variant == 3 && _dogRb != null) BeginGull();
        s_holdsTaps = true;
        GameplayEventBus.RaiseOpeningStarted();
    }

    // ── 3 Möwe ────────────────────────────────────────────────────────────────
    // The gull flies in over the broken wall edge carrying the dog, says
    // "Oh no!" and lets go right above the spot where the logo's own dog
    // sits. Everything after that is the game itself: he falls, tumbles, lands
    // in the pan and bounces, the ordinary camera filming it all. The bounce
    // is just strong enough to top out on the logo's dog, turning a little
    // into its pose; time nearly stops there while the logo pops in around him
    // (OpeningLogoBuild), then runs on, he lands again and the title is there.
    const float GullHeight = 66f;      // metres above the pan: the broken wall edge
    const float GullIn = 2.4f, GullOops = 3.0f;
    const float FallGravity = 1.8f;    // times the dog's own gravity: a real fall, a little brisker
    const float ApexTimeScale = 0.06f; // he all but hangs at the top while the logo builds
    const float LogoPace = 0.45f;      // the logo build's speed against real time (the mock's slow motion)
    // The title frame while the logo builds: wider than the tightest one (the
    // pan rim would hide DOG), about where the attract jumps keep it anyway.
    const float HoldZoom = 1.3f;

    enum Stage { Sleep, Carry, Fall, Rise, Show, Drop, Done }
    Stage _stage;

    // ── 3b Regal ──────────────────────────────────────────────────────────────
    // The ceiling variant's opening: no gull, the dog is asleep on the kitchen
    // shelf, turns in his sleep until he rolls off, and everything from the
    // fall on is the gull opening's own code. Set by CeilingStages (NaN = gull).
    public static float ShelfTopY = float.NaN;
    /// <summary>Leftmost and rightmost X he may lie at and still be wholly on the board.</summary>
    public static float ShelfMinX = float.NegativeInfinity, ShelfMaxX = float.PositiveInfinity;
    static bool ShelfOpening => !float.IsNaN(ShelfTopY);
    const float SleepFor = 2.0f;       // seconds of Zzz before he starts to turn
    const float TipFor = 0.5f;         // seconds of turning until he is over the edge
    const float TipTurn = 50f;         // degrees he turns in his sleep before he drops
    float _dogHalfLength, _dogHalfWidth;
    Transform _gull;
    Label _oops;
    float _dogX, _centreX, _gullWidth;
    float _baseFixed, _savedGravity;
    RigidbodyInterpolation2D _savedInterpolation;
    Vector3 _dogCentreOffset;          // body centre relative to the dog's pivot, upright
    float _pivotAboveFeet;             // dog's pivot above the bottom of his colliders, upright
    RigidbodyConstraints2D _savedConstraints;
    float _fallFromY, _fallFromRot;
    OpeningLogoBuild _build;
    TitleLogoSprite _logo;
    float _riseT, _riseDuration, _showT, _dropAt;
    bool _targetKnown;
    Vector2 _target;
    float _targetRot;

    void SetTimeScale(float s)
    {
        if (Mathf.Approximately(Time.timeScale, s)) return;
        if (_baseFixed <= 0f) _baseFixed = Time.fixedDeltaTime / Mathf.Max(0.0001f, Time.timeScale);
        Time.timeScale = s;
        Time.fixedDeltaTime = _baseFixed * Mathf.Max(s, 0.05f);
    }

    void BeginGull()
    {
        _dog.ScriptedMotion = true;
        _savedGravity = _dogRb.gravityScale;
        // Moved by hand while carried: interpolation would fight every placement (the flicker).
        _savedInterpolation = _dogRb.interpolation;
        _dogRb.interpolation = RigidbodyInterpolation2D.None;
        _dogRb.rotation = 0f;
        _dog.transform.rotation = Quaternion.identity;
        _dogX = _centreX = _dogRb.position.x;

        SpriteRenderer body = null;
        foreach (var r in _dog.GetComponentsInChildren<SpriteRenderer>())
            if (body == null || r.bounds.size.sqrMagnitude > body.bounds.size.sqrMagnitude) body = r;
        _dogCentreOffset = body != null ? body.bounds.center - _dog.transform.position : Vector3.zero;
        _dogCentreOffset.z = 0f;
        _dogHalfWidth = body != null ? body.bounds.size.x * 0.5f : 0.45f;
        _dogHalfLength = body != null ? body.bounds.size.y * 0.5f : 1.2f;
        float feet = _dog.transform.position.y;
        foreach (var c in _dog.GetComponentsInChildren<Collider2D>())
            if (!c.isTrigger) feet = Mathf.Min(feet, c.bounds.min.y);
        _pivotAboveFeet = _dog.transform.position.y - feet;
        _savedConstraints = _dogRb.constraints;

        var sprite = ShelfOpening ? null : Resources.Load<Sprite>("Opening/Gull");
        if (sprite != null)
        {
            var go = new GameObject("Opening Gull");
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.flipX = true;   // the art looks left; this gull flies right
            _gullWidth = 14f;
            float scale = _gullWidth / Mathf.Max(0.01f, sprite.bounds.size.x);
            go.transform.localScale = new Vector3(scale, scale, 1f);
            _gull = go.transform;
        }

        _oops = new Label(ShelfOpening ? "Zzz" : "Oh no!") { pickingMode = PickingMode.Ignore };
        _oops.AddToClassList("flyin-oops");
        _oops.style.display = DisplayStyle.None;
        _root?.Add(_oops);

        // The logo is placed (not drawn) from the start, so its dog's spot is known.
        _logo = TitleLogoSprite.Current;
        if (_logo != null)
        {
            _logo.Assembling = true;
            _build = OpeningLogoBuild.Create(_logo, _logo.Material);
        }

        // The normal camera films all of it; it only needs room for the gull
        // above the dog, and starts on that wide frame instead of zooming out to it.
        CameraHeightZoom.OverrideActive = false;
        CameraHeightZoom.ExtraHeadroom = ShelfOpening ? 2f : 6f;
        CameraHeightZoom.SnapNext = true;
        _stage = ShelfOpening ? Stage.Sleep : Stage.Carry;
        if (ShelfOpening) UpdateShelf(); else UpdateGull();
    }

    // Asleep on his side on the board, breathing, right under the logo's dog so
    // he lands beneath it like the gull's drop. Then he turns in his sleep, more
    // and more, until he is over the edge and falls — the gull's fall from there.
    void UpdateShelf()
    {
        float t = _t;
        var cam = Camera.main;
        if (_stage == Stage.Sleep)
        {
            ResolveTarget();
            float x = Mathf.Clamp(_targetKnown ? _target.x : _centreX, ShelfMinX, ShelfMaxX);
            float tip = Mathf.Clamp01((t - SleepFor) / TipFor);
            float rot = 90f + Mathf.Sin(t * 2.2f) * 3f + tip * tip * TipTurn;
            // His lowest point rests on the board, whichever way he is turned.
            float r = rot * Mathf.Deg2Rad;
            float below = _dogHalfWidth * Mathf.Abs(Mathf.Sin(r)) + _dogHalfLength * Mathf.Abs(Mathf.Cos(r));
            Vector3 off = Quaternion.Euler(0f, 0f, rot) * _dogCentreOffset;
            var pos = new Vector2(x - off.x, ShelfTopY + below - off.y);
            _dogRb.position = pos;
            _dogRb.rotation = rot;
            _dog.transform.SetPositionAndRotation(new Vector3(pos.x, pos.y, _dog.transform.position.z), Quaternion.Euler(0f, 0f, rot));
            if (tip >= 1f) LetGo();
        }

        // "Zzz" drifts up beside him while he sleeps; "huh?" as he goes over.
        if (_oops != null)
        {
            bool on = t < SleepFor + TipFor + 0.7f && _stage <= Stage.Fall;
            _oops.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (on && cam != null && _root?.panel != null)
            {
                bool awake = t >= SleepFor;
                _oops.text = awake ? "huh?" : "Zzz";
                float rise = awake ? 0f : Mathf.Repeat(t, 1.6f) * 0.8f;
                Vector3 centre = _dogRb.position + (Vector2)(Quaternion.Euler(0f, 0f, _dogRb.rotation) * _dogCentreOffset);
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(centre.x + 1.6f, centre.y + 1.4f + rise, 0f));
                Vector2 p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Screen.height - sp.y));
                _oops.style.left = p.x;
                _oops.style.top = p.y;
                float pop = awake ? Mathf.Clamp01((t - SleepFor) / 0.15f) : 1f;
                float sc = Mathf.Lerp(1.6f, 1f, pop) * (awake ? 1f : 0.8f);
                _oops.style.scale = new Scale(new Vector3(sc, sc, 1f));
            }
        }
    }

    // Where the dog's pivot must be, and how he must be turned, for his body
    // to cover the logo's dog in the frame the camera settles on. Known once
    // the UI has laid out the logo.
    void ResolveTarget()
    {
        var cam = Camera.main;
        if (_build == null || cam == null || !_build.TryLogoDogViewport(out Vector2 vp)) return;
        _cam.RestingFrame(out _, out float restOrtho);
        float ortho = restOrtho * HoldZoom;
        float centreY = _cam.FrameCentreFor(ortho);
        var centre = new Vector2(cam.transform.position.x + (vp.x - 0.5f) * 2f * ortho * cam.aspect, centreY + (vp.y - 0.5f) * 2f * ortho);
        _targetRot = _build.LogoDogRotation;
        Vector3 offset = Quaternion.Euler(0f, 0f, _targetRot) * _dogCentreOffset;
        _target = new Vector2(centre.x - offset.x, centre.y - offset.y);
        _targetKnown = true;
    }

    void UpdateGull()
    {
        float t = _t;
        float gullY = _panY + GullHeight;
        // He is dropped straight above the logo's dog, so he lands under it.
        if (_stage == Stage.Carry) { ResolveTarget(); if (_targetKnown) _dogX = _target.x; }

        // the gull: glides in from the left, hovers over the drop point, then flaps off up and away
        var cam = Camera.main;
        float halfW = cam != null ? cam.orthographicSize * cam.aspect : 20f;
        float off = Mathf.Max(0f, t - GullOops);
        float gx = t < GullIn
            ? Mathf.Lerp(_dogX - halfW - _gullWidth, _dogX - 0.8f, Ease3(t / GullIn))
            : _dogX - 0.8f + off * off * 4f;
        float gy = gullY + Mathf.Sin(t * 6f) * 0.5f + off * off * 3f;
        // Behind the dog (z -5), in front of the clouds.
        if (_gull != null) _gull.position = new Vector3(gx, gy, -4f);
        if (_gull != null && off > 3f) { Destroy(_gull.gameObject); _gull = null; }

        if (_stage == Stage.Carry)
        {
            // hanging from the beak
            var pos = new Vector2(gx + 0.8f, gullY - 2.2f + Mathf.Sin(t * 6f) * 0.5f);
            float rot = -8f + Mathf.Sin(t * 3f) * 6f;
            _dogRb.position = pos;
            _dogRb.rotation = rot;
            _dog.transform.SetPositionAndRotation(new Vector3(pos.x, pos.y, _dog.transform.position.z), Quaternion.Euler(0f, 0f, rot));
            if (t >= GullOops) LetGo();
        }

        // "Oh no!" pops beside the gull as he lets go
        if (_oops != null)
        {
            bool on = t > GullOops - 0.35f && t < GullOops + 1.1f;
            _oops.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (on && cam != null && _root?.panel != null)
            {
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(gx - 4f, gy + 4f, 0f));
                Vector2 p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Screen.height - sp.y));
                _oops.style.left = p.x;
                _oops.style.top = p.y;
                float pop = Mathf.Clamp01((t - (GullOops - 0.35f)) / 0.15f);
                float sc = Mathf.Lerp(1.6f, 1f, pop);
                _oops.style.scale = new Scale(new Vector3(sc, sc, 1f));
            }
        }
    }

    // A real fall: gravity, a tumble that ends butt-down in the pan, and the
    // game camera closing in on its own, down to the title frame.
    void LetGo()
    {
        _stage = Stage.Fall;
        // From now on he lives here: the title bounces him at this spot, not the middle.
        _dog.SetSpawnX(_dogRb.position.x);
        _dogRb.bodyType = RigidbodyType2D.Dynamic;
        _dogRb.interpolation = _savedInterpolation;
        _dogRb.gravityScale = _savedGravity * FallGravity;
        _dogRb.linearVelocity = Vector2.zero;
        _dogRb.angularVelocity = 0f;
        _fallFromY = _dogRb.position.y;
        _fallFromRot = _dogRb.rotation;
        _cam.RestingFrame(out _, out float restOrtho);
        CameraHeightZoom.MinOrtho = restOrtho * HoldZoom;
        CameraHeightZoom.ExtraHeadroom = 0f;
        CameraHeightZoom.ContractSpeedOverride = 7f;
        GameplayEventBus.TrampolineLanding += OnDogLanded;
        _dropAt = Time.unscaledTime;
    }

    // Height of the dog's pivot when he touches the pan.
    float LandingPivotY()
    {
        var pan = FindAnyObjectByType<bounce>();
        var col = pan != null ? pan.GetComponent<Collider2D>() : null;
        return (col != null ? col.bounds.max.y : _panY) + _pivotAboveFeet;
    }

    // Two turns spread over the height of the fall, so he arrives butt-down
    // however fast the game lets him fall. Same way round as the player spins him.
    void UpdateTumble()
    {
        float span = Mathf.Max(1f, _fallFromY - LandingPivotY());
        float f = Mathf.Clamp01((_fallFromY - _dogRb.position.y) / span);
        _dogRb.angularVelocity = 0f;
        _dogRb.MoveRotation(Mathf.Lerp(_fallFromRot, 720f, f));
    }

    void OnDogLanded(TrampolineLandingInfo info)
    {
        if (info.Dog != _dog) return;
        if (_stage == Stage.Fall) Bounce();
        else if (_stage == Stage.Drop) EndOpening();
    }

    // The bounce, set just strong enough that it tops out on the logo's dog,
    // with a slow turn that reaches the logo dog's tilt right at the top.
    void Bounce()
    {
        _stage = Stage.Rise;
        _dogRb.gravityScale = _savedGravity;
        if (!_targetKnown) ResolveTarget();
        float g = Mathf.Abs(Physics2D.gravity.y) * Mathf.Max(0.1f, _savedGravity);
        float height = _targetKnown ? Mathf.Max(0.5f, _target.y - _dogRb.position.y) : 3f;
        float speed = Mathf.Sqrt(2f * g * height);
        _riseDuration = speed / g;
        _riseT = 0f;
        // From the shelf he lands beside the logo dog's column (the board ends
        // before it), so the rise drifts him across; the gull's drop lands him
        // right under it and the drift is nil.
        float dx = _targetKnown ? _target.x - _dogRb.position.x : 0f;
        if (Mathf.Abs(dx) > 0.05f) _dogRb.constraints &= ~RigidbodyConstraints2D.FreezePositionX;
        _dogRb.linearVelocity = new Vector2(dx / _riseDuration, speed);
        _dogRb.angularVelocity = (_targetKnown ? _targetRot : 0f) / _riseDuration;
        // The logo's dog was measured against this exact frame; the camera holds it
        // until he kicks off, so no headroom or zoom rule can move the logo away
        // from where he tops out.
        _cam.RestingFrame(out _, out float restOrtho);
        float holdOrtho = restOrtho * HoldZoom;
        CameraHeightZoom.OverrideOrtho = holdOrtho;
        CameraHeightZoom.OverrideCentreY = _cam.FrameCentreFor(holdOrtho);
        CameraHeightZoom.OverrideActive = true;
    }

    void UpdateRise()
    {
        _riseT += Time.deltaTime;
        // time slows as he nears the top and all but stops there
        float u = _riseT / _riseDuration;
        SetTimeScale(Mathf.Lerp(1f, ApexTimeScale, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.92f, u))));
        if (u >= 0.92f) { _stage = Stage.Show; _showT = 0f; }
    }

    void UpdateShow()
    {
        _showT += Mathf.Min(Time.unscaledDeltaTime, 0.1f) * LogoPace;
        if (_build != null) _build.Tick(_showT);
        if (_showT >= OpeningLogoBuild.SwapAt || _build == null) Drop();
    }

    // The logo's dog takes over; time runs again and he kicks off it in a
    // backflip that carries him back to the middle of the pan, butt first.
    const float FlipKick = 4f;         // upward speed of the kick-off, world units/s

    void Drop()
    {
        _stage = Stage.Drop;
        _dropAt = Time.unscaledTime;
        CameraHeightZoom.OverrideActive = false;
        ShowTitle();
        _dog.SetSpawnX(_centreX);
        float g = Mathf.Abs(Physics2D.gravity.y) * Mathf.Max(0.1f, _dogRb.gravityScale);
        float drop = Mathf.Max(0.3f, _dogRb.position.y - LandingPivotY());
        float airTime = (FlipKick + Mathf.Sqrt(FlipKick * FlipKick + 2f * g * drop)) / g;
        // The dog is locked to vertical motion in the game; the flip needs the sideways
        // move, so the lock is lifted until he is back in the pan.
        _dogRb.constraints &= ~RigidbodyConstraints2D.FreezePositionX;
        // He turns about his centre of mass, so that is what has to arrive
        // over the middle (where it sits when he stands upright there).
        float comX = _dogRb.worldCenterOfMass.x;
        _dogRb.linearVelocity = new Vector2((_centreX + _dogRb.centerOfMass.x - comX) / airTime, FlipKick);
        // one full turn, rolling the way he travels, that ends upright
        float end = _centreX < comX ? 360f : -360f;
        _dogRb.angularVelocity = (end - Mathf.DeltaAngle(0f, _dogRb.rotation)) / airTime;
        StartCoroutine(EaseTimeBack());
    }

    System.Collections.IEnumerator EaseTimeBack()
    {
        float from = Time.timeScale, t = 0f;
        while (t < 0.3f)
        {
            t += Time.unscaledDeltaTime;
            SetTimeScale(Mathf.Lerp(from, 1f, Mathf.SmoothStep(0f, 1f, t / 0.3f)));
            yield return null;
        }
        SetTimeScale(1f);
    }

    // The whole title logo replaces the pieces, and the rest of the title comes in.
    void ShowTitle()
    {
        _done = true;
        s_holdsTaps = false;
        if (_build != null) _build.Finish();
        _build = null;
        if (_logo != null) _logo.Assembling = false;
        CrazyPanDogUIController.InputBlocked = false;
        _oops?.RemoveFromHierarchy();
        if (_startScreen != null) StartCoroutine(FadeInStartScreen());
    }

    // Back in the pan: the dog belongs to the game again.
    void EndOpening()
    {
        if (_stage == Stage.Done) return;
        _stage = Stage.Done;
        GameplayEventBus.TrampolineLanding -= OnDogLanded;
        CameraHeightZoom.ExtraHeadroom = 0f;
        _dog.ScriptedMotion = false;
        _dogRb.gravityScale = _savedGravity;
        _dogRb.interpolation = _savedInterpolation;
        _dogRb.constraints = _savedConstraints;
        _dog.ResetSessionScores();
    }

    const float SkipDropHeight = 7f;

    // A tap: straight to the title, the dog put back over the pan at once.
    void SkipGull()
    {
        SetTimeScale(1f);
        s_swallowUntilFrame = Time.frameCount + 1;
        CameraHeightZoom.OverrideActive = false;
        _dog.SetSpawnX(_centreX);
        if (_stage < Stage.Drop)
        {
            // Falling home from wherever he was took seconds and could land him on his head.
            // Put back a little above the pan instead, so he drops in and bounces like on the title.
            _dogRb.bodyType = RigidbodyType2D.Dynamic;
            _dogRb.constraints = _savedConstraints;
            _dogRb.gravityScale = _savedGravity;
            _dogRb.rotation = 0f;
            _dogRb.position = new Vector2(_centreX, LandingPivotY() + SkipDropHeight);
            _dog.transform.SetPositionAndRotation(new Vector3(_centreX, _dogRb.position.y, _dog.transform.position.z), Quaternion.identity);
            _dogRb.linearVelocity = Vector2.zero;
            _dogRb.angularVelocity = 0f;
            CameraHeightZoom.SnapNext = true;
        }
        if (_stage < Stage.Drop) ShowTitle();
        CameraHeightZoom.ContractSpeedOverride = 4f;
        if (_oops != null) _oops.style.display = DisplayStyle.None;
        if (_gull != null) StartCoroutine(GullOff());
        EndOpening();
    }

    void UpdateGullStages()
    {
        // Read live: when the opening begins, the camera may not have found the pan yet.
        _panY = _cam.PanY;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        bool tapped = _t > 0.3f && ((UnityEngine.InputSystem.Pointer.current != null
                      && UnityEngine.InputSystem.Pointer.current.press.wasPressedThisFrame)
                      || (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)));
        if (tapped && _stage < Stage.Drop) { SkipGull(); return; }

        if (ShelfOpening) UpdateShelf(); else UpdateGull();
        switch (_stage)
        {
            case Stage.Fall: UpdateTumble(); break;
            case Stage.Rise: UpdateRise(); break;
            case Stage.Show: UpdateShow(); break;
        }
        // safety nets: a fall or drop that never reaches the pan
        if ((_stage == Stage.Fall || _stage == Stage.Drop) && Time.unscaledTime - _dropAt > 6f) SkipGull();
    }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    static float Ease3(float u) => 1f - Mathf.Pow(1f - Mathf.Clamp01(u), 3f);

    void Update()
    {
        if (_cam == null) return;
        if (_variant == 3 && _dogRb != null)
        {
            if (_stage == Stage.Done) return;
            // Capped: the first frames after the scene loads arrive with long
            // deltas and would carry the gull halfway through its flight unseen.
            _t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            UpdateGullStages();
            return;
        }
        if (_done) return;
        _t += Time.unscaledDeltaTime;

        var pointer = UnityEngine.InputSystem.Pointer.current;
        bool skip = _t > 0.3f && pointer != null && pointer.press.wasPressedThisFrame;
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
            case 1:
            {
                // Panorama: hold wide over the whole climb, then glide in.
                float hold = 0.18f;
                float g = Mathf.Clamp01((u - hold) / (1f - hold));
                float e = g * g * (3f - 2f * g);
                float wideOrtho = CameraHeightZoom.CapForScreen(260f);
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
        s_holdsTaps = false;
        CameraHeightZoom.OverrideActive = false;
        CrazyPanDogUIController.InputBlocked = false;
        foreach (var l in _marks) l?.RemoveFromHierarchy();
        if (_variant == 2 && _dogRb != null)
        {
            // Let him drop the last bit into the pan for real.
            _dogRb.rotation = Mathf.Round(_dogRb.rotation / 360f) * 360f;
            _dogRb.bodyType = RigidbodyType2D.Dynamic;
            _dogRb.linearVelocity = new Vector2(0f, -18f);
        }

        if (_startScreen != null) StartCoroutine(PopTitle());
        else Destroy(this);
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
        // Not StyleKeyword.Null: that left the resolved opacity at 0 and the title stayed blank.
        _startScreen.style.opacity = 1f;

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
            p.el.style.opacity = 1f;
            p.el.style.translate = StyleKeyword.Null;
            p.el.style.scale = StyleKeyword.Null;
        }
        yield return new WaitForSecondsRealtime(1.2f);
        CameraHeightZoom.ContractSpeedOverride = 0f;
        while (_gull != null || _stage != Stage.Done) yield return null;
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
        Destroy(this);
    }

    void OnDestroy()
    {
        s_holdsTaps = false;
        GameplayEventBus.TrampolineLanding -= OnDogLanded;
        if (_variant == 3 && Time.timeScale > 0f && Time.timeScale < 1f) SetTimeScale(1f);
        CameraHeightZoom.ContractSpeedOverride = 0f;
        CameraHeightZoom.ExtraHeadroom = 0f;
        if (_dog != null) _dog.ScriptedMotion = false;
        if (_variant == 3 && _dogRb != null && _stage != Stage.Done)
        {
            _dogRb.gravityScale = _savedGravity;
            _dogRb.interpolation = _savedInterpolation;
            _dogRb.constraints = _savedConstraints;
            if (_dogRb.bodyType != RigidbodyType2D.Dynamic) _dogRb.bodyType = RigidbodyType2D.Dynamic;
            CameraHeightZoom.MinOrtho = 0f;
        }
        if (_build != null) _build.Finish();
        if (_logo != null) _logo.Assembling = false;
        if (_gull != null) Destroy(_gull.gameObject);
        _oops?.RemoveFromHierarchy();
        if (!_done)
        {
            CameraHeightZoom.OverrideActive = false;
            CrazyPanDogUIController.InputBlocked = false;
        }
    }
}
