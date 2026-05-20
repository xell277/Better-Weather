using System;
using System.Collections.Generic;

namespace BetterWeather
{
    public sealed class WeatherManager
    {
        private readonly object _sync = new object();
        private readonly List<WeatherDefinition> _definitions = new List<WeatherDefinition>();
        private readonly Random _random;
        private readonly WeatherConfig _config;
        private readonly WeatherRuntimeState _state;

        public WeatherManager(WeatherConfig config, WeatherRuntimeState state)
        {
            _config = config ?? WeatherConfig.CreateDefault();
            WeatherConfig.EnsureDefaults(_config);
            _state = state ?? new WeatherRuntimeState();

            if (_config.Definitions != null)
            {
                _definitions.AddRange(_config.Definitions);
            }

            int seed = _config.RandomSeed;
            if (seed == 0)
            {
                seed = Environment.TickCount;
            }

            _random = new Random(seed);
            NormalizeLoadedState();

            if (!_state.Initialized)
            {
                SelectNewWeather(FindDefinition(WeatherKind.Clear) ?? GetFallbackDefinition(true));
                _state.Initialized = true;
            }
        }

        public WeatherSnapshot GetSnapshot()
        {
            lock (_sync)
            {
                return new WeatherSnapshot
                {
                    CurrentWeather = _state.CurrentWeather,
                    CurrentIntensity = _state.CurrentIntensity,
                    ElapsedSeconds = _state.CurrentElapsedSeconds,
                    MinimumDurationSeconds = _state.CurrentMinimumDurationSeconds,
                    MaximumDurationSeconds = _state.CurrentMaximumDurationSeconds,
                    RemainingSeconds = _state.RemainingSeconds,
                    RandomTickActive = _state.CurrentElapsedSeconds >= _state.CurrentMinimumDurationSeconds,
                    ChangeVersion = _state.ChangeVersion,
                    LightningVersion = _state.LightningVersion,
                    TotalElapsedSeconds = _state.TotalElapsedSeconds,
                    Enabled = _config.Enabled
                };
            }
        }

        public WeatherRuntimeState GetStateForSave()
        {
            lock (_sync)
            {
                return new WeatherRuntimeState
                {
                    Initialized = _state.Initialized,
                    CurrentWeather = _state.CurrentWeather,
                    CurrentIntensity = _state.CurrentIntensity,
                    CurrentElapsedSeconds = _state.CurrentElapsedSeconds,
                    CurrentMinimumDurationSeconds = _state.CurrentMinimumDurationSeconds,
                    CurrentMaximumDurationSeconds = _state.CurrentMaximumDurationSeconds,
                    RemainingSeconds = _state.RemainingSeconds,
                    ChangeVersion = _state.ChangeVersion,
                    LightningVersion = _state.LightningVersion,
                    TotalElapsedSeconds = _state.TotalElapsedSeconds
                };
            }
        }

        public void Update(double deltaSeconds, bool allowSnow)
        {
            if (!_config.Enabled || deltaSeconds <= 0.0)
            {
                return;
            }

            lock (_sync)
            {
                WeatherDefinition currentDefinition = FindDefinition(_state.CurrentWeather);
                if (currentDefinition != null && currentDefinition.RequiresMountainBiome && !allowSnow)
                {
                    SelectNewWeather(GetSnowFallbackDefinition(allowSnow));
                    currentDefinition = FindDefinition(_state.CurrentWeather);
                }

                _state.TotalElapsedSeconds += (long)Math.Round(deltaSeconds, MidpointRounding.AwayFromZero);
                _state.CurrentElapsedSeconds += deltaSeconds;
                _state.RemainingSeconds = Math.Max(0.0, _state.CurrentMaximumDurationSeconds - _state.CurrentElapsedSeconds);

                if (currentDefinition != null && currentDefinition.LightningChancePerTick > 0.0)
                {
                    if (_random.NextDouble() <= currentDefinition.LightningChancePerTick)
                    {
                        _state.LightningVersion++;
                    }
                }

                if (_state.CurrentElapsedSeconds >= _state.CurrentMaximumDurationSeconds)
                {
                    SelectNewWeather(ChooseNextDefinition(allowSnow, false));
                    return;
                }

                if (currentDefinition != null &&
                    _state.CurrentElapsedSeconds >= _state.CurrentMinimumDurationSeconds &&
                    currentDefinition.ChangeChancePerTickAfterMinimum > 0.0 &&
                    _random.NextDouble() <= currentDefinition.ChangeChancePerTickAfterMinimum)
                {
                    SelectNewWeather(ChooseNextDefinition(allowSnow, false));
                }
            }
        }

        public void ForceWeather(WeatherKind kind, bool allowSnow)
        {
            lock (_sync)
            {
                WeatherDefinition definition = FindDefinition(kind);
                if (definition == null)
                {
                    definition = GetFallbackDefinition(allowSnow);
                }
                else if (definition.RequiresMountainBiome && !allowSnow)
                {
                    definition = GetSnowFallbackDefinition(false);
                }

                SelectNewWeather(definition);
            }
        }

        public void SelectRandomWeather(bool allowSnow)
        {
            lock (_sync)
            {
                SelectNewWeather(ChooseNextDefinition(allowSnow, false));
            }
        }

        private void SelectNewWeather(WeatherDefinition definition)
        {
            if (definition == null)
            {
                return;
            }

            _state.CurrentWeather = definition.Kind;
            _state.CurrentIntensity = definition.GetRandomIntensity(_random);
            _state.CurrentElapsedSeconds = 0.0;
            _state.CurrentMinimumDurationSeconds = Math.Max(1, definition.MinDurationSeconds);
            _state.CurrentMaximumDurationSeconds = Math.Max(_state.CurrentMinimumDurationSeconds, definition.GetRandomDurationSeconds(_random));
            _state.RemainingSeconds = _state.CurrentMaximumDurationSeconds;
            _state.ChangeVersion++;
            WeatherLogger.Write(
                string.Format(
                    "Weather changed to {0} | intensity={1:0.00} | min={2:0}s | max={3:0}s | tickChance={4:0.##}%",
                    _state.CurrentWeather,
                    _state.CurrentIntensity,
                    _state.CurrentMinimumDurationSeconds,
                    _state.CurrentMaximumDurationSeconds,
                    definition.ChangeChancePerTickAfterMinimum * 100.0));
        }

        private void NormalizeLoadedState()
        {
            WeatherDefinition currentDefinition = FindDefinition(_state.CurrentWeather) ?? FindDefinition(WeatherKind.Clear) ?? GetFallbackDefinition(true);

            if (_state.CurrentMinimumDurationSeconds <= 0.0)
            {
                _state.CurrentMinimumDurationSeconds = currentDefinition != null ? Math.Max(1, currentDefinition.MinDurationSeconds) : 30.0;
            }

            if (_state.CurrentMaximumDurationSeconds <= 0.0)
            {
                if (_state.RemainingSeconds > 0.0)
                {
                    _state.CurrentMaximumDurationSeconds = Math.Max(_state.CurrentMinimumDurationSeconds, _state.RemainingSeconds);
                    _state.CurrentElapsedSeconds = 0.0;
                }
                else
                {
                    _state.CurrentMaximumDurationSeconds = currentDefinition != null
                        ? Math.Max(_state.CurrentMinimumDurationSeconds, currentDefinition.MaxDurationSeconds)
                        : Math.Max(_state.CurrentMinimumDurationSeconds, 60.0);
                }
            }

            if (_state.CurrentMaximumDurationSeconds < _state.CurrentMinimumDurationSeconds)
            {
                _state.CurrentMaximumDurationSeconds = _state.CurrentMinimumDurationSeconds;
            }

            if (_state.CurrentElapsedSeconds < 0.0)
            {
                _state.CurrentElapsedSeconds = 0.0;
            }

            if (_state.CurrentElapsedSeconds > _state.CurrentMaximumDurationSeconds)
            {
                _state.CurrentElapsedSeconds = _state.CurrentMaximumDurationSeconds;
            }

            _state.RemainingSeconds = Math.Max(0.0, _state.CurrentMaximumDurationSeconds - _state.CurrentElapsedSeconds);
        }

        private WeatherDefinition ChooseNextDefinition(bool allowSnow, bool allowRepeatFallback)
        {
            List<WeatherDefinition> candidates = new List<WeatherDefinition>();
            int totalWeight = 0;

            for (int i = 0; i < _definitions.Count; i++)
            {
                WeatherDefinition definition = _definitions[i];
                if (definition == null || definition.Weight <= 0)
                {
                    continue;
                }

                if (definition.RequiresMountainBiome && !allowSnow)
                {
                    continue;
                }

                if (!allowRepeatFallback && !definition.CanRepeat && definition.Kind == _state.CurrentWeather)
                {
                    continue;
                }

                candidates.Add(definition);
                totalWeight += definition.Weight;
            }

            if (candidates.Count == 0 || totalWeight <= 0)
            {
                return GetFallbackDefinition(allowSnow);
            }

            int roll = _random.Next(1, totalWeight + 1);
            int running = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                running += candidates[i].Weight;
                if (roll <= running)
                {
                    return candidates[i];
                }
            }

            return candidates[candidates.Count - 1];
        }

        private WeatherDefinition GetFallbackDefinition(bool allowSnow)
        {
            WeatherDefinition clear = FindDefinition(WeatherKind.Clear);
            if (clear != null)
            {
                return clear;
            }

            for (int i = 0; i < _definitions.Count; i++)
            {
                WeatherDefinition definition = _definitions[i];
                if (definition == null)
                {
                    continue;
                }

                if (definition.RequiresMountainBiome && !allowSnow)
                {
                    continue;
                }

                return definition;
            }

            return null;
        }

        private WeatherDefinition GetSnowFallbackDefinition(bool allowSnow)
        {
            WeatherDefinition rain = FindDefinition(WeatherKind.Rain);
            if (rain != null && (!rain.RequiresMountainBiome || allowSnow))
            {
                return rain;
            }

            return FindDefinition(WeatherKind.Clear) ?? GetFallbackDefinition(allowSnow);
        }

        private WeatherDefinition FindDefinition(WeatherKind kind)
        {
            for (int i = 0; i < _definitions.Count; i++)
            {
                if (_definitions[i] != null && _definitions[i].Kind == kind)
                {
                    return _definitions[i];
                }
            }

            return null;
        }
    }
}
