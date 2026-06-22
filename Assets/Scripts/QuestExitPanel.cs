using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// World-space Exit button. In editor it responds to mouse UI clicks; on Quest the right controller can press or drag it.
/// </summary>
public sealed class QuestExitPanel : MonoBehaviour
{
    [SerializeField] private Transform headAnchor;
    [SerializeField] private Transform rightControllerAnchor;
    [SerializeField] private float distanceMeters = 1.35f;
    [SerializeField] private Vector2 panelSize = new(600f, 220f);
    [SerializeField] private Vector2 followOffsetMeters;
    [SerializeField] private float maxHorizontalOffsetMeters = 0.85f;
    [SerializeField] private float maxVerticalOffsetMeters = 0.45f;
    [SerializeField] private float dragEdgePixels = 70f;

    private RectTransform rectTransform;
    private RectTransform buttonRectTransform;
    private Button exitButton;
    private bool isDragging;
    private Vector2 dragGrabLocalPoint;
    private float nextStatusLogTime;

    public static QuestExitPanel Create(Transform headAnchor)
    {
        var canvasObject = new GameObject("Exit Panel", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var panel = canvasObject.AddComponent<QuestExitPanel>();
        panel.headAnchor = headAnchor;
        panel.BuildUi(canvasObject.GetComponent<Canvas>());
        QuestDebug.Log($"ExitPanel Create headAnchor={(headAnchor != null ? headAnchor.name : "null")}");
        return panel;
    }

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        exitButton = GetComponentInChildren<Button>();
        buttonRectTransform = exitButton != null ? exitButton.GetComponent<RectTransform>() : null;
        QuestDebug.Log($"ExitPanel Awake rect={(rectTransform != null)} button={(exitButton != null)}");
    }

    private void Update()
    {
        ResolveAnchors();
        HandleControllerButton();
        FollowHead();

        if (IsLookingAtPanel() && OVRInput.GetDown(OVRInput.Button.Three))
        {
            QuestDebug.Log("ExitPanel gaze+X quit");
            Quit();
        }

        if (Time.unscaledTime >= nextStatusLogTime)
        {
            nextStatusLogTime = Time.unscaledTime + 2f;
            QuestDebug.Log($"ExitPanel status active={gameObject.activeInHierarchy} pos={transform.position:F3} rot={transform.rotation.eulerAngles:F1} offset={followOffsetMeters:F3} dragging={isDragging} head={(headAnchor != null ? headAnchor.name : "null")} controller={(rightControllerAnchor != null ? rightControllerAnchor.name : "null")} camera={(Camera.main != null ? Camera.main.name : "null")} looking={IsLookingAtPanel()}");
        }
    }

    private void BuildUi(Canvas canvas)
    {
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;

        rectTransform = canvas.GetComponent<RectTransform>();
        rectTransform.sizeDelta = panelSize;
        transform.localScale = Vector3.one * 0.0015f;
        canvas.sortingOrder = 500;

        var background = new GameObject("Panel Background", typeof(Image));
        background.transform.SetParent(transform, false);
        var backgroundRect = background.GetComponent<RectTransform>();
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;
        background.GetComponent<Image>().color = new Color(0.03f, 0.05f, 0.06f, 0.82f);

        var buttonObject = new GameObject("Exit Button", typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(background.transform, false);
        var buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0.12f, 0.18f);
        buttonRect.anchorMax = new Vector2(0.88f, 0.82f);
        buttonRect.offsetMin = Vector2.zero;
        buttonRect.offsetMax = Vector2.zero;
        buttonObject.GetComponent<Image>().color = new Color(1f, 0.12f, 0.04f, 1f);

        exitButton = buttonObject.GetComponent<Button>();
        exitButton.onClick.AddListener(Quit);
        buttonRectTransform = buttonRect;

        var textObject = new GameObject("Label", typeof(Text));
        textObject.transform.SetParent(buttonObject.transform, false);
        var textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        var text = textObject.GetComponent<Text>();
        text.text = "Exit";
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.fontSize = 90;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
            ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

        QuestDebug.Log($"ExitPanel BuildUi size={panelSize} scale={transform.localScale} worldCamera={(canvas.worldCamera != null ? canvas.worldCamera.name : "null")}");
    }

    private void FollowHead()
    {
        if (headAnchor == null)
        {
            return;
        }

        var forward = Vector3.ProjectOnPlane(headAnchor.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.001f)
        {
            forward = headAnchor.forward;
        }

        var right = Vector3.ProjectOnPlane(headAnchor.right, Vector3.up).normalized;
        if (right.sqrMagnitude < 0.001f)
        {
            right = Vector3.Cross(Vector3.up, forward).normalized;
        }

        transform.position = headAnchor.position
            + forward * distanceMeters
            + right * followOffsetMeters.x
            + Vector3.up * (followOffsetMeters.y - 0.35f);
        transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
    }

    private void ResolveAnchors()
    {
        if (headAnchor == null)
        {
            var rig = FindFirstObjectByType<OVRCameraRig>();
            if (rig != null)
            {
                headAnchor = rig.centerEyeAnchor;
                rightControllerAnchor = rig.rightControllerAnchor;
                QuestDebug.Log($"ExitPanel found OVRCameraRig headAnchor={(headAnchor != null ? headAnchor.name : "null")}");
            }
        }

        if (rightControllerAnchor == null)
        {
            var rig = FindFirstObjectByType<OVRCameraRig>();
            if (rig != null)
            {
                rightControllerAnchor = rig.rightControllerAnchor;
            }
        }

        if (headAnchor == null && Camera.main != null)
        {
            headAnchor = Camera.main.transform;
            QuestDebug.Log($"ExitPanel using Camera.main headAnchor={headAnchor.name}");
        }
    }

    private void HandleControllerButton()
    {
        if (rightControllerAnchor == null || headAnchor == null || rectTransform == null || buttonRectTransform == null)
        {
            return;
        }

        var buttonOneDown = OVRInput.GetDown(OVRInput.Button.One);
        var buttonOneHeld = OVRInput.Get(OVRInput.Button.One);

        if (!buttonOneHeld)
        {
            if (isDragging)
            {
                QuestDebug.Log($"ExitPanel drag end offset={followOffsetMeters:F3}");
            }

            isDragging = false;
            return;
        }

        if (!TryGetControllerPanelPoint(out var panelLocalPoint))
        {
            return;
        }

        var isOverButton = IsOverButton(panelLocalPoint);
        var isOverEdge = IsButtonEdge(panelLocalPoint);

        if (buttonOneDown && isOverButton && !isOverEdge)
        {
            QuestDebug.Log("ExitPanel controller+A quit");
            Quit();
            return;
        }

        if (buttonOneDown && isOverEdge)
        {
            isDragging = true;
            dragGrabLocalPoint = panelLocalPoint;
            QuestDebug.Log("ExitPanel drag start");
        }

        if (isDragging)
        {
            SetOffsetFromControllerRay();
        }
    }

    private bool TryGetControllerPanelPoint(out Vector2 panelLocalPoint)
    {
        panelLocalPoint = Vector2.zero;
        var ray = new Ray(rightControllerAnchor.position, rightControllerAnchor.forward);
        var plane = new Plane(transform.forward, transform.position);

        if (!plane.Raycast(ray, out var distance) || distance < 0f || distance > 10f)
        {
            return false;
        }

        var worldPoint = ray.GetPoint(distance);
        panelLocalPoint = rectTransform.InverseTransformPoint(worldPoint);
        return true;
    }

    private bool IsButtonEdge(Vector2 panelLocalPoint)
    {
        if (buttonRectTransform == null)
        {
            return false;
        }

        if (!TryGetButtonBounds(out var bounds) || !bounds.Contains(panelLocalPoint))
        {
            return false;
        }

        var left = bounds.min.x;
        var bottom = bounds.min.y;
        var right = bounds.max.x;
        var top = bounds.max.y;
        var edge = Mathf.Min(dragEdgePixels, Mathf.Min(right - left, top - bottom) * 0.35f);

        return panelLocalPoint.x <= left + edge
            || panelLocalPoint.x >= right - edge
            || panelLocalPoint.y <= bottom + edge
            || panelLocalPoint.y >= top - edge;
    }

    private bool IsOverButton(Vector2 panelLocalPoint)
    {
        return TryGetButtonBounds(out var bounds) && bounds.Contains(panelLocalPoint);
    }

    private bool TryGetButtonBounds(out Bounds bounds)
    {
        bounds = default;
        if (rectTransform == null || buttonRectTransform == null)
        {
            return false;
        }

        bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(rectTransform, buttonRectTransform);
        return true;
    }

    private void SetOffsetFromControllerRay()
    {
        var forward = Vector3.ProjectOnPlane(headAnchor.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.001f)
        {
            forward = headAnchor.forward;
        }

        var right = Vector3.ProjectOnPlane(headAnchor.right, Vector3.up).normalized;
        if (right.sqrMagnitude < 0.001f)
        {
            right = Vector3.Cross(Vector3.up, forward).normalized;
        }

        var baseCenter = headAnchor.position + forward * distanceMeters + Vector3.down * 0.35f;
        var plane = new Plane(forward, baseCenter);
        var ray = new Ray(rightControllerAnchor.position, rightControllerAnchor.forward);
        if (!plane.Raycast(ray, out var distance) || distance < 0f || distance > 10f)
        {
            return;
        }

        var hit = ray.GetPoint(distance);
        var fromBase = hit - baseCenter;
        var scale = transform.localScale.x;
        var desiredOffsetX = Vector3.Dot(fromBase, right) - dragGrabLocalPoint.x * scale;
        var desiredOffsetY = Vector3.Dot(fromBase, Vector3.up) - dragGrabLocalPoint.y * scale;

        followOffsetMeters.x = Mathf.Clamp(desiredOffsetX, -maxHorizontalOffsetMeters, maxHorizontalOffsetMeters);
        followOffsetMeters.y = Mathf.Clamp(desiredOffsetY, -maxVerticalOffsetMeters, maxVerticalOffsetMeters);
    }

    private bool IsLookingAtPanel()
    {
        if (headAnchor == null || rectTransform == null)
        {
            return false;
        }

        var toPanel = (transform.position - headAnchor.position).normalized;
        return Vector3.Dot(headAnchor.forward, toPanel) > 0.96f;
    }

    private static void Quit()
    {
        QuestDebug.Log("ExitPanel Application.Quit");
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}
