namespace BetterWeather
{
    public sealed class WeatherVisualSettings
    {
        public bool EnableVisuals { get; set; }
        public float ParticleHeightOffset { get; set; }
        public float ParticleRadius { get; set; }
        public float RainEmissionBase { get; set; }
        public float RainEmissionMax { get; set; }
        public float SnowEmissionBase { get; set; }
        public float SnowEmissionMax { get; set; }
        public float RainFogDensity { get; set; }
        public float StormFogDensity { get; set; }
        public float FogFogDensity { get; set; }
        public float SnowFogDensity { get; set; }
        public float LightningFlashDurationSeconds { get; set; }
        public float LightningFlashIntensity { get; set; }
        public float WeatherTransitionSpeed { get; set; }

        public static WeatherVisualSettings CreateDefault()
        {
            return new WeatherVisualSettings
            {
                EnableVisuals = true,
                ParticleHeightOffset = 7f,
                ParticleRadius = 10f,
                RainEmissionBase = 550f,
                RainEmissionMax = 1600f,
                SnowEmissionBase = 180f,
                SnowEmissionMax = 600f,
                RainFogDensity = 0.0035f,
                StormFogDensity = 0.0075f,
                FogFogDensity = 0.0125f,
                SnowFogDensity = 0.0055f,
                LightningFlashDurationSeconds = 0.18f,
                LightningFlashIntensity = 1.35f,
                WeatherTransitionSpeed = 6f
            };
        }

        public static void EnsureDefaults(WeatherVisualSettings settings)
        {
            if (settings == null)
            {
                return;
            }

            if (settings.ParticleHeightOffset <= 0f)
            {
                settings.ParticleHeightOffset = 7f;
            }

            if (settings.ParticleRadius <= 1f)
            {
                settings.ParticleRadius = 10f;
            }

            if (settings.RainEmissionBase < 0f)
            {
                settings.RainEmissionBase = 0f;
            }

            if (settings.RainEmissionMax < settings.RainEmissionBase)
            {
                settings.RainEmissionMax = settings.RainEmissionBase;
            }

            if (settings.SnowEmissionBase < 0f)
            {
                settings.SnowEmissionBase = 0f;
            }

            if (settings.SnowEmissionMax < settings.SnowEmissionBase)
            {
                settings.SnowEmissionMax = settings.SnowEmissionBase;
            }

            if (settings.WeatherTransitionSpeed <= 0f)
            {
                settings.WeatherTransitionSpeed = 6f;
            }

            if (settings.LightningFlashDurationSeconds <= 0f)
            {
                settings.LightningFlashDurationSeconds = 0.18f;
            }

            if (settings.LightningFlashIntensity <= 0f)
            {
                settings.LightningFlashIntensity = 1.35f;
            }
        }
    }
}
