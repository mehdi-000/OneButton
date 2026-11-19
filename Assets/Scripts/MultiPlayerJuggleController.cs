using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Spawns extra players as peak altitude crosses escalating thresholds (duo, trio, quad…).
/// Flip input stays on the primary; partners mirror hold/release so all spin together.
/// </summary>
public class MultiPlayerJuggleController : MonoBehaviour
{
    [SerializeField] PlayerController primaryPlayer;
    [SerializeField] float unlockPeakHeightMeters = 200f;
    [Tooltip("Peak height for each additional partner after the first. If zero, matches the first unlock height.")]
    [SerializeField] float heightStepPerPartnerMeters;
    [SerializeField] int maxPartnerCount = 2;
    [FormerlySerializedAs("innerPartnerXOffset")]
    [FormerlySerializedAs("partnerXOffset")]
    [FormerlySerializedAs("secondPlayerXOffset")]
    [SerializeField] float partnerXOffset = 1.2f;
    [Tooltip("Spawn column per partner, relative to the primary dog. Entries override the alternating partnerXOffset rule; keep every value within the pan's width or that partner can never land.")]
    [SerializeField] float[] partnerXOffsets;
    [Tooltip("Where a new partner appears, as a fraction of the height the pack had reached when it was earned. 0.5 = halfway between the pan and the dog that triggered it — always below that dog, always well clear of the pan, and it needs nothing from the camera.")]
    [SerializeField, Range(0.05f, 0.9f)] float partnerSpawnHeightFraction = 0.2f;
    [Tooltip("A new partner never appears lower than this above the pan, metres. 0 = off (main game). The ceiling variant earns its second dog right after a breakthrough, when the pack may already be on its way down.")]
    [SerializeField] float partnerSpawnMinHeightMeters;
    [Tooltip("Gravity multiplier per partner. Keep the spread small — even 3% shifts the juggle period enough to drift out of lockstep over a few arcs. 1 matches the primary player exactly.")]
    [SerializeField] float[] partnerGravityScales;
    [FormerlySerializedAs("secondPlayerTint")]
    [SerializeField] Color partnerTint = new Color(0.72f, 0.88f, 1f, 1f);
    [SerializeField] Color[] extraPartnerTints;

    [Header("Partner Magnifying Lens")]
    [SerializeField] MagnifiyingLens partnerLensTemplate;
    [SerializeField] RenderTexture partnerCloseViewTexture;
    [SerializeField] Vector3 partnerLensOffset = new Vector3(0f, -10f, 0f);
    [Tooltip("Extra horizontal push away from center so partner lenses sit beside, not on top of, each character.")]
    [SerializeField] float partnerLensOutwardOffset = 2.8f;

    readonly List<PlayerController> _partners = new();
    readonly List<RenderTexture> _partnerRenderTextures = new();

    // Partner lenses are instantiated unparented, so they outlive their dog and
    // have to be tracked separately to be cleaned up between runs.
    readonly List<GameObject> _partnerLenses = new();

    bool _runActive;

    float HeightStep =>
        heightStepPerPartnerMeters > 0f ? heightStepPerPartnerMeters : unlockPeakHeightMeters;

    bool PartnersActive => _partners.Count > 0;

    /// <summary>Live partner list for UI (per-dog combo lines).</summary>
    public System.Collections.Generic.IReadOnlyList<PlayerController> Partners => _partners;
    public PlayerController PrimaryPlayer => primaryPlayer;

    /// <summary>Accent colour used for partner N — lets the UI colour-match its combo line.</summary>
    public Color PartnerAccent(int index) => PartnerTint(index);

    void Awake()
    {
        if (primaryPlayer == null)
            primaryPlayer = FindAnyObjectByType<PlayerController>();

        if (partnerLensTemplate == null)
        {
            var lenses = FindObjectsByType<MagnifiyingLens>(FindObjectsSortMode.None);
            for (int i = 0; i < lenses.Length; i++)
            {
                if (lenses[i] != null && !lenses[i].gameObject.activeSelf)
                {
                    partnerLensTemplate = lenses[i];
                    break;
                }
            }
        }
    }

    void OnEnable()
    {
        GameplayEventBus.PlayerFell += OnPlayerFell;
        GameplayEventBus.FlipHoldStarted += MirrorFlipHoldStarted;
        GameplayEventBus.FlipHoldEnded += MirrorFlipHoldEnded;
    }

    void OnDisable()
    {
        GameplayEventBus.PlayerFell -= OnPlayerFell;
        GameplayEventBus.FlipHoldStarted -= MirrorFlipHoldStarted;
        GameplayEventBus.FlipHoldEnded -= MirrorFlipHoldEnded;
        GameplayEventBus.SetPartnersActive(false);
        ReleasePartnerFlips();
    }

    void OnDestroy()
    {
        ReleasePartnerRenderTextures();
    }

    void ReleasePartnerRenderTextures()
    {
        for (int i = 0; i < _partnerRenderTextures.Count; i++)
        {
            if (_partnerRenderTextures[i] != null)
                _partnerRenderTextures[i].Release();
        }
        _partnerRenderTextures.Clear();
    }

    /// <summary>
    /// Clears partners left over from the previous run. Without this the list
    /// only ever grew: dead entries still counted toward maxPartnerCount and
    /// pushed every unlock threshold one step up, so after a few runs no partner
    /// could spawn at all. Lenses and render textures are dropped here too —
    /// they are created per partner and were previously only freed on destroy.
    /// </summary>
    void ResetPartners()
    {
        for (int i = 0; i < _partners.Count; i++)
        {
            var p = _partners[i];
            if (p != null)
                Destroy(p.PlayerRoot.gameObject);
        }
        _partners.Clear();

        for (int i = 0; i < _partnerLenses.Count; i++)
        {
            if (_partnerLenses[i] != null)
                Destroy(_partnerLenses[i]);
        }
        _partnerLenses.Clear();

        ReleasePartnerRenderTextures();
        GameplayEventBus.SetPartnersActive(false);
    }

    void FixedUpdate()
    {
        if (!PartnersActive || !CrazyPanDogUIController.GameStarted)
            return;

        float minHeight = float.PositiveInfinity;
        float maxHeight = 0f;
        bool anyAlive = false;

        if (primaryPlayer != null && !primaryPlayer.HasFallen)
        {
            anyAlive = true;
            minHeight = maxHeight = primaryPlayer.HeightAbovePlaySurface;
        }

        for (int i = 0; i < _partners.Count; i++)
        {
            var p = _partners[i];
            if (p == null || p.HasFallen) continue;
            anyAlive = true;
            float h = p.HeightAbovePlaySurface;
            minHeight = Mathf.Min(minHeight, h);
            maxHeight = Mathf.Max(maxHeight, h);
        }

        if (!anyAlive)
            return;

        if (float.IsPositiveInfinity(minHeight))
            minHeight = maxHeight;

        GameplayEventBus.SetPartnersHeights(minHeight, maxHeight);
        GameplayEventBus.SetHeightAbovePlaySurface(maxHeight);
    }

    void Update()
    {
        bool started = CrazyPanDogUIController.GameStarted;
        if (started && !_runActive)
            ResetPartners();
        _runActive = started;

        if (!started || primaryPlayer == null)
            return;

        if (_partners.Count >= maxPartnerCount)
            return;

        float nextUnlockHeight = UnlockHeightForPartnerIndex(_partners.Count);
        if (GameplayEventBus.PeakHeightAbovePlaySurface >= nextUnlockHeight)
            UnlockNextPartner();
    }

    float UnlockHeightForPartnerIndex(int partnerIndex) =>
        unlockPeakHeightMeters + partnerIndex * HeightStep;

    /// <summary>
    /// Bring the next partner in right now, ignoring the height gate. Only for
    /// <see cref="LensFusionTestRig"/> — waiting for a real run to put two dogs
    /// close enough to watch the lenses fuse is a hopeless way to check it.
    /// </summary>
    public void DebugUnlockPartnerNow()
    {
        if (_partners.Count >= maxPartnerCount) return;
        UnlockNextPartner();
    }

    void UnlockNextPartner()
    {
        int partnerIndex = _partners.Count;
        SpawnPartner(partnerIndex);

        if (partnerIndex == 0)
            GameplayEventBus.SetPartnersActive(true);

        GameplayEventBus.RaisePartnersUnlocked(_partners.Count);
    }

    // Explicit per-partner spawn columns. The old "alternate and widen" rule
    // pushed partner 3 to +2x the base offset — off the edge of the pan, so it
    // could never land. All entries must stay within the pan's width; dogs
    // freeze their x, so the spawn column is where they live forever.
    float PartnerHorizontalOffset(int partnerIndex)
    {
        if (partnerXOffsets != null && partnerIndex < partnerXOffsets.Length)
            return partnerXOffsets[partnerIndex];

        return partnerIndex % 2 == 0 ? partnerXOffset : -partnerXOffset;
    }

    float PartnerGravityScale(int partnerIndex) =>
        partnerGravityScales != null && partnerIndex < partnerGravityScales.Length
            ? partnerGravityScales[partnerIndex]
            : 1f;

    /// <summary>The dog still in play that is highest up — the one whose climb earned this partner.</summary>
    PlayerController HighestLivingDog()
    {
        PlayerController best = null;
        float bestY = float.NegativeInfinity;

        if (primaryPlayer != null && !primaryPlayer.HasFallen)
        {
            best = primaryPlayer;
            bestY = primaryPlayer.PlayerRoot.position.y;
        }

        for (int i = 0; i < _partners.Count; i++)
        {
            var p = _partners[i];
            if (p == null || p.HasFallen) continue;
            float y = p.PlayerRoot.position.y;
            if (y <= bestY) continue;
            best = p;
            bestY = y;
        }

        return best;
    }

    /// <summary>
    /// Spawn height: a fraction of the way up from the pan to the dog that
    /// earned this partner. Simple and self-scaling — the higher the run, the
    /// higher the new dog appears, always below its parent and never near the
    /// pan. No camera maths, so nothing to disagree with the zoom.
    /// </summary>
    float PartnerSpawnY()
    {
        var anchor = HighestLivingDog();
        if (anchor == null)
            return primaryPlayer != null ? primaryPlayer.PlayerRoot.position.y : 0f;

        float rootY = anchor.PlayerRoot.position.y;
        float height = Mathf.Max(0f, anchor.HeightAbovePlaySurface);
        float surfaceY = rootY - height;

        return surfaceY + Mathf.Max(height * partnerSpawnHeightFraction, partnerSpawnMinHeightMeters);
    }

    void SpawnPartner(int partnerIndex)
    {
        Transform playerRoot = primaryPlayer.PlayerRoot;
        float horizontalOffset = PartnerHorizontalOffset(partnerIndex);

        // X stays a fixed column relative to the pan (dogs freeze their x, so
        // the column is where this dog lives forever); only the height is
        // chosen for visibility.
        var spawnPos = new Vector3(
            playerRoot.position.x + horizontalOffset,
            PartnerSpawnY(),
            playerRoot.position.z);
        var cloneRootGo = Instantiate(playerRoot.gameObject, spawnPos, playerRoot.rotation, playerRoot.parent);
        cloneRootGo.name = $"Player Partner {partnerIndex + 1}";

        var attract = cloneRootGo.GetComponentInChildren<TitleAttractController>();
        if (attract != null)
            Destroy(attract);

        // The clone also inherits the title-screen butt show; without this
        // it can leave stray stars or a glow mid-game.
        var show = cloneRootGo.GetComponentInChildren<TitleButtShow>();
        if (show != null)
            Destroy(show);

        var clone = cloneRootGo.GetComponentInChildren<PlayerController>();
        clone.SetFlipInputManaged(true);
        clone.SetPublishesFlipProgress(false);
        TintSprites(cloneRootGo, PartnerTint(partnerIndex));

        var sourceRb = primaryPlayer.GetComponent<Rigidbody2D>();
        var cloneRb = clone.GetComponent<Rigidbody2D>();
        if (sourceRb != null && cloneRb != null)
            cloneRb.linearVelocity = sourceRb.linearVelocity;

        clone.ApplyGravityScaleMultiplier(PartnerGravityScale(partnerIndex));

        var partnerTexture = CreatePartnerRenderTexture();
        ConfigurePartnerCloseCam(cloneRootGo, partnerTexture);
        SpawnPartnerLens(clone, partnerTexture, partnerIndex);

        _partners.Add(clone);

        if (primaryPlayer.IsFlipHeld)
            clone.SetExternalFlipHeld(true, primaryPlayer.FlipHoldTime);
    }

    Color PartnerTint(int partnerIndex)
    {
        if (extraPartnerTints != null && partnerIndex < extraPartnerTints.Length)
            return extraPartnerTints[partnerIndex];

        float hueShift = partnerIndex * 0.12f;
        Color.RGBToHSV(partnerTint, out float h, out float s, out float v);
        var tint = Color.HSVToRGB((h + hueShift) % 1f, s, v);
        tint.a = partnerTint.a;
        return tint;
    }

    RenderTexture CreatePartnerRenderTexture()
    {
        if (partnerCloseViewTexture == null)
            return null;

        var rt = new RenderTexture(partnerCloseViewTexture.descriptor);
        rt.Create();
        _partnerRenderTextures.Add(rt);
        return rt;
    }

    static void ConfigurePartnerCloseCam(GameObject partnerRoot, RenderTexture texture)
    {
        if (texture == null) return;

        var cameras = partnerRoot.GetComponentsInChildren<Camera>(true);
        for (int i = 0; i < cameras.Length; i++)
            cameras[i].targetTexture = texture;

        var listeners = partnerRoot.GetComponentsInChildren<AudioListener>(true);
        for (int i = 0; i < listeners.Length; i++)
            Destroy(listeners[i]);
    }

    void SpawnPartnerLens(PlayerController partner, RenderTexture texture, int partnerIndex)
    {
        if (partnerLensTemplate == null || texture == null)
            return;

        var lensGo = Instantiate(partnerLensTemplate.gameObject);
        lensGo.name = $"PartnerMagnifiyingLens_{partnerIndex + 1}";
        lensGo.SetActive(true);
        _partnerLenses.Add(lensGo);

        var lens = lensGo.GetComponent<MagnifiyingLens>();
        if (lens == null) return;

        float outwardSide = PartnerHorizontalOffset(partnerIndex) >= 0f ? 1f : -1f;
        var lensOffset = partnerLensOffset + new Vector3(outwardSide * partnerLensOutwardOffset, 0f, 0f);
        lens.InitializePartner(partner, texture, lensOffset, PartnerTint(partnerIndex));

        // Spawn order is the lane order, and it never changes for the rest of
        // the run — that is the whole point of lanes.
        lens.SetLayoutKey(partnerIndex + 1);
        lens.SetLaneX(PartnerHorizontalOffset(partnerIndex));
    }

    void MirrorFlipHoldStarted()
    {
        if (!PartnersActive) return;
        float holdTime = primaryPlayer != null ? primaryPlayer.FlipHoldTime : 0f;
        for (int i = 0; i < _partners.Count; i++)
        {
            var p = _partners[i];
            if (p != null && !p.HasFallen)
                p.SetExternalFlipHeld(true, holdTime);
        }
    }

    void MirrorFlipHoldEnded()
    {
        if (!PartnersActive) return;
        ReleasePartnerFlips();
    }

    void ReleasePartnerFlips()
    {
        for (int i = 0; i < _partners.Count; i++)
        {
            if (_partners[i] != null)
                _partners[i].SetExternalFlipHeld(false);
        }
    }

    static Material _recolor;

    /// <summary>
    /// Recolours the partner to its accent hue. A multiplied tint left the
    /// orange dog almost orange; swapping the hue makes a blue (lilac, pink…)
    /// dog with the ink outline and white eye intact. Falls back to the tint
    /// if the recolour material is missing.
    /// </summary>
    static void TintSprites(GameObject root, Color tint)
    {
        if (_recolor == null) _recolor = Resources.Load<Material>("Partner/Recolor");
        Color.RGBToHSV(tint, out float hue, out _, out _);

        var renderers = root.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            bool body = r.gameObject.layer == PlayerController.DogRenderLayer;
            if (_recolor != null && body)
            {
                var m = new Material(_recolor);
                m.SetFloat("_Hue", hue);
                r.material = m;
                r.color = Color.white;
            }
            else r.color = tint;
        }
    }

    void OnPlayerFell(PlayerController _)
    {
        if (!PartnersActive || !CrazyPanDogUIController.GameStarted) return;

        ReleasePartnerFlips();
        GameplayEventBus.RaiseFallenOffSurface();
    }
}
