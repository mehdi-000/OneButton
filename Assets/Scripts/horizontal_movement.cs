using UnityEngine;
using DG.Tweening;
using Random=UnityEngine.Random;

/// <summary>
/// Sky decoration (gulls, the plane) crossing the screen, over and over.
/// It flies at a steady speed and then waits out the rest of its cycle at the
/// far side. The old ease curve packed the whole crossing into the first 20 %
/// of the cycle, so a gull shot across about three times faster than the plane.
/// </summary>
public class horizontal_movement : MonoBehaviour
{
    [Tooltip("Seconds per cycle (crossing plus the wait before the next one).")]
    [SerializeField] public Vector2 durationRange;
    [Tooltip("Crossing speed in world units per second. 0 = cross in 60 % of the cycle.")]
    [SerializeField] public float speed;
    [SerializeField] public AnimationCurve curve;   // unused, kept so the scene data stays valid

    void Start()
    {
        float from = transform.localPosition.x;
        float to = transform.position.x * -1.0f;
        float cycle = Random.Range(durationRange.x, durationRange.y);
        float crossing = speed > 0f ? Mathf.Abs(to - from) / speed : cycle * 0.6f;
        float wait = Mathf.Max(0f, cycle - crossing);

        DOTween.Sequence()
            .Append(transform.DOLocalMoveX(to, crossing).SetEase(Ease.Linear))
            .AppendInterval(wait)
            .AppendCallback(() => transform.localPosition = new Vector3(from, transform.localPosition.y, transform.localPosition.z))
            .SetLoops(-1, LoopType.Restart);
    }
}
