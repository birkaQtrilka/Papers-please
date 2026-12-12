using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Put this on a trigger collider inside the bag's opening (below the rim).
/// The bag itself needs separate SOLID colliders for its walls and bottom.
/// </summary>
[RequireComponent(typeof(Collider))]
public sealed class TrashBagZone : MonoBehaviour
{
    [Tooltip("Ignore balls that are moving upward (bounced up from the floor, popped out of the bag, ...).")]
    [SerializeField] private bool _requireDescending = true;

    [Tooltip("Hook up a sound / particle here.")]
    public UnityEvent BallScored;

    private void Reset() => GetComponent<Collider>().isTrigger = true;

    private void OnTriggerEnter(Collider other) => TryScore(other);

    // Stay too, so a ball that entered while still rising is counted once it starts falling.
    private void OnTriggerStay(Collider other) => TryScore(other);

    private void TryScore(Collider other)
    {
        Rigidbody body = other.attachedRigidbody;
        if (body == null || !body.TryGetComponent(out CrumpledPaperBall ball) || ball.InBag) return;
        if (_requireDescending && body.linearVelocity.y > 0f) return;
        ball.InBag = true;
        BallScored?.Invoke();
    }
}