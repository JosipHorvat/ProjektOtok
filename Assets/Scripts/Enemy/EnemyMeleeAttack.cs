using System.Collections.Generic;
using UnityEngine;

/// <summary>Starts a cooldown-based melee animation or an authored bull-rush animation while the enemy is close to its chase target.</summary>
[DisallowMultipleComponent]
public sealed class EnemyMeleeAttack : MonoBehaviour
{
    private const string AttackTriggerParameter = "Attack";
    private const string WalkingParameter = "IsWalking";
    private const string ChasingParameter = "IsChasing";
    private const string CombatIdleParameter = "IsCombatIdle";
    private const string ChargeWindupParameter = "IsChargeWindingUp";
    private const string ChargeDashParameter = "IsChargeDashing";
    private const string HeldAxePath = "Root/Pelvis/Chest/UpperArm_L/Forearm_L/Hand_L/Axe";
    private const string HeadBonePath = "Root/Pelvis/Chest/Neck/Head_1";
    private const float DefaultOneArmDamageMultiplier = 0.75f;
    private const float DefaultNoArmsDamageMultiplier = 0.5f;
    private const float DefaultOneArmCooldownMultiplier = 1.25f;
    private const float DefaultNoArmsCooldownMultiplier = 1.5f;
    private const float MinimumHitDirectionSqrMagnitude = 0.0001f;
    private const float DefaultChargeAnimatorSpeedMultiplier = 1.25f;
    private const int AttackHitboxOverlapCapacity = 32;
    private const float ChargeContactForwardReach = 1.5f;
    private const float ChargeContactBackReach = 0.3f;
    private const float ChargeContactBottomMargin = 0.1f;
    private const float ChargeContactHeight = 2f;

    private enum ChargePhase
    {
        None,
        Windup,
        Dash,
        Recovery
    }

    [Header("Attack Timing")]
    [Tooltip("Maximum horizontal distance from the enemy root to the target at which an axe attack can start.")]
    [SerializeField, Min(0f)] private float attackRange = 1f;
    [Tooltip("Minimum time between the starts of consecutive attacks.")]
    [SerializeField, Min(0f)] private float attackCooldown = 1.25f;
    [Tooltip("Maximum vertical separation allowed for an axe attack.")]
    [SerializeField, Min(0f)] private float maximumVerticalAttackDistance = 0.8f;
    [Header("Attack Movement")]
    [Tooltip("Distance the enemy lunges forward during each axe attack, in world units.")]
    [SerializeField, Min(0f)] private float attackLungeDistance = 0.25f;
    [Tooltip("Time taken to complete the forward axe lunge, in seconds.")]
    [SerializeField, Min(0.01f)] private float attackLungeDuration = 0.2f;
    [Tooltip("Damage applied to each IDamageable2D target hit once during an axe attack. The player needs a damage receiver before this can reduce player health.")]
    [SerializeField, Min(0f)] private float attackDamage = 10f;
    [Tooltip("Damage multiplier when exactly one arm remains.")]
    [SerializeField, Min(0f)] private float oneArmDamageMultiplier = DefaultOneArmDamageMultiplier;
    [Tooltip("Damage multiplier when no arms remain.")]
    [SerializeField, Min(0f)] private float noArmsDamageMultiplier = DefaultNoArmsDamageMultiplier;
    [Tooltip("Cooldown multiplier when exactly one arm remains.")]
    [SerializeField, Min(1f)] private float oneArmCooldownMultiplier = DefaultOneArmCooldownMultiplier;
    [Tooltip("Cooldown multiplier when no arms remain.")]
    [SerializeField, Min(1f)] private float noArmsCooldownMultiplier = DefaultNoArmsCooldownMultiplier;

    [Header("Bull Rush")]
    [Tooltip("Maximum horizontal distance from the enemy root at which a bull rush can start; keep this longer than the axe attack range.")]
    [SerializeField, Min(0f)] private float chargeTriggerRange = 3.25f;
    [Tooltip("Maximum vertical separation allowed for a bull rush.")]
    [SerializeField, Min(0f)] private float chargeMaximumVerticalAttackDistance = 0.9f;
    [Tooltip("Time spent winding up before the bull rush dash, in seconds.")]
    [SerializeField, Min(0f)] private float chargeWindupDuration = 2.5f;
    [Tooltip("Time spent recovering after the bull rush dash reaches a wall or the player, in seconds.")]
    [SerializeField, Min(0f)] private float chargeRecoveryDuration = 0.5f;
    [Tooltip("Horizontal bull rush speed in world units per second. The charge continues until the player or a wall stops it.")]
    [SerializeField, Min(0f)] private float chargeSpeed = 7f;
    [Tooltip("Impulse multiplier used for ragdoll death after a wall impact.")]
    [SerializeField, Min(1f)] private float wallImpactDeathImpulseMultiplier = 2.5f;
    [Tooltip("Animator speed multiplier while the bull-rush run animation plays.")]
    [SerializeField, Min(1f)] private float chargeAnimatorSpeedMultiplier = DefaultChargeAnimatorSpeedMultiplier;
    [Tooltip("Damage applied to each IDamageable2D target hit once during a bull rush.")]
    [SerializeField, Min(0f)] private float chargeDamage = 20f;
    [Tooltip("Impulse applied to a contacted target's attached Rigidbody2D during a bull rush.")]
    [SerializeField, Min(0f)] private float chargeKnockback = 5f;
    [Tooltip("Seconds the enemy keeps charging after launching the player before it gives up if no wall is reached.")]
    [SerializeField, Min(0f)] private float chargePostHitMaximumDuration = 2f;

    [Header("References")]
    [Tooltip("Animator on this GameObject or a child. Automatically cached when left empty.")]
    [SerializeField] private Animator animator;
    [Tooltip("Assign the melee trigger explicitly if it is not on this GameObject. Axe animation events enable it during the strike; bull rush enables it during the dash.")]
    [SerializeField] private BoxCollider2D attackHitbox;
    [Tooltip("Limb condition source. Automatically cached from a parent when left empty.")]
    [SerializeField] private EnemyLimbCondition2D limbCondition;

    private readonly HashSet<IDamageable2D> hitTargets = new HashSet<IDamageable2D>();
    private readonly HashSet<Transform> chargeKnockbackTargets = new HashSet<Transform>();
    private readonly Collider2D[] attackHitboxOverlapResults = new Collider2D[AttackHitboxOverlapCapacity];
    private Collider2D[] chargeTargetColliders = new Collider2D[0];
    private Player chargeTargetPlayer;
    private EnemyPatrolMovement movement;
    private EnemyPatrolStateMachine stateMachine;
    private EnemyPlayerDetector playerDetector;
    private CharacterStagger characterStagger;
    private EnemyHealth health;
    private Transform headBone;
    private float nextAttackTime;
    private float effectiveDamageMultiplier = 1f;
    private float effectiveCooldownMultiplier = 1f;
    private float currentAttackDamage;
    private float chargePhaseRemaining;
    private float chargePostHitElapsed;
    private float originalAnimatorSpeed = 1f;
    private bool chargeHitPlayer;
    private bool chargePlayerCollisionIgnored;
    private bool attackInProgress;
    private bool isCoolingDown;
    private bool activeChargeAttack;
    private bool activeFinalCharge;
    private bool chargeHitWall;
    private bool finalChargePending;
    private bool hasQueuedFinalCharge;
    private bool hasWarnedMissingSetup;
    private ChargePhase chargePhase;

    private void Awake()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }

        if (animator != null)
        {
            originalAnimatorSpeed = animator.speed;
        }

        if (attackHitbox == null)
        {
            attackHitbox = GetComponent<BoxCollider2D>();
        }

        movement = GetComponentInParent<EnemyPatrolMovement>();
        stateMachine = GetComponentInParent<EnemyPatrolStateMachine>();
        playerDetector = GetComponentInParent<EnemyPlayerDetector>();
        characterStagger = GetComponentInParent<CharacterStagger>();
        health = GetComponentInParent<EnemyHealth>();
        if (limbCondition == null)
        {
            limbCondition = GetComponentInParent<EnemyLimbCondition2D>();
        }

        if (animator != null)
        {
            headBone = animator.transform.Find(HeadBonePath);
        }

        if (attackHitbox != null)
        {
            attackHitbox.isTrigger = true;
            attackHitbox.enabled = false;
            ConfigureAttackHitboxPlayerCollision();
        }

        if ((animator == null || attackHitbox == null || movement == null || stateMachine == null || playerDetector == null)
            && !hasWarnedMissingSetup)
        {
            Debug.LogWarning($"{nameof(EnemyMeleeAttack)} on '{name}' requires an Animator, BoxCollider2D, patrol movement, state machine, and player detector.", this);
            hasWarnedMissingSetup = true;
        }
    }

    private void ConfigureAttackHitboxPlayerCollision()
    {
        int playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer < 0)
        {
            Debug.LogWarning($"{nameof(EnemyMeleeAttack)} on '{name}' cannot include the Player layer because it is not defined.", this);
            return;
        }

        LayerMask includedLayers = attackHitbox.includeLayers;
        includedLayers |= 1 << playerLayer;
        attackHitbox.includeLayers = includedLayers;
        attackHitbox.layerOverridePriority = Mathf.Max(attackHitbox.layerOverridePriority, 1);
    }

    private void OnEnable()
    {
        if (movement != null)
        {
            movement.WallContact += HandleWallContact;
        }

        if (limbCondition == null)
        {
            limbCondition = GetComponentInParent<EnemyLimbCondition2D>();
        }

        if (limbCondition != null)
        {
            limbCondition.LimbLost += HandleLimbLost;
            if (limbCondition.HasLostLeftArm)
            {
                QueueFinalCharge();
            }
        }

        RefreshArmModifiers();

        if (health != null)
        {
            health.Died += HandleDeath;
        }
    }

    private void OnDisable()
    {
        UnsubscribeFromLimbCondition();
        if (movement != null)
        {
            movement.WallContact -= HandleWallContact;
        }

        if (health != null)
        {
            health.Died -= HandleDeath;
        }

        CancelAttack();
    }

    private void OnDestroy()
    {
        UnsubscribeFromLimbCondition();
        if (movement != null)
        {
            movement.WallContact -= HandleWallContact;
        }

        if (health != null)
        {
            health.Died -= HandleDeath;
        }

    }

    private void FixedUpdate()
    {
        if (!attackInProgress || activeChargeAttack || attackHitbox == null || !attackHitbox.enabled)
        {
            return;
        }

        ApplyDamageToCurrentOverlaps();
    }

    private void ApplyDamageToCurrentOverlaps()
    {
        if (attackHitbox == null || !attackHitbox.enabled || activeChargeAttack)
        {
            return;
        }

        ContactFilter2D contactFilter = new ContactFilter2D();
        contactFilter.useTriggers = true;
        Physics2D.SyncTransforms();
        int overlapCount = Physics2D.OverlapCollider(attackHitbox, contactFilter, attackHitboxOverlapResults);
        for (int index = 0; index < overlapCount; index++)
        {
            Collider2D other = attackHitboxOverlapResults[index];
            if (other == null || other.transform.root == transform.root)
            {
                continue;
            }

            ApplyAxeDamageToCollider(other);
        }
    }

    private void HandleWallContact(Collider2D wallCollider)
    {
        if (wallCollider == null || !activeChargeAttack || chargePhase != ChargePhase.Dash)
        {
            return;
        }

        chargeHitWall = true;
        StopChargeAgainstWall();
    }

    private void StopChargeAgainstWall()
    {
        DisableAttackHitbox();
        if (movement != null)
        {
            movement.StopAttackLunge();
        }

        if (animator != null)
        {
            animator.speed = originalAnimatorSpeed;
            animator.SetBool(ChargeWindupParameter, false);
            animator.SetBool(ChargeDashParameter, false);
        }

        if (health == null || health.IsDead)
        {
            return;
        }

        float lethalDamage = Mathf.Max(health.CurrentHealth, health.MaximumHealth);
        int facingSign = movement != null && movement.FacingDirection < 0 ? -1 : 1;
        Vector2 impactDirection = Vector2.left * facingSign;
        Vector2 impactPoint = headBone != null ? headBone.position : transform.position;
        health.ReceiveDamage(lethalDamage, impactPoint, impactDirection, wallImpactDeathImpulseMultiplier);
    }

    private void HandleLimbLost(EnemyLimbCondition2D condition, EnemyLimbCondition2D.Limb limb)
    {
        RefreshArmModifiers();
        if (limb == EnemyLimbCondition2D.Limb.LeftArm)
        {
            QueueFinalCharge();
        }
    }

    private void QueueFinalCharge()
    {
        if (hasQueuedFinalCharge || (health != null && health.IsDead))
        {
            return;
        }

        hasQueuedFinalCharge = true;
        finalChargePending = true;
    }

    private void RefreshArmModifiers()
    {
        int remainingArms = limbCondition != null ? limbCondition.RemainingArmCount : 2;
        if (remainingArms == 1)
        {
            effectiveDamageMultiplier = oneArmDamageMultiplier;
            effectiveCooldownMultiplier = Mathf.Max(1f, oneArmCooldownMultiplier);
        }
        else if (remainingArms == 0)
        {
            effectiveDamageMultiplier = noArmsDamageMultiplier;
            effectiveCooldownMultiplier = Mathf.Max(1f, noArmsCooldownMultiplier);
        }
        else
        {
            effectiveDamageMultiplier = 1f;
            effectiveCooldownMultiplier = 1f;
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
        if ((health != null && health.IsDead) || (characterStagger != null && characterStagger.IsStaggered))
        {
            CancelAttack();
            return;
        }

        if (attackInProgress)
        {
            if (activeChargeAttack)
            {
                UpdateChargeAttack();
            }

            return;
        }

        if (TryStartPendingFinalCharge())
        {
            return;
        }

        if (isCoolingDown)
        {
            if (Time.time < nextAttackTime)
            {
                return;
            }

            isCoolingDown = false;
            if (animator != null)
            {
                animator.SetBool(CombatIdleParameter, false);
            }

            if (movement != null)
            {
                movement.SetAttackPaused(false);
            }

            UpdateAnimatorLocomotionParameters();
        }

        if (animator == null
            || attackHitbox == null
            || movement == null
            || stateMachine == null
            || playerDetector == null
            || stateMachine.CurrentState != EnemyPatrolState.Chase
            || playerDetector.CurrentTarget == null
            || Time.time < nextAttackTime)
        {
            return;
        }

        Transform target = playerDetector.CurrentTarget.transform;
        int remainingArms = limbCondition != null ? limbCondition.RemainingArmCount : 2;
        bool useChargeAttack = remainingArms == 0 || !HasUsableHeldAxe();
        float currentAttackRange = useChargeAttack ? chargeTriggerRange : attackRange;
        float currentVerticalAttackDistance = useChargeAttack
            ? chargeMaximumVerticalAttackDistance
            : maximumVerticalAttackDistance;
        Vector2 displacement = target.position - transform.position;
        if (Mathf.Abs(displacement.x) > currentAttackRange
            || Mathf.Abs(displacement.y) > currentVerticalAttackDistance)
        {
            return;
        }

        if (useChargeAttack)
        {
            StartChargeAttack(target, false);
        }
        else
        {
            StartAttack(target);
        }
    }

    // Charge windup and run poses are authored in dedicated Animator clips.



    /// <summary>Enables the configured attack trigger collider; called by the axe attack animation at the strike frame.</summary>
    public void EnableAttackHitbox()
    {
        if (attackInProgress
            && !activeChargeAttack
            && attackHitbox != null
            && (health == null || !health.IsDead)
            && (characterStagger == null || !characterStagger.IsStaggered))
        {
            attackHitbox.enabled = true;
            ApplyDamageToCurrentOverlaps();
        }
    }

    /// <summary>Disables the attack trigger collider after the active strike frames.</summary>
    public void DisableAttackHitbox()
    {
        if (attackHitbox != null)
        {
            attackHitbox.enabled = false;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!attackInProgress
            || attackHitbox == null
            || !attackHitbox.enabled
            || other == null
            || other.transform.root == transform.root)
        {
            return;
        }

        if (activeChargeAttack)
        {
            HandleChargeContact(other);
            return;
        }

        ApplyAxeDamageToCollider(other);
    }

    private void ApplyAxeDamageToCollider(Collider2D other)
    {
        if (other == null || other.transform.root == transform.root)
        {
            return;
        }

        MonoBehaviour[] targetComponents = other.GetComponentsInParent<MonoBehaviour>();
        for (int index = 0; index < targetComponents.Length; index++)
        {
            if (!(targetComponents[index] is IDamageable2D damageable) || !hitTargets.Add(damageable))
            {
                continue;
            }

            Vector2 hitPoint = other.ClosestPoint(transform.position);
            Vector2 hitDirection = (Vector2)other.transform.position - (Vector2)transform.position;
            if (hitDirection.sqrMagnitude <= MinimumHitDirectionSqrMagnitude)
            {
                hitDirection = Vector2.right * (movement != null && movement.FacingDirection < 0 ? -1f : 1f);
            }
            else
            {
                hitDirection.Normalize();
            }

            damageable.ReceiveDamage(currentAttackDamage, hitPoint, hitDirection);
            return;
        }
    }

    private void HandleChargeContact(Collider2D other)
    {
        Rigidbody2D targetBody = other.attachedRigidbody;
        Transform targetKey = targetBody != null ? targetBody.transform : other.transform.root;
        if (targetKey == null || !chargeKnockbackTargets.Add(targetKey))
        {
            return;
        }

        Vector2 hitPoint = other.ClosestPoint(transform.position);
        // The charger's pivot is at its feet. Project the shoulder strike onto
        // the near side of the victim before damage can disable the collider.
        Bounds victim = other.bounds;
        float chargeFacingSign = movement != null && movement.FacingDirection < 0 ? -1f : 1f;
        Vector2 shoulderHit = other.ClosestPoint(new Vector2(
            victim.center.x - chargeFacingSign * (victim.extents.x + 0.1f),
            Mathf.Lerp(victim.min.y, victim.max.y, 0.67f)));
        Vector2 hitDirection = (Vector2)other.transform.position - (Vector2)transform.position;
        if (hitDirection.sqrMagnitude <= MinimumHitDirectionSqrMagnitude)
        {
            hitDirection = Vector2.right * (movement != null && movement.FacingDirection < 0 ? -1f : 1f);
        }
        else
        {
            hitDirection.Normalize();
        }

        Player playerTarget = other.GetComponentInParent<Player>();
        if (targetBody != null && chargeKnockback > 0f && playerTarget == null)
        {
            targetBody.AddForce(hitDirection * chargeKnockback, ForceMode2D.Impulse);
        }

        IDamageable2D damageable = playerTarget != null
            ? playerTarget.GetComponent<PlayerHealth>()
            : null;
        if (damageable == null)
        {
            MonoBehaviour[] targetComponents = other.GetComponentsInParent<MonoBehaviour>();
            for (int i = 0; i < targetComponents.Length; i++)
            {
                if (targetComponents[i] is IDamageable2D candidateDamageable)
                {
                    damageable = candidateDamageable;
                    break;
                }
            }
        }

        if (damageable != null && hitTargets.Add(damageable))
        {
            damageable.ReceiveDamage(currentAttackDamage, hitPoint, hitDirection);
        }

        if (playerTarget != null)
        {
            PlayerHealth playerHealth = playerTarget.GetComponent<PlayerHealth>();
            IKnockdownReceiver2D knockdownReceiver = playerTarget.GetComponent<IKnockdownReceiver2D>();
            if ((playerHealth == null || !playerHealth.IsDead) && knockdownReceiver != null)
            {
                // Launch the player along the charge direction so the enemy runs through while they fly ahead.
                knockdownReceiver.TryKnockdown(shoulderHit, Vector2.right * chargeFacingSign, 0f);
            }

            chargeHitPlayer = true;
            chargePostHitElapsed = 0f;
            SetChargePlayerCollisionIgnored(true);
        }
    }

    private void SetChargePlayerCollisionIgnored(bool ignored)
    {
        if (ignored == chargePlayerCollisionIgnored)
        {
            return;
        }

        chargePlayerCollisionIgnored = ignored;
        Transform enemyRoot = movement != null ? movement.transform : transform.root;
        Collider2D[] ownColliders = enemyRoot.GetComponentsInChildren<Collider2D>(true);
        for (int ownIndex = 0; ownIndex < ownColliders.Length; ownIndex++)
        {
            for (int targetIndex = 0; targetIndex < chargeTargetColliders.Length; targetIndex++)
            {
                Collider2D ownCollider = ownColliders[ownIndex];
                Collider2D targetCollider = chargeTargetColliders[targetIndex];
                if (ownCollider != null && targetCollider != null && ownCollider != targetCollider)
                {
                    Physics2D.IgnoreCollision(ownCollider, targetCollider, ignored);
                }
            }
        }
    }

    /// <summary>Ends an axe attack and releases movement; called at the end of the attack animation.</summary>
    public void FinishAttack()
    {
        if (activeChargeAttack)
        {
            return;
        }

        FinishAttackInternal();
    }

    private void FinishAttackInternal()
    {
        DisableAttackHitbox();
        if (movement != null)
        {
            movement.StopAttackLunge();
            movement.SetAttackFacingLocked(false);
        }

        attackInProgress = false;
        activeChargeAttack = false;
        activeFinalCharge = false;
        chargeHitWall = false;
        chargePhase = ChargePhase.None;
        chargePhaseRemaining = 0f;
        if (animator != null)
        {
            animator.speed = originalAnimatorSpeed;
            animator.SetBool(ChargeWindupParameter, false);
            animator.SetBool(ChargeDashParameter, false);
        }

        isCoolingDown = Time.time < nextAttackTime;
        hitTargets.Clear();
        chargeKnockbackTargets.Clear();
        SetChargePlayerCollisionIgnored(false);
        chargeHitPlayer = false;

        if (TryStartPendingFinalCharge())
        {
            return;
        }

        if (animator != null)
        {
            animator.SetBool(CombatIdleParameter, isCoolingDown);
        }

        if (!isCoolingDown)
        {
            if (movement != null)
            {
                movement.SetAttackPaused(false);
            }

            UpdateAnimatorLocomotionParameters();
        }
    }

    private void StartAttack(Transform target)
    {
        movement.FaceTarget(target);
        movement.SetAttackFacingLocked(true);
        movement.SetAttackPaused(true);
        movement.StartAttackLunge(attackLungeDistance, attackLungeDuration);
        hitTargets.Clear();
        chargeKnockbackTargets.Clear();
        attackInProgress = true;
        activeChargeAttack = false;
        activeFinalCharge = false;
        isCoolingDown = false;
        currentAttackDamage = attackDamage * effectiveDamageMultiplier;
        float currentAttackCooldown = attackCooldown * effectiveCooldownMultiplier;
        nextAttackTime = Time.time + currentAttackCooldown;
        animator.SetBool(CombatIdleParameter, false);
        animator.SetBool(WalkingParameter, false);
        animator.ResetTrigger(AttackTriggerParameter);
        animator.SetTrigger(AttackTriggerParameter);
    }

    private void StartChargeAttack(Transform target, bool isFinalCharge)
    {
        if (target == null || animator == null || attackHitbox == null || movement == null)
        {
            return;
        }

        movement.FaceTarget(target);
        movement.SetAttackFacingLocked(true);
        movement.SetAttackPaused(true);
        hitTargets.Clear();
        chargeKnockbackTargets.Clear();
        chargeTargetPlayer = target.GetComponentInParent<Player>();
        chargeTargetColliders = target.root.GetComponentsInChildren<Collider2D>();
        chargeHitWall = false;
        chargeHitPlayer = false;
        chargePostHitElapsed = 0f;
        attackInProgress = true;
        activeChargeAttack = true;
        activeFinalCharge = isFinalCharge;
        isCoolingDown = false;
        chargePhase = ChargePhase.Windup;
        chargePhaseRemaining = Mathf.Max(0f, chargeWindupDuration);
        currentAttackDamage = chargeDamage * effectiveDamageMultiplier;
        nextAttackTime = Time.time + attackCooldown * effectiveCooldownMultiplier;
        animator.SetBool(CombatIdleParameter, false);
        animator.SetBool(WalkingParameter, false);
        animator.SetBool(ChasingParameter, false);
        animator.SetBool(ChargeWindupParameter, true);
        animator.SetBool(ChargeDashParameter, false);
        DisableAttackHitbox();

        if (chargePhaseRemaining <= 0f)
        {
            BeginChargeDash();
        }
    }

    private bool TryStartPendingFinalCharge()
    {
        if (!finalChargePending
            || attackInProgress
            || (health != null && health.IsDead)
            || (characterStagger != null && characterStagger.IsStaggered)
            || animator == null
            || attackHitbox == null
            || movement == null
            || playerDetector == null
            || playerDetector.CurrentTarget == null)
        {
            return false;
        }

        Transform target = playerDetector.CurrentTarget.transform;
        finalChargePending = false;
        StartChargeAttack(target, true);
        return attackInProgress && activeFinalCharge;
    }

    private bool HasUsableHeldAxe()
    {
        if (animator == null || (limbCondition != null && limbCondition.HasLostLeftArm))
        {
            return false;
        }

        Transform heldAxe = animator.transform.Find(HeldAxePath);
        if (heldAxe == null || !heldAxe.gameObject.activeInHierarchy)
        {
            return false;
        }

        Renderer axeRenderer = heldAxe.GetComponentInChildren<Renderer>(true);
        return axeRenderer != null && axeRenderer.enabled && axeRenderer.gameObject.activeInHierarchy;
    }

    private void UpdateChargeAttack()
    {
        if (chargePhase == ChargePhase.Dash)
        {
            if (TryHandleChargePlayerOverlap())
            {
                return;
            }

            CheckForOverlappingChargeTarget();
            if (!attackInProgress || chargePhase != ChargePhase.Dash)
            {
                return;
            }

            if (movement != null && movement.HasWallContactInFront())
            {
                chargeHitWall = true;
                StopChargeAgainstWall();
                return;
            }

            if (chargeHitPlayer)
            {
                chargePostHitElapsed += Time.deltaTime;
                if (chargePostHitElapsed >= chargePostHitMaximumDuration)
                {
                    BeginChargeRecovery();
                }
            }

            return;
        }

        float remainingFrameTime = Time.deltaTime;
        while (attackInProgress && activeChargeAttack)
        {
            if (chargePhaseRemaining > remainingFrameTime)
            {
                chargePhaseRemaining -= remainingFrameTime;
                return;
            }

            remainingFrameTime -= chargePhaseRemaining;
            chargePhaseRemaining = 0f;
            switch (chargePhase)
            {
                case ChargePhase.Windup:
                    BeginChargeDash();
                    break;
                case ChargePhase.Recovery:
                    CompleteChargeAttack();
                    return;
                default:
                    return;
            }
        }
    }

    private bool TryHandleChargePlayerOverlap()
    {
        if (chargeTargetPlayer == null || chargeHitPlayer)
        {
            return false;
        }

        Collider2D playerCollider = chargeTargetPlayer.BodyCollider;
        if (playerCollider == null || !playerCollider.enabled || playerCollider.isTrigger)
        {
            return false;
        }

        // Rig-independent reach box measured from the enemy root, so contact does not rely on the animated hitbox collider.
        Transform enemyRoot = movement != null ? movement.transform : transform.root;
        float facingSign = movement != null && movement.FacingDirection < 0 ? -1f : 1f;
        float forwardEdge = enemyRoot.position.x + facingSign * ChargeContactForwardReach;
        float backEdge = enemyRoot.position.x - facingSign * ChargeContactBackReach;
        float reachMinX = Mathf.Min(forwardEdge, backEdge);
        float reachMaxX = Mathf.Max(forwardEdge, backEdge);
        float reachMinY = enemyRoot.position.y - ChargeContactBottomMargin;
        float reachMaxY = enemyRoot.position.y + ChargeContactHeight;
        Bounds playerBounds = playerCollider.bounds;
        bool overlapsReach = playerBounds.max.x >= reachMinX
            && playerBounds.min.x <= reachMaxX
            && playerBounds.max.y >= reachMinY
            && playerBounds.min.y <= reachMaxY;
        bool overlapsHitbox = attackHitbox != null && attackHitbox.enabled && attackHitbox.bounds.Intersects(playerBounds);
        if (!overlapsReach && !overlapsHitbox)
        {
            return false;
        }

        HandleChargeContact(playerCollider);
        return true;
    }

    private void CheckForOverlappingChargeTarget()
    {
        if (chargeHitPlayer || attackHitbox == null || !attackHitbox.enabled)
        {
            return;
        }

        for (int index = 0; index < chargeTargetColliders.Length; index++)
        {
            Collider2D targetCollider = chargeTargetColliders[index];
            if (targetCollider == null || !targetCollider.enabled || targetCollider.isTrigger)
            {
                continue;
            }

            ColliderDistance2D distance = attackHitbox.Distance(targetCollider);
            if (distance.isOverlapped)
            {
                HandleChargeContact(targetCollider);
                return;
            }
        }
    }

    private void BeginChargeDash()
    {
        if (!activeChargeAttack)
        {
            return;
        }

        if (chargeSpeed <= 0f)
        {
            BeginChargeRecovery();
            return;
        }

        chargePhase = ChargePhase.Dash;
        chargePhaseRemaining = 0f;
        if (animator != null)
        {
            animator.speed = originalAnimatorSpeed * Mathf.Max(1f, chargeAnimatorSpeedMultiplier);
            animator.SetBool(ChargeWindupParameter, false);
            animator.SetBool(ChargeDashParameter, true);
            animator.SetBool(WalkingParameter, false);
            animator.SetBool(ChasingParameter, false);
        }

        movement.StartAttackCharge(chargeSpeed);
        attackHitbox.enabled = true;
        if (movement.HasWallContactInFront())
        {
            chargeHitWall = true;
            StopChargeAgainstWall();
        }
    }

    private void BeginChargeRecovery()
    {
        if (!activeChargeAttack)
        {
            return;
        }

        DisableAttackHitbox();
        if (animator != null)
        {
            animator.speed = originalAnimatorSpeed;
            animator.SetBool(ChargeWindupParameter, false);
            animator.SetBool(ChargeDashParameter, false);
            animator.SetBool(WalkingParameter, false);
            animator.SetBool(ChasingParameter, false);
        }

        if (movement != null)
        {
            movement.StopAttackLunge();
        }

        chargePhase = ChargePhase.Recovery;
        chargePhaseRemaining = Mathf.Max(0f, chargeRecoveryDuration);
        if (chargePhaseRemaining <= 0f)
        {
            CompleteChargeAttack();
        }
    }

    private void CompleteChargeAttack()
    {
        bool hitWall = chargeHitWall;
        bool shouldKillAfterRecovery = activeFinalCharge || hitWall;
        FinishAttackInternal();
        if (shouldKillAfterRecovery && health != null && !health.IsDead)
        {
            float lethalDamage = Mathf.Max(health.CurrentHealth, health.MaximumHealth);
            int facingSign = movement != null && movement.FacingDirection < 0 ? -1 : 1;
            Vector2 hitDirection = hitWall ? Vector2.left * facingSign : Vector2.right * facingSign;
            Vector2 hitPoint = headBone != null ? headBone.position : transform.position;
            float impactPower = hitWall ? wallImpactDeathImpulseMultiplier : 1f;
            health.ReceiveDamage(lethalDamage, hitPoint, hitDirection, impactPower);
        }
    }

    private void HandleDeath()
    {
        CancelAttack();
    }

    private void CancelAttack()
    {
        bool interruptedFinalCharge = activeChargeAttack && activeFinalCharge;
        if (interruptedFinalCharge && (health == null || !health.IsDead))
        {
            finalChargePending = true;
        }

        DisableAttackHitbox();
        attackInProgress = false;
        activeChargeAttack = false;
        activeFinalCharge = false;
        chargeHitWall = false;
        chargePhase = ChargePhase.None;
        chargePhaseRemaining = 0f;
        isCoolingDown = false;
        if (animator != null)
        {
            animator.speed = originalAnimatorSpeed;
            animator.SetBool(ChargeWindupParameter, false);
            animator.SetBool(ChargeDashParameter, false);
        }

        hitTargets.Clear();
        chargeKnockbackTargets.Clear();
        SetChargePlayerCollisionIgnored(false);
        chargeHitPlayer = false;

        if (animator != null)
        {
            animator.SetBool(CombatIdleParameter, false);
        }

        if (movement != null)
        {
            movement.StopAttackLunge();
            movement.SetAttackFacingLocked(false);
            movement.SetAttackPaused(false);
        }

        UpdateAnimatorLocomotionParameters();
    }

    private void UpdateAnimatorLocomotionParameters()
    {
        if (animator == null || stateMachine == null)
        {
            return;
        }

        EnemyAnimatorBridge.ApplyLocomotionState(animator, stateMachine.CurrentState);
    }
}
