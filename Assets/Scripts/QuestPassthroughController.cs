using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Keeps full-color Meta passthrough enabled as an underlay for the whole session.
/// </summary>
[DisallowMultipleComponent]
public sealed class QuestPassthroughController : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float opacity = 1f;
    [SerializeField] private bool hideEdgeRendering = true;

    private OVRManager manager;
    private OVRPassthroughLayer passthroughLayer;
    private float nextStatusLogTime;

    private void Awake()
    {
        QuestDebug.Log("Passthrough Awake; requesting HEADSET_CAMERA permission");
        OVRPermissionsRequester.Request(new List<OVRPermissionsRequester.Permission>
        {
            OVRPermissionsRequester.Permission.PassthroughCameraAccess
        });

        manager = GetComponent<OVRManager>();
        if (manager == null)
        {
            manager = gameObject.AddComponent<OVRManager>();
        }

        passthroughLayer = GetComponent<OVRPassthroughLayer>();
        if (passthroughLayer == null)
        {
            passthroughLayer = gameObject.AddComponent<OVRPassthroughLayer>();
        }

        ConfigurePassthrough();
        ConfigureCameraForUnderlay();
        LogStatus("Awake complete");
    }

    private void OnEnable()
    {
        ConfigurePassthrough();
        LogStatus("OnEnable");
    }

    private void Update()
    {
        // Keep passthrough alive even if another script or inspector tweak flips it during play.
        if (manager != null && !manager.isInsightPassthroughEnabled)
        {
            manager.isInsightPassthroughEnabled = true;
        }

        if (passthroughLayer != null && passthroughLayer.hidden)
        {
            passthroughLayer.hidden = false;
            QuestDebug.Warn("Passthrough layer was hidden; forced visible");
        }

        if (Time.unscaledTime >= nextStatusLogTime)
        {
            nextStatusLogTime = Time.unscaledTime + 2f;
            LogStatus("Status");
        }
    }

    private void ConfigurePassthrough()
    {
        manager.isInsightPassthroughEnabled = true;
        manager.controllerDrivenHandPosesType = OVRManager.ControllerDrivenHandPosesType.Natural;
        manager.SimultaneousHandsAndControllersEnabled = true;
        manager.launchSimultaneousHandsControllersOnStartup = true;
        OVRInput.EnableSimultaneousHandsAndControllers();

        passthroughLayer.hidden = false;
        passthroughLayer.textureOpacity = opacity;
        passthroughLayer.edgeRenderingEnabled = !hideEdgeRendering;
        passthroughLayer.overridePerLayerColorScaleAndOffset = false;
        QuestDebug.Log($"ConfigurePassthrough enabled={manager.isInsightPassthroughEnabled} hidden={passthroughLayer.hidden} opacity={passthroughLayer.textureOpacity}");
    }

    private static void ConfigureCameraForUnderlay()
    {
        var camera = Camera.main;
        if (camera == null)
        {
            QuestDebug.Warn("ConfigureCameraForUnderlay camera=null");
            return;
        }

        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        QuestDebug.Log($"Camera underlay configured camera={camera.name} clearFlags={camera.clearFlags} bg={camera.backgroundColor}");
    }

    private void LogStatus(string context)
    {
        var initialized = OVRManager.IsInsightPassthroughInitialized();
        var supported = OVRManager.IsInsightPassthroughSupported();
        QuestDebug.Log($"{context} passthrough desired={(manager != null && manager.isInsightPassthroughEnabled)} layer={(passthroughLayer != null)} hidden={(passthroughLayer != null && passthroughLayer.hidden)} supported={supported} initialized={initialized}");
    }
}
