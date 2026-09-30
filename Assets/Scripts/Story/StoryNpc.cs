using UnityEngine;

/// <summary>
/// A story-mode character: waits at a spot in the world (gentle bob), faces
/// the dog, and while its conversation runs it drifts to a fixed place of the
/// view so it stays beside the dog through every bounce. Not a physics object.
/// </summary>
public class StoryNpc : MonoBehaviour
{
    public Vector3 worldSpot;
    public bool followCamera;
    public Vector2 viewportAnchor = new Vector2(0.80f, 0.70f);
    public Transform face;                 // looks toward this (the dog)
    public float smoothTime = 0.5f;
    public float bobAmplitude = 0.2f;
    public float bobSpeed = 2.2f;
    [Tooltip("True if the sprite art looks LEFT at rest (the gull does).")]
    public bool artFacesLeft = true;
    [Tooltip("Character width as a fraction of the visible width, so it reads the same at every altitude (the camera zooms out a lot). 0 = keep the fixed scale.")]
    public float viewWidthFraction = 0.16f;
    [Tooltip("Where the character waits across the view, viewport 0..1 (0.14 = left edge, 0.86 = right edge). The camera zooms out a lot, so a fixed world offset from the dog's column ends up in the middle of the frame. Negative = use the world spot's x.")]
    public float edgeViewportX = -1f;
    [Tooltip("Shown only while the dog is around; fades in and out.")]
    public bool visible = true;
    public float fadeSeconds = 0.4f;

    Vector3 _vel;
    SpriteRenderer _sr;
    float _phase;
    float _alpha;

    void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        _phase = Random.Range(0f, 6.28f);
        SetAlpha(0f);
    }

    void SetAlpha(float a)
    {
        _alpha = a;
        if (_sr == null) return;
        var c = _sr.color;
        c.a = a;
        _sr.color = c;
    }

    public void SnapToSpot()
    {
        transform.position = Target();
        _vel = Vector3.zero;
    }

    Vector3 Target()
    {
        var cam = Camera.main;
        if (cam == null) return worldSpot;
        if (!followCamera)
        {
            if (edgeViewportX < 0f) return worldSpot;
            float halfWidth = cam.orthographicSize * cam.aspect;
            return new Vector3(cam.transform.position.x + (edgeViewportX * 2f - 1f) * halfWidth, worldSpot.y, worldSpot.z);
        }
        Vector3 w = cam.ViewportToWorldPoint(new Vector3(viewportAnchor.x, viewportAnchor.y, Mathf.Abs(worldSpot.z - cam.transform.position.z)));
        w.z = worldSpot.z;
        return w;
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (cam != null && viewWidthFraction > 0f && _sr != null && _sr.sprite != null)
        {
            float viewWidth = cam.orthographicSize * 2f * cam.aspect;
            float unit = Mathf.Max(0.01f, _sr.sprite.bounds.size.x);
            float k = viewWidthFraction * viewWidth / unit;
            transform.localScale = Vector3.one * k;
        }
        Vector3 target = Target();
        target.y += Mathf.Sin(Time.time * bobSpeed + _phase) * bobAmplitude;
        // Invisible characters sit on their target, so one fading in never
        // slides in from wherever the view's edge was a zoom level ago.
        if (_alpha <= 0f && !visible) { transform.position = target; _vel = Vector3.zero; }
        else transform.position = Vector3.SmoothDamp(transform.position, target, ref _vel, smoothTime, Mathf.Infinity, Time.deltaTime);
        if (_alpha != (visible ? 1f : 0f))
            SetAlpha(Mathf.MoveTowards(_alpha, visible ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, fadeSeconds)));
        transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Cos(Time.time * bobSpeed + _phase) * 5f);

        if (_sr != null && face != null)
        {
            bool dogIsLeft = face.position.x < transform.position.x;
            _sr.flipX = artFacesLeft ? !dogIsLeft : dogIsLeft;
        }
    }
}
