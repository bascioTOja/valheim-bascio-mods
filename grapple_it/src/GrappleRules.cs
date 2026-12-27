namespace GrappleIt
{
    /// <summary>The numbers behind the options, kept free of Unity so that the offline tests can run them.</summary>
    public static class GrappleRules
    {
        /// <summary>
        /// Shorter reloads count as instant: they would end before the reload animation starts, which leaves its "done"
        /// trigger set and breaks the animation of the next real reload.
        /// </summary>
        public const float ShortestReload = 0.05f;

        /// <summary>Seconds between "loaded" and the next possible shot in vanilla, while the reload animation ends (measured).</summary>
        public const float ReloadAnimationEnd = 1f;

        /// <summary>Part of the game's own waiting time that is left. 100% and above change nothing.</summary>
        public static float Cooldown(float vanillaSeconds, int percent)
        {
            if (percent >= 100) return vanillaSeconds;
            return percent <= 0 ? 0f : vanillaSeconds * percent / 100f;
        }

        public static bool IsInstant(float reloadSeconds)
        {
            return reloadSeconds < ShortestReload;
        }
    }
}
