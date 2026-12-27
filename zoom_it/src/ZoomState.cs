using System;

namespace ZoomIt
{
    /// <summary>The zoom level and its easing. No Unity or game types, so it can be tested offline.</summary>
    public class ZoomState
    {
        private const double SnapDistance = 0.001; // in ln(power), i.e. 0.1 %

        private double _target = 1;

        /// <summary>The zoom key is held and the zoom has not been interrupted.</summary>
        public bool Held { get; private set; }

        /// <summary>Current (eased) zoom level: 1 = normal view, above 1 = magnified, below 1 = camera pulled back.</summary>
        public double Power { get; private set; } = 1;

        public bool Zoomed => Power != 1;

        /// <summary>How many times the picture is magnified. Pulling the camera back does not change the field of view.</summary>
        public double Magnification => Math.Max(1, Power);

        /// <summary>A new press always starts at the default power; earlier wheel changes are forgotten.</summary>
        public void Press(double defaultPower, double min, double max)
        {
            Held = true;
            _target = Clamp(defaultPower, min, max);
        }

        /// <summary>Each step multiplies the power, so every notch looks equally big at any zoom level.</summary>
        public void Scroll(double steps, double stepFactor, double min, double max)
        {
            if (Held) _target = Clamp(_target * Math.Pow(stepFactor, steps), min, max);
        }

        /// <summary>Ease back to the normal view.</summary>
        public void Release()
        {
            Held = false;
            _target = 1;
        }

        /// <summary>Drop the zoom at once (no player or camera any more).</summary>
        public void Reset()
        {
            Release();
            Power = 1;
        }

        /// <summary>Exponential easing of ln(power): the result depends on elapsed time, not on the number of frames.</summary>
        public void Tick(double dt, double speed)
        {
            double left = Math.Log(_target / Power) * Math.Exp(-speed * dt);
            Power = Math.Abs(left) < SnapDistance ? _target : _target * Math.Exp(-left);
        }

        /// <summary>Vertical field of view (degrees) that magnifies the image exactly <paramref name="power"/> times.</summary>
        public static double Fov(double baseFov, double power)
        {
            const double halfRad = Math.PI / 360;
            return Math.Atan(Math.Tan(baseFov * halfRad) / power) / halfRad;
        }

        /// <summary>
        /// Camera distance for a zoom level. From x2 up it is always the closest one and from x0.5 down always
        /// <paramref name="farthest"/> / power, so the zoom looks the same wherever the camera was; in between it blends
        /// from the player's own distance.
        /// </summary>
        public static double Distance(double own, double closest, double farthest, double power)
        {
            double blend = Math.Min(1, Math.Abs(Math.Log(power, 2)));
            double end = power > 1 ? closest : farthest / power;
            return own + (end - own) * blend;
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(Math.Max(min, max), value));
        }
    }
}
