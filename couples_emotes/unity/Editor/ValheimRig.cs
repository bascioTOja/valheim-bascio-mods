using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace CouplesEmotes.Animation
{
    /// <summary>
    /// The player character, loaded straight from the user's own Valheim install (read only, nothing is saved into the
    /// project). The rig is humanoid, so clips use muscles and do not depend on bone names.
    /// </summary>
    static class ValheimRig
    {
        const string PlayerPrefab = "Assets/Characters/Player/Player.prefab";
        const string PairName = "CouplesEmotes_Pair";

        /// <summary>A player root (on the ground, like the game's Player object) with the game's "Visual" below it.</summary>
        public static GameObject Create(string name, Color color)
        {
            string softRef = Path.Combine(CePaths.GameDir, "valheim_Data", "StreamingAssets", "SoftRef");
            string file = Path.Combine(softRef, "Bundles", FindBundle(softRef));
            var bundle = AssetBundle.LoadFromFile(file);
            if (bundle == null) throw new InvalidOperationException("Could not load the game's bundle " + file);
            try
            {
                var prefab = bundle.LoadAsset<GameObject>(PlayerPrefab);
                var source = prefab != null ? prefab.GetComponentInChildren<Animator>(true) : null;
                if (source == null || source.avatar == null || !source.avatar.isHuman)
                    throw new InvalidOperationException("No humanoid player in " + file);

                var root = new GameObject(name);
                var visual = UnityEngine.Object.Instantiate(source.gameObject, root.transform, false);
                visual.name = "Visual";
                foreach (var t in visual.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
                var animator = visual.GetComponent<Animator>();
                animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                // The game's own shaders do not work here, and two plain colours are easier to tell apart.
                var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color, hideFlags = HideFlags.DontSave };
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is SkinnedMeshRenderer) r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray();
                    else r.enabled = false;
                }
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.DontSave;
                return root;
            }
            finally
            {
                bundle.Unload(false); // keeps the loaded mesh and avatar, but closes the file so that Steam can update the game
            }
        }

        /// <summary>The bundle's name can change with a game update, so it is looked up in the game's manifest.</summary>
        static string FindBundle(string softRef)
        {
            string manifest = Path.Combine(softRef, "manifest_extended");
            if (!File.Exists(manifest))
                throw new FileNotFoundException("Valheim not found. Use Couples Emotes > Set Valheim Folder...", manifest);
            string bundle = null;
            foreach (string line in File.ReadLines(manifest))
            {
                var m = Regex.Match(line, @"^\s*bundle: (\S+)");
                if (m.Success) bundle = m.Groups[1].Value;
                else if (bundle != null && line.TrimEnd().EndsWith("path in bundle: " + PlayerPrefab)) return bundle;
            }
            throw new InvalidOperationException(PlayerPrefab + " is not in " + manifest);
        }

        /// <summary>Both characters; place them with <see cref="Place"/>.</summary>
        public static (GameObject a, GameObject b) CreatePair() =>
            (Create("A", new Color(0.35f, 0.55f, 0.9f)), Create("B", new Color(0.95f, 0.6f, 0.35f)));

        /// <summary>Pair space as in the mod: origin between the players on the ground, +Z from A to B.</summary>
        public static void Place(GameObject player, RoleFile role) =>
            player.transform.SetLocalPositionAndRotation(role.Offset, Quaternion.Euler(0f, role.yaw, 0f));

        [MenuItem("Couples Emotes/Load Characters", priority = 1)]
        public static void LoadIntoScene()
        {
            var old = GameObject.Find(PairName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old);
            var pair = new GameObject(PairName) { hideFlags = HideFlags.DontSave };
            var (a, b) = CreatePair();
            a.transform.SetParent(pair.transform, false);
            b.transform.SetParent(pair.transform, false);
            var kiss = PoseFile.Load("kiss");
            Place(a, kiss.roles["A"]);
            Place(b, kiss.roles["B"]);
            Selection.activeGameObject = pair;
            Debug.Log("Couples Emotes: characters A (blue) and B (orange) are in the scene. They are not saved with it.");
        }
    }
}
