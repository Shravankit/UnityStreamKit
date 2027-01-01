using System;
using UnityEngine;
using WebRTCStreamSDK;

namespace WebRTCStream
{
    /// <summary>
    /// Website sends: name "weather", data { "type": "rain", "intensity": 0.8 }
    /// Type is "rain", "fog" or anything else for clear; intensity is 0 to 1.
    /// </summary>
    [AddComponentMenu("WebRTC Stream SDK/Samples/Weather Example")]
    public class WeatherExample : MonoBehaviour
    {
        [Serializable]
        public class WeatherData
        {
            public string type;
            public float intensity;
        }

        [Tooltip("Optional.")]
        [SerializeField] private ParticleSystem rain;

        private void OnEnable() => Remote.On<WeatherData>("weather", OnWeather);
        private void OnDisable() => Remote.Off<WeatherData>("weather", OnWeather);

        private void OnWeather(WeatherData data) => SetWeather(data.type, data.intensity);

        public void SetWeather(string type, float intensity)
        {
            intensity = Mathf.Clamp01(intensity);

            RenderSettings.fog = type == "fog";
            RenderSettings.fogDensity = intensity * 0.05f;

            if (rain != null)
            {
                var emission = rain.emission;
                emission.rateOverTime = type == "rain" ? intensity * 1000f : 0f;
            }
        }
    }
}
