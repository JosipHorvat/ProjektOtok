using UnityEngine;

/// <summary>Describes patrol movement capabilities after leg loss.</summary>
public enum EnemyLimbMovementMode2D
{
    Standard,
    OneLegLost,
    BothLegsLost
}

/// <summary>Applies horizontal patrol movement and probes the path ahead.</summary>
public sealed class EnemyPatrolMovement : MonoBehaviour, IHitReactionMovement2D, IKnockdownReceiver2D
{
    private const int ProbeHitCapacity = 16;
    private const float MinimumVisualScaleMagnitude = 0.0001f;
    private const float DefaultOneLegLostSpeedMultiplier = 0.75f;
    private const float DefaultBothLegsLostSpeedMultiplier = 0.45f;
    private const string DefaultWallLayerName = "Wall";

    [Header("References")]
    [Tooltip("Rigidbody2D whose horizontal velocity this component controls. Automatically cached from this GameObject when left empty.")]
    [SerializeField] private Rigidbody2D body;
    [Tooltip("Visual child whose local X scale is flipped to face the patrol direction. Automatically cached from a child when left empty.")]
    [SerializeField] private Transform visualRoot;
    [Tooltip("Limb condition source. Automatically cached from this GameObject when left empty.")]
    [SerializeField] private EnemyLimbCondition2D limbCondition;

    [Header("Patrol")]
    [Tooltip("Horizontal movement speed in world units per second.")]
    [SerializeField, Min(0f)] private float walkSpeed = 2f;
    [Tooltip("Maximum per-enemy speed variation as a fraction of the base speed. Each enemy rolls once at initialization; 0.1 means plus or minus ten percent.")]
    [SerializeField, Range(0f, 0.2f)] private float speedVariation = 0.1f;
    [Tooltip("Distance at which the enemy stops horizontal movement while chasing the player.")]
    [SerializeField, Min(0f)] private float chaseStoppingDistance = 0.8f;
    [Tooltip("When enabled, patrol begins moving right; otherwise it begins moving left.")]
    [SerializeField] private bool startMovingRight;

    [Header("Limb Loss")]
    [Tooltip("Movement speed multiplier while one leg remains lost. Both legs lost uses the separate reduced multiplier; no crawl animation is currently available.")]
    [SerializeField, Range(0f, 1f)] private float oneLegLostSpeedMultiplier = DefaultOneLegLostSpeedMultiplier;
    [Tooltip("Movement speed multiplier when both legs are lost. This is a gameplay movement mode only; no crawl animation/controller state is available.")]
    [SerializeField, Range(0f, 1f)] private float bothLegsLostSpeedMultiplier = DefaultBothLegsLostSpeedMultiplier;

    [Header("Ground Check")]
    [Tooltip("Optional marker positioned at the enemy's feet. Ground rays start here; if empty, the collider's bottom is used.")]
    [SerializeField] private Transform groundCheckPoint;
    [Tooltip("Layers that count as ground for slope walking and ledge checks.")]
    [SerializeField] private LayerMask groundLayers;
    [Tooltip("How far ahead of the feet to sample the slope and check for a ledge.")]
    [SerializeField, Min(0f)] private float groundProbeForwardDistance = 0.38f;
    [Tooltip("How far downward the ground ray searches below its raised start point.")]
    [SerializeField, Min(0f)] private float groundProbeDistance = 0.45f;

    [Header("Slope Handling")]
    [Tooltip("Maximum ground angle the enemy can walk on. Steeper ground is treated as an obstacle.")]
    [SerializeField, Range(0f, 89f)] private float maximumWalkableSlopeAngle = 60f;
    [Tooltip("How high above the collider's feet the ground sample begins, allowing uphill detection.")]
    [SerializeField, Min(0f)] private float slopeProbeHeight = 0.9f;
    [Tooltip("Vertical difference allowed when checking that the forward sample belongs to the same slope.")]
    [SerializeField, Min(0f)] private float maximumGroundStepHeight = 0.35f;
    [Tooltip("Maximum separation between the feet and ground for slope-following to be active.")]
    [SerializeField, Min(0f)] private float groundedProbeTolerance = 0.18f;

    [Header("Wall Check")]
    [Tooltip("Optional marker where the horizontal wall ray begins. If empty, the collider's center is used.")]
    [SerializeField] private Transform wallCheckPoint;
    [Tooltip("Layers that the wall ray should treat as obstacles. Set this to Wall for the project's wall geometry.")]
    [SerializeField] private LayerMask wallLayers;
    [Tooltip("Length of the horizontal ray cast in the direction the enemy is facing.")]
    [SerializeField, Min(0f)] private float wallProbeDistance = 0.45f;

    private readonly RaycastHit2D[] probeHits = new RaycastHit2D[ProbeHitCapacity];
    private Collider2D groundCollider;
    private int directionSign;
    private bool isWalking;
    private bool isChasing;
    private bool isStaggered;
    public bool IsKnockedDown { get; private set; }
    private float RiseDuration => profile ? .78f : .42f;
    internal float RiseProgress => Mathf.InverseLerp(downTime, downTime + RiseDuration, groundedAge);
    internal float FallProgress => Mathf.Clamp01(fallAge / .29f);
    private float fallAge, groundedAge, fallSide, downTime;
    private Vector3 uprightPosition;
    private Quaternion uprightRotation;
    private bool isAttackPaused;
    private bool isFacingLocked;
    private bool isAttackFacingLocked;
    private float attackLungeRemainingTime;
    private float attackLungeSpeed;
    private bool isAttackChargeActive;
    private bool wasAttackChargeGrounded;
    private Transform chaseTarget;
    private float movementSlowMultiplier = 1f;
    private float movementSpeedMultiplier = 1f;
    private float movementSlowRemaining;
    private float limbMovementMultiplier = 1f;
    private bool hasWarnedMissingBody;
    private bool hasWarnedMissingVisualRoot;

    /// <summary>Raised when the enemy's Rigidbody2D collides with a collider on its configured wall layers.</summary>
    public event System.Action<Collider2D> WallContact;

    /// <summary>The enemy's current horizontal facing direction.</summary>
    public int FacingDirection => directionSign;

    /// <summary>Explicit movement capability mode derived from the current leg-loss state.</summary>
    public EnemyLimbMovementMode2D CurrentMovementMode { get; private set; }

    private EnemyMeleeAttack melee;
    private EnemyProfile profile;
    private EnemyPatrolStateMachine patrol;

    private void Awake()
    {
        melee = GetComponentInChildren<EnemyMeleeAttack>(true);
        profile = GetComponent<EnemyHealth>()?.Profile;
        patrol = GetComponent<EnemyPatrolStateMachine>();
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        groundCollider = GetComponent<Collider2D>();
        if (limbCondition == null)
        {
            limbCondition = GetComponentInParent<EnemyLimbCondition2D>();
        }

        if (body == null && !hasWarnedMissingBody)
        {
            Debug.LogWarning($"{nameof(EnemyPatrolMovement)} on '{name}' requires a Rigidbody2D to move.", this);
            hasWarnedMissingBody = true;
        }

        if (visualRoot == null)
        {
            Transform[] childTransforms = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < childTransforms.Length; i++)
            {
                if (childTransforms[i] != transform)
                {
                    visualRoot = childTransforms[i];
                    break;
                }
            }
        }

        if (visualRoot == null && !hasWarnedMissingVisualRoot)
        {
            Debug.LogWarning($"{nameof(EnemyPatrolMovement)} on '{name}' has no visual child assigned; facing will not be flipped.", this);
            hasWarnedMissingVisualRoot = true;
        }

        directionSign = startMovingRight ? 1 : -1;
        float safeSpeedVariation = Mathf.Clamp(speedVariation, 0f, 0.2f);
        movementSpeedMultiplier = Random.Range(1f - safeSpeedVariation, 1f + safeSpeedVariation);
        ApplyFacing();
    }

    private void OnEnable()
    {
        if (limbCondition == null)
        {
            limbCondition = GetComponentInParent<EnemyLimbCondition2D>();
        }

        if (limbCondition != null)
        {
            limbCondition.LimbLost += HandleLimbLost;
        }

        RefreshLimbMovementMode();
    }

    private void OnDisable()
    {
        EndKnockdown();
        UnsubscribeFromLimbCondition();
    }

    public bool TryKnockdown(Vector2 hitPoint, Vector2 hitDirection, float impulse)
    {
        if (!isActiveAndEnabled || !body || !body.simulated || !groundCollider || !visualRoot ||
            IsKnockedDown || impulse <= 0f) return false;
        fallAge = groundedAge = 0f;
        downTime = Mathf.Lerp(.42f, .8f, Mathf.InverseLerp(6,16,impulse));
        fallSide = Mathf.Sign(hitDirection.x);
        uprightPosition = visualRoot.localPosition;
        uprightRotation = visualRoot.localRotation;
        IsKnockedDown = true;
        StopAttackLunge();
        GetComponent<CharacterStagger>()?.ForceKnockdownStagger();
        float lift = Mathf.Clamp(hitDirection.y + .32f,.16f,.85f);
        body.linearVelocity = new Vector2(hitDirection.x * impulse, Mathf.Min(6f, lift * impulse));
        return true;
    }

    private void LateUpdate()
    {
        if (!IsKnockedDown) return;
        float fall = Mathf.SmoothStep(0f,1f,fallAge / .29f);
        float rise = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(downTime,downTime + RiseDuration,groundedAge));
        float tilt = fall * (1f - rise);
        visualRoot.SetLocalPositionAndRotation(uprightPosition,uprightRotation);
        Bounds bounds = groundCollider.bounds;
        visualRoot.RotateAround(bounds.center,Vector3.forward,-fallSide * tilt * 86f);
        visualRoot.position += Vector3.down * ((bounds.extents.y - bounds.extents.x) * tilt * tilt);
    }

    private void EndKnockdown()
    {
        if (!IsKnockedDown) return;
        IsKnockedDown = false;
        if (visualRoot) visualRoot.SetLocalPositionAndRotation(uprightPosition,uprightRotation);
        GetComponent<CharacterStagger>()?.EndKnockdownStagger();
    }

    private void OnDestroy()
    {
        UnsubscribeFromLimbCondition();
    }

    private void HandleLimbLost(EnemyLimbCondition2D condition, EnemyLimbCondition2D.Limb limb)
    {
        RefreshLimbMovementMode();
    }

    private void RefreshLimbMovementMode()
    {
        int remainingLegs = limbCondition != null ? limbCondition.RemainingLegCount : 2;
        if (remainingLegs == 1)
        {
            CurrentMovementMode = EnemyLimbMovementMode2D.OneLegLost;
            limbMovementMultiplier = Mathf.Clamp01(oneLegLostSpeedMultiplier);
        }
        else if (remainingLegs == 0)
        {
            CurrentMovementMode = EnemyLimbMovementMode2D.BothLegsLost;
            limbMovementMultiplier = Mathf.Clamp01(bothLegsLostSpeedMultiplier);
        }
        else
        {
            CurrentMovementMode = EnemyLimbMovementMode2D.Standard;
            limbMovementMultiplier = 1f;
        }
    }

    private void UnsubscribeFromLimbCondition()
    {
        if (limbCondition != null)
        {
            limbCondition.LimbLost -= HandleLimbLost;
        }
    }

    private void Update()
    {
        if (movementSlowRemaining <= 0f)
        {
            return;
        }

        movementSlowRemaining -= Time.deltaTime;
        if (movementSlowRemaining <= 0f)
        {
            movementSlowMultiplier = 1f;
        }
    }

    private void FixedUpdate()
    {
        if (body == null)
        {
            return;
        }

        if (IsKnockedDown)
        {
            fallAge += Time.fixedDeltaTime;
            Vector2 speed = body.linearVelocity;
            if (speed.y <= .1f && TryGetGroundHit(0f, out var floor) && IsGroundedAt(floor)
                && IsWalkableSlope(floor.normal))
            {
                // The rotating hurtboxes can invalidate a resting contact. Use
                // the upright capsule's foot, never the rotating visual bounds.
                float penetration = floor.point.y - groundCollider.bounds.min.y;
                if (penetration > 0f)
                    body.position += Vector2.up * penetration;
                if (penetration >= -.025f)
                {
                    speed.y = 0f;
                    groundedAge += Time.fixedDeltaTime;
                }
                speed.x = Mathf.MoveTowards(speed.x,0f,32f * Time.fixedDeltaTime);
            }
            else
            {
                groundedAge = 0f;
                speed.x = Mathf.MoveTowards(speed.x,0f,7f * Time.fixedDeltaTime);
            }
            body.linearVelocity = speed;
            if (groundedAge >= downTime + RiseDuration || fallAge > 4f) EndKnockdown();
            return;
        }

        if (isStaggered)
        {
            Vector2 stoppedVelocity = body.linearVelocity;
            stoppedVelocity.x = 0f;
            if (TryGetGroundHit(0f, out RaycastHit2D groundHit) && IsGroundedAt(groundHit))
            {
                stoppedVelocity.y = 0f;
            }

            body.linearVelocity = stoppedVelocity;
            return;
        }

        if (isAttackPaused)
        {
            Vector2 pausedVelocity = body.linearVelocity;
            if (isAttackChargeActive)
            {
                bool isChargeGrounded = TryGetGroundHit(0f, out RaycastHit2D chargeGroundHit)
                    && IsGroundedAt(chargeGroundHit);
                RaycastHit2D chargeSlopeHit = default;
                bool canFollowChargeSlope = isChargeGrounded
                    && TryGetGroundHit(groundProbeForwardDistance, out chargeSlopeHit)
                    && IsWalkableSlope(chargeGroundHit.normal)
                    && IsWalkableSlope(chargeSlopeHit.normal);
                if (canFollowChargeSlope)
                {
                    Vector2 chargeSlopeTangent = new Vector2(chargeSlopeHit.normal.y, -chargeSlopeHit.normal.x).normalized;
                    pausedVelocity = chargeSlopeTangent * (directionSign * attackLungeSpeed);
                }
                else
                {
                    pausedVelocity.x = directionSign * attackLungeSpeed;
                    if (isChargeGrounded || wasAttackChargeGrounded)
                    {
                        pausedVelocity.y = 0f;
                    }
                }

                wasAttackChargeGrounded = isChargeGrounded;
            }
            else if (attackLungeRemainingTime > 0f)
            {
                float lungeStepDuration = Mathf.Min(Time.fixedDeltaTime, attackLungeRemainingTime);
                pausedVelocity.x = directionSign * attackLungeSpeed * (lungeStepDuration / Time.fixedDeltaTime);
                attackLungeRemainingTime -= lungeStepDuration;
            }
            else
            {
                pausedVelocity.x = 0f;
            }

            body.linearVelocity = pausedVelocity;
            return;
        }

        if (!isWalking && !isChasing)
        {
            return;
        }

        Vector2 velocity = body.linearVelocity;
        if (isChasing)
        {
            if (chaseTarget == null)
            {
                SetWalking(false);
                return;
            }

            float horizontalDistanceToTarget = chaseTarget.position.x - body.position.x;
            if (Mathf.Abs(horizontalDistanceToTarget) <= chaseStoppingDistance)
            {
                velocity.x = 0f;
                body.linearVelocity = velocity;
                return;
            }

            int targetDirection = horizontalDistanceToTarget > 0f ? 1 : -1;
            if (!isFacingLocked && targetDirection != directionSign)
            {
                directionSign = targetDirection;
                ApplyFacing();
            }
        }

        if (isChasing && (HasObstacleAhead() || (patrol && patrol.AllyAhead(directionSign))))
        {
            body.linearVelocity = new Vector2(0f, velocity.y);
            return;
        }
        float baseSpeed = profile ? (isChasing ? profile.chaseSpeed : profile.walkSpeed) : walkSpeed;
        float currentWalkSpeed = baseSpeed * movementSlowMultiplier * movementSpeedMultiplier * limbMovementMultiplier;
        if (isChasing)
        {
            float gap = Mathf.Abs(chaseTarget.position.x - body.position.x) - chaseStoppingDistance;
            currentWalkSpeed = Mathf.Min(currentWalkSpeed, Mathf.Sqrt(16f * Mathf.Max(0, gap)),
                Mathf.Max(0, gap) / Time.fixedDeltaTime);
        }
        if (TryGetGroundHit(0f, out RaycastHit2D currentGroundHit)
            && IsGroundedAt(currentGroundHit)
            && TryGetGroundHit(groundProbeForwardDistance, out RaycastHit2D slopeHit)
            && IsWalkableSlope(currentGroundHit.normal)
            && IsWalkableSlope(slopeHit.normal))
        {
            Vector2 slopeTangent = new Vector2(slopeHit.normal.y, -slopeHit.normal.x).normalized;
            velocity = slopeTangent * (directionSign * currentWalkSpeed);
        }
        else
        {
            velocity.x = directionSign * currentWalkSpeed;
        }

        body.linearVelocity = velocity;
    }

    /// <summary>Returns whether a wall, ledge, or unwalkable slope is ahead.</summary>
    public bool HasObstacleAhead()
    {
        if (HasWallInFront())
        {
            return true;
        }

        return HasUnsafeStepAhead();
    }

    internal bool HasUnsafeStepAhead()
    {
        if (!TryGetGroundHit(0f, out RaycastHit2D currentGroundHit)
            || !IsGroundedAt(currentGroundHit))
        {
            return false;
        }

        if (!TryGetGroundHit(groundProbeForwardDistance, out RaycastHit2D forwardGroundHit))
        {
            return true;
        }

        return !IsWalkableGroundTransition(currentGroundHit, forwardGroundHit, groundProbeForwardDistance);
    }

    /// <summary>Enables or stops patrol movement, preserving vertical velocity while airborne.</summary>
    public void SetWalking(bool walking)
    {
        isWalking = walking;
        isChasing = false;
        chaseTarget = null;
        if (!walking && body != null && !IsKnockedDown)
        {
            Vector2 velocity = body.linearVelocity;
            velocity.x = 0f;
            if (TryGetGroundHit(0f, out RaycastHit2D groundHit) && IsGroundedAt(groundHit))
            {
                velocity.y = 0f;
            }

            body.linearVelocity = velocity;
        }
    }

    /// <summary>Starts pursuing a target while preserving vertical and slope movement.</summary>
    public void SetChasing(Transform target)
    {
        isWalking = false;
        chaseTarget = target;
        isChasing = target != null;
        FaceTarget(target);
    }

    /// <summary>Faces a target horizontally unless the current attack animation has locked the facing direction.</summary>
    public void FaceTarget(Transform target)
    {
        if (target == null || isAttackFacingLocked || isFacingLocked || IsKnockedDown)
        {
            return;
        }

        float horizontalDistance = target.position.x - transform.position.x;
        if (Mathf.Abs(horizontalDistance) <= Mathf.Epsilon)
        {
            return;
        }

        int targetDirection = horizontalDistance > 0f ? 1 : -1;
        if (targetDirection != directionSign)
        {
            directionSign = targetDirection;
            ApplyFacing();
        }
    }

    /// <summary>Locks the current visual facing direction, such as when the enemy dies.</summary>
    public void LockFacing()
    {
        isFacingLocked = true;
    }

    /// <summary>Locks facing during the attack animation and tracks the chase target again when unlocked.</summary>
    public void SetAttackFacingLocked(bool locked)
    {
        isAttackFacingLocked = locked;
        if (!locked && isChasing && chaseTarget != null)
        {
            FaceTarget(chaseTarget);
        }
    }

    /// <summary>Pauses horizontal movement while the attack animation plays, preserving vertical physics.</summary>
    public void SetAttackPaused(bool paused)
    {
        bool wasAttackPaused = isAttackPaused;
        isAttackPaused = paused;
        isAttackChargeActive = false;
        wasAttackChargeGrounded = false;
        attackLungeRemainingTime = 0f;
        attackLungeSpeed = 0f;
        if (IsKnockedDown || body == null || (!paused && !wasAttackPaused))
        {
            return;
        }

        Vector2 velocity = body.linearVelocity;
        velocity.x = 0f;
        body.linearVelocity = velocity;
    }

    /// <summary>Starts a forward lunge while attack movement is paused.</summary>
    public void StartAttackLunge(float distance, float duration)
    {
        if (!isAttackPaused || body == null || distance <= 0f || duration <= 0f)
        {
            return;
        }

        isAttackChargeActive = false;
        attackLungeRemainingTime = duration;
        attackLungeSpeed = distance / duration;
    }

    /// <summary>Starts continuous horizontal charge movement while attack movement is paused.</summary>
    /// <param name="speed">Horizontal charge speed in world units per second.</param>
    public void StartAttackCharge(float speed)
    {
        if (!isAttackPaused || body == null || speed <= 0f)
        {
            return;
        }

        attackLungeRemainingTime = 0f;
        attackLungeSpeed = speed;
        isAttackChargeActive = true;
    }

    /// <summary>Stops an active attack lunge or charge without changing the enemy's vertical velocity.</summary>
    public void StopAttackLunge()
    {
        attackLungeRemainingTime = 0f;
        attackLungeSpeed = 0f;
        isAttackChargeActive = false;
        if (IsKnockedDown || body == null || !isAttackPaused)
        {
            return;
        }

        Vector2 velocity = body.linearVelocity;
        velocity.x = 0f;
        body.linearVelocity = velocity;
    }

    /// <summary>Applies a temporary movement slow, retaining the strongest active multiplier.</summary>
    public void ApplyTemporaryMovementSlow(float speedMultiplier, float duration)
    {
        if (duration <= 0f)
        {
            return;
        }

        float clampedMultiplier = Mathf.Clamp(speedMultiplier, 0.1f, 1f);
        movementSlowMultiplier = movementSlowRemaining > 0f
            ? Mathf.Min(movementSlowMultiplier, clampedMultiplier)
            : clampedMultiplier;
        movementSlowRemaining = Mathf.Max(movementSlowRemaining, duration);
    }

    /// <summary>Stops or resumes patrol/chase movement during a stagger without changing AI state.</summary>
    public void SetStaggered(bool staggered)
    {
        isStaggered = staggered;
        if (staggered && melee) melee.InterruptStrike();
        if (!staggered || body == null)
        {
            return;
        }

        Vector2 velocity = body.linearVelocity;
        velocity.x = 0f;
        if (TryGetGroundHit(0f, out RaycastHit2D groundHit) && IsGroundedAt(groundHit))
        {
            velocity.y = 0f;
        }

        body.linearVelocity = velocity;
    }

    /// <summary>Reverses patrol direction and flips only the assigned visual root.</summary>
    public void TurnAround()
    {
        if (isFacingLocked)
        {
            return;
        }

        directionSign = -directionSign;
        ApplyFacing();
    }

    private bool TryGetGroundHit(float distanceAhead, out RaycastHit2D groundHit)
    {
        return TryGetGroundHit(distanceAhead, directionSign, out groundHit);
    }

    private bool TryGetGroundHit(float distanceAhead, int facingDirection, out RaycastHit2D groundHit)
    {
        groundHit = default;
        if (groundLayers.value == 0 || groundCollider == null)
        {
            return false;
        }

        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(groundLayers);
        filter.useTriggers = false;

        Bounds colliderBounds = groundCollider.bounds;
        float groundBaseY = groundCheckPoint != null ? groundCheckPoint.position.y : colliderBounds.min.y;
        float groundBaseX = groundCheckPoint != null ? groundCheckPoint.position.x : colliderBounds.center.x;
        Vector2 origin = new Vector2(
            groundBaseX + facingDirection * distanceAhead,
            groundBaseY + slopeProbeHeight);
        float rayDistance = slopeProbeHeight + groundProbeDistance + maximumGroundStepHeight;
        int hitCount = gameObject.scene.GetPhysicsScene2D().Raycast(origin, Vector2.down, rayDistance, filter, probeHits);
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit2D hit = probeHits[i];
            if (hit.collider == null || IsOwnCollider(hit.collider))
            {
                continue;
            }

            groundHit = hit;
            return true;
        }

        return false;
    }

    private bool IsGroundedAt(RaycastHit2D groundHit)
    {
        return groundHit.distance <= slopeProbeHeight + groundedProbeTolerance;
    }

    private bool IsWalkableGroundTransition(
        RaycastHit2D currentGroundHit,
        RaycastHit2D forwardGroundHit,
        float horizontalDistance)
    {
        if (!IsWalkableSlope(currentGroundHit.normal) || !IsWalkableSlope(forwardGroundHit.normal))
        {
            return false;
        }

        Vector2 averageNormal = (currentGroundHit.normal + forwardGroundHit.normal).normalized;
        if (averageNormal.y <= 0f)
        {
            return false;
        }

        float expectedHeightChange = -averageNormal.x / averageNormal.y * directionSign * horizontalDistance;
        float actualHeightChange = forwardGroundHit.point.y - currentGroundHit.point.y;
        return Mathf.Abs(actualHeightChange - expectedHeightChange) <= maximumGroundStepHeight;
    }

    private bool IsWalkableSlope(Vector2 surfaceNormal)
    {
        return Vector2.Angle(surfaceNormal, Vector2.up) <= maximumWalkableSlopeAngle;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        Collider2D contactedCollider = collision.collider;
        if (contactedCollider == null)
        {
            return;
        }

        int contactedLayerMask = 1 << contactedCollider.gameObject.layer;
        if ((GetWallLayerMask().value & contactedLayerMask) != 0)
        {
            WallContact?.Invoke(contactedCollider);
        }
    }

    /// <summary>Returns whether a wall on the configured wall layers is immediately ahead in the current facing direction.</summary>
    public bool HasWallInFront()
    {
        int facingDirection = directionSign == 0 ? (startMovingRight ? 1 : -1) : directionSign;
        return TryGetWallHit(facingDirection, out _);
    }

    /// <summary>Returns whether the enemy's main collider is touching or within a small contact distance of a wall.</summary>
    public bool HasWallContactInFront()
    {
        if (groundCollider == null)
        {
            return false;
        }

        LayerMask layersToCheck = GetWallLayerMask();
        if (layersToCheck.value == 0)
        {
            return false;
        }

        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(layersToCheck);
        filter.useTriggers = false;
        Vector2 direction = Vector2.right * directionSign;
        int hitCount = groundCollider.Cast(direction, filter, probeHits, 0.03f);
        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit2D hit = probeHits[index];
            if (hit.collider != null && !IsOwnCollider(hit.collider))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryGetWallHit(int facingDirection, out RaycastHit2D wallHit)
    {
        wallHit = default;
        LayerMask layersToCheck = GetWallLayerMask();
        if (layersToCheck.value == 0)
        {
            return false;
        }

        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(layersToCheck);
        filter.useTriggers = false;

        Vector2 origin = GetWallRayOrigin();
        Vector2 rayDirection = Vector2.right * facingDirection;
        int hitCount = Physics2D.Raycast(origin, rayDirection, filter, probeHits, wallProbeDistance);
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit2D hit = probeHits[i];
            if (hit.collider == null || IsOwnCollider(hit.collider))
            {
                continue;
            }

            wallHit = hit;
            return true;
        }

        return false;
    }

    private LayerMask GetWallLayerMask()
    {
        return wallLayers.value != 0 ? wallLayers : LayerMask.GetMask(DefaultWallLayerName);
    }

    private Vector2 GetWallRayOrigin()
    {
        if (wallCheckPoint != null)
        {
            return wallCheckPoint.position;
        }

        if (groundCollider != null)
        {
            return groundCollider.bounds.center;
        }

        return transform.position;
    }

    private void OnDrawGizmosSelected()
    {
        int facingDirection = directionSign == 0
            ? (startMovingRight ? 1 : -1)
            : directionSign;

        Vector2 wallOrigin = GetWallRayOrigin();
        Vector2 wallDirection = Vector2.right * facingDirection;
        bool hasWall = TryGetWallHit(facingDirection, out RaycastHit2D wallHit);
        Vector2 wallRayEnd = hasWall ? wallHit.point : wallOrigin + wallDirection * wallProbeDistance;

        Gizmos.color = hasWall ? Color.red : Color.green;
        Gizmos.DrawLine(wallOrigin, wallRayEnd);
        Gizmos.DrawWireSphere(wallRayEnd, 0.05f);

        DrawGroundProbeGizmo(0f, facingDirection, Color.cyan);
        DrawGroundProbeGizmo(groundProbeForwardDistance, facingDirection, Color.yellow);
    }

    private void DrawGroundProbeGizmo(float distanceAhead, int facingDirection, Color color)
    {
        if (groundCollider == null || groundLayers.value == 0)
        {
            return;
        }

        bool hasGround = TryGetGroundHit(distanceAhead, facingDirection, out RaycastHit2D groundHit);

        Bounds colliderBounds = groundCollider.bounds;
        float groundBaseY = groundCheckPoint != null ? groundCheckPoint.position.y : colliderBounds.min.y;
        float groundBaseX = groundCheckPoint != null ? groundCheckPoint.position.x : colliderBounds.center.x;
        Vector2 rayOrigin = new Vector2(
            groundBaseX + facingDirection * distanceAhead,
            groundBaseY + slopeProbeHeight);
        Vector2 rayEnd = hasGround
            ? groundHit.point
            : rayOrigin + Vector2.down * (slopeProbeHeight + groundProbeDistance + maximumGroundStepHeight);

        Gizmos.color = hasGround ? color : Color.red;
        Gizmos.DrawLine(rayOrigin, rayEnd);
        Gizmos.DrawWireSphere(rayEnd, 0.04f);
    }

    private bool IsOwnCollider(Collider2D candidate)
    {
        if (body != null && candidate.attachedRigidbody == body)
        {
            return true;
        }

        Transform candidateTransform = candidate.transform;
        return candidateTransform == transform || candidateTransform.IsChildOf(transform);
    }

    private void ApplyFacing()
    {
        if (visualRoot == null || isFacingLocked)
        {
            return;
        }

        Vector3 scale = visualRoot.localScale;
        float magnitude = Mathf.Abs(scale.x);
        if (magnitude < MinimumVisualScaleMagnitude)
        {
            magnitude = 1f;
        }

        scale.x = magnitude * directionSign;
        visualRoot.localScale = scale;
    }
}
