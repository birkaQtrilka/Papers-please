using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// Slingshot-style throw: drag left/right to aim, pull DOWN for power, release to throw.
/// The trajectory preview is simulated with the same stepping PhysX uses (semi-implicit Euler at
/// fixedDeltaTime, zero drag), so it is exact until the ball touches something. It is cut off after
/// PreviewLength world units so the player has to judge the rest of the flight.
/// </summary>
public sealed class PaperThrowController : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [Header("Aiming")]
    [Tooltip("Forward = direction towards the bag at zero yaw. Only its heading (rotation around Y) is used.")]
    [SerializeField] private Transform _aimReference;
    [SerializeField] private float _launchPitch = 45f;
    [Tooltip("Max left/right deviation in degrees at full horizontal drag.")]
    [SerializeField] private float _maxYaw = 35f;
    [SerializeField] private float _minSpeed = 3f;
    [SerializeField] private float _maxSpeed = 9f;
    [Tooltip("Screen pixels of drag that equal full power / full yaw.")]
    [SerializeField] private float _maxDragPixels = 250f;
    [Tooltip("Pulling less than this fraction releases without throwing (lets the player cancel).")]
    [Range(0.01f, 0.5f)][SerializeField] private float _minPowerToThrow = 0.08f;
    [Tooltip("Exponential smoothing speed for mouse/touch drag. Higher = snappier, 0 = raw input.")]
    [SerializeField] private float _aimSmoothSpeed = 18f;
    [SerializeField] private float _spin = 8f;
    [Tooltip("Optional. PlayerCamera follows the mouse position, so it is frozen while dragging.")]
    [SerializeField] private PlayerCamera _playerCamera;

    [Header("Trajectory preview")]
    [SerializeField] private LineRenderer _line;
    [Tooltip("Path length (world units) that is drawn. Shorter = harder.")]
    [SerializeField] private float _previewLength = 2.5f;
    [SerializeField] private int _maxPreviewSteps = 300;
    [Tooltip("End the preview at the first solid collider the ball would touch.")]
    [SerializeField] private bool _stopPreviewOnHit = true;
    [SerializeField] private LayerMask _previewMask = ~0;
    [Tooltip("How fast the line texture scrolls forward (tiles per second). Requires Wrap Mode = Repeat.")]
    [SerializeField] private float _textureScrollSpeed = 1.5f;

    [Header("End Ball Preview")]
    [Tooltip("Optional collider-free sphere mesh placed at the end of the preview arc.")]
    [SerializeField] private Transform _endBallPreview;
    [Tooltip("Scale the end preview sphere to match the crumpled ball's world diameter.")]
    [SerializeField] private bool _matchBallRadius = true;
    [SerializeField] private Color _endBallDefaultColor = new Color(1f, 1f, 1f, 0.35f);
    [SerializeField] private Color _endBallHitColor = new Color(1f, 0.8f, 0.2f, 0.7f);

    [Header("Audio")]
    [SerializeField] private AudioResource _successHit;
    [SerializeField] private AudioResource _hit;
    [SerializeField] private AudioResource _launch;
    [SerializeField] private AudioResource _angryMan;

    [Header("3D Audio Settings")]
    [Range(0f, 1f)]
    [Tooltip("0 = 2D (constant volume), 1 = 3D (volume attenuates with distance from the ball).")]
    [SerializeField] private float _ballSpatialBlend = 1f;
    [SerializeField] private float _ballMinDistance = 1f;
    [SerializeField] private float _ballMaxDistance = 50f;
    [Space]
    [Range(0f, 1f)]
    [Tooltip("0 = 2D (constant volume), 1 = 3D (volume attenuates with distance from this controller).")]
    [SerializeField] private float _controllerSpatialBlend = 1f;
    [SerializeField] private float _controllerMinDistance = 1f;
    [SerializeField] private float _controllerMaxDistance = 50f;
    [Header("Hint")]
    [Tooltip("Optional. Shown over the ball while the player can start a drag.")]
    [SerializeField] private ThrowHintVisual _hint;
    [Tooltip("Optional. Shown above the trash bin whenever a crumbled paper is active.")]
    [SerializeField] private TrashBinArrowVisual _binArrow;

    public UnityEvent Thrown;

    private InputAction _pointer;
    private InputAction _press;
    private readonly List<Vector3> _points = new List<Vector3>(320);
    private readonly List<AudioSource> _audioPool = new List<AudioSource>();
    private bool _cameraWasCinematic;

    private Material _lineMaterial;
    private float _scrollOffset;
    private Renderer _endBallRenderer;
    private MaterialPropertyBlock _endBallPropBlock;

    private void Awake()
    {
        _pointer = new InputAction("ThrowPointer", InputActionType.Value, "<Pointer>/position");
        _press = new InputAction("ThrowPress", InputActionType.Button, "<Mouse>/leftButton");
        _press.AddBinding("<Touchscreen>/primaryTouch/press");
        HideBinArrow();
        CreatePooledAudioSource();

        if (_line != null)
        {
            _line.useWorldSpace = true;
            _line.textureMode = LineTextureMode.Tile;
            _lineMaterial = _line.material;
            _line.enabled = false;
        }

        if (_endBallPreview != null)
        {
            _endBallRenderer = _endBallPreview.GetComponentInChildren<Renderer>();
            _endBallPropBlock = new MaterialPropertyBlock();
            _endBallPreview.gameObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        _pointer.Dispose();
        _press.Dispose();
        if (_lineMaterial != null) Destroy(_lineMaterial);
    }

    private AudioSource CreatePooledAudioSource()
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.loop = false;
        source.playOnAwake = false;
        _audioPool.Add(source);
        return source;
    }

    private void ShowHint(CrumpledPaperBall ball)
    {
        if (_hint != null) _hint.Show(ball);
    }

    private void HideHint()
    {
        if (_hint != null) _hint.Hide();
    }
    private void ShowBinArrow()
    {
        if (_binArrow != null) _binArrow.Show();
    }

    private void HideBinArrow()
    {
        if (_binArrow != null) _binArrow.Hide();
    }

    public void PlayAudio(AudioResource resource)
    {
        if (resource == null) return;

        AudioSource freeSource = null;
        for (int i = 0; i < _audioPool.Count; i++)
        {
            if (!_audioPool[i].isPlaying)
            {
                freeSource = _audioPool[i];
                break;
            }
        }

        if (freeSource == null)
        {
            freeSource = CreatePooledAudioSource();
        }

        freeSource.spatialBlend = _controllerSpatialBlend;
        freeSource.minDistance = _controllerMinDistance;
        freeSource.maxDistance = _controllerMaxDistance;
        freeSource.resource = resource;
        freeSource.Play();
    }

    /// <summary>
    /// Whole aim -> throw -> outcome sequence. onResolved(true) = in the bag, false = missed.
    /// onResolved is NOT called if shouldAbort() turns true first (round ended).
    /// </summary>
    public IEnumerator Run(CrumpledPaperBall ball, Func<bool> shouldAbort, Action<bool> onResolved)
    {
        bool dragging = false;
        bool hasShot = false;
        Vector2 dragStart = default;
        Vector2 smoothedPull = default;
        Vector3 shot = default;
        _cameraWasCinematic = _playerCamera != null && _playerCamera.isCinematic;
        _pointer.Enable();
        _press.Enable();

        ball.paperHitSound = _hit;
        ball.angryManSound = _angryMan;
        ball.SpatialBlend = _ballSpatialBlend;
        ball.MinDistance = _ballMinDistance;
        ball.MaxDistance = _ballMaxDistance;
        ball.PlayControllerAudioCallback = PlayAudio;

        try
        {
            ShowHint(ball);
            ShowBinArrow();
            while (true)
            {
                if (shouldAbort())
                {
                    ball.Drop();
                    yield break;
                }

                if (PauseManager.IsPaused)
                {
                    if (dragging)
                    {
                        dragging = false;
                        hasShot = false;
                        HidePreview();
                        SetCameraFrozen(false);
                        ShowHint(ball);
                    }
                    yield return null;
                    continue;
                }

                if (!dragging)
                {
                    if (_press.WasPressedThisFrame())
                    {
                        dragging = true;
                        hasShot = false;
                        _scrollOffset = 0f;
                        dragStart = _pointer.ReadValue<Vector2>();
                        smoothedPull = Vector2.zero;
                        SetCameraFrozen(true);
                        HideHint();
                    }
                }
                else if (_press.IsPressed())
                {
                    Vector2 rawPull = dragStart - _pointer.ReadValue<Vector2>(); // slingshot: pull back = launch forward
                    if (_aimSmoothSpeed > 0f)
                    {
                        float t = 1f - Mathf.Exp(-_aimSmoothSpeed * Time.deltaTime);
                        smoothedPull = Vector2.Lerp(smoothedPull, rawPull, t);
                    }
                    else
                    {
                        smoothedPull = rawPull;
                    }

                    hasShot = TryComputeShot(smoothedPull, out shot);
                    if (hasShot) DrawPreview(ball, shot);
                    else HidePreview();
                }
                else
                {
                    // Released. Use the smoothed shot from the last pressed frame so release matches the preview.
                    dragging = false;
                    HidePreview();
                    SetCameraFrozen(false);
                    if (hasShot) break;
                    ShowHint(ball);
                }

                yield return null;
            }
            // 2. Throw. Same position and velocity the preview used.
            HideHint();
            HideBinArrow();
            ball.Launch(shot, UnityEngine.Random.onUnitSphere * _spin);
            PlayAudio(_launch);
            Thrown?.Invoke();

            // 3. Wait for the outcome: bag trigger = hit; solid collision off the "Trash" layer = miss.
            while (!ball.InBag && !ball.Missed)
            {
                if (shouldAbort()) yield break;
                yield return null;
            }

            if (ball.InBag)
            {
                PlayAudio(_successHit);
            }

            onResolved?.Invoke(ball.InBag);
        }
        finally
        {
            HideHint();  
            HideBinArrow();
            HidePreview();
            SetCameraFrozen(false);
            _pointer.Disable();
            _press.Disable();
        }
    }

    private bool TryComputeShot(Vector2 pull, out Vector3 velocity)
    {
        velocity = default;
        float power = Mathf.Clamp01(pull.y / _maxDragPixels);
        if (power < _minPowerToThrow) return false;

        float yaw = Mathf.Clamp(pull.x / _maxDragPixels, -1f, 1f) * _maxYaw;
        Vector3 heading = _aimReference != null
            ? Vector3.ProjectOnPlane(_aimReference.forward, Vector3.up)
            : Vector3.forward;
        if (heading.sqrMagnitude < 1e-4f) heading = Vector3.forward;

        Quaternion frame = Quaternion.LookRotation(heading.normalized, Vector3.up);
        Vector3 dir = frame * (Quaternion.Euler(-_launchPitch, yaw, 0f) * Vector3.forward);
        velocity = dir * Mathf.Lerp(_minSpeed, _maxSpeed, power);
        return true;
    }

    private void DrawPreview(CrumpledPaperBall ball, Vector3 velocity)
    {
        if (_line == null) return;
        SimulateArc(ball.transform.position + Vector3.forward * .05f, velocity, ball.WorldRadius, _points, out bool hitSomething);

        _line.enabled = true;
        _line.positionCount = _points.Count;
        for (int i = 0; i < _points.Count; i++) _line.SetPosition(i, _points[i]);

        if (_lineMaterial != null && _textureScrollSpeed != 0f)
        {
            _scrollOffset = Mathf.Repeat(_scrollOffset - _textureScrollSpeed * Time.deltaTime, 1f);
            Vector2 offset = _lineMaterial.mainTextureOffset;
            offset.x = _scrollOffset;
            _lineMaterial.mainTextureOffset = offset;
        }

        if (_endBallPreview != null && _points.Count > 0)
        {
            _endBallPreview.gameObject.SetActive(true);
            _endBallPreview.position = _points[_points.Count - 1];
            if (_matchBallRadius)
            {
                _endBallPreview.localScale = Vector3.one * (ball.WorldRadius * 2f);
            }

            if (_endBallRenderer != null)
            {
                Color tint = hitSomething ? _endBallHitColor : _endBallDefaultColor;
                _endBallRenderer.GetPropertyBlock(_endBallPropBlock);
                _endBallPropBlock.SetColor(BaseColorId, tint);
                _endBallPropBlock.SetColor(ColorId, tint);
                _endBallRenderer.SetPropertyBlock(_endBallPropBlock);
            }
        }
    }

    private void HidePreview()
    {
        if (_line != null) _line.enabled = false;
        if (_endBallPreview != null) _endBallPreview.gameObject.SetActive(false);
    }

    /// <summary>
    /// Mirrors PhysX: per fixed step, velocity += g*dt first, then position += velocity*dt.
    /// (The closed-form parabola drifts ~10 cm per second of flight at 50 Hz, so we don't use it.)
    /// </summary>
    private void SimulateArc(Vector3 start, Vector3 velocity, float radius, List<Vector3> result, out bool hitSomething)
    {
        result.Clear();
        result.Add(start);
        hitSomething = false;

        float dt = Time.fixedDeltaTime;
        Vector3 gravity = Physics.gravity;
        Vector3 p = start;
        Vector3 v = velocity;
        float remaining = _previewLength;

        for (int i = 0; i < _maxPreviewSteps && remaining > 0f; i++)
        {
            v += gravity * dt;
            Vector3 step = v * dt;
            float len = step.magnitude;
            if (len < 1e-6f) return;
            Vector3 dir = step / len;

            float castDist = Mathf.Min(len, remaining);

            // The ball's own collider overlaps the start of the cast, and sphere casts ignore initial overlaps.
            if (_stopPreviewOnHit &&
                Physics.SphereCast(p, radius * 0.95f, dir, out RaycastHit hit, castDist, _previewMask, QueryTriggerInteraction.Ignore))
            {
                result.Add(p + dir * hit.distance);
                hitSomething = true;
                return;
            }

            if (len >= remaining)
            {
                result.Add(p + dir * remaining);
                return;
            }

            p += step;
            remaining -= len;
            result.Add(p);
        }
    }

    private void SetCameraFrozen(bool frozen)
    {
        if (_playerCamera != null) _playerCamera.isCinematic = frozen || _cameraWasCinematic;
    }
}