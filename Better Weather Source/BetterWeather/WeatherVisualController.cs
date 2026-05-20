using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace BetterWeather
{
    public sealed class WeatherVisualController : MonoBehaviour
    {
        private WeatherVisualSettings _settings;
        private WeatherSnapshot _snapshot;
        private bool _initialized;
        private bool _savedDefaults;
        private bool _defaultFogEnabled;
        private FogMode _defaultFogMode;
        private float _defaultFogDensity;
        private Color _defaultFogColor;
        private Color _defaultAmbientLight;
        private float _defaultAmbientIntensity;
        private float _defaultReflectionIntensity;
        private Light _defaultSun;
        private float _defaultSunIntensity;
        private Material _defaultSkyboxMaterial;
        private Material _runtimeSkyboxMaterial;
        private ParticleSystem _rainSystem;
        private ParticleSystem _snowSystem;
        private MeshRenderer _rainOverlayRenderer;
        private MeshRenderer _snowOverlayRenderer;
        private Canvas _overlayCanvas;
        private RawImage _rainOverlayImage;
        private RawImage _snowOverlayImage;
        private Image _darkenOverlayImage;
        private Light _lightningLight;
        private float _lightningRemainingSeconds;
        private float _rainOverlayScroll;
        private float _snowOverlayScroll;
        private Material _rainMaterial;
        private Material _snowMaterial;
        private Material _rainOverlayMaterial;
        private Material _snowOverlayMaterial;
        private Texture2D _rainTexture;
        private Texture2D _snowTexture;
        private WeatherCameraRenderHook _cameraHook;
        private readonly List<Light> _trackedDirectionalLights = new List<Light>();
        private readonly List<float> _trackedDirectionalLightIntensities = new List<float>();

        public void Initialize(WeatherVisualSettings settings)
        {
            _settings = settings ?? WeatherVisualSettings.CreateDefault();
            WeatherVisualSettings.EnsureDefaults(_settings);
            SaveDefaults();

            if (_initialized)
            {
                return;
            }

            _initialized = true;
            _rainMaterial = CreateParticleMaterial("rain", CreateRainParticleTexture, out _rainTexture);
            _snowMaterial = CreateParticleMaterial("snow", CreateSnowParticleTexture, out _snowTexture);
            _rainOverlayMaterial = CreateOverlayMaterial("rain", _rainTexture);
            _snowOverlayMaterial = CreateOverlayMaterial("snow", _snowTexture);
            _rainSystem = CreateRainSystem();
            _snowSystem = CreateSnowSystem();
            _rainOverlayRenderer = CreateOverlayRenderer("RainOverlay", _rainOverlayMaterial);
            _snowOverlayRenderer = CreateOverlayRenderer("SnowOverlay", _snowOverlayMaterial);
            _overlayCanvas = CreateOverlayCanvas();
            _lightningLight = CreateLightningLight();
            Apply(WeatherSnapshot.Empty);
        }

        public void Apply(WeatherSnapshot snapshot)
        {
            _snapshot = snapshot;
            SaveDefaults();
            WeatherLogger.Write(
                string.Format(
                    "Apply visuals | weather={0} | intensity={1:0.00} | enabled={2} | mainCamera={3}",
                    snapshot.CurrentWeather,
                    snapshot.CurrentIntensity,
                    snapshot.Enabled,
                    Camera.main != null));
            UpdateParticleState(true);
            UpdateRenderSettings(0f);
            UpdateOverlayState(Camera.main, 0f);
        }

        public void TriggerLightning(WeatherSnapshot snapshot)
        {
            if (!_initialized || _settings == null || !_settings.EnableVisuals)
            {
                return;
            }

            if (!snapshot.Enabled || snapshot.CurrentWeather != WeatherKind.Storm)
            {
                return;
            }

            _lightningRemainingSeconds = Mathf.Max(
                _lightningRemainingSeconds,
                Mathf.Max(0.05f, _settings.LightningFlashDurationSeconds));
        }

        public void RestoreDefaultsAndCleanup()
        {
            RestoreDefaults();
        }

        public void HandleCameraPreCull(Camera camera)
        {
            if (!_initialized || _settings == null || !_settings.EnableVisuals || camera == null)
            {
                return;
            }

            UpdateAnchorTransform(camera.transform.position, camera.transform.forward);
            UpdateParticleState(false);
            UpdateRenderSettings(0f);
            UpdateOverlayState(camera, 0f);
        }

        private void LateUpdate()
        {
            if (!_initialized || _settings == null || !_settings.EnableVisuals)
            {
                return;
            }

            EnsureCameraHook();
            if (TryGetAnchorPose(out Vector3 anchorPosition, out Vector3 anchorForward))
            {
                UpdateAnchorTransform(anchorPosition, anchorForward);
            }

            UpdateParticleState(false);
            UpdateRenderSettings(Time.deltaTime);
            UpdateOverlayState(Camera.main, Time.deltaTime);
        }

        private ParticleSystem CreateRainSystem()
        {
            GameObject go = new GameObject("RainParticles");
            go.transform.SetParent(transform, false);

            ParticleSystem system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3200;
            main.startLifetime = 1.35f;
            main.startSpeed = 28f;
            main.startSize = 0.18f;
            main.startColor = new Color(0.82f, 0.9f, 1f, 0.98f);
            main.gravityModifier = 0.65f;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(_settings.ParticleRadius * 2f, 9f, _settings.ParticleRadius * 2f);

            ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 24f;
            renderer.velocityScale = 0.85f;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.minParticleSize = 0.0005f;
            renderer.maxParticleSize = 0.45f;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            if (_rainMaterial != null)
            {
                renderer.sharedMaterial = _rainMaterial;
            }

            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return system;
        }

        private ParticleSystem CreateSnowSystem()
        {
            GameObject go = new GameObject("SnowParticles");
            go.transform.SetParent(transform, false);

            ParticleSystem system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 2200;
            main.startLifetime = 5f;
            main.startSpeed = 2.8f;
            main.startSize = 0.3f;
            main.startColor = new Color(1f, 1f, 1f, 0.98f);
            main.gravityModifier = 0.1f;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(_settings.ParticleRadius * 2f, 8f, _settings.ParticleRadius * 2f);

            ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.minParticleSize = 0.0005f;
            renderer.maxParticleSize = 0.5f;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            if (_snowMaterial != null)
            {
                renderer.sharedMaterial = _snowMaterial;
            }

            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return system;
        }

        private MeshRenderer CreateOverlayRenderer(string overlayName, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = overlayName;
            go.transform.SetParent(transform, false);

            Component collider = go.GetComponent("Collider");
            if (collider != null)
            {
                Destroy(collider);
            }

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.enabled = false;
                if (material != null)
                {
                    renderer.sharedMaterial = material;
                }
            }

            return renderer;
        }

        private Canvas CreateOverlayCanvas()
        {
            GameObject root = new GameObject("WeatherOverlayCanvas");
            root.transform.SetParent(transform, false);

            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32760;

            _darkenOverlayImage = CreateFullScreenImage(root.transform, "DarkenOverlay");
            _rainOverlayImage = CreateFullScreenRawImage(root.transform, "RainOverlayUI", _rainTexture);
            _snowOverlayImage = CreateFullScreenRawImage(root.transform, "SnowOverlayUI", _snowTexture);

            WeatherLogger.Write("Created weather overlay canvas");
            return canvas;
        }

        private static RawImage CreateFullScreenRawImage(Transform parent, string objectName, Texture texture)
        {
            GameObject go = new GameObject(objectName);
            go.transform.SetParent(parent, false);

            RawImage image = go.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.texture = texture;
            image.color = new Color(1f, 1f, 1f, 0f);

            RectTransform rectTransform = image.rectTransform;
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
            return image;
        }

        private static Image CreateFullScreenImage(Transform parent, string objectName)
        {
            GameObject go = new GameObject(objectName);
            go.transform.SetParent(parent, false);

            Image image = go.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = new Color(0f, 0f, 0f, 0f);

            RectTransform rectTransform = image.rectTransform;
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
            return image;
        }

        private Light CreateLightningLight()
        {
            GameObject go = new GameObject("LightningFlash");
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(50f, -30f, 0f);

            Light lightComponent = go.AddComponent<Light>();
            lightComponent.type = LightType.Directional;
            lightComponent.color = new Color(0.82f, 0.92f, 1f, 1f);
            lightComponent.intensity = 0f;
            lightComponent.shadows = LightShadows.None;
            lightComponent.enabled = false;
            return lightComponent;
        }

        private void UpdateParticleState(bool immediateClear)
        {
            float intensity = Mathf.Clamp01((float)_snapshot.CurrentIntensity);
            Players.Player player = WeatherModEntry.TryGetPrimaryPlayer();
            WeatherKind localWeather = WeatherModEntry.GetLocalWeatherKind(player, _snapshot.CurrentWeather);
            bool enableRain = _snapshot.Enabled && (localWeather == WeatherKind.Rain || localWeather == WeatherKind.Storm);
            bool enableSnow = _snapshot.Enabled && localWeather == WeatherKind.Snow;

            ConfigureRain(intensity, enableRain, immediateClear);
            ConfigureSnow(intensity, enableSnow, immediateClear);
        }

        private void ConfigureRain(float intensity, bool enabled, bool immediateClear)
        {
            if (_rainSystem == null)
            {
                return;
            }

            ParticleSystem.MainModule main = _rainSystem.main;
            main.startLifetime = Mathf.Lerp(1f, 1.45f, intensity);
            main.startSpeed = Mathf.Lerp(21f, 34f, intensity);
            main.startSize = Mathf.Lerp(0.14f, 0.24f, intensity);

            ParticleSystem.EmissionModule emission = _rainSystem.emission;
            emission.rateOverTime = enabled
                ? Mathf.Lerp(_settings.RainEmissionBase * 1.1f, _settings.RainEmissionMax * 1.6f, intensity)
                : 0f;

            if (enabled)
            {
                if (!_rainSystem.isPlaying)
                {
                    _rainSystem.Play(true);
                }
            }
            else if (_rainSystem.isPlaying)
            {
                _rainSystem.Stop(
                    true,
                    immediateClear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private void ConfigureSnow(float intensity, bool enabled, bool immediateClear)
        {
            if (_snowSystem == null)
            {
                return;
            }

            ParticleSystem.MainModule main = _snowSystem.main;
            main.startLifetime = Mathf.Lerp(4f, 6f, intensity);
            main.startSpeed = Mathf.Lerp(2.2f, 5f, intensity);
            main.startSize = Mathf.Lerp(0.26f, 0.38f, intensity);

            ParticleSystem.EmissionModule emission = _snowSystem.emission;
            emission.rateOverTime = enabled
                ? Mathf.Lerp(_settings.SnowEmissionBase * 1.15f, _settings.SnowEmissionMax * 1.8f, intensity)
                : 0f;

            if (enabled)
            {
                if (!_snowSystem.isPlaying)
                {
                    _snowSystem.Play(true);
                }
            }
            else if (_snowSystem.isPlaying)
            {
                _snowSystem.Stop(
                    true,
                    immediateClear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private void UpdateOverlayState(Camera camera, float deltaTime)
        {
            float intensity = Mathf.Clamp01((float)_snapshot.CurrentIntensity);
            Players.Player player = WeatherModEntry.TryGetPrimaryPlayer();
            WeatherKind localWeather = WeatherModEntry.GetLocalWeatherKind(player, _snapshot.CurrentWeather);
            bool rainLike = _snapshot.Enabled && (localWeather == WeatherKind.Rain || localWeather == WeatherKind.Storm);
            bool snowLike = _snapshot.Enabled && localWeather == WeatherKind.Snow;

            _rainOverlayScroll = Mathf.Repeat(_rainOverlayScroll + (Mathf.Max(0f, deltaTime) * Mathf.Lerp(0.35f, 1.25f, intensity)), 1f);
            _snowOverlayScroll = Mathf.Repeat(_snowOverlayScroll + (Mathf.Max(0f, deltaTime) * Mathf.Lerp(0.04f, 0.12f, intensity)), 1f);

            UpdateOverlayRenderer(
                _rainOverlayRenderer,
                _rainOverlayMaterial,
                camera,
                rainLike,
                localWeather == WeatherKind.Storm ? Mathf.Lerp(0.1f, 0.24f, intensity) : Mathf.Lerp(0.06f, 0.16f, intensity),
                7f,
                6f,
                9f,
                _rainOverlayScroll);

            UpdateOverlayRenderer(
                _snowOverlayRenderer,
                _snowOverlayMaterial,
                camera,
                snowLike,
                Mathf.Lerp(0.05f, 0.16f, intensity),
                8f,
                3.5f,
                4.5f,
                _snowOverlayScroll);

            UpdateOverlayCanvas(localWeather, intensity);
        }

        private void UpdateOverlayCanvas(WeatherKind localWeather, float intensity)
        {
            bool rainLike = _snapshot.Enabled && (localWeather == WeatherKind.Rain || localWeather == WeatherKind.Storm);
            bool snowLike = _snapshot.Enabled && localWeather == WeatherKind.Snow;
            string externalTheme = WeatherModEntry.GetExternalVisualTheme();

            if (_rainOverlayImage != null)
            {
                _rainOverlayImage.enabled = rainLike;
                _rainOverlayImage.color = new Color(1f, 1f, 1f, localWeather == WeatherKind.Storm ? Mathf.Lerp(0.22f, 0.45f, intensity) : Mathf.Lerp(0.14f, 0.32f, intensity));
                _rainOverlayImage.uvRect = new Rect(0f, _rainOverlayScroll * -2.5f, 7f, 11f);
            }

            if (_snowOverlayImage != null)
            {
                _snowOverlayImage.enabled = snowLike;
                _snowOverlayImage.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.1f, 0.24f, intensity));
                _snowOverlayImage.uvRect = new Rect(0f, _snowOverlayScroll * -0.5f, 4.5f, 6f);
            }

            if (_darkenOverlayImage != null)
            {
                Color color = new Color(0f, 0f, 0f, 0f);
                switch (localWeather)
                {
                    case WeatherKind.Rain:
                        color = new Color(0.18f, 0.22f, 0.28f, Mathf.Lerp(0.04f, 0.12f, intensity));
                        break;
                    case WeatherKind.Storm:
                        color = new Color(0.07f, 0.1f, 0.16f, Mathf.Lerp(0.12f, 0.28f, intensity));
                        break;
                    case WeatherKind.Fog:
                        color = new Color(0.72f, 0.74f, 0.76f, Mathf.Lerp(0.03f, 0.1f, intensity));
                        break;
                    case WeatherKind.Snow:
                        color = new Color(0.86f, 0.9f, 0.96f, Mathf.Lerp(0.02f, 0.07f, intensity));
                        break;
                }

                ApplyExternalOverlayTheme(externalTheme, intensity, ref color);
                _darkenOverlayImage.enabled = _snapshot.Enabled && (localWeather != WeatherKind.Clear || !string.IsNullOrWhiteSpace(externalTheme));
                _darkenOverlayImage.color = color;
            }
        }

        private static void ApplyExternalOverlayTheme(string themeName, float intensity, ref Color color)
        {
            if (string.IsNullOrWhiteSpace(themeName))
            {
                return;
            }

            Color themeColor;
            float alpha;

            switch (themeName.Trim())
            {
                case "BloodMoon":
                    themeColor = new Color(0.55f, 0.06f, 0.08f, 1f);
                    alpha = Mathf.Lerp(0.12f, 0.24f, intensity);
                    break;
                case "PlagueFog":
                    themeColor = new Color(0.32f, 0.45f, 0.14f, 1f);
                    alpha = Mathf.Lerp(0.1f, 0.2f, intensity);
                    break;
                case "ArcaneStorm":
                    themeColor = new Color(0.22f, 0.08f, 0.5f, 1f);
                    alpha = Mathf.Lerp(0.12f, 0.24f, intensity);
                    break;
                case "Horde":
                    themeColor = new Color(0.36f, 0.2f, 0.12f, 1f);
                    alpha = Mathf.Lerp(0.1f, 0.18f, intensity);
                    break;
                case "BloodMoonAftermath":
                    themeColor = new Color(0.44f, 0.14f, 0.16f, 1f);
                    alpha = Mathf.Lerp(0.06f, 0.12f, intensity);
                    break;
                case "PlagueFogAftermath":
                    themeColor = new Color(0.46f, 0.56f, 0.22f, 1f);
                    alpha = Mathf.Lerp(0.05f, 0.1f, intensity);
                    break;
                case "ArcaneStormAftermath":
                    themeColor = new Color(0.36f, 0.26f, 0.64f, 1f);
                    alpha = Mathf.Lerp(0.06f, 0.12f, intensity);
                    break;
                case "HordeAftermath":
                    themeColor = new Color(0.48f, 0.34f, 0.24f, 1f);
                    alpha = Mathf.Lerp(0.05f, 0.1f, intensity);
                    break;
                default:
                    return;
            }

            color = Color.Lerp(color, themeColor, 0.72f);
            color.a = Mathf.Max(color.a, alpha);
        }

        private void UpdateRenderSettings(float deltaTime)
        {
            SaveDefaults();

            if (!_snapshot.Enabled)
            {
                RestoreDefaults();
                return;
            }

            float intensity = Mathf.Clamp01((float)_snapshot.CurrentIntensity);
            Players.Player player = WeatherModEntry.TryGetPrimaryPlayer();
            WeatherKind localWeather = WeatherModEntry.GetLocalWeatherKind(player, _snapshot.CurrentWeather);
            float lerpFactor = deltaTime <= 0f
                ? 1f
                : 1f - Mathf.Exp(-_settings.WeatherTransitionSpeed * deltaTime);

            bool targetFogEnabled = _defaultFogEnabled || localWeather != WeatherKind.Clear;
            float targetFogDensity = _defaultFogDensity;
            Color targetFogColor = _defaultFogColor;
            Color targetAmbientLight = _defaultAmbientLight;
            float targetAmbientIntensity = _defaultAmbientIntensity;
            float targetSunIntensity = _defaultSunIntensity;
            float targetReflectionIntensity = _defaultReflectionIntensity;

            switch (localWeather)
            {
                case WeatherKind.Rain:
                    targetFogDensity = Mathf.Max(_defaultFogDensity, _settings.RainFogDensity * Mathf.Lerp(0.65f, 1.2f, intensity));
                    targetFogColor = Color.Lerp(_defaultFogColor, new Color(0.57f, 0.62f, 0.69f), 0.55f + (0.2f * intensity));
                    targetAmbientLight = Color.Lerp(_defaultAmbientLight, new Color(0.67f, 0.72f, 0.79f), 0.22f + (0.08f * intensity));
                    targetAmbientIntensity = _defaultAmbientIntensity * Mathf.Lerp(0.92f, 0.72f, intensity);
                    targetSunIntensity = _defaultSunIntensity * Mathf.Lerp(0.9f, 0.68f, intensity);
                    targetReflectionIntensity = _defaultReflectionIntensity * Mathf.Lerp(0.92f, 0.7f, intensity);
                    break;
                case WeatherKind.Storm:
                    targetFogDensity = Mathf.Max(_defaultFogDensity, _settings.StormFogDensity * Mathf.Lerp(0.75f, 1.35f, intensity));
                    targetFogColor = Color.Lerp(_defaultFogColor, new Color(0.34f, 0.38f, 0.46f), 0.7f + (0.2f * intensity));
                    targetAmbientLight = Color.Lerp(_defaultAmbientLight, new Color(0.45f, 0.5f, 0.57f), 0.4f + (0.2f * intensity));
                    targetAmbientIntensity = _defaultAmbientIntensity * Mathf.Lerp(0.78f, 0.45f, intensity);
                    targetSunIntensity = _defaultSunIntensity * Mathf.Lerp(0.75f, 0.3f, intensity);
                    targetReflectionIntensity = _defaultReflectionIntensity * Mathf.Lerp(0.75f, 0.35f, intensity);
                    break;
                case WeatherKind.Fog:
                    targetFogDensity = Mathf.Max(_defaultFogDensity, _settings.FogFogDensity * Mathf.Lerp(0.65f, 1.15f, intensity));
                    targetFogColor = Color.Lerp(_defaultFogColor, new Color(0.75f, 0.78f, 0.8f), 0.6f + (0.18f * intensity));
                    targetAmbientLight = Color.Lerp(_defaultAmbientLight, new Color(0.8f, 0.82f, 0.84f), 0.18f + (0.08f * intensity));
                    targetAmbientIntensity = _defaultAmbientIntensity * Mathf.Lerp(0.95f, 0.8f, intensity);
                    targetSunIntensity = _defaultSunIntensity * Mathf.Lerp(0.92f, 0.7f, intensity);
                    targetReflectionIntensity = _defaultReflectionIntensity * Mathf.Lerp(0.95f, 0.8f, intensity);
                    break;
                case WeatherKind.Snow:
                    targetFogDensity = Mathf.Max(_defaultFogDensity, _settings.SnowFogDensity * Mathf.Lerp(0.7f, 1.2f, intensity));
                    targetFogColor = Color.Lerp(_defaultFogColor, new Color(0.84f, 0.87f, 0.91f), 0.45f + (0.12f * intensity));
                    targetAmbientLight = Color.Lerp(_defaultAmbientLight, new Color(0.88f, 0.9f, 0.94f), 0.22f + (0.08f * intensity));
                    targetAmbientIntensity = _defaultAmbientIntensity * Mathf.Lerp(0.98f, 0.86f, intensity);
                    targetSunIntensity = _defaultSunIntensity * Mathf.Lerp(0.96f, 0.78f, intensity);
                    targetReflectionIntensity = _defaultReflectionIntensity * Mathf.Lerp(0.98f, 0.82f, intensity);
                    break;
            }

            ApplyExternalThemeOverrides(
                WeatherModEntry.GetExternalVisualTheme(),
                intensity,
                ref targetFogDensity,
                ref targetFogColor,
                ref targetAmbientLight,
                ref targetAmbientIntensity,
                ref targetSunIntensity,
                ref targetReflectionIntensity);

            if (_lightningRemainingSeconds > 0f)
            {
                _lightningRemainingSeconds = Mathf.Max(0f, _lightningRemainingSeconds - Time.deltaTime);
                float flashFraction = _settings.LightningFlashDurationSeconds <= 0.001f
                    ? 0f
                    : Mathf.Clamp01(_lightningRemainingSeconds / _settings.LightningFlashDurationSeconds);
                float flashAmount = flashFraction * _settings.LightningFlashIntensity;
                targetAmbientIntensity += flashAmount * 0.6f;
                targetSunIntensity += flashAmount;

                if (_lightningLight != null)
                {
                    _lightningLight.enabled = flashFraction > 0f;
                    _lightningLight.intensity = flashAmount * 1.4f;
                }
            }
            else if (_lightningLight != null)
            {
                _lightningLight.enabled = false;
                _lightningLight.intensity = 0f;
            }

            RenderSettings.fog = targetFogEnabled;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, targetFogDensity, lerpFactor);
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, targetFogColor, lerpFactor);
            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, targetAmbientLight, lerpFactor);
            RenderSettings.ambientIntensity = Mathf.Lerp(RenderSettings.ambientIntensity, targetAmbientIntensity, lerpFactor);
            RenderSettings.reflectionIntensity = Mathf.Lerp(RenderSettings.reflectionIntensity, targetReflectionIntensity, lerpFactor);

            if (RenderSettings.sun != null)
            {
                RenderSettings.sun.intensity = Mathf.Lerp(RenderSettings.sun.intensity, targetSunIntensity, lerpFactor);
            }
            else if (_defaultSun != null)
            {
                _defaultSun.intensity = Mathf.Lerp(_defaultSun.intensity, targetSunIntensity, lerpFactor);
            }

            ApplyDirectionalLightIntensityScale(targetSunIntensity, lerpFactor);
            ApplySkyboxState(localWeather, intensity);
        }

        private void SaveDefaults()
        {
            if (_savedDefaults)
            {
                return;
            }

            _savedDefaults = true;
            _defaultFogEnabled = RenderSettings.fog;
            _defaultFogMode = RenderSettings.fogMode;
            _defaultFogDensity = RenderSettings.fogDensity;
            _defaultFogColor = RenderSettings.fogColor;
            _defaultAmbientLight = RenderSettings.ambientLight;
            _defaultAmbientIntensity = RenderSettings.ambientIntensity;
            _defaultReflectionIntensity = RenderSettings.reflectionIntensity;
            _defaultSun = RenderSettings.sun;
            _defaultSunIntensity = _defaultSun != null ? _defaultSun.intensity : 1f;
            _defaultSkyboxMaterial = RenderSettings.skybox;
            CaptureDirectionalLights();
            LogSkyboxInfo();
        }

        private void RestoreDefaults()
        {
            if (!_savedDefaults)
            {
                return;
            }

            RenderSettings.fog = _defaultFogEnabled;
            RenderSettings.fogMode = _defaultFogMode;
            RenderSettings.fogDensity = _defaultFogDensity;
            RenderSettings.fogColor = _defaultFogColor;
            RenderSettings.ambientLight = _defaultAmbientLight;
            RenderSettings.ambientIntensity = _defaultAmbientIntensity;
            RenderSettings.reflectionIntensity = _defaultReflectionIntensity;

            if (_defaultSun != null)
            {
                _defaultSun.intensity = _defaultSunIntensity;
            }

            if (_defaultSkyboxMaterial != null)
            {
                RenderSettings.skybox = _defaultSkyboxMaterial;
            }

            RestoreDirectionalLights();

            if (_lightningLight != null)
            {
                _lightningLight.enabled = false;
                _lightningLight.intensity = 0f;
            }

            if (_rainOverlayRenderer != null)
            {
                _rainOverlayRenderer.enabled = false;
            }

            if (_snowOverlayRenderer != null)
            {
                _snowOverlayRenderer.enabled = false;
            }

            if (_rainOverlayImage != null)
            {
                _rainOverlayImage.enabled = false;
                _rainOverlayImage.color = new Color(1f, 1f, 1f, 0f);
            }

            if (_snowOverlayImage != null)
            {
                _snowOverlayImage.enabled = false;
                _snowOverlayImage.color = new Color(1f, 1f, 1f, 0f);
            }

            if (_darkenOverlayImage != null)
            {
                _darkenOverlayImage.enabled = false;
                _darkenOverlayImage.color = new Color(0f, 0f, 0f, 0f);
            }
        }

        private void OnDestroy()
        {
            RestoreDefaults();

            DestroyMaterial(ref _rainMaterial);
            DestroyMaterial(ref _snowMaterial);
            DestroyMaterial(ref _rainOverlayMaterial);
            DestroyMaterial(ref _snowOverlayMaterial);
            DestroyTexture(ref _rainTexture);
            DestroyTexture(ref _snowTexture);

            if (_runtimeSkyboxMaterial != null)
            {
                Destroy(_runtimeSkyboxMaterial);
                _runtimeSkyboxMaterial = null;
            }

            if (_cameraHook != null)
            {
                Destroy(_cameraHook);
                _cameraHook = null;
            }
        }

        private void EnsureCameraHook()
        {
            Camera mainCamera = Camera.main;
            if (mainCamera == null)
            {
                return;
            }

            if (_cameraHook != null && _cameraHook.gameObject != mainCamera.gameObject)
            {
                Destroy(_cameraHook);
                _cameraHook = null;
            }

            if (_cameraHook == null)
            {
                _cameraHook = mainCamera.GetComponent<WeatherCameraRenderHook>();
                if (_cameraHook == null)
                {
                    _cameraHook = mainCamera.gameObject.AddComponent<WeatherCameraRenderHook>();
                }

                _cameraHook.Initialize(this);
                WeatherLogger.Write("Attached weather camera hook to " + mainCamera.name);
            }
        }

        private void UpdateAnchorTransform(Vector3 anchorPosition, Vector3 anchorForward)
        {
            float heightOffset = Mathf.Clamp(_settings.ParticleHeightOffset, 4f, 10f);
            transform.position = anchorPosition + (anchorForward * 3.5f) + (Vector3.up * heightOffset);
        }

        private static bool TryGetAnchorPose(out Vector3 anchorPosition, out Vector3 anchorForward)
        {
            Camera mainCamera = Camera.main;
            if (mainCamera != null)
            {
                anchorPosition = mainCamera.transform.position;
                anchorForward = mainCamera.transform.forward;
                return true;
            }

            Players.Player player = WeatherModEntry.TryGetPrimaryPlayer();
            if (player != null)
            {
                anchorPosition = player.PositionCamera;
                anchorForward = player.Forward;
                return true;
            }

            anchorPosition = default(Vector3);
            anchorForward = Vector3.forward;
            return false;
        }

        private static Material CreateParticleMaterial(string weatherName, Func<Texture2D> fallbackTextureFactory, out Texture2D particleTexture)
        {
            particleTexture = TryLoadCustomParticleTexture(weatherName);
            if (particleTexture == null)
            {
                particleTexture = fallbackTextureFactory();
                WeatherLogger.Write("Using procedural " + weatherName + " particle texture");
            }

            string[] shaderNames =
            {
                "Particles/Standard Unlit",
                "Legacy Shaders/Particles/Alpha Blended",
                "Sprites/Default",
                "Unlit/Transparent"
            };

            for (int i = 0; i < shaderNames.Length; i++)
            {
                Shader shader = Shader.Find(shaderNames[i]);
                if (shader == null)
                {
                    continue;
                }

                Material material = new Material(shader);
                material.name = "BetterWeatherParticleMaterial";
                material.hideFlags = HideFlags.DontSave;
                if (particleTexture != null && material.HasProperty("_MainTex"))
                {
                    material.mainTexture = particleTexture;
                }

                if (material.HasProperty("_Color"))
                {
                    material.color = Color.white;
                }

                WeatherLogger.Write("Created particle material using shader " + shader.name);
                return material;
            }

            WeatherLogger.Write("Failed to create particle material: no compatible shader found");
            return null;
        }

        private static Material CreateOverlayMaterial(string weatherName, Texture2D texture)
        {
            string[] shaderNames =
            {
                "Unlit/Transparent",
                "Particles/Standard Unlit",
                "Sprites/Default",
                "Legacy Shaders/Particles/Alpha Blended"
            };

            for (int i = 0; i < shaderNames.Length; i++)
            {
                Shader shader = Shader.Find(shaderNames[i]);
                if (shader == null)
                {
                    continue;
                }

                Material material = new Material(shader);
                material.name = "BetterWeather" + weatherName + "OverlayMaterial";
                material.hideFlags = HideFlags.DontSave;
                if (texture != null && material.HasProperty("_MainTex"))
                {
                    material.mainTexture = texture;
                }

                SetMaterialColor(material, new Color(1f, 1f, 1f, 0f));
                WeatherLogger.Write("Created overlay material using shader " + shader.name + " for " + weatherName);
                return material;
            }

            WeatherLogger.Write("Failed to create overlay material for " + weatherName);
            return null;
        }

        private static Texture2D TryLoadCustomParticleTexture(string weatherName)
        {
            if (string.IsNullOrEmpty(WeatherModEntry.ModFolder))
            {
                return null;
            }

            string[] candidatePaths =
            {
                Path.Combine(WeatherModEntry.ModFolder, "particles", weatherName + ".png"),
                Path.Combine(WeatherModEntry.ModFolder, weatherName + ".png")
            };

            for (int i = 0; i < candidatePaths.Length; i++)
            {
                string path = candidatePaths[i];
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    Texture2D texture = new Texture2D(2, 2, TextureFormat.ARGB32, false, true);
                    texture.name = "BetterWeatherCustom" + weatherName + "Texture";
                    texture.hideFlags = HideFlags.DontSave;
                    if (!TryLoadImageFromBytes(texture, bytes))
                    {
                        UnityEngine.Object.Destroy(texture);
                        WeatherLogger.Write("Failed to decode custom " + weatherName + " particle texture from " + path);
                        continue;
                    }

                    texture.wrapMode = TextureWrapMode.Repeat;
                    texture.filterMode = FilterMode.Bilinear;
                    WeatherLogger.Write("Loaded custom " + weatherName + " particle texture from " + path);
                    return texture;
                }
                catch (Exception exception)
                {
                    WeatherLogger.Write("Failed to load custom " + weatherName + " particle texture '" + path + "': " + exception.Message);
                }
            }

            return null;
        }

        private static bool TryLoadImageFromBytes(Texture2D texture, byte[] bytes)
        {
            try
            {
                Type imageConversionType = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule", false);
                if (imageConversionType == null)
                {
                    return false;
                }

                System.Reflection.MethodInfo loadImageWithReadableFlag = imageConversionType.GetMethod(
                    "LoadImage",
                    new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });

                if (loadImageWithReadableFlag != null)
                {
                    object result = loadImageWithReadableFlag.Invoke(null, new object[] { texture, bytes, false });
                    return result is bool && (bool)result;
                }

                System.Reflection.MethodInfo loadImage = imageConversionType.GetMethod(
                    "LoadImage",
                    new[] { typeof(Texture2D), typeof(byte[]) });

                if (loadImage == null)
                {
                    return false;
                }

                object fallbackResult = loadImage.Invoke(null, new object[] { texture, bytes });
                return fallbackResult is bool && (bool)fallbackResult;
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("ImageConversion.LoadImage failed: " + exception.Message);
                return false;
            }
        }

        private static Texture2D CreateRainParticleTexture()
        {
            const int width = 4;
            const int height = 32;
            Texture2D texture = new Texture2D(width, height, TextureFormat.ARGB32, false, true);
            texture.name = "BetterWeatherRainTexture";
            texture.hideFlags = HideFlags.DontSave;

            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float normalizedY = y / (float)(height - 1);
                float alpha = Mathf.SmoothStep(0f, 1f, normalizedY);
                alpha *= 1f - Mathf.Abs((normalizedY - 0.5f) * 0.25f);
                for (int x = 0; x < width; x++)
                {
                    float xDistance = Mathf.Abs((x - ((width - 1) * 0.5f)) / ((width - 1) * 0.5f));
                    float xAlpha = Mathf.Clamp01(1f - xDistance);
                    pixels[(y * width) + x] = new Color(1f, 1f, 1f, alpha * xAlpha);
                }
            }

            texture.SetPixels(pixels);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.Apply(false, false);
            return texture;
        }

        private static Texture2D CreateSnowParticleTexture()
        {
            const int size = 32;
            Texture2D texture = new Texture2D(size, size, TextureFormat.ARGB32, false, true);
            texture.name = "BetterWeatherSnowTexture";
            texture.hideFlags = HideFlags.DontSave;

            Color[] pixels = new Color[size * size];
            Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
            float radius = size * 0.42f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 pixelPosition = new Vector2(x, y);
                    float distance = Vector2.Distance(pixelPosition, center);
                    float alpha = Mathf.Clamp01(1f - (distance / radius));
                    alpha = alpha * alpha;
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.Apply(false, false);
            return texture;
        }

        private void CaptureDirectionalLights()
        {
            _trackedDirectionalLights.Clear();
            _trackedDirectionalLightIntensities.Clear();

            Light[] lights = FindObjectsOfType<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                Light lightComponent = lights[i];
                if (lightComponent == null || lightComponent.type != LightType.Directional)
                {
                    continue;
                }

                _trackedDirectionalLights.Add(lightComponent);
                _trackedDirectionalLightIntensities.Add(lightComponent.intensity);
            }

            WeatherLogger.Write("Captured directional lights: " + _trackedDirectionalLights.Count);
        }

        private void ApplyDirectionalLightIntensityScale(float targetSunIntensity, float lerpFactor)
        {
            if (_trackedDirectionalLights.Count == 0)
            {
                return;
            }

            float intensityScale = _defaultSunIntensity > 0.001f
                ? targetSunIntensity / _defaultSunIntensity
                : targetSunIntensity;

            for (int i = 0; i < _trackedDirectionalLights.Count; i++)
            {
                Light lightComponent = _trackedDirectionalLights[i];
                if (lightComponent == null)
                {
                    continue;
                }

                float defaultIntensity = _trackedDirectionalLightIntensities[i];
                float targetIntensity = defaultIntensity * intensityScale;
                lightComponent.intensity = Mathf.Lerp(lightComponent.intensity, targetIntensity, lerpFactor);
            }
        }

        private void RestoreDirectionalLights()
        {
            for (int i = 0; i < _trackedDirectionalLights.Count; i++)
            {
                Light lightComponent = _trackedDirectionalLights[i];
                if (lightComponent == null)
                {
                    continue;
                }

                lightComponent.intensity = _trackedDirectionalLightIntensities[i];
            }
        }

        private void ApplySkyboxState(WeatherKind localWeather, float intensity)
        {
            if (_defaultSkyboxMaterial == null)
            {
                return;
            }

            if (_runtimeSkyboxMaterial == null)
            {
                _runtimeSkyboxMaterial = new Material(_defaultSkyboxMaterial);
                _runtimeSkyboxMaterial.name = "BetterWeatherRuntimeSkybox";
                _runtimeSkyboxMaterial.hideFlags = HideFlags.DontSave;
            }

            if (localWeather == WeatherKind.Clear || !_snapshot.Enabled)
            {
                if (RenderSettings.skybox != _defaultSkyboxMaterial)
                {
                    RenderSettings.skybox = _defaultSkyboxMaterial;
                }

                return;
            }

            _runtimeSkyboxMaterial.CopyPropertiesFromMaterial(_defaultSkyboxMaterial);
            RenderSettings.skybox = _runtimeSkyboxMaterial;

            switch (localWeather)
            {
                case WeatherKind.Rain:
                    TintSkybox(
                        new Color(0.68f, 0.72f, 0.78f, 1f),
                        new Color(0.64f, 0.68f, 0.74f, 1f),
                        Mathf.Lerp(0.2f, 0.45f, intensity),
                        Mathf.Lerp(0.9f, 0.72f, intensity),
                        Mathf.Lerp(0.1f, 0.45f, intensity));
                    break;
                case WeatherKind.Storm:
                    TintSkybox(
                        new Color(0.36f, 0.4f, 0.48f, 1f),
                        new Color(0.4f, 0.44f, 0.5f, 1f),
                        Mathf.Lerp(0.45f, 0.78f, intensity),
                        Mathf.Lerp(0.72f, 0.38f, intensity),
                        Mathf.Lerp(0.25f, 0.85f, intensity));
                    break;
                case WeatherKind.Fog:
                    TintSkybox(
                        new Color(0.78f, 0.8f, 0.82f, 1f),
                        new Color(0.82f, 0.84f, 0.86f, 1f),
                        Mathf.Lerp(0.2f, 0.35f, intensity),
                        Mathf.Lerp(0.96f, 0.78f, intensity),
                        Mathf.Lerp(0.12f, 0.3f, intensity));
                    break;
                case WeatherKind.Snow:
                    TintSkybox(
                        new Color(0.86f, 0.89f, 0.94f, 1f),
                        new Color(0.9f, 0.92f, 0.96f, 1f),
                        Mathf.Lerp(0.12f, 0.28f, intensity),
                        Mathf.Lerp(0.98f, 0.86f, intensity),
                        Mathf.Lerp(0.15f, 0.35f, intensity));
                    break;
            }

            ApplyExternalSkyboxTheme(WeatherModEntry.GetExternalVisualTheme(), intensity);
        }

        private void TintSkybox(Color tintColor, Color cloudColor, float colorBlend, float exposureScale, float cloudStrength)
        {
            LerpSkyboxColor("_Tint", tintColor, colorBlend);
            LerpSkyboxColor("_SkyTint", tintColor, colorBlend);
            LerpSkyboxColor("_GroundColor", Color.Lerp(tintColor, Color.gray, 0.35f), colorBlend * 0.65f);
            LerpSkyboxColor("_Color", tintColor, colorBlend);
            LerpSkyboxColor("_CloudColor", cloudColor, colorBlend);
            LerpSkyboxColor("_CloudTint", cloudColor, colorBlend);

            ScaleSkyboxFloat("_Exposure", exposureScale);
            ScaleSkyboxFloat("_Brightness", exposureScale);
            ScaleSkyboxFloat("_AtmosphereThickness", Mathf.Lerp(1f, 0.8f, colorBlend));
            RaiseSkyboxFloat("_CloudOpacity", cloudStrength);
            RaiseSkyboxFloat("_CloudDensity", cloudStrength);
            RaiseSkyboxFloat("_Coverage", cloudStrength);
        }

        private void LerpSkyboxColor(string propertyName, Color targetColor, float blend)
        {
            if (_runtimeSkyboxMaterial == null || _defaultSkyboxMaterial == null)
            {
                return;
            }

            if (!_runtimeSkyboxMaterial.HasProperty(propertyName) || !_defaultSkyboxMaterial.HasProperty(propertyName))
            {
                return;
            }

            Color original = _defaultSkyboxMaterial.GetColor(propertyName);
            _runtimeSkyboxMaterial.SetColor(propertyName, Color.Lerp(original, targetColor, Mathf.Clamp01(blend)));
        }

        private void ScaleSkyboxFloat(string propertyName, float scale)
        {
            if (_runtimeSkyboxMaterial == null || _defaultSkyboxMaterial == null)
            {
                return;
            }

            if (!_runtimeSkyboxMaterial.HasProperty(propertyName) || !_defaultSkyboxMaterial.HasProperty(propertyName))
            {
                return;
            }

            float original = _defaultSkyboxMaterial.GetFloat(propertyName);
            _runtimeSkyboxMaterial.SetFloat(propertyName, original * scale);
        }

        private void RaiseSkyboxFloat(string propertyName, float targetNormalized)
        {
            if (_runtimeSkyboxMaterial == null || _defaultSkyboxMaterial == null)
            {
                return;
            }

            if (!_runtimeSkyboxMaterial.HasProperty(propertyName) || !_defaultSkyboxMaterial.HasProperty(propertyName))
            {
                return;
            }

            float original = _defaultSkyboxMaterial.GetFloat(propertyName);
            _runtimeSkyboxMaterial.SetFloat(propertyName, Mathf.Max(original, targetNormalized));
        }

        private void ApplyExternalThemeOverrides(
            string themeName,
            float intensity,
            ref float targetFogDensity,
            ref Color targetFogColor,
            ref Color targetAmbientLight,
            ref float targetAmbientIntensity,
            ref float targetSunIntensity,
            ref float targetReflectionIntensity)
        {
            if (string.IsNullOrWhiteSpace(themeName))
            {
                return;
            }

            switch (themeName.Trim())
            {
                case "BloodMoon":
                    targetFogDensity *= Mathf.Lerp(1.05f, 1.18f, intensity);
                    targetFogColor = Color.Lerp(targetFogColor, new Color(0.42f, 0.08f, 0.11f), 0.45f + (0.2f * intensity));
                    targetAmbientLight = Color.Lerp(targetAmbientLight, new Color(0.5f, 0.14f, 0.16f), 0.3f + (0.16f * intensity));
                    targetAmbientIntensity *= Mathf.Lerp(0.9f, 0.68f, intensity);
                    targetSunIntensity *= Mathf.Lerp(0.88f, 0.62f, intensity);
                    targetReflectionIntensity *= Mathf.Lerp(0.92f, 0.7f, intensity);
                    break;
                case "PlagueFog":
                    targetFogDensity *= Mathf.Lerp(1.08f, 1.25f, intensity);
                    targetFogColor = Color.Lerp(targetFogColor, new Color(0.44f, 0.56f, 0.28f), 0.4f + (0.2f * intensity));
                    targetAmbientLight = Color.Lerp(targetAmbientLight, new Color(0.56f, 0.64f, 0.42f), 0.24f + (0.12f * intensity));
                    targetAmbientIntensity *= Mathf.Lerp(0.94f, 0.78f, intensity);
                    targetSunIntensity *= Mathf.Lerp(0.9f, 0.72f, intensity);
                    targetReflectionIntensity *= Mathf.Lerp(0.94f, 0.82f, intensity);
                    break;
                case "ArcaneStorm":
                    targetFogDensity *= Mathf.Lerp(1.05f, 1.18f, intensity);
                    targetFogColor = Color.Lerp(targetFogColor, new Color(0.23f, 0.16f, 0.46f), 0.38f + (0.2f * intensity));
                    targetAmbientLight = Color.Lerp(targetAmbientLight, new Color(0.42f, 0.38f, 0.72f), 0.28f + (0.14f * intensity));
                    targetAmbientIntensity *= Mathf.Lerp(0.9f, 0.72f, intensity);
                    targetSunIntensity *= Mathf.Lerp(0.84f, 0.52f, intensity);
                    targetReflectionIntensity *= Mathf.Lerp(0.95f, 0.78f, intensity);
                    break;
                case "Horde":
                    targetFogDensity *= Mathf.Lerp(1.02f, 1.1f, intensity);
                    targetFogColor = Color.Lerp(targetFogColor, new Color(0.36f, 0.24f, 0.18f), 0.28f + (0.14f * intensity));
                    targetAmbientLight = Color.Lerp(targetAmbientLight, new Color(0.47f, 0.34f, 0.26f), 0.2f + (0.1f * intensity));
                    targetAmbientIntensity *= Mathf.Lerp(0.92f, 0.76f, intensity);
                    targetSunIntensity *= Mathf.Lerp(0.88f, 0.7f, intensity);
                    targetReflectionIntensity *= Mathf.Lerp(0.94f, 0.8f, intensity);
                    break;
                case "BloodMoonAftermath":
                    targetFogColor = Color.Lerp(targetFogColor, new Color(0.36f, 0.12f, 0.14f), 0.2f + (0.08f * intensity));
                    targetAmbientLight = Color.Lerp(targetAmbientLight, new Color(0.48f, 0.2f, 0.22f), 0.14f + (0.06f * intensity));
                    targetAmbientIntensity *= Mathf.Lerp(0.96f, 0.86f, intensity);
                    targetSunIntensity *= Mathf.Lerp(0.94f, 0.82f, intensity);
                    break;
                case "PlagueFogAftermath":
                    targetFogColor = Color.Lerp(targetFogColor, new Color(0.54f, 0.62f, 0.36f), 0.18f + (0.08f * intensity));
                    targetAmbientLight = Color.Lerp(targetAmbientLight, new Color(0.62f, 0.7f, 0.48f), 0.12f + (0.05f * intensity));
                    targetAmbientIntensity *= Mathf.Lerp(0.97f, 0.88f, intensity);
                    targetSunIntensity *= Mathf.Lerp(0.96f, 0.86f, intensity);
                    break;
                case "ArcaneStormAftermath":
                    targetFogColor = Color.Lerp(targetFogColor, new Color(0.36f, 0.28f, 0.6f), 0.18f + (0.08f * intensity));
                    targetAmbientLight = Color.Lerp(targetAmbientLight, new Color(0.54f, 0.5f, 0.8f), 0.14f + (0.06f * intensity));
                    targetAmbientIntensity *= Mathf.Lerp(0.96f, 0.86f, intensity);
                    targetSunIntensity *= Mathf.Lerp(0.94f, 0.82f, intensity);
                    break;
                case "HordeAftermath":
                    targetFogColor = Color.Lerp(targetFogColor, new Color(0.42f, 0.3f, 0.22f), 0.14f + (0.06f * intensity));
                    targetAmbientLight = Color.Lerp(targetAmbientLight, new Color(0.52f, 0.4f, 0.3f), 0.1f + (0.04f * intensity));
                    targetAmbientIntensity *= Mathf.Lerp(0.97f, 0.88f, intensity);
                    targetSunIntensity *= Mathf.Lerp(0.96f, 0.86f, intensity);
                    break;
            }
        }

        private void ApplyExternalSkyboxTheme(string themeName, float intensity)
        {
            if (string.IsNullOrWhiteSpace(themeName))
            {
                return;
            }

            switch (themeName.Trim())
            {
                case "BloodMoon":
                    TintSkybox(
                        new Color(0.48f, 0.09f, 0.11f, 1f),
                        new Color(0.34f, 0.08f, 0.1f, 1f),
                        Mathf.Lerp(0.35f, 0.7f, intensity),
                        Mathf.Lerp(0.82f, 0.48f, intensity),
                        Mathf.Lerp(0.18f, 0.62f, intensity));
                    break;
                case "PlagueFog":
                    TintSkybox(
                        new Color(0.44f, 0.54f, 0.28f, 1f),
                        new Color(0.56f, 0.64f, 0.34f, 1f),
                        Mathf.Lerp(0.28f, 0.56f, intensity),
                        Mathf.Lerp(0.9f, 0.7f, intensity),
                        Mathf.Lerp(0.18f, 0.5f, intensity));
                    break;
                case "ArcaneStorm":
                    TintSkybox(
                        new Color(0.26f, 0.2f, 0.56f, 1f),
                        new Color(0.42f, 0.34f, 0.78f, 1f),
                        Mathf.Lerp(0.32f, 0.68f, intensity),
                        Mathf.Lerp(0.82f, 0.46f, intensity),
                        Mathf.Lerp(0.2f, 0.7f, intensity));
                    break;
                case "Horde":
                    TintSkybox(
                        new Color(0.42f, 0.26f, 0.18f, 1f),
                        new Color(0.48f, 0.32f, 0.22f, 1f),
                        Mathf.Lerp(0.22f, 0.42f, intensity),
                        Mathf.Lerp(0.88f, 0.66f, intensity),
                        Mathf.Lerp(0.18f, 0.48f, intensity));
                    break;
                case "BloodMoonAftermath":
                    TintSkybox(
                        new Color(0.4f, 0.16f, 0.16f, 1f),
                        new Color(0.42f, 0.2f, 0.2f, 1f),
                        Mathf.Lerp(0.12f, 0.26f, intensity),
                        Mathf.Lerp(0.94f, 0.84f, intensity),
                        Mathf.Lerp(0.12f, 0.26f, intensity));
                    break;
                case "PlagueFogAftermath":
                    TintSkybox(
                        new Color(0.58f, 0.66f, 0.42f, 1f),
                        new Color(0.62f, 0.7f, 0.46f, 1f),
                        Mathf.Lerp(0.1f, 0.22f, intensity),
                        Mathf.Lerp(0.96f, 0.88f, intensity),
                        Mathf.Lerp(0.1f, 0.2f, intensity));
                    break;
                case "ArcaneStormAftermath":
                    TintSkybox(
                        new Color(0.42f, 0.36f, 0.68f, 1f),
                        new Color(0.5f, 0.44f, 0.76f, 1f),
                        Mathf.Lerp(0.12f, 0.26f, intensity),
                        Mathf.Lerp(0.95f, 0.84f, intensity),
                        Mathf.Lerp(0.12f, 0.24f, intensity));
                    break;
                case "HordeAftermath":
                    TintSkybox(
                        new Color(0.5f, 0.38f, 0.28f, 1f),
                        new Color(0.56f, 0.42f, 0.32f, 1f),
                        Mathf.Lerp(0.1f, 0.2f, intensity),
                        Mathf.Lerp(0.96f, 0.88f, intensity),
                        Mathf.Lerp(0.1f, 0.22f, intensity));
                    break;
            }
        }

        private static void UpdateOverlayRenderer(
            MeshRenderer renderer,
            Material material,
            Camera camera,
            bool enabled,
            float alpha,
            float distance,
            float textureScaleX,
            float textureScaleY,
            float textureOffsetY)
        {
            if (renderer == null)
            {
                return;
            }

            bool shouldRender = enabled && camera != null && material != null;
            renderer.enabled = shouldRender;
            if (!shouldRender)
            {
                return;
            }

            Transform rendererTransform = renderer.transform;
            rendererTransform.position = camera.transform.position + (camera.transform.forward * distance);
            rendererTransform.rotation = camera.transform.rotation * Quaternion.Euler(0f, 180f, 0f);

            float height = 2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * distance;
            float width = height * camera.aspect;
            rendererTransform.localScale = new Vector3(width * 1.08f, height * 1.08f, 1f);

            if (material.HasProperty("_MainTex"))
            {
                material.mainTextureScale = new Vector2(textureScaleX, textureScaleY);
                material.mainTextureOffset = new Vector2(0f, textureOffsetY);
            }

            SetMaterialColor(material, new Color(1f, 1f, 1f, alpha));
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material == null)
            {
                return;
            }

            if (material.HasProperty("_Color"))
            {
                material.color = color;
            }

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }
        }

        private static void DestroyMaterial(ref Material material)
        {
            if (material != null)
            {
                Destroy(material);
                material = null;
            }
        }

        private static void DestroyTexture(ref Texture2D texture)
        {
            if (texture != null)
            {
                Destroy(texture);
                texture = null;
            }
        }

        private static void LogSkyboxInfo()
        {
            try
            {
                Material skyboxMaterial = RenderSettings.skybox;
                if (skyboxMaterial == null || skyboxMaterial.shader == null)
                {
                    WeatherLogger.Write("Skybox info: no RenderSettings.skybox material available");
                    return;
                }

                Shader shader = skyboxMaterial.shader;
                List<string> propertyNames = new List<string>();
                int propertyCount = shader.GetPropertyCount();
                for (int i = 0; i < propertyCount && i < 16; i++)
                {
                    propertyNames.Add(shader.GetPropertyName(i));
                }

                WeatherLogger.Write(
                    string.Format(
                        "Skybox info: material={0} shader={1} properties={2}",
                        skyboxMaterial.name,
                        shader.name,
                        string.Join(",", propertyNames.ToArray())));
            }
            catch (Exception exception)
            {
                WeatherLogger.Write("Skybox info failed: " + exception.Message);
            }
        }
    }

    internal sealed class WeatherCameraRenderHook : MonoBehaviour
    {
        private WeatherVisualController _controller;

        public void Initialize(WeatherVisualController controller)
        {
            _controller = controller;
        }

        private void OnPreCull()
        {
            if (_controller != null)
            {
                _controller.HandleCameraPreCull(GetComponent<Camera>());
            }
        }
    }
}
