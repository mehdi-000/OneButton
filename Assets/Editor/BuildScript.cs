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
}
