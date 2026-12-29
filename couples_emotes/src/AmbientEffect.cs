using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>Many small sprites appearing around a player for a while (;petals ;fireflies). They stay where they appeared when
    /// the player walks on.</summary>
    internal abstract class AmbientEffect : MonoBehaviour
    {
        protected sealed class Particle
        {
            public SpriteRenderer R;
            public Vector3 Position, Velocity, Spin;
            public float Age, Life, Size, Phase, Floor;
            public Color Color = Color.white;
        }

        private static readonly List<AmbientEffect> Active = new List<AmbientEffect>();

        private readonly List<Particle> _particles = new List<Particle>();
        private Player _player;
        private float _until, _due;

        protected abstract float SpawnInterval { get; }
        /// <summary>About how long a particle lives: new ones stop this much before the end.</summary>
        protected abstract float LifeSeconds { get; }
        protected abstract Particle Create(Vector3 feet);
        /// <summary>Moves the particle and sets its colour, size and rotation.</summary>
        protected abstract void Animate(Particle p, float dt, Quaternion camera);

        /// <summary>Starts the effect, or extends the one this player already has.</summary>
        internal static void Play<T>(Player player, float seconds) where T : AmbientEffect
        {
            AmbientEffect fx = null;
            foreach (var other in Active)
                if (other is T && other._player == player) fx = other;
            if (fx == null)
            {
                fx = new GameObject("CouplesEmotes_" + typeof(T).Name).AddComponent<T>();
                fx._player = player;
                Active.Add(fx);
            }
            fx._until = Mathf.Max(fx._until, Time.time + Mathf.Max(1f, seconds - fx.LifeSeconds));
        }

        private void OnDestroy() => Active.Remove(this);

        private void Update()
        {
            float dt = Time.deltaTime;
            bool emitting = _player != null && !_player.IsDead() && Time.time < _until;
            if (emitting)
            {
                _due = Mathf.Min(_due + dt / SpawnInterval, 3f); // no flood after a long frame
                for (; _due >= 1f; _due -= 1f) _particles.Add(Create(_player.transform.position));
            }

            var cam = Camera.main;
            Quaternion facing = cam != null ? cam.transform.rotation : Quaternion.identity;
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    Destroy(p.R.gameObject);
                    _particles.RemoveAt(i);
                    continue;
                }
                Animate(p, dt, facing);
                p.R.transform.position = p.Position;
            }
            if (emitting || _particles.Count > 0) return;
            Active.Remove(this); // at once, so that Play does not extend an effect that is about to go
            Destroy(gameObject);
        }

        /// <summary>A new particle at a random place in a ring around the player.</summary>
        protected Particle NewParticle(string name, Sprite sprite, Vector3 feet, float minRadius, float maxRadius, float height)
        {
            float angle = Random.value * Mathf.PI * 2f, radius = Mathf.Lerp(minRadius, maxRadius, Mathf.Sqrt(Random.value));
            Vector3 position = feet + new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
            return new Particle { R = EffectSprites.Create(name, transform, position, sprite), Position = position, Phase = Random.value * 6.28f };
        }
    }

    /// <summary>Rose petals that sway down, lie on the ground for a moment and fade.</summary>
    internal sealed class PetalsEffect : AmbientEffect
    {
        private const float RestSeconds = 0.8f;
        protected override float SpawnInterval => 0.06f;
        protected override float LifeSeconds => 3.5f;

        protected override Particle Create(Vector3 feet)
        {
            var p = NewParticle("Petal", EffectSprites.Petal, feet, 0f, 1.5f, Random.Range(2.7f, 3.3f));
            SessionManager.GroundHeight(new Vector3(p.Position.x, feet.y, p.Position.z), out float ground);
            p.Floor = ground + 0.03f;
            p.Velocity = new Vector3(Random.Range(-0.12f, 0.12f), -Random.Range(0.7f, 0.95f), Random.Range(-0.12f, 0.12f));
            p.Spin = new Vector3(Random.Range(60f, 160f), Random.Range(-90f, 90f), Random.Range(40f, 120f));
            p.Life = (p.Position.y - p.Floor) / -p.Velocity.y + RestSeconds;
            p.Size = Random.Range(0.14f, 0.21f);
            p.Color = Color.Lerp(Color.white, new Color(1f, 0.75f, 0.8f), Random.value);
            return p;
        }

        protected override void Animate(Particle p, float dt, Quaternion camera)
        {
            if (p.Position.y > p.Floor)
            {
                float sway = p.Phase + p.Age * 2.2f;
                p.Position += (p.Velocity + new Vector3(Mathf.Sin(sway), 0f, Mathf.Cos(sway * 0.8f)) * 0.35f) * dt;
                p.Position.y = Mathf.Max(p.Position.y, p.Floor);
                p.R.transform.rotation = Quaternion.Euler(p.Spin * (p.Age + p.Phase));
            }
            else p.R.transform.rotation = Quaternion.Euler(90f, p.Spin.y * p.Phase, 0f);
            p.R.transform.localScale = Vector3.one * (p.Size * Mathf.Clamp01(p.Age / 0.3f));
            var c = p.Color; c.a = Mathf.Clamp01((p.Life - p.Age) / RestSeconds); p.R.color = c;
        }
    }

    /// <summary>Fireflies that wander slowly upwards and pulse. The sprites are not lit, so they glow at night.</summary>
    internal sealed class FirefliesEffect : AmbientEffect
    {
        protected override float SpawnInterval => 0.18f;
        protected override float LifeSeconds => 4.5f;

        protected override Particle Create(Vector3 feet)
        {
            var p = NewParticle("Firefly", EffectSprites.Glow, feet, 0.7f, 2.6f, Random.Range(0.2f, 1.4f));
            p.Velocity = Vector3.up * Random.Range(0.12f, 0.3f);
            p.Life = Random.Range(3.5f, 5f);
            p.Size = Random.Range(0.14f, 0.24f);
            p.Color = Color.Lerp(new Color(1f, 0.9f, 0.35f), new Color(0.7f, 1f, 0.3f), Random.value);
            return p;
        }

        protected override void Animate(Particle p, float dt, Quaternion camera)
        {
            float t = p.Phase + p.Age;
            p.Position += (p.Velocity + new Vector3(Mathf.Sin(t * 1.3f), 0.35f * Mathf.Sin(t * 2.1f), Mathf.Cos(t * 1.1f)) * 0.3f) * dt;
            p.R.transform.rotation = camera;
            p.R.transform.localScale = Vector3.one * p.Size;
            float pulse = 0.3f + 0.7f * (0.5f + 0.5f * Mathf.Sin(t * 3.5f));
            var c = p.Color; c.a = pulse * Mathf.Clamp01(p.Age / 0.6f) * Mathf.Clamp01((p.Life - p.Age) / 0.8f); p.R.color = c;
        }
    }
}
