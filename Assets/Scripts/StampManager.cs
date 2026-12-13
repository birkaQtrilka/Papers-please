using System.Collections;
using UnityEngine;
using UnityEngine.Events;

public class StampManager : MonoBehaviour
{
    public UnityEvent StampFinished;
    public UnityEvent PaperTrashed;
    public UnityEvent InkPressed;
    public UnityEvent InkStamped;
    public UnityEvent ScoreChanged;

    [SerializeField] SceneTransitionManager fadeEffector;
    [SerializeField] float fadeTime = .2f;
    [SerializeField] float fadeVignete = .2f;
    [SerializeField] float fadeUI = 0f;
    [SerializeField] AnimationCurve fadeCurve;
    [SerializeField] ScoreUI scoreUI;

    [SerializeField] Transform toStampPaperPosition;

    [SerializeField] Stamper stamper;
    [SerializeField] Transform raisedPosition;
    [SerializeField] Transform approveInk;
    [SerializeField] Transform disapproveInk;
    [SerializeField] Transform stampedRaisedPosition;
    [SerializeField] Transform folderSpot;

    [SerializeField] CurveFollowData paperFollowData;
    [SerializeField] CurveFollowData paperFollowData2;
    [SerializeField] CurveFollowData d3;
    [SerializeField] float finalpositionLerpTime;
    [SerializeField] float stampTime;
    [SerializeField] float inkRaiseTime = .2f;
    [SerializeField] float inkPressTime = .1f;
    [SerializeField] float stampRaiseTime;
    [SerializeField] float stampRaiseHoldTime;
    [SerializeField] float paperHoldTime = .2f;
    [SerializeField] float trashPaperTime = .9f;

    [SerializeField] Curve watchToDeskPath;
    [SerializeField] Curve stampToPaperPath;
    [SerializeField] Curve paperToStampPath;
    [SerializeField] Curve deskToFolderPath;
    [SerializeField] AudioSource paperAS;
    [SerializeField] AudioSource wrongAS;
    [SerializeField] AudioSource correctAS;

    public int Score = 0;

    [Header("Special Papers")]
    [SerializeField] private SpecialPaperEffectController _specialPaperEffects;
    [SerializeField] private int _correctPoints = 100;
    [SerializeField] private int _wrongPoints = -50;

    [Header("Crumpled Paper Throw")]
    [Tooltip("Leave empty to disable the mechanic.")]
    [SerializeField] private PaperThrowController _paperThrow;
    [Tooltip("Chance that a REJECTED normal paper is crumpled instead of stamped (right or wrong rejection alike).")]
    [SerializeField, Range(0f, 1f)] private float _crumpleChance = 0.25f;
    [SerializeField] private int _throwHitPoints = 150;
    [SerializeField] private int _throwMissPoints = -75;
    [Tooltip("Where the crumpled ball is held while the player aims. Optional.")]
    [SerializeField] private Transform _throwSpot;
    [SerializeField] private float _crumpleDuration = 0.35f;
    [SerializeField] private AnimationCurve _crumpleCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Seconds the ball stays in the world after the throw is resolved.")]
    [SerializeField] private float _ballCleanupDelay = 5f;

    private static readonly int CrumpleId = Shader.PropertyToID("_Crumple");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");

    private bool _roundEnded;
    public bool IsStamping { get; private set; }
    public bool RoundEnded => _roundEnded;

    public void EndRound()
    {
        if (_roundEnded) return;
        _roundEnded = true;
        if (_specialPaperEffects != null) _specialPaperEffects.EndRound();
    }

    GameObject _lastPaper;
    private void Start()
    {
        scoreUI.UpdateScore(Score);
    }

    public void TrashPaper(StampData stampData)
    {
        stampData.PaperObject.SetParent(null);
        CurveFollower paperPutFollower = new(paperFollowData, stampData.PaperObject);
        StartCoroutine(paperPutFollower.LerpToTransform(folderSpot, trashPaperTime));
        paperAS.Play();
        //DestroyLastPaper(stampData.PaperObject.gameObject);
        PaperTrashed?.Invoke();
    }

    public void StampPaper(StampData stampData)
    {
        if (_roundEnded || IsStamping || stampData.DocData == null || stampData.PaperObject == null) return;
        IsStamping = true;

        // Some rejected papers are crumpled and thrown instead of stamped.
        // IsStamping stays true for the whole throw, and StampFinished fires at the end,
        // so QueueManager's existing "wait until the paper is done" logic keeps working.
        if (ShouldCrumple(stampData))
        {
            StartCoroutine(CrumpleAndThrow(stampData));
            return;
        }

        DeactivateApproveColliders(stampData.PaperObject);
        stampData.PaperObject.SetParent(null);
        paperFollowData.path = watchToDeskPath;
        CurveFollower paperPutFollower = new(paperFollowData, stampData.PaperObject);
        StartCoroutine(paperPutFollower.WalkLoop(toStampPaperPosition, finalpositionLerpTime));

        paperPutFollower.OnFinishedWalking += () => {
            StartCoroutine(
                MoveStamperAnimation(stampData)
            );

            paperPutFollower.RemoveSubscriptions();
        };
    }

    private bool ShouldCrumple(StampData stampData)
    {
        return _paperThrow != null
            && !stampData.Approved                 // only rejected papers, whether the rejection was right or wrong
            && !stampData.DocData.IsSpecial        // special papers keep their normal flow
            && Random.value < _crumpleChance;
    }

    private IEnumerator CrumpleAndThrow(StampData stampData)
    {
        Transform root = stampData.PaperObject;
        Transform model = stampData.PaperModel != null ? stampData.PaperModel : root;

        // Take the paper out of the approve/disapprove interaction (same idea as DeactivateApproveColliders).
        foreach (var c in root.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        root.SetParent(null);
        yield return null; // lets SelectManager clear its hover highlight before the paper changes

        var meshRenderer = model.GetComponentInChildren<Renderer>();
        Material mat = meshRenderer != null ? meshRenderer.material : null; // already an instance (NPC.SetDocData)
        //meshRenderer.SetMaterials()
        float ballRadius = 0.2f;
        if (mat != null)
        {
            if (mat.HasProperty(RadiusId)) ballRadius = mat.GetFloat(RadiusId);
            mat.SetFloat(SeedId, Random.value * 100f); // every paper crumples differently
        }

        // Crumple, and carry the ball to the throw spot at the same time.
        paperAS.Play();
        Vector3 from = model.position;
        Vector3 to = _throwSpot != null ? _throwSpot.position : from;
        for (float t = 0f; t < _crumpleDuration; t += Time.deltaTime)
        {
            float k = t / _crumpleDuration;
            if (mat != null) mat.SetFloat(CrumpleId, _crumpleCurve.Evaluate(k));
            model.position = Vector3.Lerp(from, to, k);
            yield return null;
        }
        if (mat != null) mat.SetFloat(CrumpleId, 1f);
        model.position = to;

        // Detach the mesh from the rest of the paper (approve/disapprove zones etc.) and make it a physics ball.
        if (model != root)
        {
            model.SetParent(null, true);
            Destroy(root.gameObject);
        }
        CrumpledPaperBall ball = CrumpledPaperBall.Create(model, ballRadius);

        yield return _paperThrow.Run(ball, () => _roundEnded, hit =>
        {
            bool correct = stampData.Approved == stampData.DocData.shouldApprove;
            int guessPoints = correct ? _correctPoints : _wrongPoints;
            int throwPoints = hit ? _throwHitPoints : _throwMissPoints;

            ApplyNormalPaperResult(correct, guessPoints + throwPoints);
            scoreUI.UpdateScore(Score);
            if (hit)
            {
                TextFloaterFactory.Create("+"+throwPoints, ball.transform.position, Color.green);
            }
            else
            {
                TextFloaterFactory.Create(""+throwPoints, ball.transform.position, Color.red);
            }
        });

        Destroy(ball.gameObject, _ballCleanupDelay);
        IsStamping = false;
        StampFinished?.Invoke(); // QueueManager: advance the queue, game-over check (negative score), win check
    }

    IEnumerator MoveStamperAnimation(StampData stampData)
    {
        bool approved = stampData.Approved;
        Transform docObject = stampData.PaperObject;

        paperFollowData.path = stampToPaperPath;
        CurveFollower paperDeskFollower = new(paperFollowData, stamper.transform);
        yield return StartCoroutine(paperDeskFollower.LerpToTransform(raisedPosition, inkRaiseTime));

        Transform inkToActivate = approved ? approveInk : disapproveInk;
        yield return StartCoroutine(paperDeskFollower.LerpToTransform(inkToActivate, inkPressTime));

        stamper.PlayStampEffect(approved);

        InkPressed?.Invoke();

        Transform stampPaperPosition = approved ? docObject.Find("Approve") : docObject.Find("Disapprove");
        CurveFollower stampFollower = new(paperFollowData2, stamper.transform, stampToPaperPath);

        yield return StartCoroutine(stampFollower.WalkLoop(stampPaperPosition, stampTime));


        ResolvePaper(stampData);
        scoreUI.UpdateScore(Score);
        var inkRenderer = stampPaperPosition.Find("Stamp");
        inkRenderer.gameObject.SetActive(true);
        stamper.PlayStampEffect(approved);


        InkStamped?.Invoke();
        StartCoroutine(AfterStamp(inkToActivate));
        yield return new WaitForSeconds(paperHoldTime);
        CurveFollower deskToFolder = new(paperFollowData, docObject, deskToFolderPath);

        paperAS.Play();
        yield return StartCoroutine(deskToFolder.WalkLoop(folderSpot, finalpositionLerpTime));
        var rb = docObject.GetComponentInChildren<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = false;
        }
        DestroyLastPaper(docObject.gameObject);

        IsStamping = false;
        StampFinished?.Invoke();
    }

    private void ResolvePaper(StampData stampData)
    {
        if (_roundEnded || stampData.DocData == null) return;
        if (stampData.DocData.IsSpecial)
        {
            if (stampData.Approved)
            {
                if (_specialPaperEffects != null) _specialPaperEffects.Accept(stampData.DocData);
                else Debug.LogWarning("Special paper skipped: no effect controller assigned.", this);
            }
            return;
        }

        bool correct = stampData.Approved == stampData.DocData.shouldApprove;
        ApplyNormalPaperResult(correct, correct ? _correctPoints : _wrongPoints);
    }

    /// <summary>
    /// Scoring tail extracted from ResolvePaper so a stamped paper and a thrown paper share the same
    /// pipeline: special-paper multipliers/bonuses, score clamp, sounds, screen flash, ScoreChanged.
    /// "correct" = right stamp, or ball in the bag. The caller updates the score UI.
    /// </summary>
    private void ApplyNormalPaperResult(bool correct, int basePoints)
    {
        if (_roundEnded) return;
        int points = basePoints;
        if (_specialPaperEffects != null) points = _specialPaperEffects.ResolveNormalPaper(correct, points);
        int previousScore = Score;
        Score = SpecialPaperEffectController.ClampScore((double)Score + points);
        if (correct)
        {
            correctAS.Play();
            scoreUI.PositiveEffect();
            fadeEffector.StartCoroutine(fadeEffector.FadeOutInCoroutine(Color.green, fadeTime, null, fadeVignete, fadeUI, fadeCurve));
        }
        else
        {
            wrongAS.Play();
            scoreUI.NegativeEffect();
            fadeEffector.StartCoroutine(fadeEffector.FadeOutInCoroutine(Color.red, fadeTime, null, fadeVignete, fadeUI, fadeCurve));
        }
        if (Score != previousScore) ScoreChanged?.Invoke();
    }

    void DestroyLastPaper(GameObject newPaper)
    {
        if (_lastPaper != null)
        {
            Destroy(_lastPaper);
        }
        _lastPaper = newPaper;
    }

    // make adapter util
    // custom property drawer that holds scriptable object reference
    IEnumerator AfterStamp(Transform backSpot)
    {
        CurveFollower stampBack = new(d3, stamper.transform, paperToStampPath, false);
        yield return StartCoroutine(stampBack.LerpToTransform(stampedRaisedPosition, stampRaiseTime));
        yield return new WaitForSeconds(stampRaiseHoldTime);
        yield return StartCoroutine(stampBack.WalkLoop(backSpot, finalpositionLerpTime));
    }

    void DeactivateApproveColliders(Transform paper)
    {
        paper.Find("Approve").GetComponent<Collider>().enabled = false;
        paper.Find("Disapprove").GetComponent<Collider>().enabled = false;
    }
}