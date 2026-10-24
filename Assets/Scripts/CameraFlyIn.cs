using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Opening shot when the app starts: the camera begins high up in space and
/// falls down to the pan, with height stamps rushing past, so the very first
/// thing a player sees is how high this game goes. Then the title pops in.
/// Once per app launch; a tap skips it. Three variants for now (prototype):
///   0 Sturzflug  — tight frame, accelerating dive, hard brake at the pan
///   1 Panorama   — starts zoomed far out over everything, then glides in
///   2 Mit Hund   — the camera rides along with the dog falling from space
/// Added by <see cref="CrazyPanDogUIController"/> on the title screen.
/// </summary>
public class CameraFlyIn : MonoBehaviour
{
    public const string VariantPref = "FlyInVariant";
    public static bool Played;

    const float StartHeight = 1800f;   // metres above the pan
    static readonly int[] Marks = { 1500, 1000, 500, 200, 100 };

    CameraHeightZoom _cam;
    PlayerController _dog;
    Rigidbody2D _dogRb;
    VisualElement _root, _startScreen;
    readonly Label[] _marks = new Label[Marks.Length];
    int _variant;
    float _t, _duration;
    float _endCentre, _endOrtho, _panY;
    bool _done;

    public static bool ShouldPlay => !Played;

    public void Begin(CameraHeightZoom cam, PlayerController dog, VisualElement uiRoot)
    {
        _cam = cam;
        _dog = dog;
        _dogRb = dog != null ? dog.GetComponent<Rigidbody2D>() : null;
        _root = uiRoot;
        _startScreen = uiRoot != null ? uiRoot.Q<VisualElement>("start-screen") : null;
        _variant = Mathf.Clamp(PlayerPrefs.GetInt(VariantPref, 0), 0, 2);
        _duration = _variant == 1 ? 4.2f : _variant == 2 ? 4.0f : 3.4f;
        Played = true;

        _cam.RestingFrame(out _endCentre, out _endOrtho);
        _panY = _cam.PanY;
        CameraHeightZoom.OverrideActive = true;
        Place(0f);

        if (_startScreen != null) _startScreen.style.opacity = 0f;
        CrazyPanDogUIController.InputBlocked = true;

        for (int i = 0; i < Marks.Length; i++)
        {
            var l = new Label(Marks[i] + " m") { pickingMode = PickingMode.Ignore };
            l.AddToClassList("flyin-mark");
            l.style.display = DisplayStyle.None;
            _root?.Add(l);
            _marks[i] = l;
        }

        if (_variant == 2 && _dogRb != null)
        {
            _dogRb.bodyType = RigidbodyType2D.Kinematic;
            _dogRb.linearVelocity = Vector2.zero;
        }
    }

    void Update()
    {
        if (_cam == null || _done) return;
        _t += Time.unscaledDeltaTime;

        var pointer = UnityEngine.InputSystem.Pointer.current;
        bool skip = _t > 0.3f && pointer != null && pointer.press.wasPressedThisFrame;
        float u = skip ? 1f : Mathf.Clamp01(_t / _duration);
        Place(u);
        PlaceMarks();
        if (u >= 1f) Finish();
    }

    // Camera centre and size along the fly-in, u = 0..1.
    void Place(float u)
    {
        float top = _panY + StartHeight;
        float centre, ortho;
        switch (_variant)
        {
            case 1:
            {
                // Panorama: hold wide over the whole climb, then glide in.
                float hold = 0.18f;
                float g = Mathf.Clamp01((u - hold) / (1f - hold));
                float e = g * g * (3f - 2f * g);
                float wideOrtho = 260f;
                float wideCentre = _panY + StartHeight * 0.55f;
                ortho = Mathf.Exp(Mathf.Lerp(Mathf.Log(wideOrtho), Mathf.Log(_endOrtho), e));
                centre = Mathf.Lerp(wideCentre, _endCentre, e);
                break;
            }
            case 2:
            {
                // With the dog: a steady fall that brakes late, frame a little wider.
                float e = 1f - Mathf.Pow(1f - u, 2.6f);
                ortho = Mathf.Lerp(_endOrtho * 2.2f, _endOrtho, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, u)));
                centre = Mathf.Lerp(top, _endCentre, e);
                if (_dogRb != null && u < 0.97f)
                {
                    float dogY = Mathf.Max(_panY + 6f, centre - ortho * 0.15f);
                    _dogRb.position = new Vector2(_dogRb.position.x, dogY);
                    _dogRb.rotation += 720f * Time.unscaledDeltaTime;
                }
                break;
            }
            default:
            {
                // Dive: accelerate, then brake hard on the pan.
                float e = u < 0.7f
                    ? 0.85f * Mathf.Pow(u / 0.7f, 2f)
                    : 0.85f + 0.15f * (1f - Mathf.Pow(1f - (u - 0.7f) / 0.3f, 3f));
                ortho = Mathf.Lerp(_endOrtho * 1.8f, _endOrtho, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, u)));
                centre = Mathf.Lerp(top, _endCentre, e);
                break;
            }
        }
        CameraHeightZoom.OverrideCentreY = centre;
        CameraHeightZoom.OverrideOrtho = ortho;
    }

    // Height stamps sit at the right edge at their world height and rush past.
    void PlaceMarks()
    {
        var cam = Camera.main;
        if (cam == null || _root == null || _root.panel == null) return;
        for (int i = 0; i < Marks.Length; i++)
        {
            var l = _marks[i];
            Vector3 sp = cam.WorldToScreenPoint(new Vector3(0f, _panY + Marks[i], 0f));
            bool on = sp.y > -40f && sp.y < Screen.height + 40f;
            l.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) continue;
            Vector2 p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(0f, Screen.height - sp.y));
            l.style.top = p.y;
        }
    }

    void Finish()
    {
        _done = true;
        CameraHeightZoom.OverrideActive = false;
        CrazyPanDogUIController.InputBlocked = false;
        foreach (var l in _marks) l?.RemoveFromHierarchy();

        if (_variant == 2 && _dogRb != null)
        {
            // Let him drop the last bit into the pan for real.
            _dogRb.rotation = Mathf.Round(_dogRb.rotation / 360f) * 360f;
            _dogRb.bodyType = RigidbodyType2D.Dynamic;
            _dogRb.linearVelocity = new Vector2(0f, -18f);
        }

        if (_startScreen != null) StartCoroutine(PopTitle());
        else Destroy(this);
    }

    System.Collections.IEnumerator PopTitle()
    {
        float t = 0f;
        while (t < 0.35f)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / 0.35f);
            _startScreen.style.opacity = u;
            float s = Mathf.Lerp(1.15f, 1f, 1f - Mathf.Pow(1f - u, 3f));
            _startScreen.style.scale = new Scale(new Vector3(s, s, 1f));
            yield return null;
        }
        _startScreen.style.opacity = StyleKeyword.Null;
        _startScreen.style.scale = StyleKeyword.Null;
        Destroy(this);
    }

    void OnDestroy()
    {
        if (!_done)
        {
            CameraHeightZoom.OverrideActive = false;
            CrazyPanDogUIController.InputBlocked = false;
        }
    }
}
