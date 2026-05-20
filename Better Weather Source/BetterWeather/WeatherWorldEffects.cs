using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterWeather
{
    internal static class WeatherWorldEffects
    {
        private static readonly System.Random Random = new System.Random();
        private static readonly List<PendingLightningPulse> PendingLightningPulses = new List<PendingLightningPulse>();
        private static readonly List<PendingPrecipitationPulse> PendingPrecipitationPulses = new List<PendingPrecipitationPulse>();
        private static long _nextPrecipitationAtMilliseconds;
        private static long _nextFogAtMilliseconds;
        private static bool _isPaused;
        private static long _pauseStartedMilliseconds;

        public static void Reset()
        {
            PendingLightningPulses.Clear();
            PendingPrecipitationPulses.Clear();
            _nextPrecipitationAtMilliseconds = 0L;
            _nextFogAtMilliseconds = 0L;
            _isPaused = false;
            _pauseStartedMilliseconds = 0L;
        }

        public static void OnWeatherChanged(WeatherConfig config, WeatherSnapshot snapshot)
        {
            WeatherLogger.Write(
                string.Format(
                    "Builtin effects active | weather={0} | intensity={1:0.00}",
                    snapshot.CurrentWeather,
                    snapshot.CurrentIntensity));
            PendingPrecipitationPulses.Clear();
            _nextPrecipitationAtMilliseconds = 0L;
            _nextFogAtMilliseconds = 0L;
        }

        public static void SetPaused(bool paused)
        {
            long nowMilliseconds = GetNowMilliseconds();
            if (paused)
            {
                if (_isPaused)
                {
                    return;
                }

                _isPaused = true;
                _pauseStartedMilliseconds = nowMilliseconds;
                return;
            }

            if (!_isPaused)
            {
                return;
            }

            long pausedDurationMilliseconds = Math.Max(0L, nowMilliseconds - _pauseStartedMilliseconds);
            _isPaused = false;
            _pauseStartedMilliseconds = 0L;

            if (pausedDurationMilliseconds <= 0L)
            {
                return;
            }

            if (_nextPrecipitationAtMilliseconds > 0L)
            {
                _nextPrecipitationAtMilliseconds += pausedDurationMilliseconds;
            }

            if (_nextFogAtMilliseconds > 0L)
            {
                _nextFogAtMilliseconds += pausedDurationMilliseconds;
            }

            for (int i = 0; i < PendingLightningPulses.Count; i++)
            {
                PendingLightningPulses[i].DueMilliseconds += pausedDurationMilliseconds;
            }

            for (int i = 0; i < PendingPrecipitationPulses.Count; i++)
            {
                PendingPrecipitationPulses[i].DueMilliseconds += pausedDurationMilliseconds;
            }
        }

        public static void Update(WeatherConfig config, WeatherSnapshot snapshot)
        {
            if (config == null || config.Visuals == null || !config.Visuals.EnableVisuals || !snapshot.Enabled)
            {
                return;
            }

            List<Players.Player> players = Players.ConnectedPlayers;
            if (players == null || players.Count == 0)
            {
                return;
            }

            long nowMilliseconds = GetNowMilliseconds();
            ProcessPendingLightning(nowMilliseconds);
            ProcessPendingPrecipitation(nowMilliseconds);

            bool precipitationDue = nowMilliseconds >= _nextPrecipitationAtMilliseconds;
            bool fogDue = nowMilliseconds >= _nextFogAtMilliseconds;
            if (!precipitationDue && !fogDue)
            {
                return;
            }

            int nextPrecipitationDelayMilliseconds = int.MaxValue;
            int nextFogDelayMilliseconds = int.MaxValue;
            for (int i = 0; i < players.Count; i++)
            {
                Players.Player player = players[i];
                if (player == null || !player.IsConnectionReady)
                {
                    continue;
                }

                WeatherKind localWeather = ResolveWeatherForPlayer(player, snapshot.CurrentWeather);
                bool isExposedToSky = !precipitationDue || IsPlayerExposedToSky(player);
                switch (localWeather)
                {
                    case WeatherKind.Rain:
                        if (precipitationDue && isExposedToSky)
                        {
                            EmitRain(player, config.Visuals, (float)snapshot.CurrentIntensity, false);
                            nextPrecipitationDelayMilliseconds = Math.Min(nextPrecipitationDelayMilliseconds, 82);
                        }
                        break;
                    case WeatherKind.Storm:
                        if (precipitationDue && isExposedToSky)
                        {
                            EmitRain(player, config.Visuals, (float)snapshot.CurrentIntensity, true);
                            nextPrecipitationDelayMilliseconds = Math.Min(nextPrecipitationDelayMilliseconds, 58);
                        }
                        break;
                    case WeatherKind.Snow:
                        if (precipitationDue && isExposedToSky)
                        {
                            EmitSnow(player, config.Visuals, (float)snapshot.CurrentIntensity);
                            nextPrecipitationDelayMilliseconds = Math.Min(nextPrecipitationDelayMilliseconds, 112);
                        }
                        break;
                    case WeatherKind.Fog:
                        if (fogDue)
                        {
                            EmitFog(player, config.Visuals, (float)snapshot.CurrentIntensity);
                            nextFogDelayMilliseconds = Math.Min(nextFogDelayMilliseconds, 420);
                        }
                        break;
                }
            }

            if (precipitationDue)
            {
                _nextPrecipitationAtMilliseconds = nowMilliseconds + (nextPrecipitationDelayMilliseconds == int.MaxValue
                    ? 100
                    : nextPrecipitationDelayMilliseconds);
            }

            if (fogDue)
            {
                _nextFogAtMilliseconds = nowMilliseconds + (nextFogDelayMilliseconds == int.MaxValue
                    ? 420
                    : nextFogDelayMilliseconds);
            }
        }

        public static void TriggerLightning(WeatherConfig config, WeatherSnapshot snapshot)
        {
            if (config == null || config.Visuals == null || !config.Visuals.EnableVisuals || !snapshot.Enabled)
            {
                return;
            }

            List<Players.Player> players = Players.ConnectedPlayers;
            if (players == null || players.Count == 0)
            {
                return;
            }

            for (int i = 0; i < players.Count; i++)
            {
                Players.Player player = players[i];
                if (player == null || !player.IsConnectionReady)
                {
                    continue;
                }

                WeatherKind localWeather = ResolveWeatherForPlayer(player, snapshot.CurrentWeather);
                if (localWeather != WeatherKind.Storm)
                {
                    continue;
                }

                EmitLightning(player, config.Visuals, (float)snapshot.CurrentIntensity);
            }
        }

        private static void EmitRain(Players.Player player, WeatherVisualSettings settings, float intensity, bool storm)
        {
            Vector3 center = player.PositionCamera;
            float radius = Mathf.Max(8.5f, settings.ParticleRadius * 1.02f) * 4.5f;
            float referenceY = GetPrecipitationReferenceY(player);
            float groundY = GetApproximateGroundY(player);
            float top = referenceY + Mathf.Clamp((settings.ParticleHeightOffset + 12f) * 2f, 28f, 42f);
            float spawnBandHeight = storm ? 9f : 7f;

            int count = Mathf.RoundToInt(Mathf.Lerp(settings.RainEmissionBase, settings.RainEmissionMax, intensity) / 135f);
            count = storm ? Mathf.RoundToInt(count * 1.25f) : count;
            count = Mathf.RoundToInt(count * 1.95f);
            count = Mathf.Clamp(count, storm ? 24 : 15, storm ? 36 : 27);

            for (int i = 0; i < count; i++)
            {
                Vector3 start = new Vector3(
                    center.x + NextFloat(-radius, radius),
                    NextFloat(top - spawnBandHeight, top),
                    center.z + NextFloat(-radius, radius));

                Vector3 topOffset = new Vector3(
                    NextFloat(storm ? -0.006f : -0.004f, storm ? 0.006f : 0.004f),
                    -NextFloat(storm ? 0.25f : 0.21f, storm ? 0.36f : 0.29f),
                    NextFloat(storm ? -0.006f : -0.004f, storm ? 0.006f : 0.004f));

                Vector3 midOffset = new Vector3(
                    NextFloat(storm ? -0.011f : -0.007f, storm ? 0.011f : 0.007f),
                    -NextFloat(storm ? 0.37f : 0.3f, storm ? 0.51f : 0.41f),
                    NextFloat(storm ? -0.011f : -0.007f, storm ? 0.011f : 0.007f));

                Vector3 bottomOffset = new Vector3(
                    NextFloat(storm ? -0.025f : -0.015f, storm ? 0.025f : 0.015f),
                    -NextFloat(storm ? 0.48f : 0.38f, storm ? 0.66f : 0.52f),
                    NextFloat(storm ? -0.025f : -0.015f, storm ? 0.025f : 0.015f));

                float impactY = groundY - NextFloat(8f, 10f);
                float averageDropStep = (Mathf.Abs(topOffset.y) + Mathf.Abs(bottomOffset.y)) * 0.5f;
                int minSegmentsToGround = Mathf.CeilToInt(Mathf.Max(0.1f, start.y - impactY) / Mathf.Max(0.1f, averageDropStep * 0.92f));

                PendingPrecipitationPulses.Add(new PendingPrecipitationPulse
                {
                    Player = player,
                    Position = start,
                    TopSegmentOffset = topOffset,
                    MidSegmentOffset = midOffset,
                    BottomSegmentOffset = bottomOffset,
                    TopLifetime = NextFloat(storm ? 0.14f : 0.16f, storm ? 0.22f : 0.26f),
                    MidLifetime = NextFloat(storm ? 0.18f : 0.22f, storm ? 0.28f : 0.34f),
                    BottomLifetime = NextFloat(storm ? 0.22f : 0.28f, storm ? 0.34f : 0.42f),
                    RemainingSegments = Mathf.Max(minSegmentsToGround + 8, storm ? NextInt(34, 48) : NextInt(38, 54)),
                    TotalSegments = 0,
                    StepDelayTopMilliseconds = storm ? NextInt(3, 5) : NextInt(5, 8),
                    StepDelayMidMilliseconds = storm ? NextInt(2, 4) : NextInt(4, 6),
                    StepDelayBottomMilliseconds = storm ? NextInt(1, 3) : NextInt(3, 5),
                    DueMilliseconds = GetNowMilliseconds(),
                    ImpactY = impactY,
                    CreateImpact = false,
                    ImpactRadius = Mathf.Lerp(storm ? 0.85f : 0.65f, storm ? 1.4f : 1.15f, intensity),
                    ImpactStrength = Mathf.Lerp(storm ? 0.08f : 0.05f, storm ? 0.19f : 0.12f, intensity),
                    HorizontalJitterTop = storm ? 0.0035f : 0.0025f,
                    HorizontalJitterMid = storm ? 0.009f : 0.006f,
                    HorizontalJitterBottom = storm ? 0.018f : 0.012f,
                    SpawnSecondaryNearGround = false,
                    SecondaryChance = 0f,
                    RequiresSkyExposure = true,
                    MotionSmoothing = storm ? 0.08f : 0.06f,
                    VisualLengthScale = 1f
                });
            }

            for (int i = PendingPrecipitationPulses.Count - count; i < PendingPrecipitationPulses.Count; i++)
            {
                PendingPrecipitationPulses[i].TotalSegments = PendingPrecipitationPulses[i].RemainingSegments;
            }
        }

        private static void EmitSnow(Players.Player player, WeatherVisualSettings settings, float intensity)
        {
            Vector3 center = player.PositionCamera;
            float radius = Mathf.Max(7f, settings.ParticleRadius * 0.85f) * 4.5f;
            float referenceY = GetPrecipitationReferenceY(player);
            float groundY = GetApproximateGroundY(player);
            float top = referenceY + Mathf.Clamp(settings.ParticleHeightOffset + 5f, 6.5f, 10f);

            int count = Mathf.RoundToInt(Mathf.Lerp(settings.SnowEmissionBase, settings.SnowEmissionMax, intensity) / 175f);
            count = Mathf.Clamp(count, 5, 9);

            for (int i = 0; i < count; i++)
            {
                Vector3 start = new Vector3(
                    center.x + NextFloat(-radius, radius),
                    NextFloat(top - 3f, top),
                    center.z + NextFloat(-radius, radius));

                Vector3 topOffset = new Vector3(
                    NextFloat(-0.09f, 0.09f),
                    -NextFloat(0.04f, 0.08f),
                    NextFloat(-0.09f, 0.09f));

                Vector3 bottomOffset = new Vector3(
                    NextFloat(-0.17f, 0.17f),
                    -NextFloat(0.06f, 0.12f),
                    NextFloat(-0.17f, 0.17f));

                float impactY = groundY - NextFloat(8f, 10f);
                float averageDropStep = (Mathf.Abs(topOffset.y) + Mathf.Abs(bottomOffset.y)) * 0.5f;
                int minSegmentsToGround = Mathf.CeilToInt(Mathf.Max(0.1f, start.y - impactY) / Mathf.Max(0.1f, averageDropStep * 0.9f));

                PendingPrecipitationPulses.Add(new PendingPrecipitationPulse
                {
                    Player = player,
                    Position = start,
                    TopSegmentOffset = topOffset,
                    MidSegmentOffset = Vector3.Lerp(topOffset, bottomOffset, 0.5f),
                    BottomSegmentOffset = bottomOffset,
                    TopLifetime = NextFloat(0.34f, 0.48f),
                    MidLifetime = NextFloat(0.38f, 0.54f),
                    BottomLifetime = NextFloat(0.42f, 0.6f),
                    RemainingSegments = Mathf.Max(minSegmentsToGround + 2, NextInt(28, 40)),
                    TotalSegments = 0,
                    StepDelayTopMilliseconds = NextInt(54, 78),
                    StepDelayMidMilliseconds = NextInt(48, 68),
                    StepDelayBottomMilliseconds = NextInt(42, 60),
                    DueMilliseconds = GetNowMilliseconds(),
                    ImpactY = impactY,
                    CreateImpact = false,
                    ImpactRadius = Mathf.Lerp(0.35f, 0.65f, intensity),
                    ImpactStrength = Mathf.Lerp(0.02f, 0.05f, intensity),
                    HorizontalJitterTop = 0.035f,
                    HorizontalJitterMid = 0.048f,
                    HorizontalJitterBottom = 0.06f,
                    SpawnSecondaryNearGround = false,
                    SecondaryChance = 0f,
                    RequiresSkyExposure = true,
                    MotionSmoothing = 0.16f,
                    VisualLengthScale = 1f
                });
            }

            for (int i = PendingPrecipitationPulses.Count - count; i < PendingPrecipitationPulses.Count; i++)
            {
                PendingPrecipitationPulses[i].TotalSegments = PendingPrecipitationPulses[i].RemainingSegments;
            }
        }

        private static void EmitFog(Players.Player player, WeatherVisualSettings settings, float intensity)
        {
            Vector3 center = player.PositionCamera;
            float radius = Mathf.Max(6.5f, settings.ParticleRadius * 0.62f) * 4.5f;
            int cloudCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(8f, 14f, intensity)), 8, 14);

            for (int i = 0; i < cloudCount; i++)
            {
                Vector3 cloudCenter = center + new Vector3(
                    NextFloat(-radius, radius),
                    NextFloat(-1.45f, 2.15f),
                    NextFloat(-radius, radius));

                int wispsPerCloud = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(9f, 14f, intensity)), 9, 14);
                for (int j = 0; j < wispsPerCloud; j++)
                {
                    Vector3 start = cloudCenter + new Vector3(
                        NextFloat(-1.75f, 1.75f),
                        NextFloat(-0.72f, 0.72f),
                        NextFloat(-1.75f, 1.75f));

                    Vector3 end = start + new Vector3(
                        NextFloat(-0.08f, 0.08f),
                        NextFloat(-0.015f, 0.035f),
                        NextFloat(-0.08f, 0.08f));

                    ServerManager.SendParticleTrail(start, end, NextFloat(3.1f, 4.6f));

                    if (NextFloat(0f, 1f) < 0.7f)
                    {
                        Vector3 layerStart = start + new Vector3(
                            NextFloat(-0.24f, 0.24f),
                            NextFloat(-0.16f, 0.16f),
                            NextFloat(-0.24f, 0.24f));

                        Vector3 layerEnd = layerStart + new Vector3(
                            NextFloat(-0.06f, 0.06f),
                            NextFloat(-0.012f, 0.03f),
                            NextFloat(-0.06f, 0.06f));

                        ServerManager.SendParticleTrail(layerStart, layerEnd, NextFloat(2.8f, 4.2f));
                    }
                }
            }
        }

        private static void EmitLightning(Players.Player player, WeatherVisualSettings settings, float intensity)
        {
            Vector3 center = player.PositionCamera;
            float angle = NextFloat(0f, 360f) * Mathf.Deg2Rad;
            float horizontalDistance = NextFloat(10f, 22f);
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 strikeEnd = center + (direction * horizontalDistance) + new Vector3(0f, NextFloat(-2f, 4f), 0f);
            Vector3 strikeStart = strikeEnd + new Vector3(NextFloat(-1.2f, 1.2f), NextFloat(18f, 28f), NextFloat(-1.2f, 1.2f));
            Vector3 strikeMid = Vector3.Lerp(strikeStart, strikeEnd, 0.45f);

            PendingLightningPulses.Add(new PendingLightningPulse
            {
                Player = player,
                StrikeStart = strikeStart,
                StrikeMid = strikeMid,
                StrikeEnd = strikeEnd,
                Intensity = intensity,
                Stage = 0,
                DueMilliseconds = GetNowMilliseconds()
            });
        }

        private static void ProcessPendingLightning(long nowMilliseconds)
        {
            for (int i = PendingLightningPulses.Count - 1; i >= 0; i--)
            {
                PendingLightningPulse pulse = PendingLightningPulses[i];
                if (pulse == null || pulse.DueMilliseconds > nowMilliseconds)
                {
                    continue;
                }

                if (pulse.Player == null || !pulse.Player.IsConnectionReady)
                {
                    PendingLightningPulses.RemoveAt(i);
                    continue;
                }

                switch (pulse.Stage)
                {
                    case 0:
                        ServerManager.SendParticleTrail(pulse.StrikeStart, pulse.StrikeMid, NextFloat(0.65f, 0.95f));
                        pulse.Stage = 1;
                        pulse.DueMilliseconds = nowMilliseconds + 120L;
                        PendingLightningPulses[i] = pulse;
                        break;
                    case 1:
                        ServerManager.SendParticleTrail(pulse.StrikeStart, pulse.StrikeEnd, NextFloat(1.0f, 1.4f));
                        ServerManager.SendExplosionEffect(
                            pulse.StrikeEnd,
                            Mathf.Lerp(2.6f, 4.8f, pulse.Intensity),
                            Mathf.Lerp(0.45f, 1.1f, pulse.Intensity),
                            0.01f,
                            Mathf.Lerp(0.025f, 0.055f, pulse.Intensity));
                        pulse.Stage = 2;
                        pulse.DueMilliseconds = nowMilliseconds + 170L;
                        PendingLightningPulses[i] = pulse;
                        break;
                    default:
                        ServerManager.SendParticleTrail(pulse.StrikeMid, pulse.StrikeEnd, NextFloat(1.5f, 2.2f));
                        PendingLightningPulses.RemoveAt(i);
                        break;
                }
            }
        }

        private static void ProcessPendingPrecipitation(long nowMilliseconds)
        {
            for (int i = PendingPrecipitationPulses.Count - 1; i >= 0; i--)
            {
                PendingPrecipitationPulse pulse = PendingPrecipitationPulses[i];
                if (pulse == null || pulse.DueMilliseconds > nowMilliseconds)
                {
                    continue;
                }

                if (pulse.Player == null || !pulse.Player.IsConnectionReady)
                {
                    PendingPrecipitationPulses.RemoveAt(i);
                    continue;
                }

                if (pulse.RequiresSkyExposure && !IsPlayerExposedToSky(pulse.Player))
                {
                    PendingPrecipitationPulses.RemoveAt(i);
                    continue;
                }

                float progress = pulse.TotalSegments <= 1
                    ? 1f
                    : 1f - Mathf.Clamp01((float)pulse.RemainingSegments / pulse.TotalSegments);
                float weightedProgress = Mathf.SmoothStep(0f, 1f, progress);

                Vector3 segmentOffset;
                float horizontalJitter;
                float segmentLifetime;
                int stepDelay;

                if (weightedProgress < 0.5f)
                {
                    float phase = weightedProgress / 0.5f;
                    segmentOffset = Vector3.Lerp(pulse.TopSegmentOffset, pulse.MidSegmentOffset, phase);
                    horizontalJitter = Mathf.Lerp(pulse.HorizontalJitterTop, pulse.HorizontalJitterMid, phase);
                    segmentLifetime = Mathf.Lerp(pulse.TopLifetime, pulse.MidLifetime, phase);
                    stepDelay = Mathf.RoundToInt(Mathf.Lerp(pulse.StepDelayTopMilliseconds, pulse.StepDelayMidMilliseconds, phase));
                }
                else
                {
                    float phase = (weightedProgress - 0.5f) / 0.5f;
                    segmentOffset = Vector3.Lerp(pulse.MidSegmentOffset, pulse.BottomSegmentOffset, phase);
                    horizontalJitter = Mathf.Lerp(pulse.HorizontalJitterMid, pulse.HorizontalJitterBottom, phase);
                    segmentLifetime = Mathf.Lerp(pulse.MidLifetime, pulse.BottomLifetime, phase);
                    stepDelay = Mathf.RoundToInt(Mathf.Lerp(pulse.StepDelayMidMilliseconds, pulse.StepDelayBottomMilliseconds, phase));
                }

                if (pulse.HasPreviousSegmentOffset)
                {
                    segmentOffset = Vector3.Lerp(pulse.PreviousSegmentOffset, segmentOffset, 1f - Mathf.Clamp01(pulse.MotionSmoothing));
                }

                Vector3 start = pulse.Position;
                Vector3 movementEnd = start + segmentOffset + new Vector3(
                    NextFloat(-horizontalJitter, horizontalJitter),
                    0f,
                    NextFloat(-horizontalJitter, horizontalJitter));

                if (movementEnd.y <= pulse.ImpactY)
                {
                    movementEnd.y = pulse.ImpactY;
                }

                ServerManager.SendParticleTrail(start, movementEnd, segmentLifetime);

                if (pulse.SpawnSecondaryNearGround && weightedProgress > 0.62f && NextFloat(0f, 1f) < pulse.SecondaryChance)
                {
                    Vector3 secondaryStart = start + new Vector3(
                        NextFloat(-0.18f, 0.18f),
                        NextFloat(-0.08f, 0.08f),
                        NextFloat(-0.18f, 0.18f));
                    Vector3 secondaryEnd = movementEnd + new Vector3(
                        NextFloat(-0.12f, 0.12f),
                        NextFloat(-0.03f, 0.03f),
                        NextFloat(-0.12f, 0.12f));
                    if (secondaryEnd.y < pulse.ImpactY)
                    {
                        secondaryEnd.y = pulse.ImpactY;
                    }

                    ServerManager.SendParticleTrail(secondaryStart, secondaryEnd, Mathf.Max(0.12f, segmentLifetime * 0.75f));
                }

                pulse.Position = movementEnd;
                pulse.PreviousSegmentOffset = segmentOffset;
                pulse.HasPreviousSegmentOffset = true;
                pulse.RemainingSegments--;
                if (pulse.RemainingSegments <= 0 || movementEnd.y <= pulse.ImpactY + 0.02f)
                {
                    if (pulse.CreateImpact)
                    {
                        SpawnGroundSplash(movementEnd, pulse.ImpactY, pulse.ImpactRadius, pulse.ImpactStrength);
                    }

                    PendingPrecipitationPulses.RemoveAt(i);
                    continue;
                }

                pulse.DueMilliseconds = nowMilliseconds + Mathf.Max(2, stepDelay);
                PendingPrecipitationPulses[i] = pulse;
            }
        }

        private static void SpawnGroundSplash(Vector3 end, float impactY, float radius, float strength)
        {
            Vector3 impactPosition = new Vector3(end.x, impactY, end.z);
            float splashScale = 0.5f;
            float scaledRadius = radius * splashScale;
            float scaledStrength = Mathf.Max(0.01f, strength * 0.8f);

            ServerManager.SendExplosionEffect(
                impactPosition,
                scaledRadius,
                scaledStrength,
                0.01f,
                Mathf.Max(0.01f, scaledStrength * 0.45f));

            int sprayCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(2f, 4f, Mathf.InverseLerp(0.05f, 0.2f, strength))), 2, 4);
            for (int j = 0; j < sprayCount; j++)
            {
                Vector3 sprayStart = impactPosition + new Vector3(
                    NextFloat(-0.04f, 0.04f),
                    NextFloat(0.01f, 0.04f),
                    NextFloat(-0.04f, 0.04f));

                Vector3 sprayEnd = sprayStart + new Vector3(
                    NextFloat(-0.16f, 0.16f),
                    NextFloat(0.04f, 0.14f),
                    NextFloat(-0.16f, 0.16f));

                ServerManager.SendParticleTrail(sprayStart, sprayEnd, NextFloat(0.12f, 0.2f));
            }

            if (NextFloat(0f, 1f) < 0.45f)
            {
                Vector3 mistStart = impactPosition + new Vector3(
                    NextFloat(-0.08f, 0.08f),
                    NextFloat(0.005f, 0.02f),
                    NextFloat(-0.08f, 0.08f));
                Vector3 mistEnd = mistStart + new Vector3(
                    NextFloat(-0.18f, 0.18f),
                    NextFloat(0.01f, 0.04f),
                    NextFloat(-0.18f, 0.18f));

                ServerManager.SendParticleTrail(mistStart, mistEnd, NextFloat(0.18f, 0.3f));
            }
        }

        private static WeatherKind ResolveWeatherForPlayer(Players.Player player, WeatherKind currentWeather)
        {
            WeatherKind localWeather = WeatherModEntry.GetLocalWeatherKind(player, currentWeather);
            if (currentWeather == WeatherKind.Snow && player != null && player.PositionStanding.y < WeatherModEntry.GetSnowMinimumStandingHeight())
            {
                return WeatherKind.Rain;
            }

            return localWeather;
        }

        private static long GetNowMilliseconds()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static float GetPrecipitationReferenceY(Players.Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            return Mathf.Max(player.PositionStanding.y, player.PositionCamera.y);
        }

        private static float GetApproximateGroundY(Players.Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            float standingY = player.PositionStanding.y;
            float cameraY = player.PositionCamera.y;
            float eyeHeight = Mathf.Clamp(cameraY - standingY, 0.4f, 2.1f);
            float estimatedGroundFromCamera = cameraY - Mathf.Max(1.55f, eyeHeight * 0.95f);
            return Mathf.Min(standingY, estimatedGroundFromCamera);
        }

        public static bool IsPlayerExposedToSky(Players.Player player)
        {
            if (player == null || !player.IsConnectionReady)
            {
                return false;
            }

            if (player.PositionStanding.y < 0f)
            {
                return false;
            }

            if (HasSolidCoverAbove(player, 3))
            {
                return false;
            }

            Vector3 source = player.PositionCamera + new Vector3(0f, 0.05f, 0f);
            Vector3 skyTarget = source + new Vector3(0f, 64f, 0f);
            return VoxelPhysics.CanSee(source, skyTarget);
        }

        private static bool HasSolidCoverAbove(Players.Player player, int blocksToCheck)
        {
            if (player == null || blocksToCheck <= 0)
            {
                return false;
            }

            Pipliz.Vector3Int voxel = player.PositionVoxelCamera;
            for (int i = 1; i <= blocksToCheck; i++)
            {
                if (World.TryIsSolid(new Pipliz.Vector3Int(voxel.x, voxel.y + i, voxel.z), out bool isSolid) && isSolid)
                {
                    return true;
                }
            }

            return false;
        }

        private static float NextFloat(float minimum, float maximum)
        {
            return minimum + ((float)Random.NextDouble() * (maximum - minimum));
        }

        private static int NextInt(int minimumInclusive, int maximumExclusive)
        {
            if (maximumExclusive <= minimumInclusive)
            {
                return minimumInclusive;
            }

            return Random.Next(minimumInclusive, maximumExclusive);
        }

        private sealed class PendingLightningPulse
        {
            public Players.Player Player;
            public Vector3 StrikeStart;
            public Vector3 StrikeMid;
            public Vector3 StrikeEnd;
            public float Intensity;
            public int Stage;
            public long DueMilliseconds;
        }

        private sealed class PendingPrecipitationPulse
        {
            public Players.Player Player;
            public Vector3 Position;
            public Vector3 TopSegmentOffset;
            public Vector3 MidSegmentOffset;
            public Vector3 BottomSegmentOffset;
            public Vector3 PreviousSegmentOffset;
            public bool HasPreviousSegmentOffset;
            public float TopLifetime;
            public float MidLifetime;
            public float BottomLifetime;
            public int RemainingSegments;
            public int TotalSegments;
            public int StepDelayTopMilliseconds;
            public int StepDelayMidMilliseconds;
            public int StepDelayBottomMilliseconds;
            public long DueMilliseconds;
            public float ImpactY;
            public bool CreateImpact;
            public float ImpactRadius;
            public float ImpactStrength;
            public float HorizontalJitterTop;
            public float HorizontalJitterMid;
            public float HorizontalJitterBottom;
            public bool SpawnSecondaryNearGround;
            public float SecondaryChance;
            public bool RequiresSkyExposure;
            public float MotionSmoothing;
            public float VisualLengthScale;
        }
    }
}
