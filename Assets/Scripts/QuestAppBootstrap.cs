using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

/// <summary>
/// Creates the minimum runtime scene wiring for Quest passthrough, controller streaming, and exit UI.
/// You can also place these components manually in a scene if you prefer explicit editor setup.
/// </summary>
public sealed class QuestAppBootstrap : MonoBehaviour
{
    private const string BootstrapObjectName = "Quest App Bootstrap";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapAfterSceneLoad()
    {
        QuestDebug.Log("BootstrapAfterSceneLoad enter");

        if (FindFirstObjectByType<QuestAppBootstrap>() != null)
        {
            QuestDebug.Log("Bootstrap already exists; skip");
            return;
        }

        var bootstrapObject = new GameObject(BootstrapObjectName);
        DontDestroyOnLoad(bootstrapObject);
        bootstrapObject.AddComponent<QuestAppBootstrap>().BuildSceneServices();
    }

    private void BuildSceneServices()
    {
        var rig = EnsureCameraRig();
        QuestDebug.Log($"BuildSceneServices rig={rig.name} centerEye={(rig.centerEyeAnchor != null ? rig.centerEyeAnchor.name : "null")} rightController={(rig.rightControllerAnchor != null ? rig.rightControllerAnchor.name : "null")}");

        if (FindFirstObjectByType<QuestPassthroughController>() == null)
        {
            rig.gameObject.AddComponent<QuestPassthroughController>();
            QuestDebug.Log("Added QuestPassthroughController");
        }

        if (FindFirstObjectByType<QuestControllerWebSocketStreamer>() == null)
        {
            var streamer = rig.gameObject.AddComponent<QuestControllerWebSocketStreamer>();
            streamer.RightControllerAnchor = rig.rightControllerAnchor;
            streamer.TrackingSpace = rig.trackingSpace;
            QuestDebug.Log("Added QuestControllerWebSocketStreamer");
        }

        if (FindFirstObjectByType<MJPEGStreamer>() == null)
        {
            var mjpegObject = new GameObject("MJPEG Streamer");
            DontDestroyOnLoad(mjpegObject);
            mjpegObject.AddComponent<MJPEGStreamer>();
            QuestDebug.Log("Added MJPEGStreamer");
        }

        EnsureEventSystem();
    }

    private static OVRCameraRig EnsureCameraRig()
    {
        var existingRig = FindFirstObjectByType<OVRCameraRig>();
        if (existingRig != null)
        {
            EnsureOvrManager(existingRig.gameObject);
            QuestDebug.Log($"Using existing OVRCameraRig: {existingRig.name}");
            return existingRig;
        }

        DisableTemplateCamera();

        var rigObject = new GameObject("OVRCameraRig");
        var rig = rigObject.AddComponent<OVRCameraRig>();
        EnsureOvrManager(rigObject);
        QuestDebug.Log("Created runtime OVRCameraRig");
        return rig;
    }

    private static void EnsureOvrManager(GameObject target)
    {
        var manager = target.GetComponent<OVRManager>();
        if (manager == null)
        {
            manager = target.AddComponent<OVRManager>();
        }

        manager.isInsightPassthroughEnabled = true;
        manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
        QuestDebug.Log($"OVRManager ready passthrough={manager.isInsightPassthroughEnabled} trackingOrigin={manager.trackingOriginType}");
    }

    private static void DisableTemplateCamera()
    {
        var camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        camera.enabled = false;
        QuestDebug.Log($"Disabled template camera {camera.name}");
        var listener = camera.GetComponent<AudioListener>();
        if (listener != null)
        {
            listener.enabled = false;
        }
    }

    private static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null)
        {
            return;
        }

        var eventSystemObject = new GameObject("EventSystem");
        eventSystemObject.AddComponent<EventSystem>();
        eventSystemObject.AddComponent<InputSystemUIInputModule>();
        QuestDebug.Log("Created EventSystem with InputSystemUIInputModule");
    }
}
