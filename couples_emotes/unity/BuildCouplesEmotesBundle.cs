// Builds the "couplesemotes" AssetBundle that the Couples Emotes mod loads at runtime.
// Menu: Couples Emotes > Build Animation Bundle
// Every AnimationClip in Assets/CouplesEmotes/Animations goes into the bundle. The mod looks clips up by name:
//   CE_lie_back_A, CE_lie_back_B, CE_lie_side_A, CE_lie_side_B, CE_lie_t_A, CE_lie_t_B,
//   CE_hug_A, CE_hug_B, CE_kiss_A, CE_kiss_B, CE_lap_A, CE_lap_B, CE_face_A, CE_face_B   (see RolePose.ClipName in EmoteRegistry.cs)
// A missing clip simply keeps the placeholder pose for that role.
// The clips must target the Valheim player rig (bone paths under the player's "Visual" object; run the
// in-game console command `ce_bones` to log them). Do not commit or share extracted game models.
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BuildCouplesEmotesBundle
{
    const string ClipFolder = "Assets/CouplesEmotes/Animations";
    const string BundleName = "couplesemotes";

    [MenuItem("Couples Emotes/Build Animation Bundle")]
    public static void Build()
    {
        var guids = AssetDatabase.FindAssets("t:AnimationClip", new[] { ClipFolder });
        var paths = guids.Select(AssetDatabase.GUIDToAssetPath).Distinct().ToArray();
        if (paths.Length == 0)
        {
            EditorUtility.DisplayDialog("Couples Emotes", "No AnimationClips found in " + ClipFolder, "OK");
            return;
        }
        var outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AssetBundles"));
        Directory.CreateDirectory(outDir);
        var build = new AssetBundleBuild { assetBundleName = BundleName, assetNames = paths };
        var manifest = BuildPipeline.BuildAssetBundles(outDir, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
        if (manifest == null) { Debug.LogError("Couples Emotes: bundle build failed"); return; }

        // Copy next to the mod sources so build.ps1 -Deploy ships it with the DLL.
        var repoAssets = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "..", "couples_emotes", "assets"));
        Directory.CreateDirectory(repoAssets);
        File.Copy(Path.Combine(outDir, BundleName), Path.Combine(repoAssets, BundleName), true);
        Debug.Log($"Couples Emotes: built {paths.Length} clip(s) into {outDir}\{BundleName}, copied to {repoAssets}");
    }
}
