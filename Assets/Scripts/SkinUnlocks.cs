using System;
using UnityEngine;

/// <summary>
/// Skin catalogue and milestone-based unlock tracking.
/// Every skin beyond Classic is earned through a clear gameplay milestone
/// (stored in PlayerPrefs) and raises <see cref="SkinUnlocked"/> the moment
/// it is earned so the UI can celebrate it with a toast.
/// </summary>
public static class SkinUnlocks
{
    public readonly struct SkinDef
    {
        public readonly string Id;
        public readonly string NameKey;
        public readonly string HintKey;

        public SkinDef(string id, string nameKey, string hintKey)
        {
            Id = id;
            NameKey = nameKey;
            HintKey = hintKey;
        }

        public string DisplayName => Loc.Get(NameKey);
        public string UnlockHint => string.IsNullOrEmpty(HintKey) ? string.Empty : Loc.Get(HintKey);
    }

    public static readonly SkinDef[] All =
    {
        new SkinDef("", "skin_classic", ""),
        new SkinDef("Skin_Hut", "skin_hat", "unlock_hat"),
        new SkinDef("Skin_Schleifi", "skin_bowtie", "unlock_bowtie"),
        new SkinDef("Skin_Clown", "skin_clown", "unlock_clown"),
        new SkinDef("Skin_Hose1", "skin_shorts", "unlock_shorts"),
        new SkinDef("Skin_Hose2", "skin_overalls", "unlock_overalls"),
    };

    const string UnlockPrefix = "SkinUnlock_";
    const string LifetimeFlipsPref = "LifetimeFlipsTotal";
    const string BestJumpFlipsPref = "SkinBestJumpFlips";
    const string BestRunPerfectsPref = "SkinBestRunPerfects";
    const string BestHeightMetersPref = "SkinBestHeightMeters";

    const int HatFlipsInOneJump = 5;
    const int BowTiePerfectsInRun = 3;
    const int ClownHeightMeters = 150;
    const int OverallsLifetimeFlips = 100;

    static int _runPerfects;
    static int _runPeakMeters;

    /// <summary>Fired the first time a skin is unlocked.</summary>
    public static event Action<SkinDef> SkinUnlocked;

    public static bool IsUnlocked(string id)
    {
        if (string.IsNullOrEmpty(id)) return true;
        return PlayerPrefs.GetInt(UnlockPrefix + id, 0) != 0;
    }

    public static int UnlockedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < All.Length; i++)
                if (IsUnlocked(All[i].Id)) count++;
            return count;
        }
    }

    public static int LifetimeFlips => PlayerPrefs.GetInt(LifetimeFlipsPref, 0);

    public static void GetProgress(string id, out int current, out int target, out string unit)
    {
        unit = "";
        switch (id)
        {
            case "Skin_Hut":
                target = HatFlipsInOneJump;
                current = IsUnlocked(id) ? target : Mathf.Min(target, PlayerPrefs.GetInt(BestJumpFlipsPref, 0));
                return;
            case "Skin_Schleifi":
                target = BowTiePerfectsInRun;
                current = IsUnlocked(id) ? target : Mathf.Min(target, PlayerPrefs.GetInt(BestRunPerfectsPref, 0));
                return;
            case "Skin_Clown":
                target = ClownHeightMeters;
                current = IsUnlocked(id) ? target : Mathf.Min(target, PlayerPrefs.GetInt(BestHeightMetersPref, 0));
                unit = " m";
                return;
            case "Skin_Hose1":
                target = 1;
                current = IsUnlocked(id) ? 1 : 0;
                return;
            case "Skin_Hose2":
                target = OverallsLifetimeFlips;
                current = IsUnlocked(id) ? target : Mathf.Min(target, LifetimeFlips);
                return;
            default:
                current = 1;
                target = 1;
                return;
        }
    }

    /// <summary>
    /// Returns the locked skin closest to completion (by ratio) so Game Over
    /// can show a motivating one-line nudge once the beginner tips finish.
    /// </summary>
    public static bool TryGetClosestLocked(out SkinDef bestDef, out int bestCur, out int bestTarget, out string bestUnit)
    {
        bestDef = default;
        bestCur = 0;
        bestTarget = 1;
        bestUnit = "";
        float bestRatio = -1f;
        bool found = false;

        for (int i = 0; i < All.Length; i++)
        {
            var def = All[i];
            if (IsUnlocked(def.Id)) continue;
            GetProgress(def.Id, out int cur, out int tgt, out string unit);
            float ratio = tgt > 0 ? (float)cur / tgt : 0f;
            if (!found || ratio > bestRatio)
            {
                found = true;
                bestRatio = ratio;
                bestDef = def;
                bestCur = cur;
                bestTarget = tgt;
                bestUnit = unit;
            }
        }
        return found;
    }

    public static void ResetRun()
    {
        _runPerfects = 0;
        _runPeakMeters = 0;
        KeepEquipped();
    }

    /// <summary>Never revoke a skin the player already had equipped before unlocks existed.</summary>
    public static void KeepEquipped()
    {
        string equipped = DogSkins.Selected;
        if (!string.IsNullOrEmpty(equipped) && !IsUnlocked(equipped))
            GrantSilent(equipped);
    }

    public static void RecordLanding(in TrampolineLandingInfo info)
    {
        if (!info.WasCleanLanding || info.CompletedFullFlips < 1) return;

        if (info.CompletedFullFlips > PlayerPrefs.GetInt(BestJumpFlipsPref, 0))
            PlayerPrefs.SetInt(BestJumpFlipsPref, info.CompletedFullFlips);
        if (info.CompletedFullFlips >= HatFlipsInOneJump)
            TryUnlock("Skin_Hut");

        if (info.WasPerfectLanding)
        {
            _runPerfects++;
            if (_runPerfects > PlayerPrefs.GetInt(BestRunPerfectsPref, 0))
                PlayerPrefs.SetInt(BestRunPerfectsPref, _runPerfects);
            if (_runPerfects >= BowTiePerfectsInRun)
                TryUnlock("Skin_Schleifi");
        }

        int total = PlayerPrefs.GetInt(LifetimeFlipsPref, 0) + info.CompletedFullFlips;
        PlayerPrefs.SetInt(LifetimeFlipsPref, total);
        if (total >= OverallsLifetimeFlips)
            TryUnlock("Skin_Hose2");
    }

    public static void RecordPeakHeight(float meters)
    {
        // Called every frame: only a newly reached metre touches PlayerPrefs.
        int whole = Mathf.FloorToInt(meters);
        if (whole <= _runPeakMeters) return;
        _runPeakMeters = whole;
        if (whole > PlayerPrefs.GetInt(BestHeightMetersPref, 0))
            PlayerPrefs.SetInt(BestHeightMetersPref, whole);
        if (whole >= ClownHeightMeters)
            TryUnlock("Skin_Clown");
    }

    public static void RecordPartnerUnlocked(int partnerCount)
    {
        if (partnerCount >= 1)
            TryUnlock("Skin_Hose1");
    }

    public static bool TryUnlock(string id)
    {
        if (string.IsNullOrEmpty(id) || IsUnlocked(id)) return false;
        PlayerPrefs.SetInt(UnlockPrefix + id, 1);
        PlayerPrefs.Save();
        for (int i = 0; i < All.Length; i++)
        {
            if (All[i].Id == id)
            {
                SkinUnlocked?.Invoke(All[i]);
                return true;
            }
        }
        return true;
    }

    static void GrantSilent(string id)
    {
        PlayerPrefs.SetInt(UnlockPrefix + id, 1);
        PlayerPrefs.Save();
    }
}
