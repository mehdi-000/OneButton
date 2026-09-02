using UnityEngine;

public class confetti_spawner : MonoBehaviour
{
    [SerializeField] ParticleSystem particles;

    // World particles read as specks once the camera pulls back to frame
    // high-flying dogs, so a perfect landing stopped registering at exactly
    // the point the run got impressive. The screen-space burst fires
    // alongside them, anchored on the pan, and stays full size at any zoom.
    UIConfetti _uiConfetti;

    void Start()
    {
        if (particles == null)
            particles = GetComponent<ParticleSystem>();
        if (particles != null)
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    void OnEnable()
    {
        GameplayEventBus.TrampolineLanding += PlayParticles;
    }

    void OnDisable()
    {
        GameplayEventBus.TrampolineLanding -= PlayParticles;
    }

    void PlayParticles(TrampolineLandingInfo info)
    {
        if (!CrazyPanDogUIController.GameStarted) return;
        if (!info.WasPerfectLanding || info.CompletedFullFlips < 1) return;

        if (particles != null) particles.Play();

        if (_uiConfetti == null) _uiConfetti = FindAnyObjectByType<UIConfetti>();
        if (_uiConfetti != null) _uiConfetti.Burst(transform.position);
    }
}
