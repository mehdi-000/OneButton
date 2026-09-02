using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Draws the rim of a fused group of lens bubbles as the outline of their UNION.
///
/// This is what actually makes two circles look like one shape. Overlapping
/// circles already have the right silhouette — the union of two discs IS a
/// peanut with a concave waist. What ruins it is that each bubble draws its own
/// complete rim, so the arcs that ought to be buried inside the neighbour are
/// still visible and the eye reads two circles sitting on each other. Thinning
/// those rims does not help; it just makes two faint circles.
///
/// So the per-bubble rims are switched off while a group is fused and this draws
/// the outline instead, keeping only the arc of each circle that is outside
/// every other circle in its group. Two circles apart give two rings; as they
/// close, the facing arcs are eaten away and the outline becomes a single
/// waisted shape; fully overlapped, it is one circle.
/// </summary>
public class LensBlobOutline : MonoBehaviour
{
    const int SamplesPerCircle = 72;

    GameObject _holder;
    Mesh _mesh;
    MeshRenderer _renderer;
    Material _material;

    readonly List<Vector3> _verts = new();
    readonly List<int> _tris = new();
    readonly List<Color> _colors = new();

    // Rebuilt from scratch each frame; groups come and go constantly.
    readonly List<Vector2> _centres = new();
    readonly List<float> _radii = new();
    readonly List<int> _groupOf = new();
    readonly List<Color> _tints = new();

    void OnDestroy()
    {
        if (_holder != null) Destroy(_holder);
        if (_mesh != null) Destroy(_mesh);
        if (_material != null) Destroy(_material);
    }

    void EnsureHolder()
    {
        if (_holder != null) return;

        _holder = new GameObject("LensBlobOutline");
        _holder.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        _holder.hideFlags = HideFlags.DontSave;

        _mesh = new Mesh { name = "LensBlob", hideFlags = HideFlags.DontSave };
        _mesh.MarkDynamic();
        _holder.AddComponent<MeshFilter>().sharedMesh = _mesh;

        _renderer = _holder.AddComponent<MeshRenderer>();
        _material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave };
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.sortingOrder = short.MaxValue;   // over the bubbles it traces
    }

    public void BeginFrame()
    {
        _centres.Clear();
        _radii.Clear();
        _groupOf.Clear();
        _tints.Clear();
    }

    /// <summary>Add one lobe. Lobes sharing a group id are unioned together.</summary>
    public void AddLobe(Vector2 centre, float radius, int group, Color tint)
    {
        _centres.Add(centre);
        _radii.Add(radius);
        _groupOf.Add(group);
        _tints.Add(tint);
    }

    public void EndFrame(float rimWidth, float z)
    {
        if (_centres.Count == 0)
        {
            if (_renderer != null) _renderer.enabled = false;
            return;
        }

        EnsureHolder();
        _verts.Clear();
        _tris.Clear();
        _colors.Clear();

        for (int i = 0; i < _centres.Count; i++)
        {
            Vector2 c = _centres[i];
            float r = _radii[i];
            if (r <= 0.001f) continue;

            // Coincident lobes — the end state of a fusion — would each test
            // every one of their own samples as sitting exactly ON the other's
            // boundary, and floating-point noise would then decide inside or
            // outside per sample. The result was a dashed circle. One of them
            // draws; the rest stand down.
            bool duplicate = false;
            for (int j = 0; j < i; j++)
            {
                if (_groupOf[j] != _groupOf[i]) continue;
                if ((c - _centres[j]).sqrMagnitude > (r * 0.04f) * (r * 0.04f)) continue;
                if (Mathf.Abs(_radii[j] - r) > r * 0.04f) continue;
                duplicate = true;
                break;
            }
            if (duplicate) continue;

            Color tint = _tints[i];
            int group = _groupOf[i];
            float half = Mathf.Max(0.001f, rimWidth * 0.5f);

            bool prevInside = false;
            Vector3 prevOuter = Vector3.zero, prevInner = Vector3.zero;

            for (int s = 0; s <= SamplesPerCircle; s++)
            {
                float a = (s / (float)SamplesPerCircle) * Mathf.PI * 2f;
                Vector2 dirv = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Vector2 p = c + dirv * r;

                // Buried inside a sibling? Then this stretch of rim is interior
                // and must not be drawn — that omission is the whole effect.
                bool buried = false;
                for (int j = 0; j < _centres.Count; j++)
                {
                    if (j == i || _groupOf[j] != group) continue;
                    // Pulled in slightly: a sample sitting exactly on a
                    // neighbour's rim is not buried by it, it IS the rim.
                    float rj = _radii[j] * 0.985f;
                    if ((p - _centres[j]).sqrMagnitude < rj * rj) { buried = true; break; }
                }

                Vector3 outer = new Vector3(c.x + dirv.x * (r + half), c.y + dirv.y * (r + half), z);
                Vector3 inner = new Vector3(c.x + dirv.x * (r - half), c.y + dirv.y * (r - half), z);

                if (!buried && prevInside)
                {
                    int b = _verts.Count;
                    _verts.Add(prevOuter); _verts.Add(prevInner);
                    _verts.Add(outer);     _verts.Add(inner);
                    for (int q = 0; q < 4; q++) _colors.Add(tint);
                    _tris.Add(b); _tris.Add(b + 1); _tris.Add(b + 2);
                    _tris.Add(b + 1); _tris.Add(b + 3); _tris.Add(b + 2);
                    _tris.Add(b + 2); _tris.Add(b + 1); _tris.Add(b);   // both faces
                    _tris.Add(b + 2); _tris.Add(b + 3); _tris.Add(b + 1);
                }

                prevInside = !buried;
                prevOuter = outer;
                prevInner = inner;
            }
        }

        if (_verts.Count == 0)
        {
            _renderer.enabled = false;
            return;
        }

        _mesh.Clear();
        _mesh.SetVertices(_verts);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_tris, 0);
        _mesh.RecalculateBounds();
        _renderer.enabled = true;
    }
}
