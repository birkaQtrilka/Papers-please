using UnityEngine;

/// <summary>
/// Gently wobbles a pointer arrow up and down above the trash bin while active.
/// </summary>
public sealed class TrashBinArrowVisual : MonoBehaviour
{
    [SerializeField] private float _wobbleAmplitude = 0.12f;
    [SerializeField] private float _wobbleSpeed = 3.5f;

    private Vector3 _baseLocalPosition;
    private float _elapsed;
    private bool _initialized;

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        EnsureInitialized();
        _elapsed = 0f;
        transform.localPosition = _baseLocalPosition;
    }

    private void OnDisable()
    {
        if (_initialized)
        {
            transform.localPosition = _baseLocalPosition;
        }
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;
        float offsetY = Mathf.Sin(_elapsed * _wobbleSpeed) * _wobbleAmplitude;
        transform.localPosition = _baseLocalPosition + Vector3.up * offsetY;
    }

    public void Show()
    {
        EnsureInitialized();
        _elapsed = 0f;
        transform.localPosition = _baseLocalPosition;
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
    }

    public void Hide()
    {
        EnsureInitialized();
        transform.localPosition = _baseLocalPosition;
        if (gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _baseLocalPosition = transform.localPosition;
        _initialized = true;
    }
}