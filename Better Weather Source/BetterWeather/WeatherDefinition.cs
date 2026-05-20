using System;

namespace BetterWeather
{
    public sealed class WeatherDefinition
    {
        public WeatherKind Kind { get; set; }
        public int Weight { get; set; }
        public int MinDurationSeconds { get; set; }
        public int MaxDurationSeconds { get; set; }
        public double MinIntensity { get; set; }
        public double MaxIntensity { get; set; }
        public bool CanRepeat { get; set; }
        public double ChangeChancePerTickAfterMinimum { get; set; }
        public double LightningChancePerTick { get; set; }
        public bool RequiresMountainBiome { get; set; }

        public double GetRandomIntensity(Random random)
        {
            double min = Math.Max(0.0, MinIntensity);
            double max = Math.Max(min, MaxIntensity);
            if (Math.Abs(max - min) < 0.0001)
            {
                return min;
            }

            return min + (random.NextDouble() * (max - min));
        }

        public double GetRandomDurationSeconds(Random random)
        {
            int min = Math.Max(1, MinDurationSeconds);
            int max = Math.Max(min, MaxDurationSeconds);
            if (min == max)
            {
                return min;
            }

            return random.Next(min, max + 1);
        }
    }
}
