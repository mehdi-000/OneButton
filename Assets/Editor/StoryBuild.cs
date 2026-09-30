using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Builds the story mode as its OWN app, so it can live on a phone next to
/// the main game: different product name and bundle id, StoryMode as the only
/// scene. Player settings are switched for the build and restored afterwards,
/// whatever happens, so the main game's settings never change.
/// </summary>
public static class StoryBuild
{
    public const string ProductName = "Crazy PanDog Story";
    public const string BundleId = "com.Strong-Maybe.Crazy-PanDog-Story";
    public const string Scene = "Assets/Scenes/StoryMode.unity";

    public static string BuildWebGL(string outDir)
    {
        string prevProduct = PlayerSettings.productName;
        try
        {
            PlayerSettings.productName = ProductName;
            var options = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            return report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize + " -> " + report.summary.outputPath;
        }
        finally
        {
            PlayerSettings.productName = prevProduct;
            AssetDatabase.SaveAssets();
        }
    }

    public static string BuildIOS(string outDir)
    {
        var target = NamedBuildTarget.iOS;
        string prevProduct = PlayerSettings.productName;
        string prevBundle = PlayerSettings.GetApplicationIdentifier(target);
        try
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(target, BundleId);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = outDir,
                target = BuildTarget.iOS,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            return report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize + " -> " + report.summary.outputPath;
        }
        finally
        {
            PlayerSettings.productName = prevProduct;
            PlayerSettings.SetApplicationIdentifier(target, prevBundle);
            AssetDatabase.SaveAssets();
        }
    }
}
