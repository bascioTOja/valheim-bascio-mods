using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// The heart or arrow that flies from one player to another (;blowkiss ;cupid) and what happens on arrival. It
    /// follows a moving target. Without a target, or when the target is lost on the way, it fades out without a burst.
    /// </summary>
    internal sealed class EffectFlight : MonoBehaviour
    {
        private const string ArrowItem = "ArrowWood";
        private const float FadeSeconds = 0.4f;
        private const float MaxStep = 10f;   // a target that moves further in one frame has teleported
        private const int MaxActive = 40;
        /// <summary>Above 1, because it is multiplied with the dark wood texture.</summary>
        private static readonly Color Pink = new Color(2.6f, 0.9f, 1.7f);
        private static readonly Color PinkGlow = new Color(1.6f, 0.35f, 0.9f);

        private static int _active;

        private ChatEffect _effect;
        private Player _sender, _target;
        private Vector3 _start, _end;
        private float _duration, _arc, _age, _size = 1f;
        private float _fadeAt = -1f;
        private Transform _visual;
        private Vector3 _shape = Vector3.one;
        private SpriteRenderer _sprite; // null for a game model

        /// <summary><paramref name="hand"/>: where it starts after a gesture, otherwise at the head or chest.</summary>
        internal static void Launch(ChatEffect effect, Player sender, Player target, Vector3 end, Vector3? hand = null)
        {
            if (_active >= MaxActive) return;
            var fx = new GameObject("CouplesEmotes_Flight").AddComponent<EffectFlight>();
            try { fx.Begin(effect, sender, target, end, hand); }
            catch { Destroy(fx.gameObject); throw; } // nothing half-made stays in the world; the caller logs it
        }

        internal Vector3 StartPoint => _start;

        private void Awake() => _active++;

        private void OnDestroy() => _active--;

        private void Begin(ChatEffect effect, Player sender, Player target, Vector3 end, Vector3? hand)
        {
            _effect = effect;
            _sender = sender;
            _target = target;
            _end = target != null ? Goal(target) : end;
            Vector3 from = hand ?? (effect == ChatEffect.BlowKiss ? ChatEffects.Head(sender) : ChatEffects.Body(sender));
            _start = from + Vector3.ClampMagnitude(_end - from, hand != null && effect == ChatEffect.BlowKiss ? 0.1f : 0.4f);

            float distance = Vector3.Distance(_start, _end);
            switch (effect)
            {
                case ChatEffect.Cupid:
                    _duration = Mathf.Max(0.3f, distance / 20f);
                    _arc = distance * 0.02f;
                    _visual = GameModels.Create(ArrowItem, 1.1f, Vector3.forward, Vector3.back, Pink, PinkGlow, transform);
                    _shape = new Vector3(2.2f, 2.2f, 1f); // the real shaft is too thin to be seen in flight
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

        private Vector3 Goal(Player p) => _effect == ChatEffect.Cupid ? ChatEffects.Body(p) : AboveHead(p);

        private static Vector3 AboveHead(Player p) => ChatEffects.Head(p) + Vector3.up * 0.35f;

        private void Update()
        {
            _age += Time.deltaTime;
            FollowTarget();

            float k = Mathf.Clamp01(_age / _duration);
            if (k >= 1f && _fadeAt < 0f && _target != null)
            {
                Arrive();
                Destroy(gameObject);
                return;
            }
            if (_target == null && _age >= _duration - FadeSeconds) Fade();
            if (_fadeAt >= 0f && _age - _fadeAt >= FadeSeconds) { Destroy(gameObject); return; }
            Place(Path(k));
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
            if (_effect != ChatEffect.Cupid) { HeartsEffect.Burst(_end, 14); return; }
            HeartsEffect.Burst(AboveHead(_target), 12);
            if (_sender != null) HeartsEffect.Burst(AboveHead(_sender), 12);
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
            else
            {
                float k = Mathf.Clamp01(_age / _duration);
                Vector3 way = Path(k + 0.02f) - Path(k);
                if (way.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(way);
            }
        }
    }
}
