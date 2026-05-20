using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace BetterWeather
{
    public sealed class WeatherConfig
    {
        private const float DefaultSnowMinimumStandingHeight = 80f;

        private static readonly JsonSerializerSettings SerializerSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore
        };

        public bool Enabled { get; set; }
        public int TickIntervalMilliseconds { get; set; }
        public int AutoSaveEveryTicks { get; set; }
        public int RandomSeed { get; set; }
        public float SnowMinimumStandingHeight { get; set; }
        public WeatherAudioSettings Audio { get; set; }
        public WeatherVisualSettings Visuals { get; set; }
        public List<WeatherDefinition> Definitions { get; set; }

        public static WeatherConfig LoadOrCreate(string path)
        {
            WeatherConfig config = CreateDefault();
            if (File.Exists(path))
            {
                try
                {
                    string json = File.ReadAllText(path);
                    WeatherConfig loaded = JsonConvert.DeserializeObject<WeatherConfig>(json);
                    if (loaded != null)
                    {
                        config = loaded;
                    }
                }
                catch (Exception exception)
                {
                    WeatherLogger.Write("Config load failed, using defaults: " + exception);
                }
            }

            EnsureDefaults(config);
            Save(path, config);
            return config;
        }

        public static void Save(string path, WeatherConfig config)
        {
            if (string.IsNullOrEmpty(path) || config == null)
            {
                return;
            }

            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                EnsureDefaults(config);
                File.WriteAllText(path, JsonConvert.SerializeObject(config, SerializerSettings));
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Config save failed: " + exception);
            }
        }

        public static WeatherConfig CreateDefault()
        {
            return new WeatherConfig
            {
                Enabled = true,
                TickIntervalMilliseconds = 1000,
                AutoSaveEveryTicks = 30,
                RandomSeed = 0,
                SnowMinimumStandingHeight = DefaultSnowMinimumStandingHeight,
                Audio = WeatherAudioSettings.CreateDefault(),
                Visuals = WeatherVisualSettings.CreateDefault(),
                Definitions = new List<WeatherDefinition>
                {
                    new WeatherDefinition
                    {
                        Kind = WeatherKind.Clear,
                        Weight = 45,
                        MinDurationSeconds = 300,
                        MaxDurationSeconds = 900,
                        MinIntensity = 0.0,
                        MaxIntensity = 0.15,
                        CanRepeat = true,
                        ChangeChancePerTickAfterMinimum = 0.02,
                        LightningChancePerTick = 0.0,
                        RequiresMountainBiome = false
                    },
                    new WeatherDefinition
                    {
                        Kind = WeatherKind.Rain,
                        Weight = 25,
                        MinDurationSeconds = 240,
                        MaxDurationSeconds = 600,
                        MinIntensity = 0.35,
                        MaxIntensity = 0.75,
                        CanRepeat = false,
                        ChangeChancePerTickAfterMinimum = 0.025,
                        LightningChancePerTick = 0.0,
                        RequiresMountainBiome = false
                    },
                    new WeatherDefinition
                    {
                        Kind = WeatherKind.Storm,
                        Weight = 10,
                        MinDurationSeconds = 120,
                        MaxDurationSeconds = 360,
                        MinIntensity = 0.65,
                        MaxIntensity = 1.0,
                        CanRepeat = false,
                        ChangeChancePerTickAfterMinimum = 0.035,
                        LightningChancePerTick = 0.08,
                        RequiresMountainBiome = false
                    },
                    new WeatherDefinition
                    {
                        Kind = WeatherKind.Fog,
                        Weight = 12,
                        MinDurationSeconds = 180,
                        MaxDurationSeconds = 480,
                        MinIntensity = 0.3,
                        MaxIntensity = 0.85,
                        CanRepeat = false,
                        ChangeChancePerTickAfterMinimum = 0.02,
                        LightningChancePerTick = 0.0,
                        RequiresMountainBiome = false
                    },
                    new WeatherDefinition
                    {
                        Kind = WeatherKind.Snow,
                        Weight = 8,
                        MinDurationSeconds = 240,
                        MaxDurationSeconds = 720,
                        MinIntensity = 0.25,
                        MaxIntensity = 0.7,
                        CanRepeat = false,
                        ChangeChancePerTickAfterMinimum = 0.02,
                        LightningChancePerTick = 0.0,
                        RequiresMountainBiome = true
                    }
                }
            };
        }

        public static void EnsureDefaults(WeatherConfig config)
        {
            if (config == null)
            {
                return;
            }

            if (config.TickIntervalMilliseconds <= 0)
            {
                config.TickIntervalMilliseconds = 1000;
            }

            if (config.AutoSaveEveryTicks <= 0)
            {
                config.AutoSaveEveryTicks = 30;
            }

            if (config.SnowMinimumStandingHeight <= 0f)
            {
                config.SnowMinimumStandingHeight = DefaultSnowMinimumStandingHeight;
            }

            if (config.Audio == null)
            {
                config.Audio = WeatherAudioSettings.CreateDefault();
            }

            if (config.Visuals == null)
            {
                config.Visuals = WeatherVisualSettings.CreateDefault();
            }

            WeatherAudioSettings.EnsureDefaults(config.Audio);
            WeatherVisualSettings.EnsureDefaults(config.Visuals);

            if (config.Definitions == null || config.Definitions.Count == 0)
            {
                config.Definitions = CreateDefault().Definitions;
            }

            for (int i = 0; i < config.Definitions.Count; i++)
            {
                WeatherDefinition definition = config.Definitions[i];
                if (definition == null)
                {
                    continue;
                }

                if (definition.MinDurationSeconds <= 0)
                {
                    definition.MinDurationSeconds = 30;
                }

                if (definition.MaxDurationSeconds < definition.MinDurationSeconds)
                {
                    definition.MaxDurationSeconds = definition.MinDurationSeconds;
                }

                if (definition.MaxIntensity < definition.MinIntensity)
                {
                    definition.MaxIntensity = definition.MinIntensity;
                }

                if (definition.ChangeChancePerTickAfterMinimum <= 0.0)
                {
                    definition.ChangeChancePerTickAfterMinimum = GetDefaultChangeChancePerTick(definition.Kind);
                }
                else if (definition.ChangeChancePerTickAfterMinimum > 1.0)
                {
                    definition.ChangeChancePerTickAfterMinimum = 1.0;
                }

                if (definition.Kind == WeatherKind.Snow)
                {
                    definition.RequiresMountainBiome = true;
                }
            }
        }

        private static double GetDefaultChangeChancePerTick(WeatherKind kind)
        {
            switch (kind)
            {
                case WeatherKind.Clear:
                    return 0.02;
                case WeatherKind.Rain:
                    return 0.025;
                case WeatherKind.Storm:
                    return 0.035;
                case WeatherKind.Fog:
                    return 0.02;
                case WeatherKind.Snow:
                    return 0.02;
                default:
                    return 0.02;
            }
        }

        public static WeatherDefinition Find(WeatherConfig config, WeatherKind kind)
        {
            if (config == null || config.Definitions == null)
            {
                return null;
            }

            for (int i = 0; i < config.Definitions.Count; i++)
            {
                if (config.Definitions[i] != null && config.Definitions[i].Kind == kind)
                {
                    return config.Definitions[i];
                }
            }

            return null;
        }
    }
}
