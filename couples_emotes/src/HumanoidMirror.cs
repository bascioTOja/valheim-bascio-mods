using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// Mirrors a humanoid's current pose left/right through Unity's muscle space (like the Animator's "Mirror" state
    /// option, but at runtime on any state). A negative visual scale was tried first (2026-11-21): the humanoid body
    /// placement then twisted the character into a V/X shape against the partner, so it is not used.
    /// Call Apply() in LateUpdate, after the Animator has written the pose.
    /// </summary>
    internal class HumanoidMirror
    {
        private readonly HumanPoseHandler _handler;
        private HumanPose _pose;
        private static int[] _swapWith;   // muscle index -> index of the other side (or itself)
        private static bool[] _negate;    // central left/right muscles flip sign

        public HumanoidMirror(Animator animator)
        {
            _handler = new HumanPoseHandler(animator.avatar, animator.transform);
            _pose = new HumanPose();
            BuildTables();
        }

        private static void BuildTables()
        {
            if (_swapWith != null) return;
            string[] names = HumanTrait.MuscleName;
            int n = names.Length;
            _swapWith = new int[n];
            _negate = new bool[n];
            var index = new Dictionary<string, int>();
            for (int i = 0; i < n; i++) index[names[i]] = i;
            for (int i = 0; i < n; i++)
            {
                string m = names[i];
                _swapWith[i] = i;
                string other = null;
                if (m.StartsWith("Left ")) other = "Right " + m.Substring(5);
                else if (m.StartsWith("Right ")) other = "Left " + m.Substring(6);
                else if (m.StartsWith("LeftHand.")) other = "RightHand." + m.Substring(9);
                else if (m.StartsWith("RightHand.")) other = "LeftHand." + m.Substring(10);
                if (other != null && index.TryGetValue(other, out int j)) _swapWith[i] = j;
                else if (other == null && (m.Contains("Left-Right") || m.Contains("Twist")))
                    _negate[i] = true; // spine / chest / neck / head / jaw sideways and twist
            }
        }

        public void Apply()
        {
            _handler.GetHumanPose(ref _pose);
            var src = (float[])_pose.muscles.Clone();
            for (int i = 0; i < src.Length; i++)
            {
                float v = src[_swapWith[i]];
                _pose.muscles[i] = _negate[i] ? -v : v;
            }
            var p = _pose.bodyPosition;
            _pose.bodyPosition = new Vector3(-p.x, p.y, p.z);
            var r = _pose.bodyRotation;
            _pose.bodyRotation = new Quaternion(r.x, -r.y, -r.z, r.w);
            _handler.SetHumanPose(ref _pose);
        }

        public void Dispose() => _handler.Dispose();
    }
}
