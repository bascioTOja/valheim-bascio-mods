using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// The heart, arrow or flower that flies from one player to another (;blowkiss ;cupid ;flower) and what happens on arrival. It
    /// follows a moving target. Without a target, or when the target is lost on the way, it fades out without a burst.
    /// </summary>
    internal sealed class EffectFlight : MonoBehaviour
    {
        private const string ArrowItem = "ArrowWood", FlowerItem = "Dandelion";
        private const float FadeSeconds = 0.4f, FlowerSeconds = 5f;
        private const float MaxStep = 10f;   // a target that moves further in one frame has teleported
        private const int MaxActive = 40;
        /// <summary>Above 1, because it is multiplied with the dark wood texture.</summary>
        private static readonly Color Pink = new Color(2.6f, 0.9f, 1.7f);
        private static readonly Color PinkGlow = new Color(1.6f, 0.35f, 0.9f), FlowerGlow = new Color(0.9f, 0.9f, 0.9f);
        /// <summary>Above the head. Higher than the name and the health bar of the player, which would cover the flower.</summary>
        internal const float FlowerHeight = 0.95f;

        private static int _active;
        private static readonly Dictionary<Player, EffectFlight> Flowers = new Dictionary<Player, EffectFlight>();

        private ChatEffect _effect;
        private Player _sender, _target;
        private Vector3 _start, _end;
        private float _duration, _arc, _age, _size = 1f;
        private float _arrivedAt = -1f, _fadeAt = -1f;
        private Transform _visual;
        private Vector3 _shape = Vector3.one;
        private SpriteRenderer _sprite; // null for a game model

        internal static void Launch(ChatEffect effect, Player sender, Player target, Vector3 end)
        {
            if (_active >= MaxActive) return;
            var fx = new GameObject("CouplesEmotes_Flight").AddComponent<EffectFlight>();
            try { fx.Begin(effect, sender, target, end); }
            catch { Destroy(fx.gameObject); throw; } // nothing half-made stays in the world; the caller logs it
        }

        private void Awake() => _active++;

        private void OnDestroy()
        {
            _active--;
            // The player may already be destroyed, but it is still the key.
            if (!ReferenceEquals(_target, null) && Flowers.TryGetValue(_target, out var fx) && ReferenceEquals(fx, this)) Flowers.Remove(_target);
        }

        private void Begin(ChatEffect effect, Player sender, Player target, Vector3 end)
        {
            _effect = effect;
            _sender = sender;
            _target = target;
            _end = target != null ? Goal(target) : end;
            Vector3 from = effect == ChatEffect.BlowKiss ? ChatEffects.Head(sender) : ChatEffects.Body(sender);
            _start = from + Vector3.ClampMagnitude(_end - from, 0.4f);

            float distance = Vector3.Distance(_start, _end);
            switch (effect)
            {
                case ChatEffect.Cupid:
                    _duration = Mathf.Max(0.3f, distance / 20f);
                    _arc = distance * 0.02f;
                    _visual = GameModels.Create(ArrowItem, 1.1f, Vector3.forward, Vector3.back, Pink, PinkGlow, transform);
                    _shape = new Vector3(2.2f, 2.2f, 1f); // the real shaft is too thin to be seen in flight
                    break;
                case ChatEffect.Flower:
                    _duration = Mathf.Max(0.8f, distance / 6f);
                    _arc = distance * 0.1f;
                    _visual = GameModels.Create(FlowerItem, 0.9f, Vector3.forward, Vector3.up, Color.white, FlowerGlow, transform);
                    break;
                default:
                    _duration = Mathf.Max(0.6f, distance / 7f);
                    _arc = distance * 0.08f;
                    break;
            }
            transform.position = _start;
            if (_visual == null)
            {
                _sprite = EffectSprites.Create("Heart", transform, _start, EffectSprites.Heart);
                _visual = _sprite.transform;
                _size = 0.35f;
                _shape = Vector3.one;
            }
            Place(_start);
            if (effect == ChatEffect.Cupid) HeartsEffect.Trail(transform);
        }

        private Vector3 Goal(Player p)
        {
            switch (_effect)
            {
                case ChatEffect.Cupid: return ChatEffects.Body(p);
                case ChatEffect.Flower: return ChatEffects.Head(p) + Vector3.up * FlowerHeight;
                default: return AboveHead(p);
            }
        }

        private static Vector3 AboveHead(Player p) => ChatEffects.Head(p) + Vector3.up * 0.35f;

        private void Update()
        {
            _age += Time.deltaTime;
            FollowTarget();

            float k = Mathf.Clamp01(_age / _duration);
            if (_arrivedAt < 0f && k >= 1f && _fadeAt < 0f && _target != null)
            {
                Arrive();
                if (_arrivedAt < 0f) { Destroy(gameObject); return; } // it burst
            }
            if (_arrivedAt >= 0f && _age - _arrivedAt >= FlowerSeconds) Fade();
            if (_target == null && _age >= _duration - FadeSeconds) Fade();
            if (_fadeAt >= 0f && _age - _fadeAt >= FadeSeconds) { Destroy(gameObject); return; }
            Place(_arrivedAt < 0f ? Path(k) : _end + Vector3.up * (0.06f * Mathf.Sin((_age - _arrivedAt) * 2.5f)));
        }

        private void FollowTarget()
        {
            if (_fadeAt >= 0f || ReferenceEquals(_target, null)) return;
            if (_target != null && !_target.IsDead())
            {
                Vector3 goal = Goal(_target);
                if (Vector3.Distance(goal, _end) <= MaxStep) { _end = goal; return; }
            }
            Fade(); // logged out, dead or teleported
        }

        private void Fade()
        {
            if (_fadeAt < 0f) _fadeAt = _age;
        }

        private void Arrive()
        {
            switch (_effect)
            {
                case ChatEffect.Flower:
                    // One flower per head: a new one replaces the old one.
                    if (Flowers.TryGetValue(_target, out var old) && old != null) old.Fade();
                    Flowers[_target] = this;
                    _arrivedAt = _age;
                    return;
                case ChatEffect.Cupid:
                    HeartsEffect.Burst(AboveHead(_target), 12);
                    if (_sender != null) HeartsEffect.Burst(AboveHead(_sender), 12);
                    break;
                default:
                    HeartsEffect.Burst(_end, 14);
                    break;
            }
        }

        private Vector3 Path(float k) => Vector3.LerpUnclamped(_start, _end, k) + Vector3.up * (_arc * 4f * k * (1f - k));

        private void Place(Vector3 position)
        {
            transform.position = position;
            float fade = _fadeAt < 0f ? 1f : Mathf.Clamp01(1f - (_age - _fadeAt) / FadeSeconds);
            float grow = Mathf.Clamp01(_age / 0.15f);
            _visual.localScale = _shape * (_size * grow * fade);

            if (_sprite != null)
            {
                _visual.localScale *= 1f + 0.12f * Mathf.Sin(_age * 9f);
                var c = _sprite.color; c.a = fade; _sprite.color = c;
                var cam = Camera.main;
                if (cam != null) _visual.rotation = cam.transform.rotation;
            }
            else if (_effect == ChatEffect.Flower)
            {
                transform.rotation = Quaternion.Euler(0f, _age * (_arrivedAt < 0f ? 300f : 60f), 0f) * Quaternion.Euler(30f, 0f, 0f); // leaning, so that the blossoms are seen from the side
            }
            else
            {
                float k = Mathf.Clamp01(_age / _duration);
                Vector3 way = Path(k + 0.02f) - Path(k);
                if (way.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(way);
            }
        }
    }
}
