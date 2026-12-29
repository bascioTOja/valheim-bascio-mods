using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CouplesEmotes.Animation
{
    /// <summary>
    /// Builds the "couplesemotes" AssetBundle that the mod loads at runtime, from every AnimationClip in
    /// Assets/CouplesEmotes/Animations that is not a placeholder. The mod finds a clip by its name (RolePose.ClipName in
    /// EmoteRegistry.cs) and plays it instead of the pose built from the game's animations; a missing clip changes nothing.
    /// Do not commit or share extracted game models.
    /// </summary>
    public static class BuildCouplesEmotesBundle
    {
        const string BundleName = "couplesemotes";

        [MenuItem("Couples Emotes/Build Animation Bundle", priority = 20)]
        public static void Build()
        {
            var paths = AssetDatabase.FindAssets("t:AnimationClip", new[] { CePaths.ClipFolder })
                .Select(AssetDatabase.GUIDToAssetPath).Distinct()
                .Where(p => !AssetDatabase.GetLabels(new GUID(AssetDatabase.AssetPathToGUID(p))).Contains(CePaths.PlaceholderLabel)).ToArray();
            if (paths.Length == 0)
            {
                Debug.LogWarning($"Couples Emotes: no bundle built, {CePaths.ClipFolder} has only placeholders. " +
                    "Set \"placeholder\": false in a finished pose file and run Build Clips.");
                return;
            }
            var outDir = Path.Combine(CePaths.Project, "AssetBundles");
            Directory.CreateDirectory(outDir);
            var build = new AssetBundleBuild { assetBundleName = BundleName, assetNames = paths };
            var manifest = BuildPipeline.BuildAssetBundles(outDir, new[] { build },
                BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
            if (manifest == null) { Debug.LogError("Couples Emotes: bundle build failed"); return; }

            // Copy next to the mod sources so build.ps1 -Deploy ships it with the DLL.
            Directory.CreateDirectory(CePaths.ModAssets);
            File.Copy(Path.Combine(outDir, BundleName), Path.Combine(CePaths.ModAssets, BundleName), true);
            Debug.Log($"Couples Emotes: built {paths.Length} clip(s) into {Path.Combine(outDir, BundleName)}, copied to {CePaths.ModAssets}");
        }
    }
}
