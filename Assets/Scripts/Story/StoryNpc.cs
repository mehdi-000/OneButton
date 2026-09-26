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

    Vector3 _vel;
    SpriteRenderer _sr;
    float _phase;

    void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        _phase = Random.Range(0f, 6.28f);
    }

    public void SnapToSpot()
    {
        transform.position = worldSpot;
        _vel = Vector3.zero;
    }

    Vector3 Target()
    {
        if (!followCamera) return worldSpot;
        var cam = Camera.main;
        if (cam == null) return worldSpot;
        Vector3 w = cam.ViewportToWorldPoint(new Vector3(viewportAnchor.x, viewportAnchor.y, Mathf.Abs(worldSpot.z - cam.transform.position.z)));
        w.z = worldSpot.z;
        return w;
    }

    void LateUpdate()
    {
        Vector3 target = Target();
        target.y += Mathf.Sin(Time.time * bobSpeed + _phase) * bobAmplitude;
        transform.position = Vector3.SmoothDamp(transform.position, target, ref _vel, smoothTime, 80f, Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Cos(Time.time * bobSpeed + _phase) * 5f);

        if (_sr != null && face != null)
        {
            bool dogIsLeft = face.position.x < transform.position.x;
            _sr.flipX = artFacesLeft ? !dogIsLeft : dogIsLeft;
        }
    }
}
