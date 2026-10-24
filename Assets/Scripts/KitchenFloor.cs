using UnityEngine;

/// <summary>
/// The counter top around the stove, as a solid floor reaching far past the
/// screen on both sides. A dog that misses the pan lands on it instead of
/// falling through the world forever; <see cref="PlayerController"/> treats
/// that landing as a crash. Created at runtime by the first dog that needs it.
/// </summary>
public class KitchenFloor : MonoBehaviour
{
    // Below the pan (its collider sits at about -11), level with the boards
    // the stove stands on.
    const float TopBelowPan = 3f;
    const float Width = 2000f, Thickness = 6f;

    static KitchenFloor _instance;

    public static void Ensure(Collider2D pan)
    {
        if (_instance != null || pan == null) return;
        var go = new GameObject("Kitchen Floor");
        var box = go.AddComponent<BoxCollider2D>();
        box.size = new Vector2(Width, Thickness);
        float top = pan.bounds.min.y - TopBelowPan;
        go.transform.position = new Vector3(pan.bounds.center.x, top - Thickness * 0.5f, 0f);
        _instance = go.AddComponent<KitchenFloor>();
    }
}
