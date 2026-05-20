using System;
using UnityEngine;

namespace BetterWeather
{
    public interface IWeatherVisualBridge : IDisposable
    {
        void Apply(WeatherSnapshot snapshot);
        void TriggerLightning(WeatherSnapshot snapshot);
    }

    public sealed class NullWeatherVisualBridge : IWeatherVisualBridge
    {
        public void Apply(WeatherSnapshot snapshot)
        {
        }

        public void TriggerLightning(WeatherSnapshot snapshot)
        {
        }

        public void Dispose()
        {
        }
    }

    public sealed class UnityWeatherVisualBridge : IWeatherVisualBridge
    {
        private readonly WeatherVisualController _controller;

        private UnityWeatherVisualBridge(WeatherVisualController controller)
        {
            _controller = controller;
        }

        public static IWeatherVisualBridge TryCreate(WeatherConfig config)
        {
            if (config == null || config.Visuals == null || !config.Visuals.EnableVisuals)
            {
                return new NullWeatherVisualBridge();
            }

            try
            {
                UnityWrapper wrapper = UnityWrapper.Instance;
                if (wrapper == null)
                {
                    return new NullWeatherVisualBridge();
                }

                Camera[] cameras = UnityEngine.Object.FindObjectsOfType<Camera>();
                WeatherLogger.Write(
                    string.Format(
                        "Visual bridge create attempt | wrapper={0} | mainCamera={1} | cameras={2}",
                        true,
                        Camera.main != null,
                        cameras != null ? cameras.Length : 0));

                WeatherVisualController controller = UnityEngine.Object.FindObjectOfType<WeatherVisualController>();
                if (controller == null)
                {
                    GameObject root = new GameObject("BetterWeatherVisuals");
                    UnityEngine.Object.DontDestroyOnLoad(root);
                    controller = root.AddComponent<WeatherVisualController>();
                }

                controller.Initialize(config.Visuals);
                return new UnityWeatherVisualBridge(controller);
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Failed to create visual bridge: " + exception);
                return new NullWeatherVisualBridge();
            }
        }

        public void Apply(WeatherSnapshot snapshot)
        {
            if (_controller != null)
            {
                _controller.Apply(snapshot);
            }
        }

        public void TriggerLightning(WeatherSnapshot snapshot)
        {
            if (_controller != null)
            {
                _controller.TriggerLightning(snapshot);
            }
        }

        public void Dispose()
        {
            if (_controller == null)
            {
                return;
            }

            try
            {
                _controller.RestoreDefaultsAndCleanup();
                UnityEngine.Object.Destroy(_controller.gameObject);
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Visual bridge dispose failed: " + exception);
            }
        }
    }
}
