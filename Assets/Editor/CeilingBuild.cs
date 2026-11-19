using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Builds the ceiling-pan variant as its OWN app, next to the main game and
/// the story app on a phone: own product name and bundle id, GameCeiling as
/// the only scene, the pan icon. Player settings are switched for the build
/// and restored afterwards, whatever happens.
/// </summary>
public static class CeilingBuild
{
    public const string ProductName = "Crazy PanDog Decke";
    public const string BundleId = "com.Strong-Maybe.Crazy-PanDog-Ceiling";
    public const string Scene = "Assets/Scenes/GameCeiling.unity";
    public const string Icon = "Assets/Textures/AppIcon/AppIcon_Pan.png";

    // Entry point for -executeMethod, which only calls parameterless methods.
    public static void BuildIOSBatch()
    {
        string outDir = Environment.GetEnvironmentVariable("CPD_CEILING_IOS_OUT");
        if (string.IsNullOrEmpty(outDir)) outDir = "Builds-Ceiling";
        Debug.Log("CeilingBuild: " + BuildIOS(outDir));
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
