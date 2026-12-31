using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace CouplesEmotes
{
    /// <summary>
    /// Custom animations from the AssetBundle assets/couplesemotes, which the build embeds in the DLL. A file next to the DLL is
    /// ignored, so that one left over from an older version cannot replace them. Every AnimationClip in it is available by name; a RolePose whose ClipName matches plays that clip (looped) on the player's own
    /// Animator through a PlayableGraph, overriding the placeholder pose. No clip = the placeholder pose.
    /// Build the bundle with unity/Editor/BuildCouplesEmotesBundle.cs.
    /// </summary>
    public static class AnimationBundle
    {
        public const string BundleResource = "couplesemotes";
        private static readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();
        private static AssetBundle _bundle;

        public static int Count => _clips.Count;

        internal static void Load()
        {
            byte[] data;
            using (var stream = typeof(AnimationBundle).Assembly.GetManifestResourceStream(BundleResource))
            using (var memory = new MemoryStream())
            {
                if (stream == null) { Plugin.Log.LogWarning("No animations in the DLL - using placeholder poses"); return; }
                stream.CopyTo(memory);
                data = memory.ToArray();
            }
            _bundle = AssetBundle.LoadFromMemory(data);
            if (_bundle == null) { Plugin.Log.LogWarning("Could not load the animations (built with a different Unity version?) - using placeholder poses"); return; }
            foreach (var clip in _bundle.LoadAllAssets<AnimationClip>())
                _clips[clip.name] = clip;
            Plugin.Log.LogInfo($"Animation bundle loaded: {_clips.Count} clip(s): {string.Join(", ", _clips.Keys)}");
        }

        public static AnimationClip GetClip(string name) =>
            !string.IsNullOrEmpty(name) && _clips.TryGetValue(name, out var c) ? c : null;

        /// <summary>Plays one clip on an Animator until disposed. The AnimatorController keeps running underneath, so the
        /// weight blends between the game's own animation (0, also at the start) and the clip (1).</summary>
        public class ClipPlayer : System.IDisposable
        {
            private PlayableGraph _graph;
            private AnimationPlayableOutput _output;

            public float Weight { get; private set; }

            public ClipPlayer(Animator animator, AnimationClip clip)
            {
                _graph = PlayableGraph.Create("CouplesEmotes_" + clip.name);
                _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
                _output = AnimationPlayableOutput.Create(_graph, "CouplesEmotes", animator);
                var playable = AnimationClipPlayable.Create(_graph, clip);
                playable.SetApplyFootIK(false);
                _output.SetSourcePlayable(playable);
                SetWeight(0f);
                _graph.Play();
            }

            /// <summary>Another clip from its start, without blending: it has to begin in the same pose.</summary>
            public void Switch(AnimationClip clip)
            {
                if (!_graph.IsValid()) return;
                var old = _output.GetSourcePlayable();
                var playable = AnimationClipPlayable.Create(_graph, clip);
                playable.SetApplyFootIK(false);
                _output.SetSourcePlayable(playable);
                if (old.IsValid()) old.Destroy();
            }

            public void SetWeight(float weight)
            {
                Weight = weight;
                if (_graph.IsValid()) _output.SetWeight(weight);
            }

            public void Dispose()
            {
                if (_graph.IsValid()) _graph.Destroy();
            }
        }
    }
}
