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
https://github.com/Shravankit/UnityStreamKit.git?path=/Assets/_StreamPackage#v1.5.0
```

Replace `v1.5.0` with the release tag you want to install.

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

## Multiplayer

Students use the same lobby. If the instructor starts a Co-op Drive session, they enter one scene together; otherwise the
normal scene opens. Needs the multiplayer server of the website project, see
[PROTOCOL.md](Assets/_StreamPackage/Runtime/Multiplayer/PROTOCOL.md).

1. Put a **Network Player** on the root of each prefab a player can be: a car, a person, anything. Add the scripts that read
   the keyboard or steering wheel to its **Only For Owner** list. Position and rotation are sent by themselves.
2. Add a **Multiplayer Manager** to the scene and set:
   - **Main Object**: the player's own vehicle, already in the scene. Alone it stays where it is. In a session it is put on
     the spawn point the instructor chose, or a random free one.
   - **Default Object**: the prefab the other players see for it.
   - **Objects**: what else the instructor can choose, by name. The chosen one then replaces the main object.
   - **Spawn Points**: one for each player.
   To have it only when the instructor starts a session, make the manager a prefab instead, set it as **Multiplayer Manager**
   on the lobby's **Scene Launcher**, and remove it from the scene. Leave its Main Object and Spawn Points empty: the vehicle
   with the Network Player and the objects with a **Spawn Point** component are found in the scene.
3. The same scene works for one player and for a session. For a different multiplayer scene, name it like the normal one plus
   `_Multiplayer`, for example `Streaming_Multiplayer`, and add it to the Scene List.

Send anything else from your own scripts:

```csharp
using WebRTCStreamSDK.Multiplayer;

var player = GetComponent<NetworkPlayer>();
if (player.IsMine) player.Set("steer", 0.5f);   // newest value, 30 times a second (UDP)
float steer = player.GetFloat("steer");          // the same value on every player's PC
if (player.IsMine) player.Send("horn");          // happens once and always arrives while connected (TCP)
player.Received += (name, data) => Debug.Log(name);
player.Collided += (other, point, speed) => Debug.Log($"Hit {other.PlayerName} at {speed} m/s");
```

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