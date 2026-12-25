using System.Linq;
using UnityEditor;

public class BuildScript
{
    public static void BuildIOS()
    {
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = "builds",
            target = BuildTarget.iOS,
            options = BuildOptions.None
        };

        BuildPipeline.BuildPlayer(options);
    }

    /// <summary>
    /// Sideload APK for testing on a phone, signed with the debug key. The iOS
    /// identifier has hyphens, which Android package names do not allow.
    /// </summary>
    public static void BuildAndroid()
    {
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.StrongMaybe.CrazyPanDog");
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        EditorUserBuildSettings.buildAppBundle = false;

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = "Builds-Android/CrazyPanDog.apk",
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        BuildPipeline.BuildPlayer(options);
    }

    public static void BuildWebGL()
    {
        // Output folder is overridable so a new build can be produced without
        // clobbering finalitchbuild, which is the build behind the live page.
        string outDir = System.Environment.GetEnvironmentVariable("CPD_WEBGL_OUT");
        if (string.IsNullOrEmpty(outDir)) outDir = "finalitchbuild";

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };

        BuildPipeline.BuildPlayer(options);
    }

    public static void BuildMacOS()
    {
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = "Builds-macOS/CrazyPanDog.app",
            target = BuildTarget.StandaloneOSX,
            options = BuildOptions.None
        };

        BuildPipeline.BuildPlayer(options);
    }
}
