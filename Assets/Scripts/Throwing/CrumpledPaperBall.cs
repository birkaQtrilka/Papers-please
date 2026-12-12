using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Turns the crumpled paper model into a throwable physics ball.
/// TrashBagZone sets InBag when the ball drops into the bag.
/// Hitting any solid collider not on the "Trash" layer sets Missed.
/// Unity 6 API (linearVelocity / linearDamping). On 2022 and older use velocity / drag.
/// </summary>
[DisallowMultipleComponent]
public sealed class CrumpledPaperBall : MonoBehaviour
{
    private const string TrashLayerName = "Trash";
    private const string NPCLayerName = "NPC";

    public Rigidbody Body { get; private set; }
    public Action<AudioResource> PlayControllerAudioCallback { get; set; }

    public float SpatialBlend { get; set; } = 1f;
    public float MinDistance { get; set; } = 1f;
    public float MaxDistance { get; set; } = 50f;

    /// <summary>World-space radius, used by the trajectory preview's sphere casts.</summary>
    public float WorldRadius { get; private set; }

    /// <summary>Set by TrashBagZone.</summary>
    public bool InBag { get; set; }

    /// <summary>Set when the launched ball hits any collider not on the "Trash" layer.</summary>
    public bool Missed { get; private set; }

    private bool _launched;
    private int _trashLayer;
    private int _npcLayer;
    private readonly List<AudioSource> _audioPool = new List<AudioSource>();

    public AudioResource paperHitSound;
    public AudioResource angryManSound;

    /// <param name="model">Transform carrying the mesh with the crumple material. Its pivot is the ball's centre.</param>
    /// <param name="localRadius">Ball radius in the model's local units (the shader's _Radius).</param>
    public static CrumpledPaperBall Create(Transform model, float localRadius)
    {
        // Approve/Disapprove zones or the old box collider must not ride along as compound colliders.
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;

        var sphere = model.gameObject.AddComponent<SphereCollider>();
        sphere.radius = localRadius; // Unity scales this by the transform's lossy scale

        if (!model.TryGetComponent(out Rigidbody body)) body = model.gameObject.AddComponent<Rigidbody>();
        body.constraints = RigidbodyConstraints.None;
        body.useGravity = true;
        body.isKinematic = true;      // held in place until thrown
        body.linearDamping = 0f;      // zero drag keeps the trajectory preview exact
        body.angularDamping = 0.2f;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        var ball = model.gameObject.AddComponent<CrumpledPaperBall>();
        ball.Body = body;
        ball._trashLayer = LayerMask.NameToLayer(TrashLayerName);
        ball._npcLayer = LayerMask.NameToLayer(NPCLayerName);

        if (ball._trashLayer == -1)
        {
            Debug.LogWarning($"Layer \"{TrashLayerName}\" does not exist. Any collision will count as a miss.", ball);
        }

        if (ball._npcLayer == -1)
        {
            Debug.LogWarning($"Layer \"{NPCLayerName}\" does not exist. NPC hit sounds will not trigger.", ball);
        }

        Vector3 s = model.lossyScale;
        ball.WorldRadius = localRadius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        return ball;
    }

    public void Launch(Vector3 velocity, Vector3 angularVelocity)
    {
        _launched = true;
        Body.isKinematic = false;
        Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // don't tunnel through the bag trigger
        Body.linearVelocity = velocity;
        Body.angularVelocity = angularVelocity;
    }

    /// <summary>Let go without throwing (e.g. the round ended while aiming).</summary>
    public void Drop()
    {
        _launched = false;
        Body.isKinematic = false;
    }

    private void OnCollisionEnter(Collision collision)
    {
        GameObject hitObject = collision.collider.gameObject;
        Debug.Log($"CrumpledPaperBall collided with {hitObject.name} (layer {hitObject.layer})");

        if (_npcLayer != -1 && hitObject.layer == _npcLayer)
        {
            PlayControllerSound(angryManSound);
        }
        else if (!InBag)
        {
            PlayBallSound(paperHitSound);
        }

        if (!_launched || InBag || Missed) return;
        if (_trashLayer == -1 || hitObject.layer != _trashLayer)
        {
            Missed = true;
        }
    }

    public void PlayBallSound(AudioResource sound)
    {
        if (sound == null) return;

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
            freeSource = gameObject.AddComponent<AudioSource>();
            freeSource.loop = false;
            freeSource.playOnAwake = false;
            _audioPool.Add(freeSource);
        }

        freeSource.spatialBlend = SpatialBlend;
        freeSource.minDistance = MinDistance;
        freeSource.maxDistance = MaxDistance;
        freeSource.resource = sound;
        freeSource.Play();
    }

    private void PlayControllerSound(AudioResource sound)
    {
        if (sound == null) return;
        PlayControllerAudioCallback?.Invoke(sound);
    }
}