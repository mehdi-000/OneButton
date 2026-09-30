#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

/// <summary>
/// Xcode project settings the game needs that Player Settings has no field for.
/// </summary>
public static class IosPostBuild
{
    [PostProcessBuild]
    public static void OnPostProcessBuild(BuildTarget target, string path)
    {
        if (target != BuildTarget.iOS) return;

        // "Save Image" in the share sheet writes to the photo library; without
        // this key iOS kills the app the moment the player taps it.
        string plistPath = Path.Combine(path, "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(plistPath);
        plist.root.SetString("NSPhotoLibraryAddUsageDescription", "Save your score card to your photos.");
        // The game uses no encryption of its own; answers the export
        // compliance question once instead of on every upload.
        plist.root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
        plist.WriteToFile(plistPath);

#if CPD_GAMECENTER
        string projectPath = PBXProject.GetPBXProjectPath(path);
        var project = new PBXProject();
        project.ReadFromFile(projectPath);
        string mainTarget = project.GetUnityMainTargetGuid();
        var capabilities = new ProjectCapabilityManager(projectPath, "Unity-iPhone/Unity-iPhone.entitlements", targetGuid: mainTarget);
        capabilities.AddGameCenter();
        capabilities.WriteToFile();
#endif
    }
}
#endif
