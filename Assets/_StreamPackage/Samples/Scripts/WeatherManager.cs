using System;
using UnityEngine;
using WebRTCStreamSDK;

[Serializable]
public class WeatherData
{
    public string type;
    public float intensity;
}
public class WeatherManager : MonoBehaviour
{
    private void OnEnable() => Remote.On<WeatherData>("weather", OnWeather);
    private void OnDisable() => Remote.Off<WeatherData>("weather", OnWeather);

    private void OnWeather(WeatherData data) => Debug.Log($"Weather: {data.type}, Intensity: {data.intensity}");
}
