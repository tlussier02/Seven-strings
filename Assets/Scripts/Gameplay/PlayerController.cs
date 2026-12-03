using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

public class PlayerController : MonoBehaviour
{
    public InputHandler InputHandler;
    public ReceptorClock ReceptorClock;
    public QteController QteController;
    public LevelTools LevelTools;
    [System.NonSerialized]
    public float PlayerSpeed;
    public float LaneChangeDuration = 0.15f;
    public float JumpHeight = 2f;
    public float TurnDuration = 0.15f;
    public Vector3 StartPosition { get; private set; }
    public Quaternion StartRotation { get; private set; }
    public bool TurnWindowOpen { get; set; }

    private TrackPath TrackPath;
    [SerializeField] private float fallbackLaneWidth = 10f;
    [SerializeField] private float fallbackJumpDuration = 0.5f;
    private int CurrentLane = 2;
    private float LaneWidth;
    private float lateralOffset;
    private float GroundY;
    private int NextTurn;
    private bool TurnArmed;
    private bool Detached;
    private List<(double time, InputType direction)> Turns = new List<(double time, InputType direction)>();
    private Transform LaneSegment;
    private Tween LaneTween;
    private Tween JumpTween;
    private Tween TurnTween;
    private InputHandler subscribedInput;

    void Awake()
    {
        StartPosition = transform.position;
        StartRotation = transform.rotation;
        GroundY = transform.position.y;
        LevelTools = FindAnyObjectByType<LevelTools>();

        if (InputHandler == null)
            InputHandler = ReceptorClock != null
                ? ReceptorClock.GetComponent<InputHandler>()
                : FindAnyObjectByType<InputHandler>();

        if (ReceptorClock == null && InputHandler != null)
            ReceptorClock = InputHandler.GetComponent<ReceptorClock>();

        if (LevelTools != null)
            PlayerSpeed = LevelTools.GetRequiredSpeed();

        if (QteController == null)
            QteController = FindAnyObjectByType<QteController>();

        LaneSegment = LevelTools != null && LevelTools.LaneSegmentPrefab != null
            ? LevelTools.LaneSegmentPrefab.transform
            : null;

        LaneWidth = LaneSegment != null
            ? LaneSegment.localScale.x
            : fallbackLaneWidth;
    }

    void Update()
    {
        if (Time.timeScale == 0f || AudioListener.pause)
            return;
        if (ReceptorClock == null || !ReceptorClock.FoundOvertime)
            return;

        double now = ReceptorClock.Receptor;
        if (NextTurn < Turns.Count && now >= Turns[NextTurn].time)
        {
            if (TurnArmed)
                ExecuteTurn(now);
            else
                DetachFromTrack();
        }

        if (Detached)
        {
            if (!TryGetComponent<Rigidbody>(out var body) || body.isKinematic)
                transform.position += transform.forward * PlayerSpeed * Time.deltaTime;
        }
        else
        {
            Vector3 pathPosition = TrackPath.GetPosition(now);
            Vector3 heading = TrackPath.GetHeading(now);
            Vector3 right = TrackPath.RightOf(heading);
            Vector3 trackPosition = pathPosition + right * lateralOffset + (LevelTools != null ? LevelTools.LaneOffset : Vector3.zero);
            transform.position = new Vector3(trackPosition.x, transform.position.y, trackPosition.z);
        }
    }

    void OnEnable()
    {
        if (InputHandler == null)
        {
            Debug.LogError("PlayerController requires the gameplay InputHandler.", this);
            return;
        }
        subscribedInput = InputHandler;
        subscribedInput.OnInputPressed += HandleInput;
    }

    void OnDisable()
    {
        if (subscribedInput != null)
            subscribedInput.OnInputPressed -= HandleInput;
        subscribedInput = null;
    }

    public void SetPath(TrackPath trackPath, List<(double time, InputType direction)> turnList)
    {
        TrackPath = trackPath;
        Turns = turnList;
        NextTurn = 0;
        TurnArmed = false;
        Detached = false;
    }

    public void ArmTurn(double now)
    {
        if (NextTurn >= Turns.Count)
            return;
        TurnArmed = true;
        if (now >= Turns[NextTurn].time)
            ExecuteTurn(now);
    }

    public void TurnOffRails(InputType direction)
    {
        DetachFromTrack();
        TurnArmed = false;
        NextTurn++;
        transform.Rotate(0f, direction == InputType.Right ? 90f : -90f, 0f);
    }

    private void DetachFromTrack()
    {
        Detached = true;
        if (TryGetComponent<Rigidbody>(out var body))
        {
            body.isKinematic = false;
            body.linearVelocity = transform.forward * PlayerSpeed;
        }
    }

    private void HandleInput(InputType inputType)
    {
        if (QteController?.State == GameplayState.Qte)
            return;
        
        switch (inputType)
        {
            case InputType.Right:
                if (!TurnWindowOpen)
                    MoveRight();
                break;
            case InputType.Left:
                if (!TurnWindowOpen)
                    MoveLeft();
                break;
            case InputType.Jump:
                Jump();
                break;
            case InputType.Roll:
                Roll();
                break;
        }
    }

    void OnDestroy()
    {
        LaneTween?.Kill();
        JumpTween?.Kill();
        TurnTween?.Kill();
    }

    public void RestoreCheckpoint(Transform spawn, int lane, double time)
    {
        LaneTween?.Kill();
        JumpTween?.Kill();
        
        int playerLane = lane + 1;
        CurrentLane = playerLane;
        lateralOffset = (playerLane - 2) * LaneWidth;
        GroundY = spawn.position.y;
        
        int turnIndex = Turns.FindIndex(t => t.time > time);
        NextTurn = turnIndex >= 0 ? turnIndex : Turns.Count;
        TurnArmed = false;
        Detached = false;
        transform.SetPositionAndRotation(spawn.position, spawn.rotation);
        
        if (TryGetComponent<Rigidbody>(out var body))
        {
            body.position = spawn.position;
            body.rotation = spawn.rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = false;
            body.useGravity = true;
        }
        Physics.SyncTransforms();
    }

    private void ExecuteTurn(double now)
    {
        TurnArmed = false;
        Detached = false;
        NextTurn++;
        Vector3 pathPosition = TrackPath.GetPosition(now);
        transform.position = new Vector3(pathPosition.x, transform.position.y, pathPosition.z);
        if (TryGetComponent<Rigidbody>(out var body))
        {
            body.linearVelocity = Vector3.zero;
            body.isKinematic = false;
        }

        TurnTween?.Kill();
        TurnTween = transform.DORotateQuaternion(Quaternion.LookRotation(TrackPath.GetHeading(now)), TurnDuration).SetEase(Ease.OutQuad);
        LaneTween?.Kill();
        CurrentLane = 2;
        lateralOffset = 0f;
    }

    private void Jump()
    {
        if (JumpTween != null && JumpTween.IsActive() && JumpTween.IsPlaying())
            return;

        float jumpDuration = LevelTools != null && LevelTools.ChartLoader != null
            ? LevelTools.JumpLengthBeats * (60f / LevelTools.ChartLoader.Bpm) : fallbackJumpDuration;

        JumpTween?.Kill();
        JumpTween = transform.DOMoveY(GroundY + JumpHeight, jumpDuration / 2f)
            .SetEase(Ease.OutQuad).SetLoops(2, LoopType.Yoyo);
    }

    private void Roll()
    {
    }

    private void ChangeLane(int direction)
    {
        if (LaneTween != null && LaneTween.IsActive() && LaneTween.IsPlaying())
            return;

        int target = Mathf.Clamp(CurrentLane + direction, 0, 4);
        if (target == CurrentLane)
            return;
        CurrentLane = target;

        LaneTween?.Kill();
        float targetOffset = (CurrentLane - 2) * LaneWidth;
        LaneTween = DOTween.To(() => lateralOffset, value => lateralOffset = value,
            targetOffset, LaneChangeDuration).SetEase(Ease.OutQuad);
    }

    private void MoveRight()
    {
        ChangeLane(1);
    }

    private void MoveLeft()
    {
        ChangeLane(-1);
    }
}