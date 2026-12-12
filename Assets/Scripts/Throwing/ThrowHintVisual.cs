using TMPro;
using UnityEngine;

/// <summary>
/// Billboarded "you can grab this" hint: a spinning doodle circle around the crumpled ball
/// plus a text label above it. Shown/hidden by PaperThrowController.
/// Keep this object at the top level of the hierarchy (not under a scaled parent).
/// </summary>
public sealed class ThrowHintVisual : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Camera that RENDERS the ball (the one the billboard faces). Empty = Camera.main.")]
    [SerializeField] private Camera _camera;
    [Tooltip("Child object holding the circle and the label. Toggled on/off.")]
    [SerializeField] private GameObject _visuals;
    [SerializeField] private SpriteRenderer _circle;
    [SerializeField] private TextMeshPro _label;

    [Header("Circle")]
    [Tooltip("Circle diameter relative to the ball's diameter.")]
    [SerializeField] private float _sizeMultiplier = 1.6f;
    [Tooltip("Degrees per second. Negative = other direction.")]
    [SerializeField] private float _spinSpeed = 60f;
    [Tooltip("Extra distance towards the camera on top of the ball radius, so the ball never covers the circle.")]
    [SerializeField] private float _cameraOffset = 0.05f;


    [Header("Rendering")]
    [Tooltip("Copy the ball's layer so the same camera that renders the ball also renders the hint.")]
    [SerializeField] private bool _matchBallLayer = true;

    private CrumpledPaperBall _target;
    private bool _visible;

    private void Awake()
    {
        if (_visuals != null) _visuals.SetActive(false);
    }

    public void Show(CrumpledPaperBall ball)
    {
        if (ball == null || _visuals == null) return;
        _target = ball;

        float ballRadius = ball.WorldRadius;

        if (_circle != null && _circle.sprite != null)
        {
            float diameter = ballRadius * 2f * _sizeMultiplier;
            float spriteWidth = Mathf.Max(_circle.sprite.bounds.size.x, 0.0001f);
            _circle.transform.localScale = Vector3.one * (diameter / spriteWidth);
        }

        if (_matchBallLayer) SetLayerRecursive(_visuals.transform, ball.gameObject.layer);

        _visible = true;
        _visuals.SetActive(true);
        Place(); // avoid a one-frame flash at the wrong position
    }

    public void Hide()
    {
        _visible = false;
        _target = null;
        if (_visuals != null) _visuals.SetActive(false);
    }

    private void LateUpdate()
    {
        if (!_visible) return;
        if (_target == null) { Hide(); return; } // ball got destroyed

        Place();
        if (_circle != null)
            _circle.transform.Rotate(0f, 0f, -_spinSpeed * Time.deltaTime, Space.Self);
    }

    private void Place()
    {
        Camera cam = _camera != null ? _camera : Camera.main;
        if (cam == null || _target == null) return;

        Transform camT = cam.transform;
        Vector3 center = _target.transform.position;
        Vector3 towardCamera = (camT.position - center).normalized;

        transform.SetPositionAndRotation(
            center + towardCamera * (_target.WorldRadius + _cameraOffset),
            camT.rotation); // billboard: parallel to the screen
    }

    private static void SetLayerRecursive(Transform root, int layer)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
    }
}