using UnityEngine;

/// <summary>
/// Puts a skin over every dog: a sprite from Resources/Skins drawn on the dog's
/// body sprite (same 2048 canvas, centre pivot, 100 ppu), one order above it,
/// following its flip. The choice is stored in PlayerPrefs so a shop can set it
/// later; "" means no skin.
/// </summary>
public class DogSkins : MonoBehaviour
{
    public const string PrefKey = "DogSkin";
    public static readonly string[] All = { "Skin_Clown", "Skin_Hose1", "Skin_Hose2", "Skin_Hut", "Skin_Schleifi" };

    [Tooltip("Skin for this scene when nothing is stored yet (a name from Resources/Skins, empty = none).")]
    [SerializeField] string defaultSkin = "";

    Sprite _sprite;
    string _current;
    Material _bodyMaterial;
    float _nextScan;

    public static string Selected
    {
        get => PlayerPrefs.GetString(PrefKey, "");
        set { PlayerPrefs.SetString(PrefKey, value ?? ""); PlayerPrefs.Save(); }
    }

    public static Sprite Load(string skin) =>
        string.IsNullOrEmpty(skin) ? null : Resources.Load<Sprite>("Skins/" + skin);

    void Start()
    {
        if (!PlayerPrefs.HasKey(PrefKey) && !string.IsNullOrEmpty(defaultSkin)) Selected = defaultSkin;
    }

    void LateUpdate()
    {
        string want = Selected;
        if (want != _current)
        {
            _current = want;
            _sprite = Load(want);
            _nextScan = 0f;
        }
        bool rescan = Time.unscaledTime >= _nextScan;
        if (rescan) _nextScan = Time.unscaledTime + 0.5f;

        foreach (var dog in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            var body = Body(dog);
            if (body == null) continue;
            var skin = body.transform.Find("Skin");
            SpriteRenderer sr = skin != null ? skin.GetComponent<SpriteRenderer>() : null;
            if (sr == null)
            {
                if (_sprite == null) continue;
                var go = new GameObject("Skin");
                go.layer = body.gameObject.layer;
                go.transform.SetParent(body.transform, false);
                sr = go.AddComponent<SpriteRenderer>();
                rescan = true;
            }
            if (rescan)
            {
                // A partner is a clone of the first dog: its body got the recolour
                // material, the skin keeps the plain one and its own colours.
                if (_bodyMaterial == null && !body.sharedMaterial.name.Contains("Recolor")) _bodyMaterial = body.sharedMaterial;
                if (_bodyMaterial != null) sr.sharedMaterial = _bodyMaterial;
                sr.color = Color.white;
                sr.sprite = _sprite;
            }
            sr.enabled = _sprite != null && body.enabled;
            sr.sortingLayerID = body.sortingLayerID;
            sr.sortingOrder = body.sortingOrder + 1;
            sr.flipX = body.flipX;
            sr.flipY = body.flipY;
        }
    }

    // The body: the largest sprite on the dog's render layer.
    static SpriteRenderer Body(PlayerController dog)
    {
        SpriteRenderer best = null;
        foreach (var r in dog.GetComponentsInChildren<SpriteRenderer>())
        {
            if (r.gameObject.layer != PlayerController.DogRenderLayer || r.name == "Skin" || r.sprite == null) continue;
            if (best == null || r.sprite.rect.width > best.sprite.rect.width) best = r;
        }
        return best;
    }
}
