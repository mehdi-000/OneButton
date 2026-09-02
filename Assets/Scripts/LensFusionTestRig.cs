using UnityEngine;

/// <summary>
/// A bench for looking at the lens fusion. Inert until <see cref="active"/> is
/// ticked.
///
/// Waiting for a real run to put two dogs close enough to watch the bubbles fuse
/// is hopeless — it happens rarely and never on demand. This brings the partners
/// in immediately and then does one single thing: it holds each dog at a height
/// you set. One number per dog. Drag them while the game runs and the dogs move
/// up and down; everything the fusion does follows from that.
///
/// Deliberately narrow. An earlier version also forced every dog into the same
/// world column, which fought PlayerController for the x axis — two systems
/// writing the same value every frame, and the dogs jittered. It touches Y and
/// nothing else.
/// </summary>
[DefaultExecutionOrder(-100)]   // hold the dogs before the camera and lenses read them
public class LensFusionTestRig : MonoBehaviour
{
    [Tooltip("Everything here is inert until this is ticked. Leave it off for real play.")]
    [SerializeField] bool active;

    [Tooltip("How many dogs to have on the bench, counting the primary. Partners are brought in immediately rather than earned.")]
    [Range(1, 4)]
    [SerializeField] int dogCount = 2;

    [Tooltip("One height above the pan per dog — drag them while playing to move each dog up and down on its own. Above about 840 the camera has reached its zoom cap and travels, which is where the bubbles actually crowd each other in a real run.")]
    [SerializeField] float[] heights = { 1000f, 1060f };

    [Tooltip("Where dogs beyond dogCount are parked. Far enough that they cannot join a group and change what you are looking at.")]
    [SerializeField] float parkHeight = 9000f;

    MultiPlayerJuggleController _juggle;
    Transform _pan;
    bool _wasActive;

    void LateUpdate()
    {
        if (!Application.isPlaying) return;

        if (!active)
        {
            _wasActive = false;
            return;
        }

        if (_pan == null)
        {
            var go = GameObject.Find("trampoline");
            if (go == null) return;
            _pan = go.transform;
        }
        if (_juggle == null)
        {
            _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
            if (_juggle == null) return;
        }

        // Only on the frame it is switched on, so a dog that legitimately falls
        // during a session is not instantly replaced.
        if (!_wasActive)
        {
            _wasActive = true;
            for (int guard = 0; guard < 8 && _juggle.Partners.Count < dogCount - 1; guard++)
            {
                int before = _juggle.Partners.Count;
                _juggle.DebugUnlockPartnerNow();
                if (_juggle.Partners.Count == before) break;   // at the real maximum
            }
        }

        float panY = _pan.position.y;
        var dogs = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);

        // Stable order, so dog 0 stays dog 0 and the sliders do not swap dogs.
        System.Array.Sort(dogs, (a, b) => a.GetInstanceID().CompareTo(b.GetInstanceID()));

        int index = 0;
        for (int i = 0; i < dogs.Length; i++)
        {
            var d = dogs[i];
            if (d == null || d.HasFallen) continue;

            // Every dog gets a place, including the ones past dogCount. Leaving
            // them to drift meant a dog the bench did not control still joined
            // the grouping and quietly changed what was being looked at.
            float h;
            if (index < dogCount)
            {
                h = (heights != null && index < heights.Length)
                    ? heights[index]
                    : 1000f + index * 60f;
            }
            else
            {
                h = parkHeight;   // out of the way, out of the grouping
            }

            // Y only. x belongs to PlayerController.
            Vector3 p = d.transform.position;
            p.y = panY + h;
            d.transform.position = p;

            var rb = d.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.position = new Vector2(p.x, p.y);
                rb.linearVelocity = Vector2.zero;
            }

            index++;
        }
    }
}
