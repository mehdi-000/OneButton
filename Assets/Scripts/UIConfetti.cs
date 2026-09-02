using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Screen-space confetti built from UI Toolkit elements. The scene-based particle
/// confetti lives in world space and vanishes when the camera zooms out to frame
/// high-flying dogs; this burst always covers the visible screen, no matter where
/// the camera is.
///
/// Tuned to match the look of the scene prefab's ParticleSystem (Confetti):
/// radial burst, high initial speed, gravity pulling down, fast per-piece spin,
/// random colours, ~3s lifetime.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class UIConfetti : MonoBehaviour
{
    // Mirrors the scene prefab's ParticleSystem startColor: a RandomColor
    // gradient with keys pure red (0.28) → pure blue (0.68) → pure green (1.0).
    // Sampling the same curve keeps UI and world confetti visually identical.
    static readonly (float Time, Color Color)[] GradientKeys =
    {
        (0.28f, new Color(1f, 0f, 0f)),
        (0.68f, new Color(0f, 0f, 1f)),
        (1.00f, new Color(0f, 1f, 0f)),
    };

    static Color SampleGradient(float t)
    {
        if (t <= GradientKeys[0].Time) return GradientKeys[0].Color;
        for (int i = 1; i < GradientKeys.Length; i++)
        {
            if (t > GradientKeys[i].Time) continue;
            var a = GradientKeys[i - 1];
            var b = GradientKeys[i];
            float u = Mathf.InverseLerp(a.Time, b.Time, t);
            return Color.Lerp(a.Color, b.Color, u);
        }
        return GradientKeys[GradientKeys.Length - 1].Color;
    }

    [SerializeField] int piecesPerBurst = 90;
    [SerializeField] float lifetimeSeconds = 3f;
    [Tooltip("Initial radial speed in px/s — mirrors the prefab's startSpeed.")]
    [SerializeField] float burstSpeedMin = 700f;
    [SerializeField] float burstSpeedMax = 1500f;
    [Tooltip("Downward acceleration in px/s² — mirrors the prefab's gravityModifier.")]
    [SerializeField] float gravity = 2200f;
    [SerializeField] float sizeMin = 10f;
    [SerializeField] float sizeMax = 20f;
    [Tooltip("Spin speed range in deg/s — the prefab spins about 1080°/s.")]
    [SerializeField] float spinMin = 500f;
    [SerializeField] float spinMax = 1400f;

    UIDocument _ui;

    void Awake() => _ui = GetComponent<UIDocument>();

    public void Burst() => Burst(null);

    /// <summary>
    /// <paramref name="worldOrigin"/> anchors the burst on a world position
    /// (the pan, for a landing) instead of screen centre — the pieces still
    /// live in screen space, so they stay full size at any camera zoom.
    /// </summary>
    public void Burst(Vector3? worldOrigin)
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null) return;
        StartCoroutine(BurstRoutine(root, worldOrigin));
    }

    struct Piece
    {
        public VisualElement El;
        public Vector2 Origin;
        public Vector2 Velocity;
        public float Rot, RotSpeed;
    }

    IEnumerator BurstRoutine(VisualElement root, Vector3? worldOrigin)
    {
        float w = root.layout.width;
        float h = root.layout.height;
        if (w <= 0f || h <= 0f) yield break;

        // Burst origin: screen centre, slightly high — where the action is.
        var origin = new Vector2(w * 0.5f, h * 0.42f);

        var cam = Camera.main;
        if (worldOrigin.HasValue && cam != null)
        {
            Vector3 sp = cam.WorldToScreenPoint(worldOrigin.Value);
            if (sp.z > 0f)
            {
                var panel = RuntimePanelUtils.ScreenToPanel(
                    root.panel, new Vector2(sp.x, Screen.height - sp.y));
                // Off-screen (pan far below at a wide zoom): keep it on screen,
                // just biased toward where the landing happened.
                origin = new Vector2(
                    Mathf.Clamp(panel.x, w * 0.1f, w * 0.9f),
                    Mathf.Clamp(panel.y, h * 0.1f, h * 0.9f));
            }
        }

        var pieces = new List<Piece>(piecesPerBurst);
        for (int i = 0; i < piecesPerBurst; i++)
        {
            var el = new VisualElement();
            float size = Random.Range(sizeMin, sizeMax);
            el.style.position = Position.Absolute;
            el.style.left = origin.x;
            el.style.top = origin.y;
            el.style.width = size;
            el.style.height = size * Random.Range(0.45f, 0.75f);
            el.style.backgroundColor = SampleGradient(Random.value);
            el.pickingMode = PickingMode.Ignore;
            root.Add(el);

            // Radial spread, biased upward so pieces arc before gravity wins.
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float speed = Random.Range(burstSpeedMin, burstSpeedMax);
            var vel = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.85f - 0.35f) * speed;

            pieces.Add(new Piece
            {
                El = el,
                Origin = origin,
                Velocity = vel,
                Rot = Random.Range(0f, 360f),
                RotSpeed = Random.Range(spinMin, spinMax) * (Random.value < 0.5f ? -1f : 1f),
            });
        }

        float t = 0f;
        while (t < lifetimeSeconds)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                p.Velocity.y += gravity * dt;
                p.Origin += p.Velocity * dt;
                p.Rot += p.RotSpeed * dt;
                pieces[i] = p;

                p.El.style.translate = new Translate(p.Origin.x - origin.x, p.Origin.y - origin.y);
                p.El.style.rotate = new Rotate(new Angle(p.Rot, AngleUnit.Degree));
                if (t > lifetimeSeconds - 0.6f)
                    p.El.style.opacity = (lifetimeSeconds - t) / 0.6f;
            }
            yield return null;
        }

        foreach (var p in pieces)
            p.El.RemoveFromHierarchy();
    }
}
