namespace BetterWeather
{
    public sealed class WeatherAudioSettings
    {
        public bool Enabled { get; set; }
        public string RainClipName { get; set; }
        public int RainClipIntervalSeconds { get; set; }
        public string FogClipName { get; set; }
        public int FogClipIntervalSeconds { get; set; }
        public string StormWindClipName { get; set; }
        public int StormWindIntervalSeconds { get; set; }
        public string ThunderClipName { get; set; }

        public static WeatherAudioSettings CreateDefault()
        {
            return new WeatherAudioSettings
            {
                Enabled = true,
                RainClipName = "waterSplashFeet",
                RainClipIntervalSeconds = 3,
                FogClipName = "ambientForestNight",
                FogClipIntervalSeconds = 16,
                StormWindClipName = "ambientForest",
                StormWindIntervalSeconds = 2,
                ThunderClipName = "bomb"
            };
        }

        public static void EnsureDefaults(WeatherAudioSettings settings)
        {
            if (settings == null)
            {
                return;
            }

            if (settings.RainClipIntervalSeconds <= 0)
            {
                settings.RainClipIntervalSeconds = 3;
            }

            if (settings.FogClipIntervalSeconds <= 0)
            {
                settings.FogClipIntervalSeconds = 16;
            }

            if (settings.StormWindIntervalSeconds <= 0)
            {
                settings.StormWindIntervalSeconds = 2;
            }
        }
    }
}
