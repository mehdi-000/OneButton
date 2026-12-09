using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Fuses magnifying lenses whose bubbles would cover each other.
///
/// The lenses keep a constant SCREEN size while the dogs live in world columns
/// only five units apart, so zoomed out the bubbles crowd each other almost
/// permanently and a dog you cannot see is a dog you cannot land.
///
/// The merge is a water-balloon klatsch, and it is mutual — no bubble ever
/// swallows another:
///
///   APART   — every lens is its own bubble on its own dog. Untouched.
///   KLATSCH — the rims touch. The bubbles press against each other, squashing
///             along the line between them like two water balloons — they never
///             overlap, so there is never a seam of one picture over another,
///             and every dog stays visible in its own glass the whole time.
///   ONE     — at the moment of deepest squash the pair becomes one bubble at
///             the group's centre, sized by volume (√2 of a single bubble for a
///             pair) and showing every dog stacked in its own band of one
///             shared texture. It lands with a jelly wobble that settles.
///             Then it all runs backwards: the bubble squeezes back down and
///             the others pop back out, pressed, and relax onto their dogs.
///
/// Every dog is on screen at every frame of this: before the impact each dog
/// sits in its own bubble; from the impact on, the fused bubble's bands show
/// them all. Nothing fades, nothing blurs, nothing hides behind anything.
///
/// The bands are why one bubble can hold dogs that are far apart in the world:
/// each dog's own close-up camera renders into its own slice, so the distance
/// between them never has to fit into one frame.
/// </summary>
[DefaultExecutionOrder(40)]   // ahead of MagnifiyingLens (50), which applies the result
public class LensLayoutDirector : MonoBehaviour
{
    public static LensLayoutDirector Instance { get; private set; }

    [Header("When to fuse")]
    [Tooltip("Bubbles fuse once their centres are within this multiple of their combined radii. Below 1 they have to be genuinely overlapping first.")]
    [Range(0.3f, 1.6f)]
    [SerializeField] float mergeTightness = 1.1f;
    [Tooltip("And only come apart past this multiple. Must be the larger: without the gap, two dogs drifting past each other at the threshold flip between fused and separate every frame.")]
    [Range(0.4f, 2.5f)]
    [SerializeField] float splitTightness = 1.5f;

    [Header("Fusing")]
    [Tooltip("Speed of the fusion, in fractions per second. The difference between two bubbles flowing together and two bubbles snapping together.")]
    [Range(0.5f, 12f)]
    [SerializeField] float fuseSpeed = 2.2f;
    [Tooltip("Thickness of the drawn union rim, as a fraction of a bubble's radius. Match it to what the bubble's own border used to look like.")]
    [Range(0.005f, 0.15f)]
    [SerializeField] float rimWidthPerRadius = 0.035f;

    [Header("Klatsch")]
    [Tooltip("How deeply the dogs' bubbles must press before the pair fully merges. The cling starts as soon as the rims touch — the pair squashes together and STICKS there; only past this depth does it become one bubble. Higher = they cleave to each other longer first.")]
    [Range(0.02f, 0.6f)]
    [SerializeField] float fuseAt = 0.15f;
    [Tooltip("Length of the whole klatsch in seconds: the first 40% is the squash, the rest is the wobble of the fused bubble settling.")]
    [Range(0.2f, 2f)]
    [SerializeField] float fuseOverSeconds = 0.55f;
    [Tooltip("Size of the fused bubble. √2 ≈ 1.41 is exact volume conservation for a pair — the new bubble visibly holds the mass of both.")]
    [Range(1f, 2f)]
    [SerializeField] float fusedScale = 1.41f;
    [Tooltip("Half-height each dog's band shows, in world units. A dog is about 2.4 units tall, so anything under ~1.3 starts clipping it.")]
    [Range(0.4f, 6f)]
    [SerializeField] float splitBandOrtho = 1.35f;

    [Header("Column layout (experiment)")]
    [Tooltip("EXPERIMENT: the fused bubble shows the dogs side by side in vertical COLUMNS, spatially matching their lanes (left dog = left column), instead of stacked bands. Turn off to return to the proven horizontal bands instantly.")]
    [SerializeField] bool verticalColumns = true;
    [Tooltip("Half-WIDTH each column shows, in world units. A dog is ~2.4 units long, so anything under ~1.4 crops it sideways.")]
    [Range(0.8f, 4f)]
    [SerializeField] float columnHalfWidth = 1.7f;

    [Tooltip("The landing chip only shows when the next dog to land is at least this many seconds ahead of the one after it. Closer than that: no chip, they are 'both now'.")]
    [SerializeField] float landingChipMinLead = 0.35f;

    [Header("Fast pass")]
    [Tooltip("Two lenses only fuse when their dogs' vertical speeds differ by less than this (m/s). A faster pass does not fuse: the glasses give way sideways, squash against each other and wobble back, and stay two.")]
    [SerializeField] float maxFuseSpeedGap = 30f;

    /// <summary>Below this the lens is left entirely alone, so solo play is untouched.</summary>
    const float FusionEpsilon = 0.001f;

    /// <summary>Fraction of the clock spent squashing; the impact moment.</summary>
    const float ImpactAt = 0.4f;
    /// <summary>Signed depth at which rims touch and the cling begins.</summary>
    const float TouchAt = 0.02f;
    /// <summary>Where the clock STICKS while the pair clings — fully pressed, not yet one.</summary>
    const float HoldAt = ImpactAt - 0.02f;
    /// <summary>Squash factors at full press, along the axis and across it.</summary>
    const float SquashAlong = 0.76f;
    const float SquashAcross = 1.15f;
    /// <summary>How much of two touching radii the pair keeps — rims kiss, pictures never overlap.</summary>
    const float PressFraction = 0.99f;
    /// <summary>Extra depth the merge keeps once latched, so physics jitter cannot yo-yo it.</summary>
    const float ReleaseGap = 0.2f;
    /// <summary>Half a dog's length in world units: a lens never gives way so far that its dog sticks out.</summary>
    const float DogHalfLength = 1.3f;

    readonly List<MagnifiyingLens> _lenses = new();
    readonly List<MagnifiyingLens> _active = new();
    readonly List<int> _group = new();
    readonly List<bool> _folded = new();
    readonly List<float> _badgeSides = new();
    readonly List<int> _badgeSlots = new();
    readonly List<int> _groupId = new();
    LensBlobOutline _outline;

    /// <summary>Read by the test rig so it can show where the thresholds sit.</summary>
    public float MergeTightness => mergeTightness;
    public float SplitTightness => splitTightness;

    void OnEnable()
    {
        Instance = this;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;

        // The close-up cameras cull to the dog layer only. A global Light2D
        // left on any other layer would be culled with the scenery, and the
        // dogs would render unlit — black silhouettes in every bubble. The
        // light moves to the dog layer with them; the main camera renders
        // every layer, so nothing changes anywhere else.
        var lights = FindObjectsByType<UnityEngine.Rendering.Universal.Light2D>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++)
            if (lights[i].lightType == UnityEngine.Rendering.Universal.Light2D.LightType.Global)
                lights[i].gameObject.layer = PlayerController.DogRenderLayer;

        // Lenses already in the scene enabled before this did — script order
        // between two OnEnables is not defined, so sweep for them once.
        var existing = FindObjectsByType<MagnifiyingLens>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < existing.Length; i++)
            Register(existing[i]);
    }

    void OnDisable()
    {
        for (int i = 0; i < _lenses.Count; i++)
        {
            if (_lenses[i] == null) continue;
            _lenses[i].ReleaseLayout();
            _lenses[i].MergeBlend = 0f;
            _lenses[i].MergeGroupStamp = -1;
            _lenses[i].ClearSplitView();
        }
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        RestoreHiddenRenderers();
        if (Instance == this) Instance = null;
    }

    // ── every close-up camera shows ONLY its own dog ────────────────────────
    //
    // The dogs share one render layer, so when they crowd together every
    // close-up camera framed every nearby dog — which is where the ghost
    // pandas in the fused bands came from (N bands × N visible dogs). Around
    // each close-up camera's render, every OTHER dog's renderers are switched
    // off and restored right after. Works for the normal close view too, so a
    // passing dog can no longer photobomb someone else's bubble.

    readonly Dictionary<Camera, MagnifiyingLens> _camToLens = new();
    readonly Dictionary<PlayerController, Renderer[]> _dogRenderers = new();
    readonly List<Renderer> _hiddenRenderers = new();

    void RefreshCameraMap()
    {
        _camToLens.Clear();
        for (int i = 0; i < _lenses.Count; i++)
        {
            var l = _lenses[i];
            if (l == null) continue;
            var cam = l.CloseUpCamera;
            if (cam != null) _camToLens[cam] = l;
        }
    }

    Renderer[] RenderersOf(PlayerController dog)
    {
        if (!_dogRenderers.TryGetValue(dog, out var rs) || rs == null)
        {
            rs = dog.PlayerRoot.GetComponentsInChildren<Renderer>(true);
            _dogRenderers[dog] = rs;
        }
        return rs;
    }

    void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (!_camToLens.TryGetValue(cam, out var owner) || owner == null) return;
        var ownDog = owner.Dog;

        for (int i = 0; i < _lenses.Count; i++)
        {
            var l = _lenses[i];
            if (l == null || l == owner) continue;
            var dog = l.Dog;
            if (dog == null || dog == ownDog) continue;
            var rs = RenderersOf(dog);
            for (int r = 0; r < rs.Length; r++)
            {
                if (rs[r] == null || !rs[r].enabled) continue;
                rs[r].enabled = false;
                _hiddenRenderers.Add(rs[r]);
            }
        }

        HideSceneryInFrontOf(ownDog);
    }

    // ── nothing covers the dog inside its own lens ──────────────────────────
    //
    // The foreground cloud deck sits at the dog's depth with the same sorting,
    // so which one draws on top was a coin toss — inside the lens the cloud
    // won and the dog vanished. The main view keeps its flying-through-clouds
    // look; only the close-up render drops scenery that would draw over the dog.

    readonly List<SpriteRenderer> _scenery = new();
    float _sceneryScanAt = -1f;

    void HideSceneryInFrontOf(PlayerController dog)
    {
        if (dog == null) return;
        SpriteRenderer body = null;
        foreach (var r in RenderersOf(dog))
            if (r is SpriteRenderer sr && sr.gameObject.layer == PlayerController.DogRenderLayer) { body = sr; break; }
        if (body == null) return;

        if (Time.unscaledTime >= _sceneryScanAt)
        {
            _sceneryScanAt = Time.unscaledTime + 2f;
            _scenery.Clear();
            foreach (var r in FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Exclude))
                if (r.gameObject.layer != PlayerController.DogRenderLayer && r.GetComponentInParent<PlayerController>() == null)
                    _scenery.Add(r);
        }

        int dogLayer = SortingLayer.GetLayerValueFromID(body.sortingLayerID);
        float dogZ = body.transform.position.z;
        for (int i = 0; i < _scenery.Count; i++)
        {
            var r = _scenery[i];
            if (r == null || !r.enabled) continue;
            int layer = SortingLayer.GetLayerValueFromID(r.sortingLayerID);
            bool inFront = layer > dogLayer
                || (layer == dogLayer && (r.sortingOrder > body.sortingOrder
                    || (r.sortingOrder == body.sortingOrder && r.transform.position.z <= dogZ + 0.01f)));
            if (!inFront) continue;
            r.enabled = false;
            _hiddenRenderers.Add(r);
        }
    }

    void OnEndCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        RestoreHiddenRenderers();
    }

    void RestoreHiddenRenderers()
    {
        for (int i = 0; i < _hiddenRenderers.Count; i++)
            if (_hiddenRenderers[i] != null) _hiddenRenderers[i].enabled = true;
        _hiddenRenderers.Clear();
    }

    public static void Register(MagnifiyingLens lens)
    {
        if (Instance == null || lens == null) return;
        if (!Instance._lenses.Contains(lens)) Instance._lenses.Add(lens);
    }

    public static void Unregister(MagnifiyingLens lens)
    {
        if (Instance == null || lens == null) return;
        Instance._lenses.Remove(lens);
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return;

        _lenses.RemoveAll(l => l == null);

        // Broader than actual visibility on purpose: a dog that has briefly left
        // the frame keeps its place in the group, or the blob re-forms around a
        // different set of dogs every time someone flies off the top.
        _active.Clear();
        for (int i = 0; i < _lenses.Count; i++)
        {
            var l = _lenses[i];
            if (l == null || !l.isActiveAndEnabled || !l.WantsLayout) continue;
            // An edge-marked dog is represented by its MARKER, and the marker
            // shows the dog's own camera feed. A marked dog folded into a
            // merge would band that camera — and every marker of the group
            // would suddenly show the whole composite, dogs doubled across
            // markers. Off screen means: no fusing, own feed, one dog per
            // marker. (The drop is invisible — the dog is off screen.)
            if (OffscreenDogIndicators.IsMarked(l.Dog)) continue;
            _active.Add(l);
        }

        // Stable ordering. Anything live would let two dogs swap order and take
        // their group identity with them.
        _active.Sort((a, b) => a.LayoutKey.CompareTo(b.LayoutKey));

        for (int i = 0; i < _lenses.Count; i++)
            if (_lenses[i] != null) _lenses[i].ClearLayout();

        // A lens that just dropped OUT of the layout (its dog fell, the run
        // ended) never reaches the per-group cleanup below — a merge that was
        // live at that moment would leave its camera banded and its clocks
        // wound forever, and the NEXT run would start on composite leftovers.
        for (int i = 0; i < _lenses.Count; i++)
        {
            var l = _lenses[i];
            if (l == null || _active.Contains(l)) continue;
            if (l.FuseProgress > 0f || l.MergeBlend > 0f || l.FuseLatched)
            {
                l.ReleaseLayout();
                l.MergeBlend = 0f;
                l.MergeGroupStamp = -1;
            }
        }

        RefreshCameraMap();
        Fuse();
    }

    void Fuse()
    {
        if (_outline == null) _outline = gameObject.AddComponent<LensBlobOutline>();
        _outline.BeginFrame();

        int n = _active.Count;
        if (n == 0) { _outline.EndFrame(0f, 0f); return; }

        AssignGroups(n);
        UpdateBumps(n);

        int groupCount = 0;
        for (int i = 0; i < n; i++) groupCount = Mathf.Max(groupCount, _groupId[i] + 1);

        float rim = 0f, rimZ = 0f;
        bool becameOne = false, cameApart = false;

        for (int g = 0; g < groupCount; g++)
        {
            _group.Clear();
            for (int i = 0; i < n; i++)
                if (_groupId[i] == g) _group.Add(i);
            if (_group.Count == 0) continue;

            bool together = _group.Count > 1;

            int stamp = -1;
            if (together)
            {
                stamp = _active[_group[0]].LayoutKey;
                for (int k = 1; k < _group.Count; k++)
                    stamp = Mathf.Min(stamp, _active[_group[k]].LayoutKey);
            }

            // Columns: order by LANE — the launch offset the juggle controller
            // assigned each dog, which is the world's left-to-right order and
            // never changes for the rest of the run. So the dog on the left in
            // the world owns the left column, always. (Ordering by an x sampled
            // from the live body looked right until a dog joined from a marker
            // or spawned mid-flight and landed on the other side of a column.)
            // Bands: order by height so the stack matches the world.
            if (verticalColumns)
                _group.Sort((x, y) =>
                {
                    int byLane = _active[x].LaneX.CompareTo(_active[y].LaneX);
                    return byLane != 0 ? byLane : _active[x].LayoutKey.CompareTo(_active[y].LayoutKey);
                });
            else
                _group.Sort((x, y) => _active[x].DogStableCentre.y.CompareTo(_active[y].DogStableCentre.y));

            // The host is FIXED for the life of the group: the member with the
            // smallest layout key (the primary dog while it is in). The host
            // owns the fused bubble — its tint, the shared texture every
            // camera renders into, the badge anchors, and (for 3+) the middle
            // spot — so a host that followed the lowest dog swapped all of
            // that every time two dogs crossed in altitude, which read as the
            // big lens randomly changing. _active is sorted by layout key, so
            // the smallest index is the smallest key.
            int host = _group[0];
            for (int k = 1; k < _group.Count; k++)
                if (_group[k] < host) host = _group[k];
            Color tint = _active[host].AccentColor;

            // How deeply the bubbles actually sit inside one another, from their
            // real positions. Nothing is moved to make this happen: bubbles that
            // travel to a shared centre leave their own dogs standing there, and
            // a lens hovering beside the dog it belongs to reads as broken. Real
            // droplets do not migrate either — they overlap where they are, and
            // the shape follows.
            // Signed: positive once the closest pair's rims press, negative
            // while there is still a gap. Unclamped, because the trigger sits
            // right AT the touch and a clamped depth is zero on both sides of
            // it. Base radii on purpose — measuring with the squashed radius
            // would feed the choreography back into its own trigger.
            float rawDepth = float.NegativeInfinity;
            for (int a = 0; a < _group.Count; a++)
            {
                for (int c = a + 1; c < _group.Count; c++)
                {
                    var la = _active[_group[a]];
                    var lc = _active[_group[c]];
                    float reach = la.BubbleBaseWorldRadius + lc.BubbleBaseWorldRadius;
                    if (reach <= 0.001f) continue;
                    float d = (la.DogStableCentre - lc.DogStableCentre).magnitude;
                    rawDepth = Mathf.Max(rawDepth, 1f - d / reach);
                }
            }
            float deepest = Mathf.Clamp01(rawDepth);

            // Smoothed only so the tint and the fuse do not chatter on a dog
            // that is hovering right at a threshold.
            float blend = 0f;
            for (int k = 0; k < _group.Count; k++)
            {
                var l = _active[_group[k]];
                l.MergeGroupStamp = stamp;
                l.MergeBlend = Mathf.MoveTowards(
                    l.MergeBlend, together ? deepest : 0f, fuseSpeed * Time.deltaTime);
                blend = Mathf.Max(blend, l.MergeBlend);
            }

            var shared = together ? _active[host].OwnCloseTexture : null;

            // Two thresholds, both with hysteresis against physics jitter:
            // at TouchAt the rims meet and the pair squashes together and
            // CLINGS — pressed, sticking, still two. Only past fuseAt does it
            // actually become one bubble. The stick in between is the point:
            // they cleave to each other before they give in.
            bool wasCling = false, wasDeep = false;
            for (int k = 0; k < _group.Count; k++)
            {
                wasCling |= _active[_group[k]].FuseLatched;
                wasDeep |= _active[_group[k]].DeepLatched;
            }
            bool fused = together && shared != null
                && rawDepth >= (wasCling ? TouchAt - ReleaseGap : TouchAt);
            bool deep = fused
                && rawDepth >= (wasDeep ? Mathf.Max(TouchAt, fuseAt - 0.1f) : fuseAt);

            // The fused bubble sits at the group's centre, so every dog in it
            // is under the glass; for a pair this is also the contact point the
            // bubbles press against.
            Vector3 centre = Vector3.zero;
            if (together)
            {
                for (int k = 0; k < _group.Count; k++)
                    centre += _active[_group[k]].DogStableCentre;
                centre /= _group.Count;
                centre.z = MagnifiyingLens.AnchorZ;
            }

            float hostProgBefore = _active[host].FuseProgress;
            float progTarget = !fused ? 0f : (deep ? 1f : HoldAt);
            for (int k = 0; k < _group.Count; k++)
            {
                var l = _active[_group[k]];
                l.FuseLatched = fused;
                l.DeepLatched = deep;
                l.FuseProgress = Mathf.MoveTowards(
                    l.FuseProgress, progTarget,
                    Time.deltaTime / Mathf.Max(0.05f, fuseOverSeconds));
            }
            float hostProg = _active[host].FuseProgress;
            // Heard when it is seen: the bubbles become one, or two again, as the
            // clock crosses the impact, which trails the latch by up to a third of a second.
            becameOne |= hostProgBefore < ImpactAt && hostProg >= ImpactAt;
            cameApart |= hostProgBefore >= ImpactAt && hostProg < ImpactAt;

            // Which members are FOLDED into the fused bubble right now —
            // decided from where the bubbles actually ARE, not from the clock.
            // The eased positions pass through each other on the way out of a
            // merge, and two overlapping pictures is the one thing this whole
            // choreography exists to prevent: a member stays hidden (its dog
            // stays visible in the fused bubble's band) until its bubble has
            // genuinely cleared the host's.
            // Greedy, host first: a member stays visible only while its bubble
            // clears every ALREADY-visible member — not just the host. Two
            // spare bubbles easing to opposite press positions can cross each
            // other, and that overlap is the one thing this exists to prevent.
            _folded.Clear();
            bool anyFolded = false;
            for (int k = 0; k < _group.Count; k++) _folded.Add(false);
            for (int k = 0; k < _group.Count; k++)
            {
                int idx = _group[k];
                var lens = _active[idx];
                if (!together || idx == host || lens.FuseProgress <= 0f) continue;

                float squashT = Mathf.Clamp01(lens.FuseProgress / ImpactAt);
                float half = lens.BubbleBaseWorldRadius * Mathf.Lerp(1f, SquashAlong, squashT);
                bool folded = false;
                for (int j = 0; j < _group.Count && !folded; j++)
                {
                    if (j == k || _folded[j]) continue;
                    int jdx = _group[j];
                    if (jdx != host && _active[jdx].FuseProgress > 0f && j > k) continue; // only vs already-decided + host
                    var other = _active[jdx];
                    float otherT = Mathf.Clamp01(other.FuseProgress / ImpactAt);
                    float req = (half + other.BubbleBaseWorldRadius * Mathf.Lerp(1f, SquashAlong, otherT))
                                * PressFraction;
                    Vector2 gap = lens.transform.position - other.transform.position;
                    folded = gap.magnitude < req * 0.8f;
                }
                _folded[k] = folded;
                anyFolded |= folded;
            }

            // The bands (and the fused bubble showing them) stay live from the
            // impact until every member has physically cleared out again — so
            // a dog is ALWAYS on screen: in its own glass, or in a band.
            bool bandNow = together && (hostProg >= ImpactAt || (anyFolded && hostProg > 0f));

            // Volume-true size for ANY group: fusedScale is calibrated for a
            // pair (√2), so a group of four grows to √4 = 2 — four dogs' worth
            // of glass, and four bands that stay readable.
            float volScale = fusedScale * Mathf.Sqrt(_group.Count / 2f);

            // Where the fused bubble actually is, for docking the combo
            // counters of the dogs shown inside it. Each counter goes to the
            // side its dog actually is on — left dogs left, right dogs right —
            // and the counters sharing a side spread out among themselves.
            Vector2 hostBubbleC = default;
            float hostBubbleR = 0f;
            bool hostBubbleOk = bandNow && _active[host].TryGetBubble(out hostBubbleC, out hostBubbleR);

            // One sky colour for every band of the fused bubble. Bands painted
            // by their own dogs' altitudes differ just enough that the border
            // between them reads as a drawn line.
            // Which member lands next — its slot gets the chip. Only a FALLING
            // dog can land next: a dog that just left the pan is the lowest
            // for a moment but is on its way up. The lowest faller wins, and
            // the chip sticks to it until it bounces or another faller is
            // clearly lower, so two dogs crossing do not make it flicker.
            int landingK = PickLanding(stamp);

            Color bandSky = Color.clear;
            bool bandSkyOk = false;
            if (bandNow && InfiniteSkyBackdrop.Instance != null)
            {
                bandSky = InfiniteSkyBackdrop.Instance.SkyColorAtWorldY(_active[host].DogStableCentre.y);
                bandSkyOk = true;
            }
            // Balanced and rock-stable: rank the members by their frozen lane
            // anchor — the left half of the group docks its counters left, the
            // right half right. Four dogs always split 2/2, and nothing can
            // ever flip sides mid-run, because the anchors never move.
            _badgeSides.Clear();
            _badgeSlots.Clear();
            int leftCount = 0, rightCount = 0;
            for (int k = 0; k < _group.Count; k++)
            {
                var l = _active[_group[k]];
                int rank = 0;
                for (int j = 0; j < _group.Count; j++)
                {
                    if (j == k) continue;
                    var o = _active[_group[j]];
                    // Same key as the column order, so a badge sits on the
                    // side of the column it belongs to.
                    if (o.LaneX < l.LaneX || (o.LaneX == l.LaneX && o.LayoutKey < l.LayoutKey)) rank++;
                }
                float side = rank < (_group.Count + 1) / 2 ? -1f : 1f;
                _badgeSides.Add(side);
                _badgeSlots.Add(side < 0f ? leftCount++ : rightCount++);
            }

            for (int k = 0; k < _group.Count; k++)
            {
                int idx = _group[k];
                var lens = _active[idx];

                if (!together && lens.MergeBlend <= FusionEpsilon && lens.FuseProgress <= 0f)
                {
                    lens.ClearSplitView();
                    lens.ClearFusedBadgeAnchor();
                    lens.HostsLiveComposite = false;
                    // alone and settled: hands off, unless it is brushing past
                    // another lens too fast to fuse with it
                    if (_bumps.TryGetValue(lens, out var b))
                    {
                        var bp = lens.Placement;
                        bp.Nudge = new Vector3(b.Off, 0f, 0f);
                        bp.ScaleXY = AxisScale(b.Axis,
                            1f - (1f - SquashAlong) * b.Sq,
                            1f + (SquashAcross - 1f) * b.Sq);
                        lens.Apply(bp);
                    }
                    continue;
                }

                bool isHost = idx == host;
                float prog = lens.FuseProgress;
                bool merged = prog >= ImpactAt;

                var p = lens.Placement;
                p.FusionTint = tint;              // own rims stay on — the
                p.TintBlend = lens.MergeBlend;    // bubbles never overlap

                if (together && prog > 0f)
                {
                    Vector2 axis = (Vector2)(lens.DogStableCentre - centre);
                    axis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector2.up;

                    if (!merged)
                    {
                        // SQUASH — pressed against the partner at the contact
                        // point, flattening along the line between them like a
                        // water balloon. Tangent, never overlapping: no seam.
                        float squashT = Mathf.Clamp01(prog / ImpactAt);
                        float along = Mathf.Lerp(1f, SquashAlong, squashT);
                        float across = Mathf.Lerp(1f, SquashAcross, squashT);
                        p.ScaleXY = AxisScale(axis, along, across);
                        float half = lens.BubbleBaseWorldRadius * along * PressFraction;
                        p.Position = (_group.Count == 2 || !isHost)
                            ? centre + (Vector3)(axis * half)
                            : centre;   // 3+ dogs: the host holds the middle
                        p.Hidden = _folded[k];   // still clearing out of a merge
                        // The bubble that is still showing the bands keeps the
                        // size the wobble left it at (size(0) = 0.70 · fused)
                        // and deflates from there — not a snap back to full.
                        if (isHost && bandNow)
                            p.ScaleMultiplier = Mathf.Lerp(1f, volScale * 0.70f, squashT);
                    }
                    else if (isHost)
                    {
                        // ONE — jelly wobble settling into the volume-true size.
                        float t = (prog - ImpactAt) / (1f - ImpactAt);
                        float w = Mathf.Exp(-4.5f * t);
                        float size = 1f - 0.30f * w * Mathf.Cos(t * 22f);
                        float jelly = 0.14f * w * Mathf.Sin(t * 22f);
                        p.Position = centre;
                        p.ScaleMultiplier = volScale * size;
                        p.ScaleXY = new Vector2(1f + jelly, 1f - jelly);
                    }
                    else
                    {
                        // Folded into the fused bubble; its dog is on screen in
                        // that bubble's band, so nothing is ever invisible.
                        p.Hidden = true;
                        p.Position = centre;
                    }
                }
                else if (prog > 0f)
                {
                    // The group dissolved mid-klatsch (a dog teleported or
                    // fell): relax continuously in place while easing home.
                    float t = Mathf.InverseLerp(ImpactAt, 1f, prog);
                    p.ScaleMultiplier = Mathf.Lerp(1f, fusedScale, t);   // group is gone; pair size
                }
                lens.Apply(p);

                // From the impact until everyone has cleared out again, every
                // camera renders its own dog into its band of the shared
                // texture and the fused bubble displays it — each dog moves
                // seamlessly between its own glass and the shared one.
                lens.HostsLiveComposite = bandNow && isHost;
                if (bandNow)
                {
                    Rect band;
                    float ortho;
                    if (verticalColumns)
                    {
                        band = new Rect(k / (float)_group.Count, 0f, 1f / _group.Count, 1f);
                        // Ortho is the HALF-HEIGHT; solve it so the column's
                        // half-width comes out at columnHalfWidth.
                        ortho = columnHalfWidth * _group.Count * shared.height / (float)shared.width;
                    }
                    else
                    {
                        band = new Rect(0f, k / (float)_group.Count, 1f, 1f / _group.Count);
                        ortho = splitBandOrtho;
                    }
                    lens.SetSplitView(shared, band, ortho);
                    if (bandSkyOk)
                        lens.SetCloseCamBackground(landingK >= 0 && k == landingK
                            ? Color.Lerp(bandSky, _active[_group[landingK]].AccentColor, 0.28f)
                            : bandSky);
                    if (isHost)
                    {
                        lens.SetDisplayTexture(shared);
                        if (landingK >= 0)
                            lens.SetLandingHighlight(
                                landingK, _group.Count, verticalColumns,
                                _active[_group[landingK]].AccentColor);
                        else lens.ClearLandingHighlight();
                    }
                    else lens.ClearLandingHighlight();
                    if (hostBubbleOk)
                        lens.SetFusedBadgeAnchor(
                            hostBubbleC, hostBubbleR, k,
                            _badgeSides[k], _badgeSlots[k],
                            _badgeSides[k] < 0f ? leftCount : rightCount);
                    else
                        lens.ClearFusedBadgeAnchor();
                }
                else
                {
                    lens.ClearSplitView();
                    lens.ClearFusedBadgeAnchor();
                    lens.ClearLandingHighlight();
                }
            }
        }

        _outline.EndFrame(rim, rimZ);

        if (becameOne) GameplayEventBus.RaiseLensesMerged();
        if (cameApart) GameplayEventBus.RaiseLensesSplit();
    }

    /// <summary>
    /// Axis-aligned approximation of a squash along an arbitrary axis: the
    /// document cannot rotate (its picture would rotate with it), so the
    /// squash is projected onto x and y. Vertical or horizontal pairs — the
    /// usual case, the dogs live in columns — get the full effect; diagonal
    /// pairs degrade gracefully toward uniform.
    /// </summary>
    static Vector2 AxisScale(Vector2 axis, float along, float across)
    {
        float ax = axis.x * axis.x;
        float ay = axis.y * axis.y;
        return new Vector2(Mathf.Lerp(across, along, ax), Mathf.Lerp(across, along, ay));
    }

    /// <summary>
    /// Chain lenses into groups by whether their bubbles actually overlap. The
    /// threshold is the sum of the two radii, so it scales with the zoom for
    /// free — which is exactly what a fixed world distance failed to do, leaving
    /// bubbles sitting on top of each other at full zoom-out and never fusing.
    ///
    /// Two lenses that were in the SAME group last frame are held together by
    /// the wider split threshold; anyone else has to come inside the merge one.
    /// Per pair rather than per lens, or one fused blob widens the threshold for
    /// every dog on screen and swallows a third from far too far away.
    /// </summary>
    // Which lens holds the landing chip per group (keyed by the group stamp),
    // so the choice can stick across frames.
    readonly Dictionary<int, MagnifiyingLens> _landingByStamp = new Dictionary<int, MagnifiyingLens>();
    const float LandingSwitchMargin = 0.5f;   // world units another faller must be lower by

    int PickLanding(int stamp)
    {
        int best = -1;
        float bestY = float.PositiveInfinity;
        for (int k = 0; k < _group.Count; k++)
        {
            var l = _active[_group[k]];
            if (l.DogVelocityY >= 0f) continue;
            if (l.DogStableCentre.y < bestY) { bestY = l.DogStableCentre.y; best = k; }
        }

        MagnifiyingLens prev;
        _landingByStamp.TryGetValue(stamp, out prev);
        int prevK = -1;
        if (prev != null)
            for (int k = 0; k < _group.Count; k++)
                if (_active[_group[k]] == prev) { prevK = k; break; }

        if (prevK >= 0 && _active[_group[prevK]].DogVelocityY < 0f
            && (best < 0 || _active[_group[prevK]].DogStableCentre.y <= bestY + LandingSwitchMargin))
            best = prevK;             // still falling and not clearly overtaken: keep it
        else if (best < 0 && prevK >= 0)
            best = prevK;             // nobody falling yet: keep the last choice
        else if (best < 0)
        {
            best = 0;                 // fresh group, everyone rising: lowest dog
            for (int k = 1; k < _group.Count; k++)
                if (_active[_group[k]].DogStableCentre.y < _active[_group[best]].DogStableCentre.y)
                    best = k;
        }

        _landingByStamp[stamp] = _active[_group[best]];

        // Two dogs about to land almost together: a chip on one of them promises
        // time for the other that the player does not have. Show nothing then.
        float lead = LandingLead(best);
        bool hadChip = _chipShownByStamp.TryGetValue(stamp, out bool shown) && shown;
        float need = hadChip ? landingChipMinLead * 0.6f : landingChipMinLead;   // hysteresis
        bool showChip = lead >= need;
        _chipShownByStamp[stamp] = showChip;
        return showChip ? best : -1;
    }

    readonly Dictionary<int, bool> _chipShownByStamp = new Dictionary<int, bool>();

    // Seconds between the chosen dog's landing and the next-earliest landing in
    // the group. +inf when nobody else is falling.
    float LandingLead(int k)
    {
        float mine = _active[_group[k]].SecondsToLanding;
        if (float.IsInfinity(mine)) return float.PositiveInfinity;
        float next = float.PositiveInfinity;
        for (int j = 0; j < _group.Count; j++)
        {
            if (j == k) continue;
            float t = _active[_group[j]].SecondsToLanding;
            if (t < next) next = t;
        }
        return next - mine;
    }

    void AssignGroups(int n)
    {
        _groupId.Clear();
        for (int i = 0; i < n; i++) _groupId.Add(-1);

        int next = 0;
        for (int i = 0; i < n; i++)
        {
            if (_groupId[i] != -1) continue;
            _groupId[i] = next;

            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int a = 0; a < n; a++)
                {
                    if (_groupId[a] != next) continue;
                    for (int c = 0; c < n; c++)
                    {
                        if (_groupId[c] != -1) continue;

                        bool wereTogether =
                            _active[a].MergeGroupStamp != -1 &&
                            _active[a].MergeGroupStamp == _active[c].MergeGroupStamp;

                        float touch = _active[a].BubbleBaseWorldRadius + _active[c].BubbleBaseWorldRadius;
                        // A fused pair comes apart before either dog leaves the
                        // fused glass (it sits between them, fusedScale times a
                        // bubble's radius): held any longer, a dog flew on outside
                        // it with no lens of his own, his own still folded away.
                        float split = Mathf.Min(splitTightness, fusedScale * 0.85f);
                        float threshold = touch * (wereTogether ? split : mergeTightness);

                        if ((_active[a].DogStableCentre - _active[c].DogStableCentre).magnitude > threshold)
                            continue;
                        // Dogs racing past each other do not fuse: the merge
                        // would be over before it read, and the fused glass
                        // would be torn apart again a moment later. They
                        // brush past instead (UpdateBumps).
                        if (!wereTogether &&
                            Mathf.Abs(_active[a].DogVelocityY - _active[c].DogVelocityY) > maxFuseSpeedGap)
                            continue;

                        _groupId[c] = next;
                        grew = true;
                    }
                }
            }
            next++;
        }
    }
    // ── brushing past ───────────────────────────────────────────────────────
    //
    // Two lenses too fast to fuse still touch. Each gives way SIDEWAYS (along
    // the flight line it would leave its dog behind), only as far as keeps its
    // dog under the glass, and squashes against the other along the line
    // between them. Both run on underdamped springs, so after the pass they
    // wobble back to round instead of snapping.

    sealed class Bump
    {
        public float Off, OffV, Sq, SqV;
        public Vector2 Axis = Vector2.up;
    }

    readonly Dictionary<MagnifiyingLens, Bump> _bumps = new();
    readonly List<float> _bumpOff = new();
    readonly List<float> _bumpPress = new();
    readonly List<Vector2> _bumpAxis = new();
    readonly List<MagnifiyingLens> _bumpGone = new();

    static float MaxGive(float radius) => Mathf.Max(0f, radius - DogHalfLength) * 0.9f;

    void UpdateBumps(int n)
    {
        _bumpOff.Clear(); _bumpPress.Clear(); _bumpAxis.Clear();
        for (int i = 0; i < n; i++) { _bumpOff.Add(0f); _bumpPress.Add(0f); _bumpAxis.Add(Vector2.up); }

        for (int a = 0; a < n; a++)
        {
            for (int c = a + 1; c < n; c++)
            {
                if (_groupId[a] == _groupId[c]) continue;
                var la = _active[a];
                var lc = _active[c];
                float ra = la.BubbleBaseWorldRadius, rc = lc.BubbleBaseWorldRadius;
                float reach = ra + rc;
                if (reach < 0.001f) continue;
                Vector2 d = la.DogStableCentre - lc.DogStableCentre;
                float dist = d.magnitude;
                float over = reach - dist;
                if (over <= 0f) continue;

                // Lanes never swap, so the two always part to the same sides.
                float side = la.LaneX != lc.LaneX ? Mathf.Sign(la.LaneX - lc.LaneX)
                    : (la.LayoutKey < lc.LayoutKey ? -1f : 1f);
                float give = over * 0.5f;
                _bumpOff[a] += side * Mathf.Min(give, MaxGive(ra));
                _bumpOff[c] -= side * Mathf.Min(give, MaxGive(rc));

                float press = Mathf.Clamp01(over / reach);
                Vector2 axis = dist > 0.0001f ? d / dist : Vector2.up;
                if (press > _bumpPress[a]) { _bumpPress[a] = press; _bumpAxis[a] = axis; }
                if (press > _bumpPress[c]) { _bumpPress[c] = press; _bumpAxis[c] = axis; }
            }
        }

        float h = Mathf.Min(Time.deltaTime, 0.05f) * 0.5f;
        for (int i = 0; i < n; i++)
        {
            var l = _active[i];
            if (!_bumps.TryGetValue(l, out var b))
            {
                if (_bumpPress[i] <= 0f) continue;
                b = new Bump();
                _bumps[l] = b;
            }
            float maxOff = MaxGive(l.BubbleBaseWorldRadius);
            float target = Mathf.Clamp(_bumpOff[i], -maxOff, maxOff);
            for (int step = 0; step < 2; step++)
            {
                b.OffV += (-(b.Off - target) * 260f - b.OffV * 18f) * h;
                b.Off += b.OffV * h;
                b.SqV += (-(b.Sq - _bumpPress[i]) * 420f - b.SqV * 9f) * h;
                b.Sq += b.SqV * h;
            }
            b.Off = Mathf.Clamp(b.Off, -maxOff, maxOff);
            b.Sq = Mathf.Clamp(b.Sq, -0.6f, 1f);
            if (_bumpPress[i] > 0f) b.Axis = _bumpAxis[i];
        }

        _bumpGone.Clear();
        foreach (var kv in _bumps)
        {
            var b = kv.Value;
            int i = kv.Key != null ? _active.IndexOf(kv.Key) : -1;
            bool settled = (i < 0 || _bumpPress[i] <= 0f)
                && Mathf.Abs(b.Off) < 0.002f && Mathf.Abs(b.OffV) < 0.01f
                && Mathf.Abs(b.Sq) < 0.002f && Mathf.Abs(b.SqV) < 0.02f;
            if (i < 0 || settled) _bumpGone.Add(kv.Key);
        }
        for (int i = 0; i < _bumpGone.Count; i++) _bumps.Remove(_bumpGone[i]);
    }
}
