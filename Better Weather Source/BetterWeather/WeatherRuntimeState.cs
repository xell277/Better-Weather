namespace BetterWeather
{
    public sealed class WeatherRuntimeState
    {
        public bool Initialized { get; set; }
        public WeatherKind CurrentWeather { get; set; }
        public double CurrentIntensity { get; set; }
        public double CurrentElapsedSeconds { get; set; }
        public double CurrentMinimumDurationSeconds { get; set; }
        public double CurrentMaximumDurationSeconds { get; set; }
        public double RemainingSeconds { get; set; }
        public int ChangeVersion { get; set; }
        public int LightningVersion { get; set; }
        public long TotalElapsedSeconds { get; set; }
    }
}
