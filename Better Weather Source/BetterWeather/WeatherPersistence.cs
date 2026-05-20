using System;
using System.IO;
using Newtonsoft.Json;

namespace BetterWeather
{
    public static class WeatherPersistence
    {
        private static readonly JsonSerializerSettings SerializerSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore
        };

        public static WeatherRuntimeState LoadState(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new WeatherRuntimeState();
            }

            try
            {
                string json = File.ReadAllText(path);
                WeatherRuntimeState state = JsonConvert.DeserializeObject<WeatherRuntimeState>(json);
                return state ?? new WeatherRuntimeState();
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("LoadState failed: " + exception);
                return new WeatherRuntimeState();
            }
        }

        public static void SaveState(string path, WeatherRuntimeState state)
        {
            if (string.IsNullOrEmpty(path) || state == null)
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

                string json = JsonConvert.SerializeObject(state, SerializerSettings);
                File.WriteAllText(path, json);
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("SaveState failed: " + exception);
            }
        }
    }
}
