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
    public const string Icon = "Assets/Textures/AppIcon/AppIcon_StorySpin.png";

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

    // Entry point for -executeMethod, which only calls parameterless methods.
    public static void BuildIOSBatch()
    {
        string outDir = Environment.GetEnvironmentVariable("CPD_STORY_IOS_OUT");
        if (string.IsNullOrEmpty(outDir)) outDir = "Builds-Story";
        Debug.Log("StoryBuild: " + BuildIOS(outDir));
    }

    public static string BuildIOS(string outDir)
    {
        var target = NamedBuildTarget.iOS;
        string prevProduct = PlayerSettings.productName;
        string prevBundle = PlayerSettings.GetApplicationIdentifier(target);
        Texture2D[] prevIcons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
        try
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(target, BundleId);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { AssetDatabase.LoadAssetAtPath<Texture2D>(Icon) }, IconKind.Any);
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
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, prevIcons, IconKind.Any);
            AssetDatabase.SaveAssets();
        }
    }
}
