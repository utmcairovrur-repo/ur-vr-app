# Quest 3S Passthrough Controller Streaming Setup

## Recommendation

Use the Meta XR SDK Core package with OpenXR enabled. This project uses a small local `ClientWebSocket` wrapper so the build does not need Meta Voice/Interaction packages that can collide in Unity 6.4 Android Gradle builds on Linux.

If you later add a third-party WebSocket package, prefer NativeWebSocket over WebSocketSharp for Quest/Android.

## Included scripts

- `Assets/Scripts/QuestAppBootstrap.cs`: auto-wires the runtime scene after load.
- `Assets/Scripts/QuestPassthroughController.cs`: enables full-color passthrough as an always-on underlay.
- `Assets/Scripts/QuestControllerWebSocketStreamer.cs`: reads `OVRInput.Axis1D.PrimaryIndexTrigger` (RTouch) and streams the right controller pose as CSV at ~100 Hz, with left trigger (gripper) and A button (home) held flags.
- `Assets/Scripts/QuestWebSocketClient.cs`: minimal async WebSocket client based on `System.Net.WebSockets.ClientWebSocket`.
- `Assets/Scripts/MJPEGStreamer.cs`: serves the headset/passthrough view as MJPEG over HTTP on port `8090`.
- `Assets/Scripts/QuestExitPanel.cs`: creates a floating world-space `Exit` button and calls `Application.Quit()`.

## Unity and packages

This project already has the key packages in `Packages/manifest.json`:

- `com.meta.xr.sdk.core`
- `com.unity.xr.management`
- `com.unity.xr.openxr`
- `com.unity.inputsystem`
- `com.unity.ugui`

If you start from a new project, install Meta XR All-in-One SDK and OpenXR Plugin from Package Manager.

## Player settings

Use these settings for Quest 3S Android builds:

- Build target: `Android`
- Architecture: `ARM64`
- Scripting backend: `IL2CPP`
- Minimum API level: Android 10/API 29 or newer recommended
- Target API level: Automatic or latest installed
- Graphics API: Vulkan recommended; disable Auto Graphics API if you need to force Vulkan
- Color Space: Linear recommended
- Internet access: Require or Auto
- Package name: change from the Unity template default before release

## XR settings

Under `Project Settings > XR Plug-in Management`:

- Enable XR Plug-in Management for Android.
- Use OpenXR or Meta XR depending on your chosen provider setup.
- For OpenXR Android features, enable Meta Quest support / Meta XR feature and Touch controller profile.
- Ensure passthrough is allowed in Meta/Oculus project settings if shown by your installed SDK version.

## Android permissions

The app needs internet/network access for WebSocket streaming:

```xml
<uses-permission android:name="android.permission.INTERNET" />
<uses-permission android:name="android.permission.ACCESS_NETWORK_STATE" />
```

Unity normally adds `INTERNET` when network APIs are used, but for strict builds create a custom Android manifest and include the permissions explicitly.

Passthrough permission handling is managed by the Meta XR SDK and headset OS prompts/policies. On device, approve any passthrough/spatial permission prompts shown by Quest.

## Configure WebSocket URL

The default URL is in `QuestControllerWebSocketStreamer`:

```csharp
[SerializeField] private string websocketUrl = "ws://192.168.0.246:8765";
```

For production, replace it with your server address, for example:

```text
ws://192.168.0.246:8765
```

If you prefer inspector configuration, add `QuestControllerWebSocketStreamer` to your `OVRCameraRig` manually and edit `Websocket Url` there. The bootstrap only creates one if none exists.

## Runtime behavior

- Passthrough is enabled for the whole session.
- Pose is streamed continuously at ~100 Hz as a newline-terminated CSV line:

```text
px,py,pz,qx,qy,qz,qw,tracking,gripper,home\n
```

  - `px..qw` — right-controller pose, `F5` precision. Axes remapped to the robot frame: `pos = (z, -x, y)`, `rot = (z, -x, y, -w)`.
  - `tracking` (right index trigger), `gripper` (left index trigger), `home` (A button) — `1`/`0` held flags. Buttons are sent as held state, not one-shot pulses; the server does rising-edge detection.
  - Holding the right index trigger past `0.5` enters control mode (arm follows while held).

- On connect the app sends a handshake and the server replies with status:

```json
{"vr_connected":true}
```
```json
{"vr":"on","robot":"on"}
```

  The reply is stored as `VrOnline` / `RobotOnline`.

- On recenter the app pauses teleop and sends `{"recentered":true}`; re-hold the tracking trigger to re-anchor.

- The floating Exit panel follows the user's view with a saved side offset. Click it in editor. On Quest, point the right controller at the center and press A to exit, or point at the button edge and hold A to drag it to the side.
