using UnityEngine;

[DisallowMultipleComponent]
public sealed class QuestControllerVisualizer : MonoBehaviour
{
    [SerializeField] private Transform rightControllerAnchor;
    [SerializeField] private Transform trackingSpace;
    [SerializeField] private float modelScale = 1f;
    [SerializeField] private float rayLength = 0.55f;

    private Transform markerRoot;
    private float nextLogTime;

    public Transform RightControllerAnchor
    {
        get => rightControllerAnchor;
        set => rightControllerAnchor = value;
    }

    public Transform TrackingSpace
    {
        get => trackingSpace;
        set => trackingSpace = value;
    }

    private void Awake()
    {
        markerRoot = new GameObject("Right Controller Model").transform;
        markerRoot.SetParent(transform, false);
        markerRoot.localScale = Vector3.one * modelScale;

        BuildControllerModel(markerRoot, rayLength);
        QuestDebug.Log("ControllerVisualizer Awake created screenshot-style controller model");
    }

    private void Update()
    {
        GetRightControllerWorldPose(out var position, out var rotation);
        markerRoot.SetPositionAndRotation(position, rotation);

        if (Time.unscaledTime >= nextLogTime)
        {
            nextLogTime = Time.unscaledTime + 1f;
            var positionValid = OVRInput.GetControllerPositionValid(OVRInput.Controller.RTouch);
            var rotationValid = OVRInput.GetControllerOrientationValid(OVRInput.Controller.RTouch);
            QuestDebug.Log($"ControllerVisualizer pos={position:F3} rot={rotation.eulerAngles:F1} posValid={positionValid} rotValid={rotationValid} anchor={(rightControllerAnchor != null ? rightControllerAnchor.name : "null")}");
        }
    }

    private static void BuildControllerModel(Transform parent, float rayLength)
    {
        var black = new Color(0.015f, 0.017f, 0.018f, 1f);
        var dark = new Color(0.045f, 0.05f, 0.055f, 1f);
        var white = new Color(0.82f, 0.82f, 0.78f, 1f);
        var gray = new Color(0.18f, 0.19f, 0.20f, 1f);
        var label = new Color(0.68f, 0.72f, 0.78f, 1f);

        // Local model: +Z points forward from controller, +Y up. Shape mirrors screenshot.
        CreatePrimitive("Black Oval Face", PrimitiveType.Sphere, parent, new Vector3(0f, 0.035f, 0.02f), new Vector3(0.085f, 0.115f, 0.035f), black, Quaternion.Euler(-12f, 0f, 0f));
        CreatePrimitive("Face Rim", PrimitiveType.Sphere, parent, new Vector3(0f, 0.035f, 0.015f), new Vector3(0.09f, 0.12f, 0.02f), dark, Quaternion.Euler(-12f, 0f, 0f));

        CreatePrimitive("White Handle", PrimitiveType.Capsule, parent, new Vector3(0f, -0.095f, -0.018f), new Vector3(0.045f, 0.105f, 0.045f), white, Quaternion.Euler(8f, 0f, 0f));
        CreatePrimitive("Handle Neck", PrimitiveType.Sphere, parent, new Vector3(0f, -0.018f, -0.003f), new Vector3(0.052f, 0.04f, 0.043f), white, Quaternion.Euler(8f, 0f, 0f));
        CreatePrimitive("Side Trigger", PrimitiveType.Capsule, parent, new Vector3(0.052f, -0.028f, 0.016f), new Vector3(0.022f, 0.04f, 0.018f), new Color(0.65f, 0.65f, 0.62f, 1f), Quaternion.Euler(0f, 0f, -25f));

        CreatePrimitive("Thumbstick", PrimitiveType.Cylinder, parent, new Vector3(-0.036f, 0.061f, 0.052f), new Vector3(0.019f, 0.01f, 0.019f), gray, Quaternion.Euler(90f, 0f, 0f));
        CreatePrimitive("Thumbstick Cap", PrimitiveType.Sphere, parent, new Vector3(-0.036f, 0.061f, 0.064f), new Vector3(0.023f, 0.023f, 0.010f), gray);

        CreateButton("Button Y", parent, new Vector3(0.026f, 0.058f, 0.056f), "Y", label);
        CreateButton("Button X", parent, new Vector3(0.012f, 0.021f, 0.060f), "X", label);
        CreateButton("Menu Button", parent, new Vector3(-0.040f, 0.012f, 0.058f), "M", label);

        CreatePrimitive("Forward Ray", PrimitiveType.Cylinder, parent, Vector3.forward * (rayLength * 0.5f + 0.07f), new Vector3(0.007f, rayLength * 0.5f, 0.007f), new Color(1f, 0.82f, 0.05f, 0.9f), Quaternion.Euler(90f, 0f, 0f));
        CreatePrimitive("Ray Tip", PrimitiveType.Sphere, parent, Vector3.forward * (rayLength + 0.08f), Vector3.one * 0.018f, new Color(1f, 0.82f, 0.05f, 1f));
    }

    private static void CreateButton(string name, Transform parent, Vector3 localPosition, string letter, Color textColor)
    {
        CreatePrimitive(name, PrimitiveType.Cylinder, parent, localPosition, new Vector3(0.015f, 0.006f, 0.015f), new Color(0.075f, 0.08f, 0.088f, 1f), Quaternion.Euler(90f, 0f, 0f));

        var labelObject = new GameObject(name + " Label");
        labelObject.transform.SetParent(parent, false);
        labelObject.transform.localPosition = localPosition + new Vector3(0f, 0f, 0.011f);
        labelObject.transform.localRotation = Quaternion.identity;
        labelObject.transform.localScale = Vector3.one * 0.0012f;

        var text = labelObject.AddComponent<TextMesh>();
        text.text = letter;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.fontSize = 26;
        text.color = textColor;
    }

    private void GetRightControllerWorldPose(out Vector3 position, out Quaternion rotation)
    {
        if (rightControllerAnchor != null)
        {
            position = rightControllerAnchor.position;
            rotation = rightControllerAnchor.rotation;
            return;
        }

        var localPosition = OVRInput.GetLocalControllerPosition(OVRInput.Controller.RTouch);
        var localRotation = OVRInput.GetLocalControllerRotation(OVRInput.Controller.RTouch);

        if (trackingSpace != null)
        {
            position = trackingSpace.TransformPoint(localPosition);
            rotation = trackingSpace.rotation * localRotation;
            return;
        }

        position = localPosition;
        rotation = localRotation;
    }

    private static void CreatePrimitive(string name, PrimitiveType type, Transform parent, Vector3 localPosition, Vector3 localScale, Color color, Quaternion? localRotation = null)
    {
        var primitive = GameObject.CreatePrimitive(type);
        primitive.name = name;
        primitive.transform.SetParent(parent, false);
        primitive.transform.localPosition = localPosition;
        primitive.transform.localRotation = localRotation ?? Quaternion.identity;
        primitive.transform.localScale = localScale;

        var collider = primitive.GetComponent<Collider>();
        if (collider != null)
        {
            Destroy(collider);
        }

        var renderer = primitive.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            renderer.material.color = color;
            renderer.material.EnableKeyword("_EMISSION");
            renderer.material.SetColor("_EmissionColor", color * 0.25f);
        }
    }
}
