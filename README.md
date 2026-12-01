# UnityStreamKit

WebRTC video streaming SDK for Unity, including a streaming demo with control and
telemetry examples.

## Install

### Download a release

Download and extract the [latest WebRTC Stream SDK package](https://github.com/Shravankit/UnityStreamKit/releases/latest/download/WebRTCStreamSDK.zip).
In Unity, open **Window > Package Manager**, choose **+ > Add package from disk...**,
and select the extracted `package.json`.

The ZIP includes the SDK and the Streaming Demo sample. After installing, select
**WebRTC Stream SDK** in Package Manager and import **Streaming Demo** from its
Samples section.

### Install from Git

In Package Manager, choose **+ > Add package from git URL...** and enter:

```text
https://github.com/Shravankit/UnityStreamKit.git?path=/Assets/_StreamPackage#v1.1.5
```

Replace `v1.1.5` with the release tag you want to install.

## Publish a release

1. Set the `version` in `Assets/_StreamPackage/package.json` to the release version.
2. From the repository root, create the package ZIP. This keeps `package.json` at
   the archive root and includes the importable Streaming Demo:

   ```powershell
   $package = "Assets\_StreamPackage"
   Compress-Archive -Path "$package\package.json", "$package\Editor", "$package\Runtime", "$package\Samples~" -DestinationPath "WebRTCStreamSDK.zip" -Force
   ```

3. Push the matching `vX.Y.Z` tag and create a GitHub Release for it.
4. Upload `WebRTCStreamSDK.zip` as a release asset, then publish the release.

The ZIP contains the package manifest, SDK, and `Samples~` demo at its root.
The [latest download link](https://github.com/Shravankit/UnityStreamKit/releases/latest/download/WebRTCStreamSDK.zip)
will work once that asset has been uploaded to a published release.