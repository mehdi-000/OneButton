using UnityEngine;

/// <summary>
/// Title-screen tutorial affordance: a hand-drawn arrow that leaves the hint
/// text, swings out to the right, drops through one loop-de-loop and hooks
/// back in from the lower left to point at the attract dog's rear — the
/// thruster end — so new players connect "LAND ON YOUR BUTT" with the actual
/// body part. The fixed part is an authored path (offsets from the text, in
/// fractions of the frame height, so it keeps its proportions on any phone);
/// only the last swoosh follows the bouncing dog. Drawn with LineRenderers at
/// runtime; the text itself lives in the start-screen UXML.
/// Visible only while the attract loop runs.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class TutorialSpinHint : MonoBehaviour
{
    const int CurveSegments = 220;
    const int FinalSegments = 48;

    [SerializeField] Color color = new Color(1f, 0.97f, 0.9f, 0.96f);
    [Tooltip("Ink outline drawn under the stroke — same trick as the painted art's purple outlines.")]
    [SerializeField] Color outlineColor = new Color(0.40f, 0.30f, 0.62f, 0.9f);
    [SerializeField] float lineWidth = 0.24f;
    [SerializeField] float outlineExtra = 1.7f;
    [Tooltip("Viewport anchor where the hint text ends (the arrow's tail).")]
    [SerializeField] Vector2 textAnchorViewport = new Vector2(0.30f, 0.79f);
    [Tooltip("The authored stroke, as offsets from the tail in fractions of the FRAME HEIGHT (x and y alike, so a circle stays a circle). The last point is where the arrow hands over to the swoosh that follows the dog.")]
    [SerializeField] Vector2[] pathOffsets =
    {
        new Vector2(0.000f,  0.000f),
        new Vector2(0.050f,  0.006f),
        new Vector2(0.100f,  0.000f),   // across the top, above the dog's apex
        new Vector2(0.150f, -0.020f),
        new Vector2(0.180f, -0.060f),   // down the right side of the dog
        new Vector2(0.186f, -0.100f),
        new Vector2(0.186f, -0.135f),   // handover: heading straight down
    };
    [Tooltip("How quickly the tip follows the bouncing dog. Low = calm and laggy, high = glued to it.")]
    [SerializeField] float followSpeed = 35f;
    [Tooltip("Gap between the arrowhead and the dog's rear EDGE (not its centre — the sausage is long, so a centre-based gap touched the butt when the dog stood upright and floated off it when it lay flat).")]
    [SerializeField] float standoffDistance = 0.6f;
    [Tooltip("Direction the head travels as it arrives at the dog. (-1, 0.15) comes in from the right, a touch from below — the bow comes down the right side, and a side approach never tangles with the fixed stroke however the dog is spinning.")]
    [SerializeField] Vector2 arriveDirection = new Vector2(-1f, 0.15f);
    [Tooltip("How far the final swoosh may dive below the dog before hooking back up.")]
    [SerializeField] float hookDepth = 1.5f;
    [SerializeField] float arrowHeadSize = 0.9f;
    [Tooltip("How wide the head opens: sideways reach of each arm relative to its length.")]
    [SerializeField] float arrowHeadWidth = 0.62f;
    [SerializeField] int sortingOrder = 400;

    PlayerController _player;
    SpriteRenderer[] _bodySprites;
    Camera _cam;
    Vector3 _smoothedDog;
    bool _dogInitialized;
    float _dogFloorY = float.PositiveInfinity;   // lowest dog centre seen: the pan surface
    float _smoothedHalfAlong;
    bool _halfInitialized;
    LineRenderer _curve;
    LineRenderer _head;
    LineRenderer _curveOutline;
    LineRenderer _headOutline;
    Vector3[] _pts;
    readonly Vector3[] _headPts = new Vector3[3];

    void Awake()
    {
        _player = GetComponent<PlayerController>();
        _bodySprites = GetComponentsInChildren<SpriteRenderer>(true);

        // Instantiate() clones child objects along with the component, so a
        // partner clone arrives carrying the ORIGINAL's frozen line children —
        // ghost arrows in mid-game. Purge inherited ones before creating ours.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var c = transform.GetChild(i);
            if (c.name.StartsWith("hint-curve") || c.name.StartsWith("hint-head"))
                Destroy(c.gameObject);
        }

        _pts = new Vector3[CurveSegments + FinalSegments + 1];
        _curveOutline = CreateLine("hint-curve-outline", _pts.Length, outlineColor, lineWidth * outlineExtra, sortingOrder - 1);
        _curve = CreateLine("hint-curve", _pts.Length, color, lineWidth, sortingOrder);
        // Open V with round caps and corners, a touch heavier than the stroke
        // so the point reads as the business end of a marker line.
        _headOutline = CreateLine("hint-head-outline", 3, outlineColor, lineWidth * outlineExtra * 1.3f, sortingOrder - 1);
        _head = CreateLine("hint-head", 3, color, lineWidth * 1.3f, sortingOrder);
        _headOutline.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
        _head.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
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
        // Pen pressure: thin where it leaves the text, swelling toward the
        // business end. Round caps and corners kill the polygon look.
        lr.widthMultiplier = width;
        lr.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.55f), new Keyframe(0.45f, 0.95f), new Keyframe(1f, 1.15f));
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

    Bounds BodyBounds()
    {
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.one);
        if (_bodySprites != null)
            for (int i = 0; i < _bodySprites.Length; i++)
            {
                var sr = _bodySprites[i];
                if (sr == null || !sr.enabled || sr.sprite == null) continue;
                if (!any) { b = sr.bounds; any = true; }
                else b.Encapsulate(sr.bounds);
            }
        return b;
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * ((2f * p1) + (-p0 + p2) * t
                       + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                       + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    void LateUpdate()
    {
        bool show = _player.AttractMode && !CrazyPanDogUIController.GameStarted
            && !CrazyPanDogUIController.InputBlocked;
        _curve.enabled = show;
        _head.enabled = show;
        _curveOutline.enabled = show;
        _headOutline.enabled = show;
        if (!show || pathOffsets == null || pathOffsets.Length < 2) return;

        if (_cam == null) _cam = Camera.main;
        if (_cam == null) return;

        float z = transform.position.z - 0.5f;
        float frameH = _cam.orthographicSize * 2f;

        // Tail: world point at the end of the hint text.
        Vector3 tail = _cam.ViewportToWorldPoint(
            new Vector3(textAnchorViewport.x, textAnchorViewport.y, -_cam.transform.position.z + z));
        tail.z = z;

        // ── the FIXED part: the authored stroke ─────────────────────────────
        // Composed against the text, never against the dog, so the loop keeps
        // its shape while the tip tracks the bounce.
        int n = pathOffsets.Length;
        Vector3 P(int i)
        {
            i = Mathf.Clamp(i, 0, n - 1);
            return tail + new Vector3(pathOffsets[i].x, pathOffsets[i].y, 0f) * frameH;
        }
        int idx = 0;
        int segs = n - 1;
        for (int i = 0; i < CurveSegments; i++)
        {
            float u = (float)i / CurveSegments * segs;
            int s = Mathf.Min(segs - 1, Mathf.FloorToInt(u));
            float t = u - s;
            Vector3 p = CatmullRom(P(s - 1), P(s), P(s + 1), P(s + 2), t);
            p.z = z;
            _pts[idx++] = p;
        }
        Vector3 handover = P(n - 1); handover.z = z;
        Vector3 exitTan = (P(n - 1) - P(n - 2)).normalized;

        // ── the FOLLOWING part ───────────────────────────────────────────────
        // The painted body, not the physics capsule: in the attract loop the
        // art sits well off the collider, and the arrow points at what the
        // player sees.
        Bounds b = BodyBounds();
        Vector3 rawDog = new Vector3(b.center.x, b.center.y, z);
        if (!_dogInitialized) { _smoothedDog = rawDog; _dogInitialized = true; }
        _smoothedDog = Vector3.Lerp(_smoothedDog, rawDog, 1f - Mathf.Exp(-followSpeed * Time.deltaTime));
        _smoothedDog.z = z;

        Vector3 arrive = new Vector3(arriveDirection.x, arriveDirection.y, 0f).normalized;
        // Distance from the body's centre to its box edge along the arrival
        // ray, so the gap is measured from where the body actually ends,
        // whatever its rotation. (A projected half-size overshoots badly on a
        // diagonal approach to a long sausage.)
        float halfAlong = Mathf.Min(
            b.extents.x / Mathf.Max(0.05f, Mathf.Abs(arrive.x)),
            b.extents.y / Mathf.Max(0.05f, Mathf.Abs(arrive.y)));
        _smoothedHalfAlong = _halfInitialized
            ? Mathf.Lerp(_smoothedHalfAlong, halfAlong, 1f - Mathf.Exp(-followSpeed * 0.5f * Time.deltaTime))
            : halfAlong;
        _halfInitialized = true;
        Vector3 tip = _smoothedDog - arrive * (_smoothedHalfAlong + standoffDistance);
        // The pan is a floor: at the bottom of the attract bounce the dog sits
        // on it, and an arrow that keeps its full gap there points into the
        // pan instead of at the dog.
        _dogFloorY = Mathf.Min(_dogFloorY, rawDog.y);
        tip.y = Mathf.Max(tip.y, _dogFloorY - 0.35f);
        tip.z = z;

        // Swoosh: leaves the handover along the stroke's own exit tangent,
        // dips below the dog and hooks up into it.
        float fl = Mathf.Max(0.5f, (tip - handover).magnitude);
        Vector3 f1 = handover + exitTan * (fl * 0.4f);
        Vector3 f2 = tip - arrive * Mathf.Min(fl * 0.5f, hookDepth);
        for (int i = 0; i <= FinalSegments && idx < _pts.Length; i++)
        {
            float u = (float)i / FinalSegments;
            float w = 1 - u;
            Vector3 p = w * w * w * handover + 3f * w * w * u * f1 + 3f * w * u * u * f2 + u * u * u * tip;
            p.z = z;
            _pts[idx++] = p;
        }
        while (idx < _pts.Length) _pts[idx++] = tip;
        _curve.SetPositions(_pts);
        _curveOutline.SetPositions(_pts);

        // Arrowhead along the arrival tangent: an open V whose vertex is the
        // stroke's own end point, so head and line are one continuous mark.
        Vector3 headPerp = new Vector3(-arrive.y, arrive.x, 0f);
        _headPts[0] = tip - arrive * arrowHeadSize + headPerp * arrowHeadSize * arrowHeadWidth;
        _headPts[1] = tip;
        _headPts[2] = tip - arrive * arrowHeadSize - headPerp * arrowHeadSize * arrowHeadWidth;
        for (int i = 0; i < 3; i++) _headPts[i].z = z;
        _head.SetPositions(_headPts);
        _headOutline.SetPositions(_headPts);
    }
}
