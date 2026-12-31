using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// Added to every Player on every client. Reads the player's PoseKey ZDO string and applies what the vanilla
    /// sync cannot carry: the procedural overlay (roll on side, hug arms, kiss lean), a custom AnimationClip from
    /// the bundle if present, the label above the initiator's head and the hearts effect.
    /// </summary>
    public class PoseDriver : MonoBehaviour
    {
        private Player _player;
        private string _lastPose = "";
        private CoupleEmoteDef _def;
        private RolePose _pose;
        private bool _isA;
        private float _since;
        private Transform _visual;
        private Quaternion _visualRot0;
        private Vector3 _visualPos0;
        private bool _visualTouched;
        private HumanoidMirror _mirror;
        private Transform _mirrorProbe;
        private Quaternion _mirrorWritten;
        private HeartsEffect _hearts;
        private long _partnerId;
        private Collider _ignoredA, _ignoredB;
        private AnimationBundle.ClipPlayer _clip;
        // The clip of the emote that has just ended, fading back to the game's own animation.
        private const float FadeOutTime = 0.5f;
        private AnimationBundle.ClipPlayer _fading;
        private float _fadeFrom, _fadeStart;
        private bool _clipStands; // the feet of the current (or fading) clip stand on the ground

        /// <summary>How far the custom animation is blended in; -1 = none is playing.</summary>
        internal float ClipWeight => (_clip ?? _fading)?.Weight ?? -1f;

        private Transform _lUpper, _lFore, _lHand, _rUpper, _rFore, _rHand, _spine, _chest, _head;
        private bool _bonesSearched;
        // Last rotation we wrote per bone. If the animator did not evaluate since (AnimatePhysics frames without a
        // physics step), the bone still holds our value and we must not add the offset a second time.
        private readonly System.Collections.Generic.Dictionary<Transform, Quaternion> _written =
            new System.Collections.Generic.Dictionary<Transform, Quaternion>();

        private bool Fresh(Transform b)
        {
            if (b == null) return false;
            return !_written.TryGetValue(b, out var q) || Quaternion.Angle(q, b.rotation) > 0.01f;
        }

        private void Mark(params Transform[] bones)
        {
            foreach (var b in bones) if (b != null) _written[b] = b.rotation;
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Awake))]
        private static class Player_Awake_Patch
        {
            private static void Postfix(Player __instance)
            {
                if (__instance.GetComponent<PoseDriver>() == null) __instance.gameObject.AddComponent<PoseDriver>();
            }
        }

        /// <summary>The game turns the head and chest towards where the camera looks, also on top of a custom animation. Let that
        /// fade out while the animation blends in, so that the heads stay as they were made.</summary>
        [HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.UpdateLookat))]
        private static class CharacterAnimEvent_UpdateLookat_Patch
        {
            private static void Postfix(CharacterAnimEvent __instance)
            {
                if (!(__instance.m_character is Player player) || !player.TryGetComponent<PoseDriver>(out var driver)) return;
                float w = driver.ClipWeight;
                if (w <= 0f) return;
                __instance.m_animator.SetLookAtWeight(__instance.m_lookAtWeight * (1f - w), player.IsAttached() ? 0f : __instance.m_bodyLookWeight,
                    __instance.m_headLookWeight, __instance.m_eyeLookWeight, __instance.m_lookClamp);
            }
        }

        /// <summary>The game also puts the soles of the feet flat on the ground. That helps a standing pose on uneven ground, but it
        /// twists the feet and shins of somebody who lies or sits, so there it fades out with the animation.</summary>
        [HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.UpdateFootIK))]
        private static class CharacterAnimEvent_UpdateFootIK_Patch
        {
            private static void Postfix(CharacterAnimEvent __instance)
            {
                if (!(__instance.m_character is Player player) || !player.TryGetComponent<PoseDriver>(out var driver)) return;
                float w = driver.ClipWeight;
                if (w <= 0f || driver._clipStands) return;
                var animator = __instance.m_animator;
                foreach (var foot in __instance.m_feets)
                {
                    animator.SetIKPositionWeight(foot.m_ikHandle, animator.GetIKPositionWeight(foot.m_ikHandle) * (1f - w));
                    animator.SetIKRotationWeight(foot.m_ikHandle, animator.GetIKRotationWeight(foot.m_ikHandle) * (1f - w));
                }
            }
        }

        private void Awake()
        {
            _player = GetComponent<Player>();
        }

        private void LateUpdate()
        {
            if (_player == null) return;
            string pose = SessionManager.GetPose(_player);
            if (pose != _lastPose)
            {
                _lastPose = pose;
                OnPoseChanged(pose);
            }
            UpdateFadeOut();
            if (_def == null) return;
            UpdatePartnerCollision();
            float t = Time.time - _since;
            float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.05f, Plugin.AlignTime.Value)));
            if (_clip != null) _clip.SetWeight(w); // a custom animation drives the whole body itself
            else
            {
                if (_mirror != null && _mirrorProbe != null && Quaternion.Angle(_mirrorProbe.rotation, _mirrorWritten) > 0.01f)
                {
                    _mirror.Apply();
                    _mirrorWritten = _mirrorProbe.rotation;
                }
                ApplyOverlay(w);
            }
        }

        private void UpdateFadeOut()
        {
            if (_fading == null) return;
            float t = (Time.time - _fadeStart) / FadeOutTime;
            if (t >= 1f) StopFadeOut();
            else _fading.SetWeight(_fadeFrom * (1f - Mathf.SmoothStep(0f, 1f, t)));
        }

        private void StopFadeOut()
        {
            _fading?.Dispose();
            _fading = null;
        }

        private void OnPoseChanged(string pose)
        {
            Stop();
            if (string.IsNullOrEmpty(pose)) return;
            var parts = pose.Split('|');
            if (parts.Length < 4) return;
            _def = EmoteRegistry.Get(parts[0]);
            if (_def == null) return;
            _isA = parts[1] == "A";
            long.TryParse(parts[2], out _partnerId);
            _pose = EmoteRegistry.ResolvePose(_def, _isA);
            _since = Time.time;
            _visual = _player.m_visual != null ? _player.m_visual.transform : null;
            if (_visual != null) { _visualRot0 = _visual.localRotation; _visualPos0 = _visual.localPosition; }
            if (_pose.MirrorVisual && _player.m_animator != null && _player.m_animator.isHuman)
            {
                _mirror = new HumanoidMirror(_player.m_animator);
                _mirrorProbe = _player.m_animator.GetBoneTransform(HumanBodyBones.Hips);
            }

            var clip = AnimationBundle.GetClip(_pose.ClipName);
            if (clip != null && _player.m_animator != null)
            {
                StopFadeOut(); // one clip at a time on an Animator
                Gesture.Stop(_player);
                _clip = new AnimationBundle.ClipPlayer(_player.m_animator, clip);
                _clipStands = _pose.Mode == BodyMode.Stand;
            }

            if (_isA && Plugin.ShowLabelAboveHead.Value && Chat.instance != null)
                Chat.instance.SetNpcText(_player.gameObject, Vector3.up * 2.1f, 20f, 3.5f, "", _def.DisplayName, false);

            if (_isA && _def.Effect == EmoteEffect.Hearts)
            {
                var go = new GameObject("CouplesEmotes_Hearts");
                _hearts = go.AddComponent<HeartsEffect>();
                _hearts.Follow = _player.transform;
                _hearts.LocalOffset = new Vector3(0f, 1.95f, _def.StandDistance * 0.5f);
            }
            Plugin.Debug($"{_player.GetPlayerName()} pose -> {pose} (clip {(clip != null ? clip.name : "none")})");
        }

        /// <summary>
        /// The two participants must not push each other apart (hug/kiss/lying on each other). Every client with the mod
        /// ignores collision between the two players' capsules for as long as this player is posed, then restores it.
        /// Each client only simulates its own player's rigidbody, so doing it everywhere keeps all views consistent.
        /// </summary>
        private void UpdatePartnerCollision()
        {
            if (_ignoredA != null || _partnerId == 0 || _player.m_collider == null) return;
            foreach (var other in Player.GetAllPlayers())
            {
                if (other == null || other == _player || other.GetPlayerID() != _partnerId || other.m_collider == null) continue;
                var key = PairKey(_player.m_collider, other.m_collider);
                _pairCount.TryGetValue(key, out int n);
                _pairCount[key] = n + 1;
                if (n == 0) Physics.IgnoreCollision(_player.m_collider, other.m_collider, true);
                _ignoredA = _player.m_collider;
                _ignoredB = other.m_collider;
                Plugin.Debug($"ignoring collision {_player.GetPlayerName()} <-> {other.GetPlayerName()}");
                break;
            }
        }

        private static readonly System.Collections.Generic.Dictionary<long, int> _pairCount =
            new System.Collections.Generic.Dictionary<long, int>();

        private static long PairKey(Collider a, Collider b)
        {
            long x = a.GetInstanceID(), y = b.GetInstanceID();
            if (x > y) { var t = x; x = y; y = t; }
            return (x << 32) ^ (y & 0xffffffffL);
        }

        private void RestoreCollision()
        {
            if (_ignoredA != null && _ignoredB != null)
            {
                // Both participants' drivers hold a reference; collision comes back when the last one lets go.
                var key = PairKey(_ignoredA, _ignoredB);
                _pairCount.TryGetValue(key, out int n);
                if (n <= 1) { _pairCount.Remove(key); Physics.IgnoreCollision(_ignoredA, _ignoredB, false); }
                else _pairCount[key] = n - 1;
            }
            _ignoredA = _ignoredB = null;
        }

        private float _clearLyingAt = -1f;
        private static readonly int LyingDown = Animator.StringToHash("lying_down");
        private static int _hasLyingDown = -1;

        /// <summary>Safety net on every client: if a pose ended and this player's animator still says lying_down while
        /// not attached, clear it so the "Standing Up" state can finish (otherwise the character freezes).</summary>
        private void Update()
        {
            if (_clearLyingAt < 0f || Time.time < _clearLyingAt) return;
            _clearLyingAt = -1f;
            var a = _player != null ? _player.m_animator : null;
            if (a == null || _player.IsAttached() || !string.IsNullOrEmpty(SessionManager.GetPose(_player))) return;
            if (_hasLyingDown < 0)
            {
                _hasLyingDown = 0;
                foreach (var prm in a.parameters) if (prm.nameHash == LyingDown) _hasLyingDown = 1;
            }
            if (_hasLyingDown == 1 && a.GetBool(LyingDown))
            {
                a.SetBool(LyingDown, false);
                Plugin.Log.LogInfo($"cleared stuck lying_down on {_player.GetPlayerName()}");
            }
        }

        private void Stop()
        {
            if (_pose != null && _pose.Mode == BodyMode.Attach) _clearLyingAt = Time.time + 1.5f;
            RestoreCollision();
            _partnerId = 0;
            if (_clip != null)
            {
                StopFadeOut();
                _fading = _clip;
                _fadeFrom = _clip.Weight;
                _fadeStart = Time.time;
                _clip = null;
            }
            if (_hearts != null) { _hearts.StopEmitting(); _hearts = null; }
            if (_mirror != null) { _mirror.Dispose(); _mirror = null; }
            if (_visualTouched && _visual != null)
            {
                _visual.localRotation = _visualRot0;
                _visual.localPosition = _visualPos0;
            }
            _visualTouched = false;
            _written.Clear();
            _def = null;
            _pose = null;
        }

        private void OnDestroy()
        {
            Stop();
            StopFadeOut();
        }

        // ------------------------------------------------------------------ procedural overlay

        private void FindBones()
        {
            if (_bonesSearched || _visual == null) return;
            _bonesSearched = true;
            var anim = _player.m_animator;
            if (anim != null && anim.isHuman)
            {
                _lUpper = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                _lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
                _rUpper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
                _rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                _rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
                _spine = anim.GetBoneTransform(HumanBodyBones.Spine);
                _chest = anim.GetBoneTransform(HumanBodyBones.Chest);
                _head = anim.GetBoneTransform(HumanBodyBones.Head);
            }
            // Generic rig fallback: Valheim's player skeleton uses Mixamo-style names.
            if (_lUpper == null) _lUpper = Find("LeftArm");
            if (_lFore == null) _lFore = Find("LeftForeArm");
            if (_lHand == null) _lHand = Find("LeftHand");
            if (_rUpper == null) _rUpper = Find("RightArm");
            if (_rFore == null) _rFore = Find("RightForeArm");
            if (_rHand == null) _rHand = Find("RightHand");
            if (_spine == null) _spine = Find("Spine1");
            if (_chest == null) _chest = Find("Spine2");
            if (_head == null) _head = Find("Head");
            Plugin.Debug($"bones: human={anim?.isHuman} LArm={_lUpper?.name} LFore={_lFore?.name} RArm={_rUpper?.name} Spine={_spine?.name} Chest={_chest?.name} Head={_head?.name}");
        }

        private Transform Find(string name)
        {
            foreach (var t in _visual.GetComponentsInChildren<Transform>(true))
                if (t.name == name || t.name.EndsWith(":" + name)) return t;
            return null;
        }

        /// <summary>Rotate a bone so that its direction toward its child points along 'dir' (world space), blended by w.</summary>
        private void Aim(Transform bone, Transform child, Vector3 dir, float w)
        {
            if (bone == null || child == null || w <= 0f || !Fresh(bone)) return;
            Vector3 cur = child.position - bone.position;
            if (cur.sqrMagnitude < 1e-6f) return;
            Quaternion delta = Quaternion.FromToRotation(cur, dir);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, delta, w) * bone.rotation;
            Mark(bone);
        }

        private void ApplyOverlay(float w)
        {
            var tr = _player.transform;
            switch (_pose.Procedural)
            {
                case ProceduralPose.HugArms:
                {
                    FindBones();
                    float a = w * _pose.ProceduralAmount;
                    Vector3 f = tr.forward, r = tr.right, u = Vector3.up;
                    Aim(_lUpper, _lFore, (f * 0.85f - r * 0.35f - u * 0.25f).normalized, a);
                    Aim(_rUpper, _rFore, (f * 0.85f + r * 0.35f - u * 0.25f).normalized, a);
                    Aim(_lFore, _lHand, (f * 0.35f + r * 0.9f - u * 0.05f).normalized, a);
                    Aim(_rFore, _rHand, (f * 0.35f - r * 0.9f - u * 0.05f).normalized, a);
                    break;
                }

                case ProceduralPose.HandsForward:
                {
                    FindBones();
                    float a = w * _pose.ProceduralAmount;
                    Vector3 f = tr.forward, r = tr.right, u = Vector3.up;
                    // Upper arms forward-down, forearms further down: hands rest in front of the hips (partner's chest).
                    Aim(_lUpper, _lFore, (f * 0.55f - r * 0.15f - u * 0.8f).normalized, a);
                    Aim(_rUpper, _rFore, (f * 0.55f + r * 0.15f - u * 0.8f).normalized, a);
                    Aim(_lFore, _lHand, (f * 0.75f + r * 0.05f - u * 0.65f).normalized, a);
                    Aim(_rFore, _rHand, (f * 0.75f - r * 0.05f - u * 0.65f).normalized, a);
                    break;
                }

                case ProceduralPose.KissLean:
                {
                    FindBones();
                    float a = w * _pose.ProceduralAmount;
                    Vector3 r = tr.right;
                    // Lean the parent first; children are read after so the order matters for Fresh().
                    if (Fresh(_spine)) { _spine.rotation = Quaternion.AngleAxis(8f * a, r) * _spine.rotation; Mark(_spine); }
                    if (Fresh(_chest)) { _chest.rotation = Quaternion.AngleAxis(6f * a, r) * _chest.rotation; Mark(_chest); }
                    if (Fresh(_head)) { _head.rotation = Quaternion.AngleAxis(12f * a, r) * _head.rotation; Mark(_head); }
                    // Hands lightly on the partner's arms.
                    Vector3 f = tr.forward, u = Vector3.up;
                    Aim(_lUpper, _lFore, (f * 0.6f - r * 0.25f - u * 0.75f).normalized, a * 0.8f);
                    Aim(_rUpper, _rFore, (f * 0.6f + r * 0.25f - u * 0.75f).normalized, a * 0.8f);
                    break;
                }
            }
        }
    }
}
