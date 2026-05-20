using System;
using System.Collections.Generic;
using System.IO;
using TerrainGeneration2;
using UnityEngine;

namespace BetterWeather
{
    [ModLoader.ModManager]
    public static class WeatherModEntry
    {
        public const string Namespace = "BetterWeather";

        private static readonly List<BiomeLocation> BiomeScratch = new List<BiomeLocation>(8);

        public static string ModFolder;
        public static string ConfigPath;
        public static string StatePath;
        public static string LogPath;

        private static WeatherConfig _config;
        private static WeatherManager _manager;
        private static IWeatherVisualBridge _bridge = new NullWeatherVisualBridge();
        private static readonly Dictionary<int, AmbientLoopState> AmbientLoopStates = new Dictionary<int, AmbientLoopState>();
        private static int _lastAppliedChangeVersion = -1;
        private static int _lastAppliedLightningVersion = -1;
        private static int _lastAppliedSoundChangeVersion = -1;
        private static long _lastUpdateMilliseconds;
        private static double _pendingUpdateMilliseconds;
        private static int _ticksSinceSave;
        private static long _nextAmbientAudioAtSecond = -1;
        private static bool _attemptedBridgeCreation;
        private static string _externalVisualTheme = string.Empty;

        [ModLoader.ModCallback(ModLoader.EModCallbackType.OnAssemblyLoaded, Namespace + ".OnAssemblyLoaded")]
        public static void OnAssemblyLoaded(string path)
        {
            ModFolder = Path.GetDirectoryName(path) ?? string.Empty;
            ConfigPath = Path.Combine(ModFolder, "weatherconfig.json");
            StatePath = Path.Combine(ModFolder, "weatherstate.json");
            LogPath = Path.Combine(ModFolder, "weather.log");

            WeatherLogger.Initialize(LogPath);
            WeatherLogger.Write("Assembly loaded from " + path);

            _config = WeatherConfig.LoadOrCreate(ConfigPath);
            WeatherRuntimeState state = WeatherPersistence.LoadState(StatePath);
            _manager = new WeatherManager(_config, state);
            _lastUpdateMilliseconds = GetNowMilliseconds();
            TryLoadOptionalAudioPatch();
            SyncVisuals(true);
        }

        [ModLoader.ModCallback(ModLoader.EModCallbackType.AfterWorldLoad, Namespace + ".AfterWorldLoad")]
        public static void AfterWorldLoad()
        {
            _lastUpdateMilliseconds = GetNowMilliseconds();
            _pendingUpdateMilliseconds = 0.0;
            WeatherWorldEffects.Reset();
            EnsureVisualBridge();
            SyncVisuals(true);
        }

        [ModLoader.ModCallback(ModLoader.EModCallbackType.OnLateUpdate, Namespace + ".OnLateUpdate")]
        public static void OnLateUpdate()
        {
            EnsureVisualBridge();
        }

        [ModLoader.ModCallback(ModLoader.EModCallbackType.OnUpdate, Namespace + ".OnUpdate")]
        public static void OnUpdate()
        {
            if (_config == null || _manager == null)
            {
                return;
            }

            long now = GetNowMilliseconds();
            bool isPaused = Players.GetPauseState();
            WeatherWorldEffects.SetPaused(isPaused);

            if (isPaused)
            {
                StopAllAmbientLoops(sendStopPackets: true);
                _lastUpdateMilliseconds = now;
                _pendingUpdateMilliseconds = 0.0;
                return;
            }

            if (_lastUpdateMilliseconds <= 0)
            {
                _lastUpdateMilliseconds = now;
                return;
            }

            long elapsedMilliseconds = Math.Max(0L, now - _lastUpdateMilliseconds);
            _lastUpdateMilliseconds = now;
            _pendingUpdateMilliseconds += elapsedMilliseconds;

            int intervalMilliseconds = Math.Max(100, _config.TickIntervalMilliseconds);
            while (_pendingUpdateMilliseconds >= intervalMilliseconds)
            {
                _pendingUpdateMilliseconds -= intervalMilliseconds;
                bool allowSnow = IsSnowAllowedAnywhere();
                _manager.Update(intervalMilliseconds / 1000.0, allowSnow);
                _ticksSinceSave++;

                if (_ticksSinceSave >= Math.Max(1, _config.AutoSaveEveryTicks))
                {
                    _ticksSinceSave = 0;
                    SaveState();
                }
            }

            SyncVisuals(false);
            PlayAmbientWeatherAudio();
        }

        [ModLoader.ModCallback(ModLoader.EModCallbackType.OnQuit, Namespace + ".OnQuit")]
        public static void OnQuit()
        {
            StopAllAmbientLoops(sendStopPackets: false);
            SaveState();

            try
            {
                _bridge.Dispose();
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Bridge dispose failed on quit: " + exception);
            }
        }

        public static void SetEnabled(bool enabled)
        {
            if (_config == null)
            {
                return;
            }

            _config.Enabled = enabled;
            WeatherConfig.Save(ConfigPath, _config);

            if (!enabled)
            {
                StopAllAmbientLoops(sendStopPackets: true);
                ForceWeather(WeatherKind.Clear);
            }

            WeatherLogger.Write("Weather enabled set to " + enabled);
            SyncVisuals(true);
        }

        public static void ForceWeather(WeatherKind kind)
        {
            if (_manager == null)
            {
                return;
            }

            _manager.ForceWeather(kind, IsSnowAllowedAnywhere());
            SaveState();
            SyncVisuals(true);
        }

        public static void RandomizeWeather()
        {
            if (_manager == null)
            {
                return;
            }

            _manager.SelectRandomWeather(IsSnowAllowedAnywhere());
            SaveState();
            SyncVisuals(true);
        }

        public static void SetExternalVisualTheme(string themeName)
        {
            _externalVisualTheme = string.IsNullOrWhiteSpace(themeName)
                ? string.Empty
                : themeName.Trim();
        }

        public static void ClearExternalVisualTheme()
        {
            _externalVisualTheme = string.Empty;
        }

        public static string GetExternalVisualTheme()
        {
            return _externalVisualTheme;
        }

        public static WeatherSnapshot GetSnapshot()
        {
            if (_manager == null)
            {
                return WeatherSnapshot.Empty;
            }

            return _manager.GetSnapshot();
        }

        public static WeatherConfig GetConfig()
        {
            return _config;
        }

        public static float GetSnowMinimumStandingHeight()
        {
            return _config != null && _config.SnowMinimumStandingHeight > 0f
                ? _config.SnowMinimumStandingHeight
                : 80f;
        }

        public static WeatherKind GetLocalWeatherKind(Players.Player player, WeatherKind currentWeather)
        {
            if (currentWeather == WeatherKind.Snow && ShouldReplaceSnowWithRain(player))
            {
                return WeatherKind.Rain;
            }

            return currentWeather;
        }

        public static string GetStatusText(Players.Player player)
        {
            WeatherSnapshot snapshot = GetSnapshot();
            bool isOnMountain = player != null && IsPlayerInMountainBiome(player);
            bool isInSnowZone = player != null && IsPlayerInSnowZone(player);
            float standingHeight = player != null ? player.PositionStanding.y : 0f;
            float snowMinimumHeight = GetSnowMinimumStandingHeight();
            WeatherKind localWeather = GetLocalWeatherKind(player, snapshot.CurrentWeather);
            WeatherDefinition currentDefinition = _config != null ? WeatherConfig.Find(_config, snapshot.CurrentWeather) : null;
            double secondsUntilRandom = Math.Max(0.0, snapshot.MinimumDurationSeconds - snapshot.ElapsedSeconds);
            string phaseText = snapshot.RandomTickActive
                ? string.Format("random tick {0:0.#}%/tick", currentDefinition != null ? currentDefinition.ChangeChancePerTickAfterMinimum * 100.0 : 0.0)
                : string.Format("locked {0:0}s", secondsUntilRandom);
            string weatherText = localWeather != snapshot.CurrentWeather
                ? string.Format("{0} (local {1})", snapshot.CurrentWeather, localWeather)
                : snapshot.CurrentWeather.ToString();

            return string.Format(
                "Weather: {0} | intensity {1:0.00} | phase {2} | hard cap {3:0}s | enabled={4} | mountain={5} | snowZone={6} | y={7:0.0}/{8:0.0} | next roll: {9}",
                weatherText,
                snapshot.CurrentIntensity,
                phaseText,
                snapshot.RemainingSeconds,
                snapshot.Enabled,
                isOnMountain,
                isInSnowZone,
                standingHeight,
                snowMinimumHeight,
                GetChanceSummary(snapshot.CurrentWeather, isInSnowZone));
        }

        public static Players.Player TryGetPrimaryPlayer()
        {
            List<Players.Player> players = Players.ConnectedPlayers;
            if (players == null)
            {
                return null;
            }

            for (int i = 0; i < players.Count; i++)
            {
                Players.Player player = players[i];
                if (player != null && player.IsConnectionReady)
                {
                    return player;
                }
            }

            return null;
        }

        public static bool IsPlayerInMountainBiome(Players.Player player)
        {
            return TryGetContainingMountainBiome(player, out _);
        }

        public static bool IsPlayerInSnowZone(Players.Player player)
        {
            if (!TryGetContainingMountainBiome(player, out _))
            {
                return false;
            }

            return player.PositionStanding.y >= GetSnowMinimumStandingHeight();
        }

        private static bool TryGetContainingMountainBiome(Players.Player player, out BiomeLocation containingMountainBiome)
        {
            containingMountainBiome = default(BiomeLocation);
            if (player == null || ServerManager.TerrainGenerator == null)
            {
                return false;
            }

            try
            {
                BiomeScratch.Clear();
                ServerManager.TerrainGenerator.GetMetaBiomeLocations(player.PositionVoxelStanding, BiomeScratch);
                if (BiomeScratch.Count == 0)
                {
                    return false;
                }

                int voxelX = player.PositionVoxelStanding.x;
                int voxelZ = player.PositionVoxelStanding.z;
                for (int i = 0; i < BiomeScratch.Count; i++)
                {
                    BiomeLocation location = BiomeScratch[i];
                    if (location.Type != EBiomeType.Mountain)
                    {
                        continue;
                    }

                    float minX = Mathf.Min(location.Minimum.x, location.Maximum.x);
                    float maxX = Mathf.Max(location.Minimum.x, location.Maximum.x);
                    float minZ = Mathf.Min(location.Minimum.y, location.Maximum.y);
                    float maxZ = Mathf.Max(location.Minimum.y, location.Maximum.y);

                    if (voxelX >= minX && voxelX <= maxX &&
                        voxelZ >= minZ && voxelZ <= maxZ)
                    {
                        containingMountainBiome = location;
                        return true;
                    }
                }
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Mountain biome check failed: " + exception);
            }

            return false;
        }

        private static void EnsureVisualBridge()
        {
            if (!(_bridge is NullWeatherVisualBridge))
            {
                return;
            }

            if (_attemptedBridgeCreation && Players.GetPauseState())
            {
                return;
            }

            _attemptedBridgeCreation = true;
            try
            {
                _bridge?.Dispose();
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Existing bridge dispose failed: " + exception);
            }

            try
            {
                _bridge = UnityWeatherVisualBridge.TryCreate(_config) ?? new NullWeatherVisualBridge();
                WeatherLogger.Write("Visual bridge initialized: " + _bridge.GetType().Name);
            }
            catch (Exception exception)
            {
                _bridge = new NullWeatherVisualBridge();
                WeatherLogger.Write("Visual bridge init failed: " + exception);
            }
        }

        private static void SyncVisuals(bool force)
        {
            if (_manager == null || _config == null)
            {
                return;
            }

            if (Players.GetPauseState())
            {
                return;
            }

            WeatherSnapshot snapshot = _manager.GetSnapshot();
            if (force || snapshot.ChangeVersion != _lastAppliedChangeVersion)
            {
                _lastAppliedChangeVersion = snapshot.ChangeVersion;
                _lastAppliedSoundChangeVersion = snapshot.ChangeVersion;
                _nextAmbientAudioAtSecond = snapshot.TotalElapsedSeconds + 1;
                WeatherWorldEffects.OnWeatherChanged(_config, snapshot);
                _bridge.Apply(snapshot);
            }

            WeatherWorldEffects.Update(_config, snapshot);
            _bridge.Apply(snapshot);

            if (snapshot.LightningVersion != _lastAppliedLightningVersion)
            {
                _lastAppliedLightningVersion = snapshot.LightningVersion;
                WeatherWorldEffects.TriggerLightning(_config, snapshot);
                _bridge.TriggerLightning(snapshot);
                PlayThunderAudio();
            }
        }

        private static void PlayAmbientWeatherAudio()
        {
            if (_config == null || _config.Audio == null || !_config.Audio.Enabled || _manager == null)
            {
                StopAllAmbientLoops(sendStopPackets: true);
                return;
            }

            WeatherSnapshot snapshot = _manager.GetSnapshot();
            if (!snapshot.Enabled)
            {
                StopAllAmbientLoops(sendStopPackets: true);
                return;
            }

            UpdateAmbientWeatherLoops(snapshot);

            if (snapshot.CurrentWeather != WeatherKind.Fog)
            {
                _nextAmbientAudioAtSecond = -1;
                return;
            }

            if (snapshot.ChangeVersion != _lastAppliedSoundChangeVersion)
            {
                _lastAppliedSoundChangeVersion = snapshot.ChangeVersion;
                _nextAmbientAudioAtSecond = snapshot.TotalElapsedSeconds + 1;
            }

            if (_nextAmbientAudioAtSecond >= 0 && snapshot.TotalElapsedSeconds < _nextAmbientAudioAtSecond)
            {
                return;
            }

            string clipName = _config.Audio.FogClipName;
            int intervalSeconds = _config.Audio.FogClipIntervalSeconds;

            if (string.IsNullOrEmpty(clipName) || intervalSeconds <= 0)
            {
                return;
            }

            if (TrySendAudioToPlayers(clipName))
            {
                int intensityReduction = Mathf.RoundToInt((float)snapshot.CurrentIntensity * 2f);
                _nextAmbientAudioAtSecond = snapshot.TotalElapsedSeconds + Math.Max(2, intervalSeconds - intensityReduction);
            }
            else
            {
                _nextAmbientAudioAtSecond = snapshot.TotalElapsedSeconds + 3;
            }
        }

        private static void UpdateAmbientWeatherLoops(WeatherSnapshot snapshot)
        {
            List<Players.Player> players = Players.ConnectedPlayers;
            if (players == null || players.Count == 0)
            {
                AmbientLoopStates.Clear();
                return;
            }

            HashSet<int> connectedPlayerKeys = new HashSet<int>();
            long nowSecond = snapshot.TotalElapsedSeconds;

            for (int i = 0; i < players.Count; i++)
            {
                Players.Player player = players[i];
                if (player == null || !player.IsConnectionReady)
                {
                    continue;
                }

                int playerKey = GetPlayerKey(player);
                connectedPlayerKeys.Add(playerKey);

                WeatherKind localWeather = GetLocalWeatherKind(player, snapshot.CurrentWeather);
                bool shouldPlayLoop =
                    (localWeather == WeatherKind.Rain || localWeather == WeatherKind.Storm) &&
                    WeatherWorldEffects.IsPlayerExposedToSky(player);

                if (!shouldPlayLoop)
                {
                    StopAmbientLoop(playerKey, player, sendStopPacket: true);
                    continue;
                }

                string clipName = localWeather == WeatherKind.Storm
                    ? _config.Audio.StormWindClipName
                    : _config.Audio.RainClipName;
                int intervalSeconds = localWeather == WeatherKind.Storm
                    ? _config.Audio.StormWindIntervalSeconds
                    : _config.Audio.RainClipIntervalSeconds;

                if (string.IsNullOrEmpty(clipName) || intervalSeconds <= 0)
                {
                    StopAmbientLoop(playerKey, player, sendStopPacket: true);
                    continue;
                }

                if (!AudioManager.TryGetIndex(clipName, out AudioManager.AudioClipIndex clipIndex))
                {
                    StopAmbientLoop(playerKey, player, sendStopPacket: true);
                    continue;
                }

                if (AmbientLoopStates.TryGetValue(playerKey, out AmbientLoopState loopState))
                {
                    bool sameLoop =
                        loopState.Weather == localWeather &&
                        string.Equals(loopState.ClipName, clipName, StringComparison.Ordinal);

                    if (sameLoop)
                    {
                        continue;
                    }

                    StopAmbientLoop(playerKey, player, sendStopPacket: true);
                }

                StartAmbientLoop(playerKey, player, clipIndex, clipName, localWeather, intervalSeconds);
            }

            List<int> staleKeys = new List<int>();
            foreach (KeyValuePair<int, AmbientLoopState> pair in AmbientLoopStates)
            {
                if (!connectedPlayerKeys.Contains(pair.Key))
                {
                    staleKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < staleKeys.Count; i++)
            {
                AmbientLoopStates.Remove(staleKeys[i]);
            }
        }

        private static void StartAmbientLoop(
            int playerKey,
            Players.Player player,
            AudioManager.AudioClipIndex clipIndex,
            string clipName,
            WeatherKind weather,
            int intervalSeconds)
        {
            try
            {
                AudioManager.AudioClipPlayingID playingId = AudioManager.AudioClipPlayingID.GenerateNew();
                int loopLengthMilliseconds = Math.Max(2000, intervalSeconds * 1000);
                AudioManager.SendPlayLoopPacket(player, player.PositionStanding, clipIndex, playingId, 0, loopLengthMilliseconds);

                AmbientLoopStates[playerKey] = new AmbientLoopState
                {
                    ClipName = clipName,
                    ClipIndex = clipIndex,
                    PlayingId = playingId,
                    Weather = weather
                };
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Ambient loop start failed for '" + clipName + "': " + exception.Message);
                AmbientLoopStates.Remove(playerKey);
            }
        }

        private static void StopAmbientLoop(int playerKey, Players.Player player, bool sendStopPacket)
        {
            if (!AmbientLoopStates.TryGetValue(playerKey, out AmbientLoopState loopState))
            {
                return;
            }

            try
            {
                if (sendStopPacket && player != null && player.IsConnectionReady)
                {
                    AudioManager.Stop(player.PositionStanding, loopState.ClipIndex, loopState.PlayingId);
                }
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Ambient loop stop failed for '" + loopState.ClipName + "': " + exception.Message);
            }

            AmbientLoopStates.Remove(playerKey);
        }

        private static void StopAllAmbientLoops(bool sendStopPackets)
        {
            if (AmbientLoopStates.Count == 0)
            {
                return;
            }

            Dictionary<int, Players.Player> playersByKey = new Dictionary<int, Players.Player>();
            List<Players.Player> players = Players.ConnectedPlayers;
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    Players.Player player = players[i];
                    if (player == null || !player.IsConnectionReady)
                    {
                        continue;
                    }

                    playersByKey[GetPlayerKey(player)] = player;
                }
            }

            List<int> keys = new List<int>(AmbientLoopStates.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                Players.Player player = null;
                playersByKey.TryGetValue(keys[i], out player);
                StopAmbientLoop(keys[i], player, sendStopPackets);
            }

            AmbientLoopStates.Clear();
        }

        private static void PlayThunderAudio()
        {
            if (_config == null || _config.Audio == null || !_config.Audio.Enabled)
            {
                return;
            }

            if (string.IsNullOrEmpty(_config.Audio.ThunderClipName))
            {
                return;
            }

            TrySendAudioToPlayers(_config.Audio.ThunderClipName);
        }

        private static bool TrySendAudioToPlayers(string clipName)
        {
            if (string.IsNullOrEmpty(clipName))
            {
                return false;
            }

            bool sentAny = false;
            List<Players.Player> players = Players.ConnectedPlayers;
            if (players == null)
            {
                return false;
            }

            for (int i = 0; i < players.Count; i++)
            {
                Players.Player player = players[i];
                if (player == null || !player.IsConnectionReady)
                {
                    continue;
                }

                try
                {
                    AudioManager.SendAudio(player, clipName);
                    sentAny = true;
                }
                catch (Exception exception)
                {
                    WeatherLogger.Write("Audio send failed for clip '" + clipName + "': " + exception.Message);
                }
            }

            return sentAny;
        }

        private static bool IsSnowAllowedAnywhere()
        {
            List<Players.Player> players = Players.ConnectedPlayers;
            if (players == null || players.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < players.Count; i++)
            {
                Players.Player player = players[i];
                if (player != null && player.IsConnectionReady && IsPlayerInSnowZone(player))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ShouldReplaceSnowWithRain(Players.Player player)
        {
            if (player == null || !player.IsConnectionReady)
            {
                return false;
            }

            if (!IsPlayerInMountainBiome(player))
            {
                return true;
            }

            return player.PositionStanding.y < GetSnowMinimumStandingHeight();
        }

        private static int GetPlayerKey(Players.Player player)
        {
            return player != null ? player.ID.ID.ID : -1;
        }

        private static string GetChanceSummary(WeatherKind currentWeather, bool allowSnow)
        {
            if (_config == null || _config.Definitions == null || _config.Definitions.Count == 0)
            {
                return "n/a";
            }

            int totalWeight = 0;
            for (int i = 0; i < _config.Definitions.Count; i++)
            {
                WeatherDefinition definition = _config.Definitions[i];
                if (definition == null || definition.Weight <= 0)
                {
                    continue;
                }

                if (definition.RequiresMountainBiome && !allowSnow)
                {
                    continue;
                }

                if (!definition.CanRepeat && definition.Kind == currentWeather)
                {
                    continue;
                }

                totalWeight += definition.Weight;
            }

            if (totalWeight <= 0)
            {
                return "n/a";
            }

            List<string> parts = new List<string>();
            for (int i = 0; i < _config.Definitions.Count; i++)
            {
                WeatherDefinition definition = _config.Definitions[i];
                if (definition == null || definition.Weight <= 0)
                {
                    continue;
                }

                if (definition.RequiresMountainBiome && !allowSnow)
                {
                    continue;
                }

                if (!definition.CanRepeat && definition.Kind == currentWeather)
                {
                    continue;
                }

                double chance = (definition.Weight * 100.0) / totalWeight;
                parts.Add(string.Format("{0} {1:0.#}%", definition.Kind, chance));
            }

            return string.Join(", ", parts.ToArray());
        }

        private static void TryLoadOptionalAudioPatch()
        {
            if (string.IsNullOrEmpty(ModFolder))
            {
                return;
            }

            string audioPatchPath = Path.Combine(ModFolder, "weatheraudio.json");
            if (!File.Exists(audioPatchPath))
            {
                return;
            }

            try
            {
                AudioManager.QueueAudioPatchFile(audioPatchPath, 100);
                WeatherLogger.Write("Loaded optional audio patch: " + audioPatchPath);
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Audio patch load failed: " + exception);
            }
        }

        private static void SaveState()
        {
            try
            {
                if (_manager != null)
                {
                    WeatherPersistence.SaveState(StatePath, _manager.GetStateForSave());
                }
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("SaveState exception: " + exception);
            }
        }

        private static long GetNowMilliseconds()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private sealed class AmbientLoopState
        {
            public string ClipName;
            public AudioManager.AudioClipIndex ClipIndex;
            public AudioManager.AudioClipPlayingID PlayingId;
            public WeatherKind Weather;
        }
    }
}
