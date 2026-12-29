using System.IO;
using UnityEditor;
using UnityEngine;

namespace CouplesEmotes.Animation
{
    /// <summary>Every folder the tools read or write. The Unity project sits in _local/unity/&lt;name&gt; of the repository.</summary>
    static class CePaths
    {
        /// <summary>Generated clips, inside the (private) Unity project.</summary>
        public const string ClipFolder = "Assets/CouplesEmotes/Animations";
        /// <summary>Asset label of clips built from a pose file with "placeholder": true. They never go into the bundle.</summary>
        public const string PlaceholderLabel = "CE_Placeholder";
        const string GameDirKey = "CouplesEmotes.GameDir";

        public static string Project => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        public static string Repo => Path.GetFullPath(Path.Combine(Project, "..", "..", ".."));
        public static string Poses => Path.Combine(Repo, "couples_emotes", "unity", "Poses");
        public static string ModAssets => Path.Combine(Repo, "couples_emotes", "assets");
        public static string Preview => Path.Combine(Repo, "_local", "anim_preview");

        public static string GameDir => EditorPrefs.GetString(GameDirKey, @"D:\Steam\steamapps\common\Valheim");

        [MenuItem("Couples Emotes/Set Valheim Folder...", priority = 100)]
        static void PickGameDir()
        {
            string dir = EditorUtility.OpenFolderPanel("Valheim folder", GameDir, "");
            if (!string.IsNullOrEmpty(dir)) EditorPrefs.SetString(GameDirKey, dir);
        }
    }
}
