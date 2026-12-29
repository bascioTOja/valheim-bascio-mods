using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CouplesEmotes.Animation
{
    /// <summary>Turns Poses/*.json into humanoid AnimationClips: CE_&lt;id&gt;_&lt;role&gt; (loop), ..._in and ..._out.</summary>
    static class PoseClipBuilder
    {
        [MenuItem("Couples Emotes/Build Clips", priority = 2)]
        public static void BuildAll()
        {
            var rig = ValheimRig.Create("CE_scale", Color.gray);
            int built = 0, placeholders = 0;
            try
            {
                var animator = rig.GetComponentInChildren<Animator>();
                float metresPerUnit = animator.humanScale * animator.transform.lossyScale.y;
                foreach (string id in PoseFile.AllIds())
                {
                    try
                    {
                        var file = PoseFile.Load(id);
                        // Build everything first: a mistake in the file must not leave half of the clips updated.
                        var clips = (from r in PoseFile.Roles from p in PoseFile.Phases select Build(file, r, p, metresPerUnit)).ToList();
                        foreach (var clip in clips) Save(clip, file.placeholder);
                        built += clips.Count;
                        if (file.placeholder) placeholders += clips.Count;
                    }
                    catch (Exception e) { Debug.LogError($"Couples Emotes: {id}: {e.Message}"); }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(rig); }
            AssetDatabase.SaveAssets();
            Debug.Log($"Couples Emotes: built {built} clip(s), {placeholders} of them placeholders");
        }

        static AnimationClip Build(PoseFile file, string roleName, string phaseName, float metresPerUnit)
        {
            var role = file.roles[roleName];
            var phase = role.phases[phaseName];
            string where = $"role {roleName}, phase {phaseName}";
            var keys = phase.keys.OrderBy(k => k.t).ToList();
            if (keys[0].t < 0f || keys[keys.Count - 1].t > phase.length) throw new InvalidDataException($"{where}: a key is outside 0..{phase.length}");

            var curves = new Dictionary<string, AnimationCurve>();
            void Add(string property, float time, float value)
            {
                if (!curves.TryGetValue(property, out var c)) curves[property] = c = new AnimationCurve();
                c.AddKey(time, value);
            }

            Quaternion previous = Quaternion.identity;
            void AddPose(float time, KeyFile key)
            {
                var pos = Vector(key.bodyPos ?? role.Base.bodyPos, where) / metresPerUnit;
                var rot = Quaternion.Euler(Vector(key.bodyRot ?? role.Base.bodyRot, where));
                if (Quaternion.Dot(previous, rot) < 0f) rot = new Quaternion(-rot.x, -rot.y, -rot.z, -rot.w);
                previous = rot;
                Add("RootT.x", time, pos.x); Add("RootT.y", time, pos.y); Add("RootT.z", time, pos.z);
                Add("RootQ.x", time, rot.x); Add("RootQ.y", time, rot.y); Add("RootQ.z", time, rot.z); Add("RootQ.w", time, rot.w);

                var muscles = new Dictionary<string, float>(role.Base.muscles);
                if (key.muscles != null) foreach (var m in key.muscles) muscles[m.Key] = m.Value;
                foreach (string unknown in muscles.Keys.Except(HumanTrait.MuscleName))
                    throw new InvalidDataException($"{where}: unknown muscle \"{unknown}\"");
                foreach (string name in HumanTrait.MuscleName)
                    Add(CurveName(name), time, muscles.TryGetValue(name, out float v) ? v : 0f);
            }

            foreach (var key in keys) AddPose(key.t, key);
            // The first and last pose are held to the ends; a loop returns to its first pose.
            if (keys[0].t > 0f) AddPose(0f, keys[0]);
            var last = keys[keys.Count - 1];
            if (last.t < phase.length) AddPose(phase.length, phaseName == "loop" ? keys[0] : last);
            else if (phaseName == "loop" && curves.Values.Any(c => Mathf.Abs(c[0].value - c[c.length - 1].value) > 0.001f))
                throw new InvalidDataException($"{where}: the last key differs from the first, so the loop would jump");

            var clip = new AnimationClip { name = PoseFile.ClipName(file.id, roleName, phaseName), frameRate = 30f };
            foreach (var pair in curves)
            {
                var curve = pair.Value;
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                }
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), pair.Key), curve);
            }
            // All body movement stays in the pose: the mod keeps the player's root in place.
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = phaseName == "loop";
            settings.loopBlend = false;
            settings.loopBlendOrientation = settings.loopBlendPositionY = settings.loopBlendPositionXZ = true;
            settings.keepOriginalOrientation = settings.keepOriginalPositionY = settings.keepOriginalPositionXZ = true;
            settings.heightFromFeet = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        static Vector3 Vector(float[] v, string where) =>
            v != null && v.Length == 3 ? new Vector3(v[0], v[1], v[2]) : throw new InvalidDataException($"{where}: bodyPos and bodyRot need 3 numbers");

        /// <summary>Clips call finger muscles "LeftHand.Index.1 Stretched", HumanTrait calls them "Left Index 1 Stretched".</summary>
        static string CurveName(string muscle)
        {
            foreach (string side in new[] { "Left ", "Right " })
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                    if (muscle.StartsWith(side + finger + " "))
                        return side.Trim() + "Hand." + finger + "." + muscle.Substring(side.Length + finger.Length + 1);
            return muscle;
        }

        static void Save(AnimationClip clip, bool placeholder)
        {
            Directory.CreateDirectory(CePaths.ClipFolder);
            string path = $"{CePaths.ClipFolder}/{clip.name}.anim";
            var asset = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (asset == null) { AssetDatabase.CreateAsset(clip, path); asset = clip; }
            else
            {
                EditorUtility.CopySerialized(clip, asset);
                EditorUtility.SetDirty(asset);
                UnityEngine.Object.DestroyImmediate(clip);
            }
            var labels = AssetDatabase.GetLabels(asset).Where(l => l != CePaths.PlaceholderLabel);
            AssetDatabase.SetLabels(asset, (placeholder ? labels.Append(CePaths.PlaceholderLabel) : labels).ToArray());
        }
    }
}
