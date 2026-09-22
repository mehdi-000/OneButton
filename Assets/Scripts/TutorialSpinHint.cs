using UnityEngine;

/// <summary>
/// Title-screen tutorial affordance: a hand-drawn arrow that leaves the hint
/// text, bows wide to the left with two open curls, and swings back up to point
/// at the attract dog's rear — the thruster end — so new players connect
/// "LAND ON YOUR BUTT" with the actual body part. Drawn with a LineRenderer
/// bezier at runtime; the text itself lives in the start-screen UXML.
/// Visible only while the attract loop runs.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class TutorialSpinHint : MonoBehaviour
{
    // A curl gets roughly a quarter of the points; at 64 segments that is 16
    // for a full turn, which renders as a polygon. 192 keeps them round.
    const int CurveSegments = 192;

    [SerializeField] Color color = new Color(1f, 0.97f, 0.9f, 0.96f);
    [Tooltip("Ink outline drawn under the stroke — same trick as the painted art's purple outlines.")]
    [SerializeField] Color outlineColor = new Color(0.40f, 0.30f, 0.62f, 0.9f);
    [SerializeField] float lineWidth = 0.13f;
    [SerializeField] float outlineExtra = 1.85f;
    [Tooltip("Viewport anchor where the hint text sits (the arrow's tail).")]
    [SerializeField] Vector2 textAnchorViewport = new Vector2(0.24f, 0.84f);
    [Tooltip("Viewport point the FIXED part of the arrow is composed against — the middle of the attract dog's flight path. The bow and curls are built from this, never from the dog's live position, so they keep their shape while the tip tracks it.")]
    [SerializeField] Vector2 dogAnchorViewport = new Vector2(0.52f, 0.60f);
    [Tooltip("How quickly the tip follows the bouncing dog. Low = calm and laggy, high = glued to it.")]
    [SerializeField] float followSpeed = 35f;
    [Tooltip("The arrow stops this far below the dog instead of touching it.")]
    [SerializeField] float standoffDistance = 2.7f;
    [Tooltip("Depth of the bow, in world units. Higher = the arrow swings further out before turning back up.")]
    [SerializeField] float curveBulge = 2.4f;
    [Tooltip("Where along the base curve the two loops sit (0..1).")]
    [SerializeField] float loopCenter1 = 0.145f;
    [SerializeField] float loopCenter2 = 0.40f;
    [Tooltip("Radius of each loop circle.")]
    [SerializeField] float loopRadius = 0.42f;
    [Tooltip("How much the loop opens as it comes round. 1 = a closed circle; >1 spirals the exit outward, so entry and exit do not sit on top of each other.")]
    [SerializeField] float loopOpen = 1.22f;
    [Tooltip("How far along the path the loop drifts while turning (fraction of the whole curve). A little drift is what makes a curl look handwritten; too much shears it into a scribble.")]
    [SerializeField] float loopAdvance = 0.028f;
    [Tooltip("Leftward bow, relative to the downward sag. Higher = the arrow swings wide left before coming back up.")]
    [SerializeField] float bowLeft = 0.6f;
    [Tooltip("How far the arrow runs STRAIGHT DOWN out of the hint text before the bow starts. This is what keeps the top end vertical instead of leaning into the bend.")]
    [SerializeField] float leadIn = 1.1f;
    [Tooltip("Sideways tilt of the arrival direction. 0 = straight up into the dog's rear; positive leans right.")]
    [SerializeField] float arriveTilt = 0.22f;
    [Tooltip("How far the final swoosh may dive below the dog before hooking back up. Caps how deep the hook reaches when the dog is low in the pan.")]
    [SerializeField] float hookDepth = 2.6f;
    [Tooltip("Length of the filled arrowhead, in world units. The stroke stops short of it so the head reads as its own inked shape.")]
    [SerializeField] float arrowHeadSize = 0.78f;
    [Tooltip("Width of the arrowhead base relative to its length. ~0.9 is a chunky marker triangle.")]
    [SerializeField] float arrowHeadWidth = 0.92f;
    [Tooltip("Hand wobble: how far (in stroke widths) the pen drifts off the ideal curve. 0 = a plotter line, ~0.3 = a confident hand.")]
    [SerializeField, Range(0f, 1f)] float handWobble = 0.32f;
    [SerializeField] int sortingOrder = 400;

    PlayerController _player;
    Collider2D _bodyCollider;
    Camera _cam;
    Vector3 _smoothedDog;
    bool _dogInitialized;
    LineRenderer _curve;
    LineRenderer _head;
    LineRenderer _curveOutline;
    LineRenderer _headOutline;
    Vector3[] _pts;
    readonly Vector3[] _headPts = new Vector3[2];

    void Awake()
    {
        _player = GetComponent<PlayerController>();
        _bodyCollider = GetComponent<Collider2D>();

        // Instantiate() clones child objects along with the component, so a
        // partner clone arrives carrying the ORIGINAL's frozen line children —
        // ghost arrows in mid-game. Purge inherited ones before creating ours.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var c = transform.GetChild(i);
            if (c.name.StartsWith("hint-curve") || c.name.StartsWith("hint-head"))
                Destroy(c.gameObject);
        }

        _pts = new Vector3[CurveSegments + 1];
        _curveOutline = CreateLine("hint-curve-outline", CurveSegments + 1, outlineColor, lineWidth * outlineExtra, sortingOrder - 1);
        _curve = CreateLine("hint-curve", CurveSegments + 1, color, lineWidth, sortingOrder);
        // The head is a FILLED triangle: a two-point line whose width runs
        // from the full base down to zero at the tip. Cheaper than a mesh and
        // it reads as a marker-drawn arrowhead instead of a wire V.
        _headOutline = CreateLine("hint-head-outline", 2, outlineColor, 1f, sortingOrder - 1);
        _head = CreateLine("hint-head", 2, color, 1f, sortingOrder);
        SetHeadTaper(_headOutline, outlineExtra);
        SetHeadTaper(_head, 1f);
    }

    void SetHeadTaper(LineRenderer lr, float inkScale)
    {
        // Base width = triangle base; the outline adds the same ink margin the
        // stroke has, extended past the tip so the point stays sharp.
        float baseW = arrowHeadSize * arrowHeadWidth + (inkScale - 1f) * lineWidth * 1.4f;
        lr.widthMultiplier = 1f;
        lr.widthCurve = new AnimationCurve(new Keyframe(0f, baseW), new Keyframe(1f, 0f));
        lr.numCapVertices = 0;
        lr.numCornerVertices = 0;
        lr.textureMode = LineTextureMode.Stretch;
    }

    LineRenderer CreateLine(string childName, int positions, Color c, float width, int order)
    {
        var go = new GameObject(childName);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.positionCount = positions;
        lr.useWorldSpace = true;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = lr.endColor = c;
        // Taper: thin where it leaves the text, swelling toward the business
        // end — a pen stroke, not a wire. Round caps and corners kill the
        // polygon look on the curls.
        lr.widthMultiplier = width;
        lr.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.42f), new Keyframe(0.35f, 0.85f), new Keyframe(0.72f, 1.15f),
            new Keyframe(0.93f, 1.0f), new Keyframe(1f, 0.9f));
        lr.numCapVertices = 8;
        lr.numCornerVertices = 8;
        lr.sortingOrder = order;
        return lr;
    }

    void OnDisable()
    {
        if (_curve != null) _curve.enabled = false;
        if (_head != null) _head.enabled = false;
        if (_curveOutline != null) _curveOutline.enabled = false;
        if (_headOutline != null) _headOutline.enabled = false;
    }

    void OnDestroy()
    {
        // The line renderers live on child objects; without this they survive
        // component destruction as frozen orphans (a stray mini-arrow mid-game).
        if (_curve != null) Destroy(_curve.gameObject);
        if (_head != null) Destroy(_head.gameObject);
        if (_curveOutline != null) Destroy(_curveOutline.gameObject);
        if (_headOutline != null) Destroy(_headOutline.gameObject);
    }

    void LateUpdate()
    {
        bool show = _player.AttractMode && !CrazyPanDogUIController.GameStarted
            && !CrazyPanDogUIController.InputBlocked;
        _curve.enabled = show;
        _head.enabled = show;
        _curveOutline.enabled = show;
        _headOutline.enabled = show;
        if (!show) return;

        if (_cam == null) _cam = Camera.main;
        if (_cam == null) return;

        float z = transform.position.z - 0.5f;

        // Tail: world point under the hint text.
        Vector3 tail = _cam.ViewportToWorldPoint(
            new Vector3(textAnchorViewport.x, textAnchorViewport.y, -_cam.transform.position.z + z));
        tail.z = z;

        // Target: a FIXED point in the middle of the attract dog's flight path.
        // The dog sweeps through it every bounce; a static arrow reads as a
        // deliberate hand-drawn overlay, while one that chases the dog keeps
        // stretching and squashing its loops into a scribble.
        Vector3 target = _cam.ViewportToWorldPoint(
            new Vector3(dogAnchorViewport.x, dogAnchorViewport.y, -_cam.transform.position.z + z));
        target.z = z;

        // ── the FIXED part ───────────────────────────────────────────────
        // The bow and both curls are composed against a fixed reference tip,
        // never against the dog. That separation is the whole trick: an arrow
        // rebuilt end-to-end from the dog's live position gets stretched and
        // squashed every bounce, which is what shears the curls into a scribble.
        Vector3 arriveRef = new Vector3(arriveTilt, 1f, 0f).normalized;
        Vector3 tipRef = target - arriveRef * standoffDistance;
        tipRef.z = z;
        float len = Mathf.Max(1.5f, (tipRef - tail).magnitude);

        // Quartic bezier. A cubic cannot do this shape — it has one control
        // point per end, so a leftward bow forces the tail to leave the text at
        // an angle, which reads as the top end "leaning right". The extra middle
        // control point separates the two jobs: p1 sits straight below the tail
        // (vertical exit), p2 carries the left bow, p3 sets the upward arrival.
        Vector3 p1 = tail + Vector3.down * leadIn;
        Vector3 p2 = tail + Vector3.down * Mathf.Abs(curveBulge) * 2.2f
                          + Vector3.left * Mathf.Abs(curveBulge) * bowLeft * 2.6f;
        Vector3 p3 = tipRef - arriveRef * (len * 0.55f);

        // Each curl is a hand-drawn loop, not a compass circle: while the pen
        // turns, its centre drifts a little way along the path AND the radius
        // grows, so the exit spirals out past the entry instead of closing
        // exactly onto it. The leftover offset is handed to whatever follows.
        // The radius is a constant, NOT a fraction of the path length — that is
        // what stops the curls resizing as the tip moves.
        float rEff = loopRadius;
        float loopArc = Mathf.PI * rEff * (1f + Mathf.Max(1f, loopOpen));   // 2πr at mean radius

        Vector3 B(float u)
        {
            float w = 1 - u;
            return w * w * w * w * tail
                 + 4f * w * w * w * u * p1
                 + 6f * w * w * u * u * p2
                 + 4f * w * u * u * u * p3
                 + u * u * u * u * tipRef;
        }
        Vector3 Btan(float u)
        {
            float w = 1 - u;
            // Quartic derivative, dropped the constant 4 — only direction matters.
            Vector3 d = w * w * w * (p1 - tail)
                      + 3f * w * w * u * (p2 - p1)
                      + 3f * w * u * u * (p3 - p2)
                      + u * u * u * (tipRef - p3);
            return d.normalized;
        }

        // ── the FOLLOWING part ───────────────────────────────────────────────
        // Handover happens right after the second curl; from there a cubic
        // reaches out to wherever the dog actually is.
        float uEnd = Mathf.Clamp01(loopCenter2 + loopAdvance);

        Bounds b = _bodyCollider != null ? _bodyCollider.bounds
            : new Bounds(transform.position, Vector3.one);
        Vector3 rawDog = new Vector3(b.center.x, b.center.y, z);
        if (!_dogInitialized) { _smoothedDog = rawDog; _dogInitialized = true; }
        _smoothedDog = Vector3.Lerp(_smoothedDog, rawDog, 1f - Mathf.Exp(-followSpeed * Time.deltaTime));
        _smoothedDog.z = z;

        Vector3 handover = B(uEnd);

        // The arrival stays "from below" wherever the dog is: the final swoosh
        // dives under it and hooks back up, so the head always points at its
        // rear rather than down onto its back. The curls sit ABOVE the dog's
        // whole flight range, so aiming straight at it would mean pointing down
        // at it every single frame.
        Vector3 arrive = arriveRef;
        // The gap to the dog's rear shrinks as the dog drops toward the pan:
        // at full standoff a low dog would put the head inside the pan.
        float lowness = Mathf.Clamp01((handover.y - _smoothedDog.y)
                                      / Mathf.Max(0.001f, _cam.orthographicSize * 0.6f));
        float standoff = Mathf.Lerp(standoffDistance, standoffDistance * 0.62f, lowness);
        Vector3 tip = _smoothedDog - arrive * standoff;
        tip.z = z;

        // Segment budget proportional to arc length, so points are spent evenly
        // and the circles come out round rather than polygonal.
        float fixedLen = (handover - tail).magnitude * 1.15f;
        float finalLen = (tip - handover).magnitude * 1.1f;
        float total = fixedLen + 2f * loopArc + finalLen;
        int loopPts = Mathf.Clamp(Mathf.RoundToInt(CurveSegments * (loopArc / total)), 24, 48);
        int finalPts = Mathf.Clamp(Mathf.RoundToInt(CurveSegments * (finalLen / total)), 16, 80);
        int travelPts = Mathf.Max(8, CurveSegments - 2 * loopPts - finalPts);
        int t1 = Mathf.Max(4, Mathf.RoundToInt(travelPts * (loopCenter1 / uEnd)));
        int t2 = Mathf.Max(4, travelPts - t1);

        int idx = 0;
        Vector3 pending = Vector3.zero;   // where a curl left off, still to blend out

        void Travel(float uFrom, float uTo, int count)
        {
            for (int i = 0; i < count && idx <= CurveSegments; i++)
            {
                float f = (float)i / count;
                Vector3 p = B(Mathf.Lerp(uFrom, uTo, f));
                if (pending != Vector3.zero)
                {
                    // Ease the curl's exit offset back onto the base curve over
                    // the first third of this stretch.
                    float k = Mathf.Clamp01(f / 0.33f);
                    p += pending * (1f - k * k * (3f - 2f * k));
                }
                p.z = z;
                _pts[idx++] = p;
            }
            pending = Vector3.zero;
        }
        void Loop(float uFrom, float uTo)
        {
            Vector3 d0 = Btan(uFrom);
            Vector3 n0 = new Vector3(-d0.y, d0.x, 0f);
            float a0 = Mathf.Atan2(-n0.y, -n0.x);   // entry sits opposite the centre
            Vector3 last = Vector3.zero;
            for (int i = 0; i < loopPts && idx <= CurveSegments; i++)
            {
                float f = (float)i / loopPts;
                float u = Mathf.Lerp(uFrom, uTo, f);

                Vector3 d = Btan(u);
                Vector3 n = new Vector3(-d.y, d.x, 0f);
                Vector3 c = B(u) + n * rEff;
                float r = rEff * Mathf.Lerp(1f, Mathf.Max(1f, loopOpen), f);

                float a = a0 + f * Mathf.PI * 2f;
                last = c + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * r;
                last.z = z;
                _pts[idx++] = last;
            }
            // Hand the exit offset to whatever follows instead of snapping back.
            pending = last - B(uTo);
            pending.z = 0f;
        }

        Travel(0f, loopCenter1, t1);
        Loop(loopCenter1, loopCenter1 + loopAdvance);
        Travel(loopCenter1 + loopAdvance, loopCenter2, t2);
        Loop(loopCenter2, loopCenter2 + loopAdvance);

        // Final swoosh: starts exactly where curl 2 left off (offset included,
        // so the open exit stays open) and heads out to the live tip.
        Vector3 e0 = handover + pending;
        Vector3 eTan = Btan(uEnd);
        float fl = Mathf.Max(0.5f, (tip - e0).magnitude);
        Vector3 f1 = e0 + eTan * (fl * 0.45f);
        // The hook flattens as the dog drops: at full depth it would dive under
        // a pan-level dog and drag the line across the pan floor. Up high it
        // keeps the full sweep the composition is built around.
        float depth = Mathf.Lerp(hookDepth, hookDepth * 0.72f, lowness);
        Vector3 f2 = tip - arrive * Mathf.Min(fl * 0.55f, depth);
        for (int i = 0; i <= finalPts && idx <= CurveSegments; i++)
        {
            float u = (float)i / finalPts;
            float w = 1 - u;
            Vector3 p = w * w * w * e0 + 3f * w * w * u * f1 + 3f * w * u * u * f2 + u * u * u * tip;
            p.z = z;
            _pts[idx++] = p;
        }
        // Fill any rounding remainder with the exact endpoint.
        while (idx <= CurveSegments)
        {
            Vector3 p = tip; p.z = z;
            _pts[idx++] = p;
        }

        // The stroke stops inside the head's base instead of running through
        // to the tip — otherwise the stroke's own outline pokes out of the
        // triangle's sides and the head looks glued on.
        Vector3 headBase = tip - arrive * arrowHeadSize;
        Vector3 strokeEnd = headBase + arrive * (arrowHeadSize * 0.25f);
        strokeEnd.z = z;
        float pullRadius = arrowHeadSize * 0.8f;
        for (int i = CurveSegments; i >= 0; i--)
        {
            // Walk back from the tip: every point of the final approach that
            // sits inside the head is pulled onto the stroke end, so the last
            // stretch stays straight and clean. Stop at the first point
            // outside — the hook below and the whole path above must stay.
            if ((_pts[i] - tip).sqrMagnitude > pullRadius * pullRadius) break;
            _pts[i] = strokeEnd;
        }

        ApplyHandWobble(z);

        _curve.SetPositions(_pts);
        _curveOutline.SetPositions(_pts);

        // Filled arrowhead along the arrival tangent; the outline starts a
        // touch earlier and ends a touch later so the ink margin wraps the
        // whole triangle, point included.
        _headPts[0] = headBase; _headPts[0].z = z;
        _headPts[1] = tip;      _headPts[1].z = z;
        _head.SetPositions(_headPts);
        float ink = lineWidth * (outlineExtra - 1f) * 0.9f;
        _headPts[0] = headBase - arrive * ink; _headPts[0].z = z;
        _headPts[1] = tip + arrive * ink * 1.6f; _headPts[1].z = z;
        _headOutline.SetPositions(_headPts);
    }

    /// <summary>
    /// Nudges every stroke point sideways by a slow, fixed-phase wave so the
    /// line drifts the way a hand does. The phase is tied to the point index,
    /// not to time, so the fixed part of the arrow never shimmers; the
    /// amplitude fades to zero at both ends so the tail stays under the text
    /// and the last stretch arrives straight into the head.
    /// </summary>
    void ApplyHandWobble(float z)
    {
        if (handWobble <= 0f) return;
        float amp = handWobble * lineWidth;
        for (int i = 1; i < CurveSegments; i++)
        {
            Vector3 d = _pts[i + 1] - _pts[i - 1];
            if (d.sqrMagnitude < 1e-6f) continue;
            d.Normalize();
            Vector3 n = new Vector3(-d.y, d.x, 0f);
            float u = (float)i / CurveSegments;
            float fade = Mathf.Sin(u * Mathf.PI);                       // 0 at both ends
            fade = Mathf.Min(1f, fade * 1.6f);                          // flat 1 through the middle
            float w = Mathf.Sin(i * 0.23f) * 0.6f + Mathf.Sin(i * 0.071f + 1.3f) * 0.4f;
            Vector3 p = _pts[i] + n * (w * amp * fade);
            p.z = z;
            _pts[i] = p;
        }
    }
}
