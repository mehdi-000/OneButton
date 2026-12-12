using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// The thin layer to the platform's own services: Game Center, the share
/// sheet and the App Store rating prompt. Everything here is a no-op where
/// the service does not exist (editor, WebGL), so callers never branch.
///
/// Game Center is behind the CPD_GAMECENTER scripting define: the capability
/// needs a paid developer account, and a build signed with a free account
/// fails to provision once the entitlement is in the project. Turn it on in
/// Player Settings → Scripting Define Symbols once the account and the
/// leaderboard in App Store Connect exist.
/// </summary>
public static class PlatformServices
{
    /// <summary>Leaderboard ID as created in App Store Connect.</summary>
    public const string LeaderboardId = "crazypandog.score";

    /// <summary>Appended to shared scores. Fill in once the app has its store page.</summary>
    public const string StoreUrl = "";

    const string RunsPlayedPref = "RunsPlayed";
    const string ReviewAskedVersionPref = "ReviewAskedVersion";
    const int RunsBeforeReviewPrompt = 5;

    // ── Game Center ──

    public static bool GameCenterEnabled
    {
        get
        {
#if CPD_GAMECENTER && UNITY_IOS && !UNITY_EDITOR
            return true;
#else
            return false;
#endif
        }
    }

    public static void SignIn()
    {
#if CPD_GAMECENTER && UNITY_IOS && !UNITY_EDITOR
        if (!Social.localUser.authenticated) Social.localUser.Authenticate(_ => { });
#endif
    }

    public static void ReportScore(int score)
    {
#if CPD_GAMECENTER && UNITY_IOS && !UNITY_EDITOR
        if (score > 0 && Social.localUser.authenticated) Social.ReportScore(score, LeaderboardId, _ => { });
#endif
    }

    public static void ShowLeaderboard()
    {
#if CPD_GAMECENTER && UNITY_IOS && !UNITY_EDITOR
        if (Social.localUser.authenticated) Social.ShowLeaderboardUI();
        else Social.localUser.Authenticate(ok => { if (ok) Social.ShowLeaderboardUI(); });
#endif
    }

    // ── share sheet ──

#if UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")]
    static extern void CPD_ShareImage(string path, string text);
#endif

    /// <summary>True in the editor as well, so the button's layout can be checked there; sharing itself does nothing off the device.</summary>
    public static bool CanShare
    {
        get
        {
#if UNITY_IOS || UNITY_ANDROID
            return true;
#else
            return false;
#endif
        }
    }

    public static void ShareImage(string pngPath, string text)
    {
#if UNITY_IOS && !UNITY_EDITOR
        CPD_ShareImage(pngPath, text);
#elif UNITY_ANDROID && !UNITY_EDITOR
        ShareTextAndroid(text);
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    static void ShareTextAndroid(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            using var intentClass = new AndroidJavaClass("android.content.Intent");
            using var intent = new AndroidJavaObject("android.content.Intent");
            intent.Call<AndroidJavaObject>("setAction", intentClass.GetStatic<string>("ACTION_SEND"));
            intent.Call<AndroidJavaObject>("setType", "text/plain");
            intent.Call<AndroidJavaObject>("putExtra", intentClass.GetStatic<string>("EXTRA_TEXT"), text);

            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            using var chooser = intentClass.CallStatic<AndroidJavaObject>("createChooser", intent, "");
            activity.Call("startActivity", chooser);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[PlatformServices] Android share failed: " + e.Message);
        }
    }
#endif

    // ── rating prompt ──

    /// <summary>
    /// Counts the run, and asks for a rating at a good moment: a new personal
    /// best, after a handful of runs, once per app version. Apple caps the
    /// prompt at three a year on its own; this only picks the moment.
    /// </summary>
    public static void RunFinished(bool newBest)
    {
        int runs = PlayerPrefs.GetInt(RunsPlayedPref, 0) + 1;
        PlayerPrefs.SetInt(RunsPlayedPref, runs);
        if (!newBest || runs < RunsBeforeReviewPrompt) return;
        if (PlayerPrefs.GetString(ReviewAskedVersionPref, "") == Application.version) return;
        PlayerPrefs.SetString(ReviewAskedVersionPref, Application.version);
#if UNITY_IOS && !UNITY_EDITOR
        UnityEngine.iOS.Device.RequestStoreReview();
#endif
    }
}
