# UnityStreamKit

WebRTC video streaming SDK for Unity, including a streaming demo with control and
telemetry examples.

## Install

### Download a release

Download and extract the [latest WebRTC Stream SDK package](https://github.com/Shravankit/UnityStreamKit/releases/latest/download/WebRTCStreamSDK.zip).
In Unity, open **Window > Package Manager**, choose **+ > Add package from disk...**,
and select the extracted `package.json`.

### Install from Git

In Package Manager, choose **+ > Add package from git URL...** and enter:

```text
https://github.com/Shravankit/UnityStreamKit.git?path=/Assets/_StreamPackage#v1.3.1
```

Replace `v1.3.1` with the release tag you want to install.

### Try the demo

1. In Package Manager, select **WebRTC Stream SDK**, open **Samples** and click **Import** next to
   **Lobby and Streaming Demo**. It is copied to `Assets/Samples`, where you can open and edit it.
2. Choose **Tools > WebRTC Stream SDK > Set Up Demo**. This adds the demo scenes to the build list, allows
   plain HTTP, turns on Run In Background and opens the Lobby scene.
3. Press Play, enter your server address and log in.

The demo scenes were made with URP. In other render pipelines the cube can appear pink; the SDK still works.

## Exchange data with the website

Weather, obstacles or anything else: you choose the name and the data. This works while a scene is streaming.

```csharp
using WebRTCStreamSDK;

[Serializable] class WeatherData { public string type; public float intensity; }

void OnEnable()  => Remote.On<WeatherData>("weather", OnWeather);
void OnDisable() => Remote.Off<WeatherData>("weather", OnWeather);
void OnWeather(WeatherData d) => SetWeather(d.type, d.intensity);

Remote.Send("hit", new HitData { kind = "man", speed = 42 }); // Unity -> website
```

The website sends this on its `control` data channel, with the data as JSON text in `value`:

```js
controlChannel.send(JSON.stringify({
  type: "control", target: "weather", value: JSON.stringify({ type: "rain", intensity: 0.8 })
}));
```

Messages from Unity arrive in the same format on the `telemetry` data channel. See `WeatherExample.cs` and
`ObstacleExample.cs` in the demo.

## Feedback

Found a bug or have an idea? [Send feedback](https://github.com/Shravankit/UnityStreamKit/issues/new) on GitHub.

## Publish a release

1. Set the `version` in `Assets/_StreamPackage/package.json` to the release version.
2. Edit the demo in `Assets/StreamingDemo`, then copy it into the package. This is what **Import** gives people:

   ```powershell
   Remove-Item -Recurse "Assets\_StreamPackage\Samples~\StreamingDemo\*"
   Copy-Item -Recurse "Assets\StreamingDemo\*" "Assets\_StreamPackage\Samples~\StreamingDemo"
   ```

3. From the repository root, create the package ZIP. This keeps `package.json` at
   the archive root and includes the importable Streaming Demo:

   ```powershell
   $package = "Assets\_StreamPackage"
   Compress-Archive -Path "$package\package.json", "$package\Editor", "$package\Runtime", "$package\Samples~" -DestinationPath "WebRTCStreamSDK.zip" -Force
   ```

4. Push the matching `vX.Y.Z` tag and create a GitHub Release for it.
5. Upload `WebRTCStreamSDK.zip` as a release asset, then publish the release.

The ZIP contains the package manifest, SDK, and `Samples~` demo at its root.
The [latest download link](https://github.com/Shravankit/UnityStreamKit/releases/latest/download/WebRTCStreamSDK.zip)
will work once that asset has been uploaded to a published release.