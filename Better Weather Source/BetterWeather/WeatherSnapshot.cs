namespace BetterWeather
{
    public struct WeatherSnapshot
    {
        public static readonly WeatherSnapshot Empty = new WeatherSnapshot
        {
            CurrentWeather = WeatherKind.Clear,
            CurrentIntensity = 0.0,
            ElapsedSeconds = 0.0,
            MinimumDurationSeconds = 0.0,
            MaximumDurationSeconds = 0.0,
            RemainingSeconds = 0.0,
            RandomTickActive = false,
            ChangeVersion = 0,
            LightningVersion = 0,
            TotalElapsedSeconds = 0,
            Enabled = false
        };

        public WeatherKind CurrentWeather;
        public double CurrentIntensity;
        public double ElapsedSeconds;
        public double MinimumDurationSeconds;
        public double MaximumDurationSeconds;
        public double RemainingSeconds;
        public bool RandomTickActive;
        public int ChangeVersion;
        public int LightningVersion;
        public long TotalElapsedSeconds;
        public bool Enabled;
    }
}
