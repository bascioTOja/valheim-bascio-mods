using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// What the sender does before the heart or the arrow flies (;blowkiss ;cupid): waits for the right moment of the animation and
    /// then launches the flight from the hand. The game itself shows its emote of blowing a kiss. The bow shot is played here, on
    /// every client, from the game's own clips and with a bow that is only a picture. Moving, attacking or an emote for two ends the
    /// gesture early and launches the flight at once.
    /// </summary>
    internal sealed class Gesture : MonoBehaviour
    {
        private const string BowItem = "Bow", AimClip = "Bow Aim Idle 01", ShotClip = "Bow Aim Recoil";
        // In seconds. The hand leaves the mouth 1 s into the game's emote, the string is released 0.17 s into its shot clip.
        private const float KissRelease = 1f, KissEnd = 1.8f;
        private const float RaiseTime = 0.35f, ShotAt = 0.8f, ArrowRelease = ShotAt + 0.17f, LowerAt = ShotAt + 0.45f, LowerTime = 0.35f;
        private const float InterruptedTime = 0.15f;
        private const float MovedAway = 0.3f; // m
        private const float TurnSpeed = 540f; // degrees per second

        /// <summary>The wood of the bow is redder than that of the arrow, so it needs more blue to look pink.</summary>
        private static readonly Color BowTint = new Color(2.9f, 1.7f, 3.4f), BowGlow = new Color(1.7f, 0.65f, 1.8f);

        private static readonly Dictionary<Player, Gesture> Active = new Dictionary<Player, Gesture>();
        private static AnimationClip _aim, _shot;

        private ChatEffect _effect;
        private Player _player, _target;
        private Vector3 _end, _startedAt;
        private float _age, _lowerAt = LowerAt, _lowerTime = LowerTime;
        private bool _launched, _shooting;
        private AnimationBundle.ClipPlayer _clip; // null for the kiss
        private Transform _bow;
        private readonly List<GameObject> _hidden = new List<GameObject>(); // what the player really holds

        internal static bool IsActive(Player p) => Active.ContainsKey(p);

        /// <summary>Whether the local player stands still with nothing else to do. Otherwise only the effect is shown.</summary>
        internal static bool CanStart(Player p) =>
            p.m_moveDir == Vector3.zero && p.GetVelocity().magnitude < 0.5f && p.IsOnGround() && p.CanMove() && !p.IsSwimming()
            && !p.InEmote() && !p.IsBlocking() && !p.InDodge() && !p.IsSitting() && !SessionManager.LocalInSession && IsFree(p);

        /// <summary>What every client can tell about any player.</summary>
        private static bool IsFree(Player p) =>
            !p.IsDead() && !p.InAttack() && !p.IsDrawingBow() && !p.IsAttached() && !p.IsAttachedToShip() && !p.IsStaggering()
            && string.IsNullOrEmpty(SessionManager.GetPose(p)) && !IsActive(p)
            && !(p.TryGetComponent<PoseDriver>(out var driver) && driver.ClipWeight >= 0f);

        /// <summary>False if the animation cannot be shown; then the caller launches the flight itself.</summary>
        internal static bool Begin(ChatEffect effect, Player player, Player target, Vector3 end)
        {
            if (!IsFree(player) || (effect == ChatEffect.Cupid && !FindClips(player.m_animator))) return false;
            var gesture = new GameObject("CouplesEmotes_Gesture").AddComponent<Gesture>();
            gesture._effect = effect;
            gesture._player = player;
            gesture._target = target;
            gesture._end = end;
            gesture._startedAt = player.transform.position;
            Active[player] = gesture;
            if (effect == ChatEffect.Cupid)
            {
                gesture._clip = new AnimationBundle.ClipPlayer(player.m_animator, _aim);
                gesture._bow = GameModels.CreateInHand(BowItem, player.m_visEquipment.m_leftHand, BowTint, BowGlow);
            }
            return true;
        }

        /// <summary>At once, without blending out, because something else takes over the Animator. The flight still starts.</summary>
        internal static void Stop(Player player)
        {
            if (!Active.TryGetValue(player, out var gesture)) return;
            gesture.Launch();
            gesture.CleanUp();
            Destroy(gesture.gameObject);
        }

        /// <summary>From the game's own controller, so no file of the game is part of the mod.</summary>
        private static bool FindClips(Animator animator)
        {
            if (_aim != null && _shot != null) return true;
            if (animator == null || animator.runtimeAnimatorController == null) return false;
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip.name == AimClip) _aim = clip;
                else if (clip.name == ShotClip) _shot = clip;
            }
            if (_aim != null && _shot != null) return true;
            Plugin.Log.LogWarning("The game has no bow animation, the arrow flies without it");
            return false;
        }

        // After the Animator, so that the hands are where they are drawn.
        private void LateUpdate()
        {
            if (_player == null || _player.IsDead()) { Destroy(gameObject); return; }
            _age += Time.deltaTime;
            if (_age < _lowerAt && IsInterrupted())
            {
                Launch();
                _lowerAt = _age;
                _lowerTime = InterruptedTime;
            }
            if (_age >= (_clip != null ? ArrowRelease : KissRelease)) Launch();
            if (_age >= (_clip != null ? _lowerAt + _lowerTime : Mathf.Min(KissEnd, _lowerAt))) { Destroy(gameObject); return; }
            if (_clip != null) UpdateBow();
        }

        private bool IsInterrupted() =>
            (_player.IsOwner() && _player.m_moveDir != Vector3.zero) || _player.InAttack() || _player.IsDrawingBow() || _player.IsAttached()
            || _player.IsStaggering() || Vector3.Distance(_player.transform.position, _startedAt) > MovedAway;

        private void UpdateBow()
        {
            if (!_shooting && _age >= ShotAt && _age < _lowerAt)
            {
                _shooting = true;
                _clip.Switch(_shot); // it begins in the pose of the aim
            }
            float raise = Mathf.SmoothStep(0f, 1f, _age / RaiseTime), lower = Mathf.SmoothStep(1f, 0f, (_age - _lowerAt) / _lowerTime);
            _clip.SetWeight(raise * lower);
            if (_bow == null) return;
            // The game makes a new object when something else is taken in the hand, so look every time.
            Hide(_player.m_visEquipment.m_leftItemInstance);
            Hide(_player.m_visEquipment.m_rightItemInstance);
            _bow.localScale = Vector3.one * Mathf.Max(0.001f, raise * lower);
        }

        private void Hide(GameObject item)
        {
            if (item == null || !item.activeSelf) return;
            item.SetActive(false);
            _hidden.Add(item);
        }

        /// <summary>Only the owner turns the player, the game sends it to the others. In the physics step, like the game: a rotation
        /// set later is undone by the rigidbody.</summary>
        private void FixedUpdate()
        {
            if (_launched || _player == null || _player.IsDead() || !_player.IsOwner() || _player.m_moveDir != Vector3.zero) return;
            Vector3 way = (_target != null ? _target.transform.position : _end) - _player.transform.position;
            way.y = 0f;
            if (way.sqrMagnitude < 0.01f) return;
            _player.transform.rotation = Quaternion.RotateTowards(_player.transform.rotation, Quaternion.LookRotation(way), TurnSpeed * Time.fixedDeltaTime);
        }

        private void Launch()
        {
            if (_launched) return;
            _launched = true;
            var visual = _player.m_visEquipment;
            var hand = _clip != null ? visual.m_leftHand : visual.m_rightHand;
            bool interrupted = _age < (_clip != null ? ArrowRelease : KissRelease);
            EffectFlight.Launch(_effect, _player, _target, _end, interrupted || hand == null ? (Vector3?)null : hand.position);
        }

        private void CleanUp()
        {
            if (!ReferenceEquals(_player, null) && Active.TryGetValue(_player, out var active) && ReferenceEquals(active, this)) Active.Remove(_player);
            _clip?.Dispose();
            _clip = null;
            if (_bow != null) Destroy(_bow.gameObject);
            foreach (var item in _hidden) if (item != null) item.SetActive(true);
            _hidden.Clear();
        }

        private void OnDestroy() => CleanUp();

        /// <summary>The game's clip of the shot calls the real attack. There is none here, but one that has just ended could still
        /// be remembered.</summary>
        [HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.OnAttackTrigger))]
        private static class CharacterAnimEvent_OnAttackTrigger_Patch
        {
            private static bool Prefix(CharacterAnimEvent __instance) =>
                !(__instance.m_character is Player player) || !IsActive(player) || player.InAttack();
        }
    }
}
