using System.Collections.Generic;
using UnityEngine;

/// <summary>Identifies the defensive action selected by a short Quick Step tap.</summary>
public enum PlayerDefensiveAction
{
    ForwardTumble,
    BackwardHop
}

[RequireComponent(typeof(Rigidbody2D), typeof(CapsuleCollider2D), typeof(PlayerInputReader))]
public class Player : MonoBehaviour
{
    [SerializeField] private DeviceInteractionPromptUI interactionIcon;
    internal DeviceInteractionPromptUI InteractionIcon => interactionIcon;

    /// <summary>Raised when a selected defensive action animation should start.</summary>
    public event System.Action<PlayerDefensiveAction> QuickStepAnimationRequested;
    /// <summary>Raised when a tumble ends, with the cooldown in seconds before the next one.</summary>
    public event System.Action<float> TumbleCooldownStarted;
    /// <summary>Raised when ladder visuals change, including the facing direction.</summary>
    public event System.Action<bool, bool> LadderVisualModeChanged;
    /// <summary>Raised at jump takeoff.</summary>
    public event System.Action JumpTakeoff;
    /// <summary>Raised on landing with downward impact speed.</summary>
    public event System.Action<float> Landed;

    /// <summary>Latest input for the ladder animation.</summary>
    public float LadderClimbAnimationInput { get; private set; }
    /// <summary>Updates the ladder animation input.</summary>
    public void SetLadderClimbAnimationInput(float value) => LadderClimbAnimationInput = value;

    #region Constants

    private const float MinimumInput = PlayerState.HorizontalInputThreshold;
    private const float MinimumTangentHorizontal = 0.01f;
    private const float MinimumGroundMovementVelocity = 0.01f;
    private const float GroundedVerticalVelocityThreshold = 0.1f;
    private const float JumpApexVelocityThreshold = 2.5f;
    private const float LadderGrabInputDeadZone = 0.1f;
    private const float MinimumQuickStepTravelDuration = 0.01f;
    private const float MinimumTumbleDuration = 0.05f;
    private const float MinimumTumbleMomentumAverage = 0.01f;
    private const int TumbleMomentumSampleCount = 32;
    private const float MinimumTumbleColliderHeightMultiplier = 0.2f;
    private const float TumbleHeadroomSkin = 0.02f;
    private const float HalfExtentFactor = 0.5f;
    private const int HeadroomOverlapCapacity = 1;
    private const float MinimumLocomotionSpeedDenominator = 0.01f;
    private const float MinimumLocomotionAnimationDampTime = 0.01f;
    private const float DefaultLocomotionAnimationDampTime = 0.12f;
    private const float WalkRunBlendThreshold = 0.5f;
    private const float CommittedMeleeMovementMultiplier = 0.4f;
    private const float GroundProbeMinimumSize = 0.01f;
    private const float GroundProbeLift = 0.02f;
    private const float SupportContinuityTolerance = 0.04f;
    private const float MaximumGroundingDownwardSpeed = 0.1f;
    private const int GroundContactLossGraceSteps = 1;
    private const int GroundProbeCapacity = 16;
    private const int EnemyOverlapCapacity = 16;
    private const string EnemyLayerName = "Enemy";
    private const float EnemyResistanceTransitionSpeed = 8f;
    private const float MinimumEnemyOverlapDepth = 0.001f;
    private const float MaximumEnemyOverlapCorrectionPerStep = 0.015f;

    #endregion

    #region Component References

    public Rigidbody2D rb { get; private set; }
    public PlayerInputReader InputReader { get; private set; }

    private CapsuleCollider2D capsuleCollider;
    private PlayerSquash playerSquash;
    private PlayerHealth playerHealth;
    private WeaponHoldController weaponHoldController;
    private LadderClimbVolume availableLadder;
    private LadderClimbVolume activeLadder;
    private readonly List<Collider2D> ladderIgnoredGroundColliders = new List<Collider2D>();

    #endregion

    #region Movement Settings

    [Header("Movement")]
    public float moveSpeed = 5f;
    [SerializeField, Range(0.1f, 1f)] private float aimingMoveSpeedMultiplier = 0.75f;
    public float smoothMovement = 10f;
    public float acceleration = 120f;
    public float airDeceleration = 30f;
    [SerializeField, Min(0f)] private float groundDeceleration = 30f;

    [Header("Ground Walking Response")]
    [Tooltip("Walking acceleration along the support tangent in units per second squared. Run retains smoothMovement response.")]
    [SerializeField, Min(0f)] private float groundAcceleration = 65f;
    [Tooltip("Walking acceleration while reversing direction, in units per second squared.")]
    [SerializeField, Min(0f)] private float groundReversalAcceleration = 85f;

    [Header("Forward Tumble and Run")]
    [Tooltip("Committed horizontal travel distance for a forward tumble, in world units.")]
    [SerializeField, Min(0f)] private float tumbleDistance = 2.6f;
    [Tooltip("Total tumble duration in gameplay seconds. Keep it in step with the Player_Dash clip length.")]
    [SerializeField, Min(MinimumTumbleDuration)] private float tumbleDuration = 0.5f;
    [Tooltip("Relative forward speed across the normalized tumble. It is normalized, so the roll always covers Tumble Distance.")]
    [SerializeField] private AnimationCurve tumbleMomentumCurve = new AnimationCurve(
        new Keyframe(0f, 0.55f),
        new Keyframe(0.18f, 1.2f),
        new Keyframe(0.7f, 1f),
        new Keyframe(1f, 0.45f));
    [Tooltip("Seconds after a tumble ends before another tumble can start.")]
    [SerializeField, Min(0f)] private float tumbleCooldown = 0.6f;
    [Tooltip("Body collider height multiplier while tumbling. The collider stays pinned to the feet.")]
    [SerializeField, Range(MinimumTumbleColliderHeightMultiplier, 1f)] private float tumbleColliderHeightMultiplier = 0.55f;
    [Tooltip("A held forward Quick Step becomes a run only after this duration.")]
    [SerializeField, Min(0f)] private float quickStepRunHoldThreshold = 0.28f;
    [Tooltip("Start offset of the tumble invulnerability window.")]
    [SerializeField, Min(0f)] private float tumbleInvulnerabilityStart = 0.06f;
    [Tooltip("Duration of the tumble invulnerability window.")]
    [SerializeField, Min(0f)] private float tumbleInvulnerabilityDuration = 0.28f;
    [SerializeField, Range(1f, 2f)] private float runSpeedMultiplier = 1.9f;

    [Header("Backward Hop")]
    [Tooltip("Committed horizontal distance for the backward hop, in world units.")]
    [SerializeField, Min(0f)] private float backwardHopDistance = 1.1f;
    [Tooltip("Horizontal travel phase duration for the backward hop.")]
    [SerializeField, Min(MinimumQuickStepTravelDuration)] private float backwardHopTravelDuration = 0.2f;
    [Tooltip("Recovery duration after the backward-hop impulse.")]
    [SerializeField, Min(0f)] private float backwardHopRecoveryDuration = 0.12f;
    [Tooltip("Initial vertical velocity applied by the grounded backward hop.")]
    [SerializeField, Min(0f)] private float backwardHopVerticalImpulse = 8.5f;
    [Tooltip("Additional delay before another defensive action can start.")]
    [SerializeField, Min(0f)] private float defensiveActionRearmRecoveryDuration = 0.08f;

    #endregion

    #region Animation Settings

    [SerializeField, Min(MinimumLocomotionAnimationDampTime)]
    private float locomotionAnimationDampTime = DefaultLocomotionAnimationDampTime;

    #endregion

    #region Slope and Grounding Settings

    [Header("Slope Movement")]
    [SerializeField, Range(0f, 89f)]
    private float maxSlopeAngle = 50f;

    [SerializeField]
    private float slopeStickSpeed = 6f;

    [SerializeField]
    private float maximumGroundSnapSpeed = 25f;

    [Header("Ground Adhesion")]
    [Tooltip("Maximum extra downward probe reach while continuously supported. Never used to acquire a landing from the air.")]
    [SerializeField, Min(0f)] private float maximumGroundAdhesionDistance = 0.18f;
    [Tooltip("Physics steps of slope travel included in the support probe. Forward support must confirm a continuous surface.")]
    [SerializeField, Range(0f, 2f)] private float groundProbePredictionSteps = 1.5f;

    [Tooltip("Proportional response used to correct small gaps to walkable ground.")]
    [SerializeField, Min(0f)]
    private float groundSnapResponse = 8f;

    [Tooltip("Extra cast distance used to keep ground contact stable over small gaps and slopes.")]
    [SerializeField]
    private float groundProbeSkin = 0.05f;

    #endregion

    #region Jump Settings

    [Header("Jump")]
    public float jumpForce = 10f;
    [SerializeField, Range(0f, 0.15f)] private float runningJumpLift = 0.065f;
    [SerializeField, Range(0f, 0.2f)] private float runningJumpCarry = 0.08f;
    private float launchDirection;
    public float RunningJumpBlend { get; private set; }

    public void LaunchJump()
    {
        launchDirection = facingDir;
        float forwardSpeed = rb.linearVelocity.x * launchDirection;
        if (HasGroundContact)
            forwardSpeed /= Mathf.Max(CurrentGroundInfo.Tangent.x, MinimumTangentHorizontal);
        RunningJumpBlend = IsForwardRunRequested && !IsOnLadder && runSpeedMultiplier > 1f
            ? Mathf.InverseLerp(moveSpeed, moveSpeed * runSpeedMultiplier, forwardSpeed)
            : 0f;
        if (RunningJumpBlend > 0f)
            SetHorizontalVelocity(launchDirection * forwardSpeed * (1f + runningJumpCarry * RunningJumpBlend));
        SetVerticalVelocity(jumpForce * (1f + runningJumpLift * RunningJumpBlend));
    }

    [Tooltip("Maximum time the player can hold jump before the upward phase is cut.")]
    public float jumpTimeMax = 0.18f;

    public float fallAcceleration = 110f;
    public float maxFallSpeed = 40f;
    public float jumpEndEarlyGravityModifier = 3f;

    [Header("Jump Apex Control")]
    [Tooltip("Gravity multiplier used briefly around the top of a full jump. Lower values create a softer apex.")]
    [Range(0.1f, 1f)]
    public float jumpApexGravityMultiplier = 0.75f;

    [Tooltip("Duration of the gentle gravity phase around the top of a full jump.")]
    [Min(0f)]
    public float jumpApexHangTime = 0.03f;

    [Tooltip("Small downward velocity used to keep confirmed ground contact stable. Values are clamped to a safe near-zero range.")]
    public float groundingForce = 0f;
    public float coyoteTime = 0.15f;
    public float jumpBufferTime = 0.15f;

    [SerializeField, Range(0f, 1f)]
    private float jumpCutVelocityMultiplier = 0.4f;

    public float JumpCutVelocityMultiplier => jumpCutVelocityMultiplier;

    #endregion

    #region Collision Check Settings

    [Header("Ground Check")]
    public Transform groundCheck;
    public float groundCheckDistance = 0.2f;
    public LayerMask whatIsGround;

    [Header("Wall Check")]
    public Transform wallCheck;
    public float wallCheckDistance = 0.5f;
    public LayerMask whatIsWall;

    [Header("Enemy Separation")]
    [Tooltip("Fraction of player-enemy overlap corrected each physics step. Lower values allow smoother pass-through; 1 fully separates immediately.")]
    [SerializeField, Range(0f, 1f)] private float enemyOverlapPushStrength = 0.5f;
    [Tooltip("Small clearance kept after nudging the player out of an enemy.")]
    [SerializeField, Min(0f)] private float enemyOverlapSeparationSkin = 0.02f;
    [Tooltip("Horizontal movement multiplier while pressing into an overlapping enemy. Lower values make it harder to force through; 1 keeps normal speed.")]
    [SerializeField, Range(0.1f, 1f)] private float enemyPassThroughSpeedMultiplier = 0.85f;

    #endregion

    #region Runtime State

    private float incomingFallSpeed;
    private float lastGroundedTime = float.NegativeInfinity;
    private bool coyoteJumpAvailable;
    private float jumpApexTimeRemaining;
    private bool jumpApexUsed;
    private bool jumpApexControlAvailable;
    private bool suppressAirborneLadderGrabUntilClimbReleased;
    private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[16];

    private GroundInfo currentGroundInfo;
    private int groundContactLossSteps;
    private readonly RaycastHit2D[] groundProbeHits = new RaycastHit2D[GroundProbeCapacity];
    private readonly Collider2D[] enemyOverlapResults = new Collider2D[EnemyOverlapCapacity];
    private int enemyLayerMask;
    private bool isPushingIntoEnemy;
    private float enemyResistanceBlend;
    private Vector2 previousMotorTangent = Vector2.right;
    private bool hasGroundMotorVelocity;
    private bool isHitStaggered;
    private bool isDeathLocked;
    private float defensiveActionRearmReadyAt;
    private float tumbleReadyAt;
    private float tumbleMomentumAverage = 1f;
    private BodyColliderMode bodyColliderMode = BodyColliderMode.Standing;
    private Vector2 standingColliderSize;
    private Vector2 standingColliderOffset;
    private readonly Collider2D[] headroomOverlapResults = new Collider2D[HeadroomOverlapCapacity];

    /// <summary>Tracks which shape the body collider currently has.</summary>
    private enum BodyColliderMode
    {
        Standing,
        Tumbling,
        AwaitingHeadroom
    }

    private GroundInfo lastWalkableGroundInfo = new GroundInfo(
        false,
        Vector2.up,
        Vector2.right,
        Vector2.zero,
        0f,
        0f);

    public int facingDir { get; private set; } = 1;

    #endregion

    #region State Machine

    public PlayerStateMachine stateMachine { get; private set; }

    public PlayerIdleState idleState { get; private set; }
    public PlayerMoveState moveState { get; private set; }
    public PlayerJumpState jumpState { get; private set; }
    public PlayerAirState airState { get; private set; }
    public PlayerLadderState ladderState { get; private set; }
    public PlayerQuickStepState quickStepState { get; private set; }

    #endregion

    #region Public State Data

    public Vector2 MoveInput
    {
        get
        {
            Vector2 movementInput = InputReader.MoveInput;
            if (InputReader.IsMeleeAttackCommitted)
            {
                movementInput.x *= CommittedMeleeMovementMultiplier;
            }

            movementInput.x *= Mathf.Lerp(1f, enemyPassThroughSpeedMultiplier, enemyResistanceBlend);

            return movementInput;
        }
    }

    public float TumbleDuration =>
        Mathf.Max(tumbleDuration, MinimumTumbleDuration);

    public float TumbleCooldown =>
        Mathf.Max(0f, tumbleCooldown);

    /// <summary>Seconds left before another tumble can start.</summary>
    public float TumbleCooldownRemaining =>
        Mathf.Max(0f, tumbleReadyAt - Time.time);

    public bool IsTumbleReady =>
        Time.time >= tumbleReadyAt;

    public float QuickStepRunHoldThreshold =>
        Mathf.Max(quickStepRunHoldThreshold, 0f);

    public float TumbleInvulnerabilityStart =>
        Mathf.Max(0f, tumbleInvulnerabilityStart);

    public float TumbleInvulnerabilityDuration =>
        Mathf.Max(0f, tumbleInvulnerabilityDuration);

    public float BackwardHopSpeed =>
        backwardHopDistance / Mathf.Max(backwardHopTravelDuration, MinimumQuickStepTravelDuration);

    public float BackwardHopTravelDuration =>
        Mathf.Max(backwardHopTravelDuration, MinimumQuickStepTravelDuration);

    public float BackwardHopTotalDuration =>
        BackwardHopTravelDuration + Mathf.Max(0f, backwardHopRecoveryDuration);

    public float BackwardHopVerticalImpulse =>
        Mathf.Max(0f, backwardHopVerticalImpulse);

    public float DefensiveActionRearmRecoveryDuration =>
        Mathf.Max(0f, defensiveActionRearmRecoveryDuration);

    public PlayerDefensiveAction ActiveDefensiveAction { get; private set; }

    public bool IsForwardRunRequested =>
        InputReader != null &&
        InputReader.QuickStepHeld &&
        InputReader.QuickStepHeldDuration >= QuickStepRunHoldThreshold &&
        !InputReader.FocusAimHeld &&
        MoveInput.x * facingDir > MinimumInput;

    /// <summary>Latest support geometry, or neutral geometry when no walkable support exists.</summary>
    public GroundInfo CurrentGroundInfo => currentGroundInfo;

    public bool HasGroundContact => currentGroundInfo.HasGround;
    public bool IsGroundContactLossConfirmed => groundContactLossSteps > GroundContactLossGraceSteps;
    public bool IsGameplayMovementLocked => isHitStaggered || isDeathLocked;
    public bool IsOnLadder => stateMachine != null && stateMachine.CurrentState == ladderState;
    public float LadderCyclePhase => activeLadder
        ? Mathf.Repeat(activeLadder.RungPosition(this) * 0.5f, 1f) : 0f;
    public bool CanGrabAvailableLadder =>
        availableLadder != null &&
        stateMachine != null &&
        (stateMachine.CurrentState == idleState ||
         stateMachine.CurrentState == moveState ||
         stateMachine.CurrentState == jumpState ||
         stateMachine.CurrentState == airState);
    public CapsuleCollider2D BodyCollider => capsuleCollider;
    public LadderClimbVolume ActiveLadder => activeLadder;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        InitializeStates();
        CacheComponents();
        int enemyLayer = LayerMask.NameToLayer(EnemyLayerName);
        enemyLayerMask = enemyLayer >= 0 ? 1 << enemyLayer : 0;

        rb.gravityScale = 0f;
    }

    private void Start()
    {
        ResolveSpawnOverlap();
        RefreshGroundInfo();
        stateMachine.Initialize(idleState);
    }

    public void PlaceAtSpawn(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        if (!rb || !capsuleCollider) return; // Start will handle placement before Awake.
        incomingFallSpeed = 0f;
        ResolveSpawnOverlap();
        RefreshGroundInfo();
    }

    private void ResolveSpawnOverlap()
    {
        if (!capsuleCollider.enabled || !rb.simulated) return;
        Physics2D.SyncTransforms();
        Bounds bounds = capsuleCollider.bounds;
        float radius = GroundRadius(bounds);
        float reach = bounds.extents.y - radius;
        if (reach <= 0f) return;

        // Sweep just the lower half of the capsule. Never pull a player down onto a ledge.
        var physics = UnityEngine.PhysicsSceneExtensions2D.GetPhysicsScene2D(gameObject.scene);
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(whatIsGround);
        int count = physics.CircleCast(bounds.center, radius, Vector2.down, reach, filter, groundProbeHits);
        float lift = 0f;
        for (int i = 0; i < count; i++)
        {
            var hit = groundProbeHits[i];
            if (hit.distance <= 0f || hit.collider == capsuleCollider || !IsWalkable(hit)) continue;
            // Cast contact has a tolerance. Measure actual penetration before moving the player.
            ColliderDistance2D separation = capsuleCollider.Distance(hit.collider);
            if (separation.isValid && separation.isOverlapped)
                lift = Mathf.Max(lift, -separation.distance / hit.normal.y);
        }
        if (lift <= .001f) return;
        lift += Physics2D.defaultContactOffset;
        Vector2 top = (Vector2)bounds.center + Vector2.up * reach;
        if (physics.CircleCast(top, radius, Vector2.up, lift, filter, groundProbeHits) != 0) return;
        transform.position += Vector3.up * lift;
        Physics2D.SyncTransforms();
    }

    private void Update()
    {
        EnsureRuntimeInitialization();
        if (IsGameplayMovementLocked)
        {
            return;
        }

        stateMachine.CurrentState?.Update();
        TryGrabNearbyLadder();
        TryEnterNearbyLadder();
    }

    private void FixedUpdate()
    {
        EnsureRuntimeInitialization();
        if (IsGameplayMovementLocked)
        {
            return;
        }

        TryRestoreStandingCollider();

        // Ground information is refreshed before any state physics runs.
        RefreshGroundInfo();
        ResolveGroundedState();

        stateMachine.CurrentState?.FixedUpdate();
        // Contacts can zero vertical velocity before the next ground probe.
        incomingFallSpeed = stateMachine.CurrentState == airState || stateMachine.CurrentState == jumpState
            ? Mathf.Max(0f, -rb.linearVelocity.y) : 0f;
        ResolveEnemyOverlap();
        float targetResistanceBlend = isPushingIntoEnemy ? 1f : 0f;
        enemyResistanceBlend = Mathf.MoveTowards(
            enemyResistanceBlend,
            targetResistanceBlend,
            EnemyResistanceTransitionSpeed * Time.fixedDeltaTime);
    }

    private void OnDisable()
    {
        ClearQuickStepInput();
        quickStepState?.CancelActiveAction();
        SetTumbleInvulnerabilityActive(false);
    }

    private void ResolveEnemyOverlap()
    {
        isPushingIntoEnemy = false;
        if (capsuleCollider == null || rb == null || enemyLayerMask == 0 || enemyOverlapPushStrength <= 0f)
        {
            return;
        }

        ContactFilter2D contactFilter = new ContactFilter2D();
        contactFilter.SetLayerMask(enemyLayerMask);
        contactFilter.useTriggers = false;
        int overlapCount = Physics2D.OverlapCollider(capsuleCollider, contactFilter, enemyOverlapResults);
        float deepestOverlap = MinimumEnemyOverlapDepth;
        Vector2 correction = Vector2.zero;

        for (int index = 0; index < overlapCount; index++)
        {
            Collider2D enemyCollider = enemyOverlapResults[index];
            if (enemyCollider == null || !enemyCollider.enabled || enemyCollider == capsuleCollider)
            {
                continue;
            }

            EnemyHealth enemyHealth = enemyCollider.GetComponentInParent<EnemyHealth>();
            if (enemyHealth == null
                || enemyHealth.IsDead
                || enemyCollider.attachedRigidbody != enemyHealth.GetComponent<Rigidbody2D>())
            {
                continue;
            }

            ColliderDistance2D overlap = capsuleCollider.Distance(enemyCollider);
            if (!overlap.isOverlapped
                || float.IsNaN(overlap.distance)
                || float.IsInfinity(overlap.distance)
                || overlap.normal.sqrMagnitude <= Mathf.Epsilon)
            {
                continue;
            }

            Vector2 separationDirection = overlap.normal;
            Vector2 centerSeparation = capsuleCollider.bounds.center - enemyCollider.bounds.center;
            if (centerSeparation.sqrMagnitude > Mathf.Epsilon
                && Vector2.Dot(separationDirection, centerSeparation) < 0f)
            {
                separationDirection = -separationDirection;
            }

            float horizontalInput = InputReader != null ? InputReader.MoveInput.x : 0f;
            if (Mathf.Abs(horizontalInput) > MinimumInput
                && horizontalInput * separationDirection.x < 0f)
            {
                isPushingIntoEnemy = true;
            }

            float overlapDepth = -overlap.distance;
            if (overlapDepth <= deepestOverlap)
            {
                continue;
            }

            deepestOverlap = overlapDepth;
            float correctionDistance = Mathf.Min(
                (overlapDepth + enemyOverlapSeparationSkin) * enemyOverlapPushStrength,
                MaximumEnemyOverlapCorrectionPerStep);
            correction = separationDirection * correctionDistance;
        }

        if (correction != Vector2.zero)
        {
            rb.position += correction;
        }
    }

    #endregion

    #region Movement

    /// <summary>Transitions airborne states to a grounded state as soon as contact is confirmed.</summary>
    private void ResolveGroundedState()
    {
        if (!HasGroundContact ||
            (stateMachine.CurrentState != jumpState &&
             stateMachine.CurrentState != airState))
        {
            return;
        }

        float impactSpeed = Mathf.Max(incomingFallSpeed, -rb.linearVelocity.y);
        incomingFallSpeed = 0f;
        stateMachine.CurrentState.Land(impactSpeed);
    }

    /// <summary>Starts a short grounded evade using the movement intent sampled at Quick Step release.</summary>
    public bool TryStartQuickStep(float horizontalInput)
    {
        if (InputReader == null ||
            !HasGroundContact ||
            Time.time < defensiveActionRearmReadyAt ||
            (stateMachine.CurrentState != idleState && stateMachine.CurrentState != moveState) ||
            !InputReader.TryConsumeQuickStepRelease(QuickStepRunHoldThreshold, out _, out float capturedMovementIntent))
        {
            return false;
        }

        float actionIntent = Mathf.Abs(capturedMovementIntent) > MinimumInput
            ? capturedMovementIntent
            : horizontalInput;
        bool isForwardIntent = actionIntent * facingDir > MinimumInput;
        if (isForwardIntent && !IsTumbleReady)
        {
            // The release is consumed so a cooling-down tumble never falls back to a backward hop.
            return false;
        }

        PlayerDefensiveAction action = isForwardIntent
            ? PlayerDefensiveAction.ForwardTumble
            : PlayerDefensiveAction.BackwardHop;
        int movementDirection = isForwardIntent ? facingDir : -facingDir;

        quickStepState.SetDefensiveAction(action, movementDirection);
        stateMachine.ChangeState(quickStepState);
        return true;
    }

    public void SetHorizontalVelocity(float velocityX) =>
        rb.linearVelocity = new Vector2(
            velocityX,
            rb.linearVelocity.y);

    public void SetVerticalVelocity(float velocityY) =>
        rb.linearVelocity = new Vector2(
            rb.linearVelocity.x,
            velocityY);

    /// <summary>Applies the backward hop's committed horizontal impulse and gameplay gravity.</summary>
    public void ApplyBackwardHopMovement(float horizontalInput, float hopSpeed)
    {
        SetHorizontalVelocity(horizontalInput * Mathf.Max(0f, hopSpeed));
        ApplyGravity(false, false);
    }

    /// <summary>Clears any buffered Quick Step press when grounded eligibility is lost.</summary>
    public void ClearQuickStepInput() => InputReader?.ClearQuickStepInput();

    /// <summary>Sets the authoritative tumble invulnerability window on player health.</summary>
    public void SetTumbleInvulnerabilityActive(bool active)
    {
        if (playerHealth == null)
        {
            playerHealth = GetComponent<PlayerHealth>();
        }

        playerHealth?.SetTumbleInvulnerabilityActive(active);
    }

    /// <summary>Forward speed for the normalized tumble time, shaped by the momentum curve.</summary>
    public float GetTumbleSpeed(float normalizedTime)
    {
        float averageSpeed = tumbleDistance / TumbleDuration;
        if (tumbleMomentumCurve == null || tumbleMomentumCurve.length == 0)
        {
            return averageSpeed;
        }

        float relativeSpeed = Mathf.Max(0f, tumbleMomentumCurve.Evaluate(Mathf.Clamp01(normalizedTime)));
        return averageSpeed * relativeSpeed / tumbleMomentumAverage;
    }

    /// <summary>Prepares the momentum profile and lowers the body collider for a tumble.</summary>
    public void BeginTumble()
    {
        RefreshTumbleMomentumAverage();
        ApplyTumbleCollider();
    }

    /// <summary>Starts the tumble cooldown and restores the standing collider once there is headroom.</summary>
    public void EndTumble()
    {
        tumbleReadyAt = Time.time + TumbleCooldown;
        TumbleCooldownStarted?.Invoke(TumbleCooldown);

        if (bodyColliderMode == BodyColliderMode.Tumbling)
        {
            bodyColliderMode = BodyColliderMode.AwaitingHeadroom;
            TryRestoreStandingCollider();
        }
    }

    /// <summary>Restores the standing collider immediately, without a headroom check or cooldown.</summary>
    public void CancelTumble()
    {
        if (bodyColliderMode == BodyColliderMode.Standing || capsuleCollider == null)
        {
            return;
        }

        capsuleCollider.size = standingColliderSize;
        capsuleCollider.offset = standingColliderOffset;
        bodyColliderMode = BodyColliderMode.Standing;
    }

    private void RefreshTumbleMomentumAverage()
    {
        tumbleMomentumAverage = 1f;
        if (tumbleMomentumCurve == null || tumbleMomentumCurve.length == 0)
        {
            return;
        }

        float momentumSum = 0f;
        for (int sampleIndex = 0; sampleIndex < TumbleMomentumSampleCount; sampleIndex++)
        {
            float sampleTime = (sampleIndex + HalfExtentFactor) / TumbleMomentumSampleCount;
            momentumSum += Mathf.Max(0f, tumbleMomentumCurve.Evaluate(sampleTime));
        }

        tumbleMomentumAverage = Mathf.Max(
            momentumSum / TumbleMomentumSampleCount,
            MinimumTumbleMomentumAverage);
    }

    private void ApplyTumbleCollider()
    {
        if (capsuleCollider == null || bodyColliderMode == BodyColliderMode.Tumbling)
        {
            return;
        }

        if (bodyColliderMode == BodyColliderMode.Standing)
        {
            standingColliderSize = capsuleCollider.size;
            standingColliderOffset = capsuleCollider.offset;
        }

        float tumbleHeight = Mathf.Max(
            standingColliderSize.x,
            standingColliderSize.y * tumbleColliderHeightMultiplier);
        float removedHeight = standingColliderSize.y - tumbleHeight;
        capsuleCollider.size = new Vector2(standingColliderSize.x, tumbleHeight);
        capsuleCollider.offset = new Vector2(
            standingColliderOffset.x,
            standingColliderOffset.y - removedHeight * HalfExtentFactor);
        bodyColliderMode = BodyColliderMode.Tumbling;
    }

    private void TryRestoreStandingCollider()
    {
        if (bodyColliderMode != BodyColliderMode.AwaitingHeadroom || capsuleCollider == null)
        {
            return;
        }

        if (!HasStandingHeadroom())
        {
            return;
        }

        capsuleCollider.size = standingColliderSize;
        capsuleCollider.offset = standingColliderOffset;
        bodyColliderMode = BodyColliderMode.Standing;
    }

    /// <summary>Checks the space the standing collider would reclaim above the lowered one.</summary>
    private bool HasStandingHeadroom()
    {
        float removedHeight = standingColliderSize.y - capsuleCollider.size.y;
        if (removedHeight <= TumbleHeadroomSkin)
        {
            return true;
        }

        Vector3 worldScale = transform.lossyScale;
        Vector2 localCenter = new Vector2(
            standingColliderOffset.x,
            standingColliderOffset.y + (standingColliderSize.y - removedHeight) * HalfExtentFactor);
        Vector2 worldSize = new Vector2(
            Mathf.Max(GroundProbeMinimumSize, standingColliderSize.x * Mathf.Abs(worldScale.x) - TumbleHeadroomSkin),
            Mathf.Max(GroundProbeMinimumSize, removedHeight * Mathf.Abs(worldScale.y) - TumbleHeadroomSkin));
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(whatIsGround);
        filter.useTriggers = false;
        int blockerCount = Physics2D.OverlapBox(
            transform.TransformPoint(localCenter),
            worldSize,
            0f,
            filter,
            headroomOverlapResults);
        return blockerCount == 0;
    }

    /// <summary>Starts the configured re-arm delay after a defensive action exits.</summary>
    public void StartDefensiveActionRearmRecovery()
    {
        defensiveActionRearmReadyAt = Time.time + DefensiveActionRearmRecoveryDuration;
    }

    /// <summary>Updates the selected action and notifies the central animation controller.</summary>
    public void TriggerQuickStepAnimation(PlayerDefensiveAction action)
    {
        ActiveDefensiveAction = action;
        QuickStepAnimationRequested?.Invoke(action);
    }


    /// <summary>Registers the ladder trigger currently overlapping this player.</summary>
    public void SetAvailableLadder(LadderClimbVolume ladder)
    {
        availableLadder = ladder;
    }

    /// <summary>Clears a ladder trigger when its volume no longer overlaps this player.</summary>
    public void ClearAvailableLadder(LadderClimbVolume ladder)
    {
        if (availableLadder == ladder)
        {
            availableLadder = null;
        }
    }

    /// <summary>Aligns the player with the active ladder's climb lane.</summary>
    public void AlignToLadder(LadderClimbVolume ladder)
    {
        if (ladder == null || rb == null)
        {
            return;
        }

        Vector2 position = rb.position;
        position.x = ladder.GetPlayerRootX(this, facingDir);
        position.y = ladder.GetNearestRungRootY(this);
        rb.position = position;
    }

    /// <summary>Enables or restores animation, IK, and weapon behavior for ladder traversal.</summary>
    public void SetLadderVisualMode(bool isClimbing)
    {
        LadderClimbAnimationInput = 0f;
        LadderVisualModeChanged?.Invoke(isClimbing, facingDir > 0);

        weaponHoldController?.SetLadderMode(isClimbing);
        playerSquash?.SetLadderClimbing(isClimbing);
    }

    /// <summary>Ignores only ground colliders crossing the ladder lane while attached.</summary>
    public void SetLadderGroundCollisionMode(bool ignoreGroundInLane)
    {
        if (capsuleCollider == null)
        {
            return;
        }

        if (ignoreGroundInLane)
        {
            ladderIgnoredGroundColliders.Clear();
            if (activeLadder == null || whatIsGround.value == 0)
            {
                return;
            }

            Bounds ladderBounds = activeLadder.TriggerBounds;
            Vector2 querySize = new Vector2(
                ladderBounds.size.x + capsuleCollider.bounds.size.x,
                ladderBounds.size.y);
            Collider2D[] groundColliders = Physics2D.OverlapBoxAll(
                ladderBounds.center,
                querySize,
                0f,
                whatIsGround.value);

            foreach (Collider2D groundCollider in groundColliders)
            {
                if (groundCollider == null || groundCollider == capsuleCollider || groundCollider.isTrigger)
                {
                    continue;
                }

                Physics2D.IgnoreCollision(capsuleCollider, groundCollider, true);
                ladderIgnoredGroundColliders.Add(groundCollider);
            }

            return;
        }

        foreach (Collider2D groundCollider in ladderIgnoredGroundColliders)
        {
            if (groundCollider != null)
            {
                Physics2D.IgnoreCollision(capsuleCollider, groundCollider, false);
            }
        }

        ladderIgnoredGroundColliders.Clear();
    }

    /// <summary>Prevents a still-held climb input from immediately reattaching after dismount.</summary>
    public void SuppressAirborneLadderGrabUntilClimbReleased()
    {
        suppressAirborneLadderGrabUntilClimbReleased = true;
    }

    /// <summary>Releases the ladder reference after exiting or jumping away.</summary>
    public void ReleaseActiveLadder()
    {
        activeLadder = null;
    }

    /// <summary>Dismounts at a ladder endpoint, clears ignored collisions, and resumes ground or air movement.</summary>
    public void ExitLadderAtEndpoint(LadderClimbVolume ladder, float horizontalDirection)
    {
        if (ladder == null || rb == null || !IsOnLadder)
        {
            return;
        }

        SetLadderGroundCollisionMode(false);

        Vector2 dismountPosition = rb.position;
        dismountPosition.x = ladder.GetPlayerDismountRootX(this, horizontalDirection);
        rb.position = dismountPosition;
        rb.linearVelocity = Vector2.zero;
        stateMachine.ChangeState(airState);
    }

    private void TryGrabNearbyLadder()
    {
        if (InputReader == null)
        {
            return;
        }

        bool climbUpHeld = InputReader.ClimbInput > LadderGrabInputDeadZone;
        if (!climbUpHeld)
        {
            suppressAirborneLadderGrabUntilClimbReleased = false;
        }

        if (!CanGrabAvailableLadder)
        {
            return;
        }

        bool explicitGrabPressed = InputReader.ExplicitLadderGrabPressedThisFrame;
        bool climbUpPressed = InputReader.ClimbUpPressedThisFrame &&
                              !suppressAirborneLadderGrabUntilClimbReleased;
        bool heldWhileAirborne =
            (stateMachine.CurrentState == jumpState || stateMachine.CurrentState == airState) &&
            climbUpHeld &&
            !suppressAirborneLadderGrabUntilClimbReleased;

        if (!explicitGrabPressed && !climbUpPressed && !heldWhileAirborne)
        {
            return;
        }

        AttachToLadder(availableLadder);
    }

    private void TryEnterNearbyLadder()
    {
        if (IsOnLadder || !HasGroundContact || availableLadder == null || InputReader == null ||
            (stateMachine.CurrentState != idleState && stateMachine.CurrentState != moveState))
        {
            return;
        }

        float climbInput = InputReader.ClimbInput;
        if (Mathf.Abs(climbInput) <= PlayerState.HorizontalInputThreshold ||
            !availableLadder.CanEnter(this, climbInput))
        {
            return;
        }

        AttachToLadder(availableLadder);
    }

    private void AttachToLadder(LadderClimbVolume ladder)
    {
        if (ladder == null || !ladder.CanMount(this))
        {
            return;
        }

        int ladderDirection = ladder.GetFacingDirectionToLadder(this);
        if (ladderDirection == 0 || facingDir != ladderDirection)
        {
            return;
        }

        activeLadder = ladder;
        stateMachine.ChangeState(ladderState);
    }

    /// <summary>Temporarily interrupts movement and player-local gameplay input after a hit.</summary>
    public void SetHitStaggered(bool staggered)
    {
        if (isDeathLocked || isHitStaggered == staggered)
        {
            return;
        }

        isHitStaggered = staggered;
        InputReader?.SetTemporaryGameplayInputLocked(staggered);
        if (!staggered)
        {
            return;
        }

        SetTumbleInvulnerabilityActive(false);
        ClearQuickStepInput();
        SetZeroVelocity();
        if (stateMachine == null || stateMachine.CurrentState == null)
        {
            return;
        }

        PlayerState interruptState = HasGroundContact ? idleState : airState;
        if (interruptState != null && stateMachine.CurrentState != interruptState)
        {
            stateMachine.ChangeState(interruptState);
        }
    }

    /// <summary>Permanently disables player gameplay movement and input after death.</summary>
    public void SetDeathLocked()
    {
        if (isDeathLocked)
        {
            return;
        }

        isDeathLocked = true;
        isHitStaggered = false;
        InputReader?.SetPermanentGameplayInputLocked();
        SetTumbleInvulnerabilityActive(false);
        CancelTumble();
        ClearQuickStepInput();
        SetZeroVelocity();
    }

    public void SetZeroVelocity() =>
        rb.linearVelocity = Vector2.zero;

    /// <summary>Returns true when the latest movement input contains horizontal intent.</summary>
    public bool HasLiveMovementInput =>
        Mathf.Abs(MoveInput.x) > MinimumInput;

    /// <summary>Stops vertical jump or fall motion when a landing is confirmed.</summary>
    public void StopAtGround()
    {
        SetVerticalVelocity(GetControlledGroundingVelocity());
    }

    /// <summary>Moves along walkable ground while preserving input release deceleration.</summary>
    public void ApplyGroundMovement(float horizontalInput)
    {
        if (!HasGroundContact)
        {
            ApplyAirMovement(horizontalInput);
            ApplyGravity(false, false);
            return;
        }

        Vector2 tangent = CurrentGroundInfo.Tangent;
        bool hasMovementInput = Mathf.Abs(horizontalInput) > MinimumInput;
        float currentMoveSpeed = GetGroundMoveSpeed();
        float targetSurfaceVelocity = hasMovementInput
            ? horizontalInput * currentMoveSpeed
            : 0f;
        // Recover controlled speed using the tangent that produced the last velocity.
        // Re-dividing by the new slope would inject speed on every slope transition.
        Vector2 velocityTangent = hasGroundMotorVelocity ? previousMotorTangent : tangent;
        float currentSurfaceVelocity = rb.linearVelocity.x /
            Mathf.Max(velocityTangent.x, MinimumTangentHorizontal);
        bool isReversing = currentSurfaceVelocity * targetSurfaceVelocity < 0f;
        float movementRate = IsForwardRunRequested ? smoothMovement * currentMoveSpeed : groundAcceleration;
        if (!hasMovementInput)
            movementRate = groundDeceleration;
        else if (isReversing)
        {
            // Spend at most about 80 ms braking a full sprint. Keep aim strafing unchanged.
            movementRate = groundReversalAcceleration;
            if (InputReader != null && !InputReader.FocusAimHeld && stateMachine.CurrentState == moveState)
                movementRate = Mathf.Max(movementRate, moveSpeed * runSpeedMultiplier / .08f);
        }
        float surfaceVelocity = Mathf.MoveTowards(
            currentSurfaceVelocity,
            targetSurfaceVelocity,
            Mathf.Max(0f, movementRate) * Time.fixedDeltaTime);
        float horizontalVelocity = surfaceVelocity * tangent.x;
        previousMotorTangent = tangent;
        hasGroundMotorVelocity = true;

        rb.linearVelocity = new Vector2(
            horizontalVelocity,
            GetGroundMovementVerticalVelocity(
                horizontalVelocity,
                tangent,
                hasMovementInput));
    }

    /// <summary>Applies the committed quick-step movement while following the current ground slope.</summary>
    public void ApplyQuickStepMovement(float horizontalInput, float quickStepSpeed)
    {
        if (!HasGroundContact)
        {
            SetHorizontalVelocity(horizontalInput * Mathf.Max(0f, quickStepSpeed));
            ApplyGravity(false, false);
            return;
        }

        Vector2 tangent = CurrentGroundInfo.Tangent;
        float tangentHorizontal = Mathf.Max(
            Mathf.Abs(tangent.x),
            MinimumTangentHorizontal);
        float movementSpeed = Mathf.Max(0f, quickStepSpeed);
        float targetSurfaceVelocity = horizontalInput * movementSpeed;
        // The tumble curve already shapes acceleration and recovery.
        float horizontalVelocity = targetSurfaceVelocity * tangentHorizontal;
        previousMotorTangent = tangent;
        hasGroundMotorVelocity = true;
        bool hasMovementInput = Mathf.Abs(horizontalInput) > MinimumGroundMovementVelocity;

        rb.linearVelocity = new Vector2(
            horizontalVelocity,
            GetGroundMovementVerticalVelocity(
                horizontalVelocity,
                tangent,
                hasMovementInput));
    }

    private float GetGroundMovementVerticalVelocity(
        float horizontalVelocity,
        Vector2 tangent,
        bool hasMovementInput)
    {
        float verticalVelocity =
            horizontalVelocity * tangent.y /
            Mathf.Max(Mathf.Abs(tangent.x), MinimumTangentHorizontal);

        // Support is vertical, separate from controlled tangent travel. It cannot
        // increase horizontal speed, and never corrects farther than the measured gap.
        float supportSpeed = Mathf.Min(
            GetGroundSnapSpeed(),
            Mathf.Max(0f, slopeStickSpeed),
            CurrentGroundInfo.Distance / Mathf.Max(Time.fixedDeltaTime, Mathf.Epsilon));
        return verticalVelocity - supportSpeed;
    }

    private float GetGroundMoveSpeed()
    {
        bool isAiming = InputReader != null && InputReader.FocusAimHeld;
        float speedMultiplier = isAiming ? aimingMoveSpeedMultiplier : 1f;
        if (IsForwardRunRequested)
        {
            speedMultiplier *= runSpeedMultiplier;
        }

        return moveSpeed * speedMultiplier;
    }

    public void ApplyAirMovement(float horizontalInput)
    {
        bool continuingRun = horizontalInput * launchDirection > MinimumInput;
        if (!continuingRun || InputReader.FocusAimHeld) RunningJumpBlend = 0f;
        float airSpeed = IsForwardRunRequested ? moveSpeed * runSpeedMultiplier : moveSpeed;
        // Releasing sprint after launch should not brake a held forward jump.
        if (RunningJumpBlend > 0f)
            airSpeed = Mathf.Max(airSpeed, moveSpeed * Mathf.Lerp(1f,
                runSpeedMultiplier * (1f + runningJumpCarry), RunningJumpBlend));
        float targetVelocityX = horizontalInput * airSpeed;

        float movementRate =
            Mathf.Abs(horizontalInput) > MinimumInput
                ? acceleration
                : airDeceleration;

        float velocityX = Mathf.MoveTowards(
            rb.linearVelocity.x,
            targetVelocityX,
            movementRate * Time.fixedDeltaTime);

        SetHorizontalVelocity(velocityX);
    }

    #endregion

 
    #region Gravity

    /// <summary>Resets the one-shot apex control for a newly started jump.</summary>
    public void ResetJumpApexControl()
    {
        jumpApexTimeRemaining = 0f;
        jumpApexUsed = false;
        jumpApexControlAvailable = true;
    }

    public void ApplyGravity(
        bool grounded,
        bool jumpEndedEarly)
    {
        if (grounded && rb.linearVelocity.y <= 0f)
        {
            SetVerticalVelocity(GetControlledGroundingVelocity());
            return;
        }

        if (jumpEndedEarly)
        {
            jumpApexTimeRemaining = 0f;
            jumpApexUsed = true;
            jumpApexControlAvailable = false;
        }

        float gravity =
            jumpEndedEarly &&
            rb.linearVelocity.y > 0f
                ? fallAcceleration *
                  jumpEndEarlyGravityModifier
                : fallAcceleration;

        if (!jumpEndedEarly &&
            (jumpApexTimeRemaining > 0f || TryStartJumpApex()))
        {
            gravity *= jumpApexGravityMultiplier;
            jumpApexTimeRemaining =
                Mathf.Max(
                    0f,
                    jumpApexTimeRemaining - Time.fixedDeltaTime);
        }

        // Build downward momentum after the apex without changing takeoff or jump cuts.
        if (stateMachine.CurrentState == airState && rb.linearVelocity.y < 0f)
            gravity *= 1f + 0.22f * Mathf.SmoothStep(0f, 1f, -rb.linearVelocity.y / 9f);

        float velocityY = Mathf.MoveTowards(
            rb.linearVelocity.y,
            -maxFallSpeed,
            gravity * Time.fixedDeltaTime);

        SetVerticalVelocity(velocityY);
    }

    private bool TryStartJumpApex()
    {
        if (jumpApexUsed ||
            !jumpApexControlAvailable ||
            jumpApexHangTime <= 0f ||
            Mathf.Abs(rb.linearVelocity.y) > JumpApexVelocityThreshold)
        {
            return false;
        }

        jumpApexUsed = true;
        jumpApexTimeRemaining = jumpApexHangTime;
        return true;
    }

    #endregion

    #region Grounding and Jump Timing

    public void MarkGrounded()
    {
        RunningJumpBlend = 0f;
        lastGroundedTime = Time.time;
        coyoteJumpAvailable = true;
    }

    public bool CanUseCoyoteJump()
    {
        if (!coyoteJumpAvailable)
            return false;

        if (Time.time >
            lastGroundedTime + coyoteTime)
        {
            coyoteJumpAvailable = false;
        }

        return coyoteJumpAvailable;
    }

    public void ConsumeCoyoteJump() =>
        coyoteJumpAvailable = false;

    #endregion

    #region Facing

    public void CheckIfShouldFlip(int inputDirection)
    {
        if (InputReader != null && InputReader.FocusAimHeld)
        {
            return;
        }

        SetFacingDirection(inputDirection);
    }

    /// <summary>Turns the player toward a nonzero horizontal direction.</summary>
    public void SetFacingDirection(int direction)
    {
        if (direction != 0 && direction != facingDir)
        {
            Flip();
        }
    }

    public void Flip()
    {
        facingDir *= -1;

        transform.Rotate(
            0f,
            180f,
            0f);
    }

    #endregion

    #region Animation and Interaction

    public void TriggerJumpTakeoffStretch()
    {
        playerSquash?.TriggerJumpTakeoff();
        JumpTakeoff?.Invoke();
    }

    /// <summary>Plays the landing squash, scaled by how fast the player hit the ground.</summary>
    public void TriggerLandingSquash(float impactSpeed)
    {
        playerSquash?.TriggerSquash(impactSpeed);
        Landed?.Invoke(impactSpeed);
    }

    public float GetAnimationVerticalVelocity() =>
        HasGroundContact
            ? 0f
            : rb.linearVelocity.y;

    /// <summary>Triggers the authored animation for the currently selected defensive action.</summary>
    public void TriggerQuickStepAnimation()
    {
        TriggerQuickStepAnimation(ActiveDefensiveAction);
    }

    /// <summary>Run cycle multiplier for the current input.</summary>
    public float AnimationRunSpeedMultiplier => IsForwardRunRequested ? runSpeedMultiplier : 1f;

    /// <summary>Actual movement speed relative to the current walking reference speed.</summary>
    public float AnimationWalkPlaybackSpeed
    {
        get
        {
            if (rb == null) return 0f;
            Vector2 tangent = CurrentGroundInfo.Tangent;
            float movementSpeed = HasGroundContact
                ? Mathf.Abs(rb.linearVelocity.x) / Mathf.Max(tangent.x, MinimumTangentHorizontal)
                : Mathf.Abs(rb.linearVelocity.x);
            bool isAiming = InputReader != null && InputReader.FocusAimHeld;
            float referenceSpeed = moveSpeed * (isAiming ? aimingMoveSpeedMultiplier : 1f);
            return movementSpeed / Mathf.Max(referenceSpeed, MinimumLocomotionSpeedDenominator);
        }
    }

    /// <summary>Normalized locomotion blend target, using actual speed through acceleration and braking.</summary>
    public float AnimationNormalizedLocomotionSpeed
    {
        get
        {
            float normalizedMovementSpeed = Mathf.Clamp01(AnimationWalkPlaybackSpeed);
            if (AnimationWalkPlaybackSpeed <= 1f)
            {
                return normalizedMovementSpeed * WalkRunBlendThreshold;
            }

            float normalizedRunSpeed = Mathf.InverseLerp(1f, runSpeedMultiplier, AnimationWalkPlaybackSpeed);
            return Mathf.Lerp(WalkRunBlendThreshold, 1f, normalizedRunSpeed);
        }
    }
    /// <summary>Damping time used for the locomotion blend.</summary>
    public float LocomotionAnimationDampTime => Mathf.Max(locomotionAnimationDampTime, MinimumLocomotionAnimationDampTime);

    #endregion

    #region Initialization

    private void InitializeStates()
    {
        stateMachine =
            new PlayerStateMachine();

        idleState = new PlayerIdleState(this, stateMachine);
        moveState = new PlayerMoveState(this, stateMachine);
        jumpState = new PlayerJumpState(this, stateMachine);
        airState = new PlayerAirState(this, stateMachine);

        ladderState =
            new PlayerLadderState(
                this,
                stateMachine);

        quickStepState =
            new PlayerQuickStepState(
                this,
                stateMachine);
    }

    private void CacheComponents()
    {
        playerSquash =
            GetComponentInChildren<PlayerSquash>();

        weaponHoldController =
            GetComponentInChildren<WeaponHoldController>();

        if (playerSquash == null)
        {
            Debug.LogWarning("Player has no PlayerSquash in its children; squash and stretch is disabled.", this);
        }

        rb =
            GetComponent<Rigidbody2D>();

        capsuleCollider =
            GetComponent<CapsuleCollider2D>();

        InputReader =
            GetComponent<PlayerInputReader>();

        playerHealth =
            GetComponent<PlayerHealth>();
    }

    private void EnsureRuntimeInitialization()
    {
        if (rb == null || capsuleCollider == null || InputReader == null)
        {
            CacheComponents();
            if (rb != null)
            {
                rb.gravityScale = 0f;
            }
        }

        if (stateMachine == null)
        {
            InitializeStates();
        }

        if (stateMachine.CurrentState == null)
        {
            RefreshGroundInfo();
            stateMachine.Initialize(idleState);
        }
    }

    #endregion

    #region Collision Checks

    public bool IsAnyWallDetected() =>
        wallCheck != null &&
        Physics2D.Raycast(
            wallCheck.position,
            Vector2.right * facingDir,
            wallCheckDistance,
            whatIsWall);

    private void RefreshGroundInfo()
    {
        bool isGroundMovementState = stateMachine != null &&
            (stateMachine.CurrentState == idleState || stateMachine.CurrentState == moveState ||
             stateMachine.CurrentState == quickStepState);
        bool canFollowGround = HasGroundContact && isGroundMovementState;
        if (IsOnLadder)
        {
            LoseGroundContact();
            return;
        }

        // Uphill travel has positive world Y velocity even with both boots on the slope.
        // Accept actual support first, but never snap an ascending jump by proximity.
        bool ascending = !canFollowGround && rb.linearVelocity.y > GroundedVerticalVelocityThreshold;
        if (TrySetGroundContactFromPhysicsContacts(ascending))
        {
            return;
        }
        if (ascending)
        {
            LoseGroundContact();
            return;
        }

        Bounds bounds = capsuleCollider.bounds;
        float baseReach = GetGroundCastDistance();
        float predictedSlopeVerticalSpeed = Mathf.Abs(rb.linearVelocity.x) *
            Mathf.Tan(maxSlopeAngle * Mathf.Deg2Rad);
        float predictedVerticalTravel = Mathf.Max(
            Mathf.Abs(rb.linearVelocity.y),
            predictedSlopeVerticalSpeed) * Time.fixedDeltaTime *
            Mathf.Max(0f, groundProbePredictionSteps);
        float reach = canFollowGround
            ? Mathf.Max(baseReach, Mathf.Min(maximumGroundAdhesionDistance, baseReach + predictedVerticalTravel))
            : baseReach;
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(whatIsGround);
        filter.useTriggers = false;
        // Match the rounded sole so an uphill corner cannot report support early.
        int hitCount = Physics2D.CircleCast(GetGroundCastOrigin(bounds), GroundRadius(bounds),
            Vector2.down, filter, groundProbeHits, reach + GroundProbeLift);
        int nearestHitIndex = -1;
        float nearestDistance = float.PositiveInfinity;
        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit2D hit = groundProbeHits[index];
            // Initial overlaps return synthetic inverse-cast normals, not terrain normals.
            if (!IsGroundHitValid(hit) || hit.distance <= 0f || hit.collider == capsuleCollider)
            {
                continue;
            }

            float gap = Mathf.Max(0f, hit.distance - GroundProbeLift);
            if (gap > baseReach && !HasContinuousForwardSupport(bounds, hit, reach))
            {
                continue;
            }

            if (hit.distance < nearestDistance)
            {
                nearestHitIndex = index;
                nearestDistance = hit.distance;
            }
        }

        if (nearestHitIndex >= 0)
        {
            SetGroundContactFromHit(groundProbeHits[nearestHitIndex], bounds);
            return;
        }

        LoseGroundContact();
    }

    private bool HasContinuousForwardSupport(Bounds bounds, RaycastHit2D support, float reach)
    {
        // An extended cast is only adhesion, never an airborne landing or a ledge magnet.
        // Require terrain beneath next step's center on the previous support plane.
        float nextX = bounds.center.x + rb.linearVelocity.x * Time.fixedDeltaTime;
        Vector2 origin = new Vector2(nextX, bounds.min.y + GroundProbeLift);
        RaycastHit2D forward = Physics2D.Raycast(origin, Vector2.down,
            reach + GroundProbeLift, whatIsGround);
        if (!IsWalkable(forward) || forward.collider.isTrigger || forward.distance <= 0f)
        {
            return false;
        }

        Vector2 oldTangent = lastWalkableGroundInfo.Tangent;
        float expectedY = lastWalkableGroundInfo.Point.y +
            (nextX - lastWalkableGroundInfo.Point.x) * oldTangent.y /
            Mathf.Max(oldTangent.x, MinimumTangentHorizontal);
        float tolerance = SupportContinuityTolerance + Mathf.Max(0f, groundProbeSkin);
        return Mathf.Abs(forward.point.y - expectedY) <= tolerance &&
            Mathf.Abs(forward.point.y - support.point.y) <= reach;
    }

    private void SetGroundContactFromHit(
        RaycastHit2D hit,
        Bounds bounds)
    {
        Vector2 normal =
            hit.normal.normalized;

        Vector2 tangent =
            new Vector2(
                normal.y,
                -normal.x).normalized;

        float distance = Mathf.Max(0f, hit.distance - GroundProbeLift);

        SetGroundContact(
            normal,
            tangent,
            hit.point,
            distance);
    }

    private bool TrySetGroundContactFromPhysicsContacts(bool ascending)
    {
        int contactCount = capsuleCollider.GetContacts(groundContacts);
        bool hadCurrentSupport = currentGroundInfo.HasGround;
        Vector2 previousNormal = currentGroundInfo.Normal;
        Vector2 previousPoint = currentGroundInfo.Point;
        Vector2 previousTangent = currentGroundInfo.Tangent;
        Bounds bounds = capsuleCollider.bounds;
        int bestContactIndex = -1;
        float bestScore = float.PositiveInfinity;

        for (int i = 0; i < contactCount; i++)
        {
            ContactPoint2D contact = groundContacts[i];
            Collider2D supportCollider = contact.collider == capsuleCollider
                ? contact.otherCollider : contact.collider;
            if (supportCollider == null || supportCollider.isTrigger ||
                !IsLayerInGroundMask(supportCollider.gameObject.layer))
            {
                continue;
            }

            Vector2 normal = contact.normal.normalized;
            // Preserve the actual collision normal; an underside is not a floor.
            if (normal.y <= 0f ||
                Vector2.Angle(normal, Vector2.up) > maxSlopeAngle ||
                (ascending && Vector2.Dot(rb.linearVelocity, normal) > GroundedVerticalVelocityThreshold))
            {
                continue;
            }

            float horizontalOffset = Mathf.Abs(contact.point.x - bounds.center.x) /
                Mathf.Max(bounds.extents.x, GroundProbeMinimumSize);
            float score;
            if (hadCurrentSupport)
            {
                float expectedY = previousPoint.y +
                    (contact.point.x - previousPoint.x) * previousTangent.y /
                    Mathf.Max(previousTangent.x, MinimumTangentHorizontal);
                float planeError = Mathf.Abs(contact.point.y - expectedY);
                float normalError = 1f - Mathf.Clamp01(Vector2.Dot(normal, previousNormal));
                score = planeError * 4f + normalError * 0.25f + horizontalOffset * 0.05f;
            }
            else
            {
                // Prefer the highest valid support under the capsule, then the
                // contact nearest its center. This is independent of contact order.
                score = -contact.point.y + horizontalOffset * 0.05f +
                    (1f - normal.y) * 0.01f;
            }

            bool isPreferred = score < bestScore;
            if (!isPreferred && bestContactIndex >= 0 && Mathf.Approximately(score, bestScore))
            {
                ContactPoint2D currentBestContact = groundContacts[bestContactIndex];
                Vector2 currentBestNormal = currentBestContact.normal.normalized;
                isPreferred = contact.point.y > currentBestContact.point.y ||
                    (Mathf.Approximately(contact.point.y, currentBestContact.point.y) &&
                     (contact.point.x < currentBestContact.point.x ||
                      (Mathf.Approximately(contact.point.x, currentBestContact.point.x) &&
                       (normal.y > currentBestNormal.y ||
                        (Mathf.Approximately(normal.y, currentBestNormal.y) && normal.x < currentBestNormal.x)))));
            }

            if (isPreferred)
            {
                bestScore = score;
                bestContactIndex = i;
            }
        }

        if (bestContactIndex < 0)
        {
            return false;
        }

        ContactPoint2D bestContact = groundContacts[bestContactIndex];
        Vector2 bestNormal = bestContact.normal.normalized;
        Vector2 bestTangent = new Vector2(bestNormal.y, -bestNormal.x).normalized;
        SetGroundContact(bestNormal, bestTangent, bestContact.point, 0f);
        return true;
    }

    private bool IsLayerInGroundMask(int layer) =>
        (whatIsGround.value & (1 << layer)) != 0;

    private void SetGroundContact(
        Vector2 normal,
        Vector2 tangent,
        Vector2 point,
        float distance)
    {
        // Collision geometry must react immediately at crests. Smooth only visuals,
        // never the motor tangent: a lagging uphill tangent launches on flatter ground.
        tangent = new Vector2(normal.y, -normal.x).normalized;
        currentGroundInfo = new GroundInfo(true, normal, tangent, point, distance,
            Vector2.SignedAngle(Vector2.right, tangent));
        groundContactLossSteps = 0;

        lastWalkableGroundInfo =
            currentGroundInfo;
    }

    private void LoseGroundContact()
    {
        hasGroundMotorVelocity = false;
        groundContactLossSteps = Mathf.Min(groundContactLossSteps + 1, GroundContactLossGraceSteps + 1);
        currentGroundInfo = new GroundInfo(false, Vector2.up, Vector2.right,
            Vector2.zero, 0f, 0f);
    }

    private bool IsGroundHitValid(RaycastHit2D hit) =>
        IsWalkable(hit);

    private bool IsWalkable(
        RaycastHit2D hit) =>
        hit.collider != null &&
        Vector2.Angle(
            hit.normal,
            Vector2.up) <= maxSlopeAngle;

    #endregion

    #region Helpers

    private float GetControlledGroundingVelocity() =>
        Mathf.Clamp(groundingForce, -MaximumGroundingDownwardSpeed, 0f);

    private float GetGroundSnapSpeed()
    {
        float gap =
            CurrentGroundInfo.Distance;

        if (gap <= 0f)
            return 0f;

        return Mathf.Min(
            gap * Mathf.Max(0f, groundSnapResponse),
            Mathf.Max(0f, maximumGroundSnapSpeed));
    }

    private float GetGroundCastDistance() =>
        Mathf.Max(0f, groundCheckDistance) + Mathf.Max(0f, groundProbeSkin);

    private static float GroundRadius(Bounds bounds) =>
        Mathf.Max(GroundProbeMinimumSize, Mathf.Min(bounds.extents.x, bounds.extents.y));

    private static Vector2 GetGroundCastOrigin(Bounds bounds) =>
        new Vector2(bounds.center.x, bounds.min.y + GroundRadius(bounds) + GroundProbeLift);

    #endregion

    #region Data Types

    public readonly struct GroundInfo
    {
        public GroundInfo(
            bool hasGround,
            Vector2 normal,
            Vector2 tangent,
            Vector2 point,
            float distance,
            float angle)
        {
            HasGround = hasGround;
            Normal = normal;
            Tangent = tangent;
            Point = point;
            Distance = distance;
            Angle = angle;
        }

        public bool HasGround { get; }
        public Vector2 Normal { get; }
        public Vector2 Tangent { get; }
        public Vector2 Point { get; }
        public float Distance { get; }
        public float Angle { get; }
    }

    #endregion

    #region Gizmos

    private void OnDrawGizmosSelected()
    {
        CapsuleCollider2D capsule =
            capsuleCollider != null
                ? capsuleCollider
                : GetComponent<CapsuleCollider2D>();

        if (capsule == null)
            return;

        Bounds bounds =
            capsule.bounds;

        Vector2 origin =
            GetGroundCastOrigin(bounds);

        float radius = GroundRadius(bounds);
        Vector2 size = Vector2.one * (radius * 2f);

        float distance =
            GetGroundCastDistance();

        Gizmos.color =
            Color.red;

        Gizmos.DrawWireSphere(origin, radius);
        Gizmos.DrawWireSphere(origin + Vector2.down * distance, radius);

        DrawGizmoCastEdge(
            origin,
            size.x,
            distance,
            -0.5f);

        DrawGizmoCastEdge(
            origin,
            size.x,
            distance,
            0.5f);

        if (wallCheck != null)
        {
            Gizmos.DrawLine(
                wallCheck.position,
                wallCheck.position +
                new Vector3(
                    wallCheckDistance *
                    facingDir,
                    0));
        }
    }

    private void DrawGizmoCastEdge(
        Vector2 origin,
        float width,
        float distance,
        float side)
    {
        Vector2 edge =
            origin +
            Vector2.right *
            width *
            side;

        Gizmos.DrawLine(
            edge,
            edge +
            Vector2.down *
            distance);
    }

    #endregion
}
