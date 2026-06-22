using UnityEngine;

[DisallowMultipleComponent]
public sealed class QuestControllerArmOverlay : MonoBehaviour
{
    [SerializeField] private Transform headAnchor;
    [SerializeField] private Transform leftControllerAnchor;
    [SerializeField] private Transform rightControllerAnchor;
    [SerializeField, Range(0.02f, 0.12f)] private float armRadius = 0.045f;
    [SerializeField, Range(0.01f, 0.08f)] private float palmRadius = 0.035f;

    private ArmModel leftArm;
    private ArmModel rightArm;

    public Transform HeadAnchor
    {
        get => headAnchor;
        set => headAnchor = value;
    }

    public Transform LeftControllerAnchor
    {
        get => leftControllerAnchor;
        set => leftControllerAnchor = value;
    }

    public Transform RightControllerAnchor
    {
        get => rightControllerAnchor;
        set => rightControllerAnchor = value;
    }

    private void Awake()
    {
        var material = CreateSkinMaterial();
        leftArm = CreateArm("Left Arm Overlay", material);
        rightArm = CreateArm("Right Arm Overlay", material);
        QuestDebug.Log("ControllerArmOverlay Awake created hand/forearm overlays");
    }

    private void LateUpdate()
    {
        UpdateArm(leftArm, leftControllerAnchor, -1f);
        UpdateArm(rightArm, rightControllerAnchor, 1f);
    }

    private void UpdateArm(ArmModel arm, Transform controller, float side)
    {
        if (arm == null)
        {
            return;
        }

        var hasController = controller != null && controller.gameObject.activeInHierarchy;
        arm.Root.SetActive(hasController);
        if (!hasController)
        {
            return;
        }

        var wrist = controller.position - controller.forward * 0.035f - controller.up * 0.055f;
        var shoulder = GetShoulder(side);
        var elbow = Vector3.Lerp(shoulder, wrist, 0.56f) + Vector3.down * 0.08f + controller.right * side * 0.05f;

        PositionCapsule(arm.UpperArm, shoulder, elbow, armRadius);
        PositionCapsule(arm.Forearm, elbow, wrist, armRadius * 0.88f);

        arm.Palm.transform.SetPositionAndRotation(wrist, controller.rotation);
        arm.Palm.transform.localScale = new Vector3(palmRadius * 1.6f, palmRadius, palmRadius * 1.25f);

        for (var i = 0; i < arm.Fingers.Length; i++)
        {
            var offset = (i - 2) * palmRadius * 0.42f;
            var start = wrist + controller.right * offset + controller.up * 0.01f + controller.forward * 0.025f;
            var end = start + controller.forward * (0.045f + Mathf.Abs(i - 2) * -0.004f) - controller.up * 0.012f;
            PositionCapsule(arm.Fingers[i], start, end, palmRadius * 0.16f);
        }
    }

    private Vector3 GetShoulder(float side)
    {
        if (headAnchor == null)
        {
            return transform.position + new Vector3(0.18f * side, -0.25f, -0.05f);
        }

        return headAnchor.position
               + headAnchor.right * (0.18f * side)
               - headAnchor.up * 0.24f
               - headAnchor.forward * 0.04f;
    }

    private ArmModel CreateArm(string name, Material material)
    {
        var root = new GameObject(name);
        root.transform.SetParent(transform, false);

        return new ArmModel
        {
            Root = root,
            UpperArm = CreateCapsule("Upper Arm", root.transform, material),
            Forearm = CreateCapsule("Forearm", root.transform, material),
            Palm = CreatePrimitive("Palm", PrimitiveType.Sphere, root.transform, material),
            Fingers = new[]
            {
                CreateCapsule("Finger 0", root.transform, material),
                CreateCapsule("Finger 1", root.transform, material),
                CreateCapsule("Finger 2", root.transform, material),
                CreateCapsule("Finger 3", root.transform, material),
                CreateCapsule("Finger 4", root.transform, material)
            }
        };
    }

    private static GameObject CreateCapsule(string name, Transform parent, Material material)
    {
        return CreatePrimitive(name, PrimitiveType.Capsule, parent, material);
    }

    private static GameObject CreatePrimitive(string name, PrimitiveType type, Transform parent, Material material)
    {
        var primitive = GameObject.CreatePrimitive(type);
        primitive.name = name;
        primitive.transform.SetParent(parent, false);

        var collider = primitive.GetComponent<Collider>();
        if (collider != null)
        {
            Destroy(collider);
        }

        var renderer = primitive.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material = material;
        }

        return primitive;
    }

    private static Material CreateSkinMaterial()
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        var color = new Color(0.78f, 0.56f, 0.42f, 0.92f);
        material.color = color;
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", color * 0.08f);
        return material;
    }

    private static void PositionCapsule(GameObject capsule, Vector3 start, Vector3 end, float radius)
    {
        var midpoint = (start + end) * 0.5f;
        var direction = end - start;
        var length = Mathf.Max(direction.magnitude, 0.001f);

        capsule.transform.position = midpoint;
        capsule.transform.rotation = Quaternion.FromToRotation(Vector3.up, direction.normalized);
        capsule.transform.localScale = new Vector3(radius, length * 0.5f, radius);
    }

    private sealed class ArmModel
    {
        public GameObject Root;
        public GameObject UpperArm;
        public GameObject Forearm;
        public GameObject Palm;
        public GameObject[] Fingers;
    }
}
