# VR UR3E Teleop Controller

Meta Quest 3 / 3S app for **teleoperating a Universal Robots arm (UR3E) in VR**. The
headset streams right-controller pose and button state over WebSocket to a robot-side
server, which maps the motion onto the arm and a Robotiq gripper. Full-color passthrough
stays on the whole session so the operator sees the real robot while driving it.

## How it works

```
 Quest 3S headset                                    Robot-side server
┌────────────────────────┐   pose CSV @100Hz   ┌────────────────────────────┐
│ QuestControllerWeb-    │ ──── ws://:8765 ──▶ │ WebSocket teleop server    │
│ SocketStreamer         │ ◀── status JSON ─── │  → UR arm + Robotiq gripper│
│ MJPEGStreamer :8090    │ ──── MJPEG ───────▶ │ (optional viewer)          │
│ Passthrough underlay   │                     └────────────────────────────┘
└────────────────────────┘
```

### Controls

| Input | Action |
|-------|--------|
| Right index trigger (hold) | **Tracking** — arm follows controller pose while held |
| Left index trigger (hold) | **Gripper** — close/open |
| Right **A** button | **Home** |
| Recenter (system) | Pauses teleop; must re-hold right trigger to re-anchor |

Hold the right trigger past `0.5` to enter control mode. Pose is streamed continuously;
buttons are sent as held-state (not pulses) so a dropped frame can't lose a press — the
server does rising-edge detection.

### Wire protocol

The streamer sends one newline-terminated **CSV line** per frame (~100 Hz):

```
px,py,pz,qx,qy,qz,qw,tracking,gripper,home\n
```

- `px..qw` — right-controller pose, F5 precision (~0.01 mm). Axes remapped to robot
  frame: `pos = (z, -x, y)`, `rot = (z, -x, y, -w)`.
- `tracking` / `gripper` / `home` — `1` or `0` held flags.

On connect the app sends `{"vr_connected":true}`; the server replies `{"vr":"on","robot":"on"}`
(stored as `VrOnline` / `RobotOnline`). On recenter the app sends `{"recentered":true}`.

## Key scripts ([Assets/Scripts/](Assets/Scripts/))

- [QuestAppBootstrap.cs](Assets/Scripts/QuestAppBootstrap.cs) — auto-wires the scene at
  runtime (camera rig, passthrough, streamer, MJPEG, event system). No manual setup needed.
- [QuestControllerWebSocketStreamer.cs](Assets/Scripts/QuestControllerWebSocketStreamer.cs)
  — reads controller input, builds pose CSV, drift-free 100 Hz pacing.
- [QuestWebSocketClient.cs](Assets/Scripts/QuestWebSocketClient.cs) — minimal async
  `ClientWebSocket` wrapper (avoids Meta Voice/Interaction package collisions in Gradle builds).
- [QuestPassthroughController.cs](Assets/Scripts/QuestPassthroughController.cs) — full-color
  passthrough underlay.
- [MJPEGStreamer.cs](Assets/Scripts/MJPEGStreamer.cs) — serves the headset/passthrough view
  as MJPEG over HTTP on port `8090`.
- [QuestExitPanel.cs](Assets/Scripts/QuestExitPanel.cs) — floating world-space Exit button.

## Requirements

- **Unity 6000.4.7f1** (see [ProjectSettings/ProjectVersion.txt](ProjectSettings/ProjectVersion.txt))
- Android Build Support module (SDK + NDK + OpenJDK) via Unity Hub
- Meta Quest 3 / 3S in developer mode
- Robot-side WebSocket teleop server reachable on the LAN
- Key Unity packages (already in [Packages/manifest.json](Packages/manifest.json)):
  `com.meta.xr.sdk.core`, `com.unity.xr.openxr`, `com.unity.xr.management`,
  `com.unity.inputsystem`, `com.unity.ugui`

## Run in Unity

1. **Open the project** — Unity Hub → *Add* → select this folder → open with `6000.4.7f1`.

2. **Set the server address** — default WebSocket URL is in
   [QuestControllerWebSocketStreamer.cs:13](Assets/Scripts/QuestControllerWebSocketStreamer.cs#L13):
   ```csharp
   [SerializeField] private string websocketUrl = "ws://192.168.0.246:8765";
   ```
   Change it to your robot PC's IP, in code or in the Inspector on the
   `QuestControllerWebSocketStreamer` component.

3. **Editor play (sanity check)** — open a scene in [Assets/Scenes/](Assets/Scenes/) and
   press Play. With Meta XR Simulator or a Link-connected headset you can verify
   streaming/logs.

4. **Build to Quest** — `File → Build Settings → Android` → *Switch Platform*.
   Player settings (also in [Assets/Docs/Quest3S_Setup.md](Assets/Docs/Quest3S_Setup.md)):
   - Architecture **ARM64**, scripting backend **IL2CPP**
   - Min API level **29+**, Graphics API **Vulkan**, Color Space **Linear**
   - Internet access **Require** (WebSocket + MJPEG need `INTERNET`)
   - `Project Settings → XR Plug-in Management` → enable for Android (OpenXR + Meta Quest /
     Touch controller profile, or Meta XR provider).
   - Connect the headset over USB, then **Build And Run** (or build an APK and `adb install`).

5. **On device** — approve passthrough prompts; ensure headset and robot PC are on the same
   network. Hold the right trigger to drive the arm; A to home; left trigger for the gripper.

## Setup details

See [Assets/Docs/Quest3S_Setup.md](Assets/Docs/Quest3S_Setup.md) for full player/XR settings
and Android manifest notes.
