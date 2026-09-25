using UnityEngine;

/// <summary>
/// The story mode's talking gull. It is not a physics object: while a
/// conversation runs it flies alongside the camera at a fixed spot of the view
/// (so it stays beside the dog through every bounce), bobbing a little; between
/// conversations it waits off-screen to the right.
/// </summary>
public class StorySeagull : MonoBehaviour
{
    [Tooltip("Where the gull hovers while talking, in viewport space (0..1).")]
    public Vector2 viewportAnchor = new Vector2(0.80f, 0.70f);
    [Tooltip("Viewport x it parks at when it is not part of the scene.")]
    public float viewportParkX = 1.45f;
    public float smoothTime = 0.55f;
    public float bobAmplitude = 0.25f;
    public float bobSpeed = 2.4f;
    [Tooltip("Set so the gull looks toward the dog (left) while it hovers on the right.")]
    public bool flipXWhenFacingLeft = false;   // Vogel1 faces left natively

    bool _present;
    Vector3 _vel;
    float _z;
    SpriteRenderer _sr;

    public bool Present => _present;

    void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        _z = transform.position.z;
    }

    public void SetDepth(float z) => _z = z;

    public void SetPresent(bool present, bool snap = false)
    {
        _present = present;
        if (snap)
        {
            transform.position = Target();
            _vel = Vector3.zero;
        }
    }

    Vector3 Target()
    {
        var cam = Camera.main;
        if (cam == null) return transform.position;
        Vector2 vp = _present ? viewportAnchor : new Vector2(viewportParkX, viewportAnchor.y);
        Vector3 w = cam.ViewportToWorldPoint(new Vector3(vp.x, vp.y, Mathf.Abs(_z - cam.transform.position.z)));
        w.z = _z;
        return w;
    }

    void LateUpdate()
    {
        Vector3 target = Target();
        target.y += Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
        transform.position = Vector3.SmoothDamp(transform.position, target, ref _vel, smoothTime, 60f, Time.deltaTime);

        // a touch of tilt with the bob, like wings working
        float tilt = Mathf.Cos(Time.time * bobSpeed) * 6f;
        transform.rotation = Quaternion.Euler(0f, 0f, tilt);

        if (_sr != null) _sr.flipX = flipXWhenFacingLeft;
    }
}
