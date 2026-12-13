using TMPro;
using UnityEngine;

[RequireComponent(typeof(TextMeshPro))]
public class TextFloater : MonoBehaviour
{
    [SerializeField] private float duration = 1f;
    [SerializeField] private float riseHeight = 1.5f;

    [Tooltip("Higher = starts fast and slows down more aggressively. 1 = constant speed.")]
    [SerializeField, Range(1f, 5f)] private float slowdown = 2f;

    [Tooltip("Fraction of the lifetime at which fading begins (0 = fade the whole time).")]
    [SerializeField, Range(0f, 1f)] private float fadeStart = 0.3f;

    private TextMeshPro tmp;
    private Vector3 startPosition;
    private Color startColor;
    private float elapsed;

    private void Awake()
    {
        tmp = GetComponent<TextMeshPro>();
    }

    public void Init(string text, Color color)
    {
        tmp.SetText(text);
        tmp.color = color;

        startColor = color;
        startPosition = transform.position;
        elapsed = 0f;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);

        // Ease-out: fast at the start, velocity approaches zero at the end
        float eased = 1f - Mathf.Pow(1f - t, slowdown);
        transform.position = startPosition + Vector3.up * (riseHeight * eased);

        // Fade out, optionally holding full opacity for the first part
        float fadeT = Mathf.InverseLerp(fadeStart, 1f, t);
        Color c = startColor;
        c.a = startColor.a * (1f - fadeT);
        tmp.color = c;

        if (t >= 1f)
        {
            Destroy(gameObject);
        }
    }
}