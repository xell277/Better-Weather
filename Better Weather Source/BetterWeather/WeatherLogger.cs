using System.IO;

namespace BetterWeather
{
    public static class WeatherLogger
    {
        public static void Initialize(string logPath)
        {
            try
            {
                if (!string.IsNullOrEmpty(logPath) && File.Exists(logPath))
                {
                    File.Delete(logPath);
                }
            }
            catch
            {
            }
        }

        public static void Write(string message)
        {
        }
    }
}
