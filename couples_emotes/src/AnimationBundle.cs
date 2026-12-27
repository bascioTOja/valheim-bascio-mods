using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace CouplesEmotes
{
    /// <summary>
    /// Optional custom animations. If an AssetBundle named "couplesemotes" sits next to the DLL, every AnimationClip
    /// in it is available by name; a RolePose whose ClipName matches plays that clip (looped) on the player's own
    /// Animator through a PlayableGraph, overriding the placeholder pose. No bundle = placeholders only.
    /// Build the bundle with _local/unity/.../Assets/CouplesEmotes/Editor/BuildCouplesEmotesBundle.cs.
    /// </summary>
    public static class AnimationBundle
    {
        public const string BundleFile = "couplesemotes";
        private static readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();
        private static AssetBundle _bundle;

        public static int Count => _clips.Count;

        internal static void TryLoad(string pluginDir)
        {
            string path = Path.Combine(pluginDir ?? "", BundleFile);
            if (!File.Exists(path))
            {
                Plugin.Log.LogInfo($"No animation bundle at {path} - using placeholder poses");
                return;
            }
            _bundle = AssetBundle.LoadFromFile(path);
            if (_bundle == null) { Plugin.Log.LogWarning($"Could not load AssetBundle {path} (built with a different Unity version?)"); return; }
            foreach (var clip in _bundle.LoadAllAssets<AnimationClip>())
                _clips[clip.name] = clip;
            Plugin.Log.LogInfo($"Animation bundle loaded: {_clips.Count} clip(s): {string.Join(", ", _clips.Keys)}");
        }

        public static AnimationClip GetClip(string name) =>
            !string.IsNullOrEmpty(name) && _clips.TryGetValue(name, out var c) ? c : null;

        /// <summary>Plays one clip on an Animator until disposed, then hands control back to the AnimatorController.</summary>
        public class ClipPlayer : System.IDisposable
        {
            private PlayableGraph _graph;

            public ClipPlayer(Animator animator, AnimationClip clip)
            {
                _graph = PlayableGraph.Create("CouplesEmotes_" + clip.name);
                _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
                var output = AnimationPlayableOutput.Create(_graph, "CouplesEmotes", animator);
                var playable = AnimationClipPlayable.Create(_graph, clip);
                playable.SetApplyFootIK(false);
                output.SetSourcePlayable(playable);
                _graph.Play();
            }

            public void Dispose()
            {
                if (_graph.IsValid()) _graph.Destroy();
            }
        }
    }
}
