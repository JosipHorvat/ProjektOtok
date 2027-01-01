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
    private const float ChargeContactForwardReach = .52f;
    private const float ChargeContactBackReach = .08f;
    private const float ChargeContactBottomMargin = .12f;
    private const float ChargeContactHeight = 1.24f;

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
    [Tooltip("Horizontal bull rush speed in world units per second. The dash ends on impact, at a ledge or after its travel budget.")]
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
    [SerializeField, Min(0f)] private float chargePostHitMaximumDuration = .14f;
    [SerializeField, Min(.1f)] private float maximumChargeDistance = 4.5f;
    private float dashStartX;
    private Collider2D bodyCollider;
    private EnemyPartRig partRig;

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
    internal bool IsAttacking => attackInProgress;
    private AnimatorOverrideController attackController;
    private EnemyProfile profile;
    private int nextSwing;
    private bool throwing;
    private Vector2 throwAim;
    private static readonly int AttackState = Animator.StringToHash("EnemyHuman_Attack");
    private bool throwStarted;
    private enum Strike { Overhead, Sweep, Thrust }
    private Strike strike;
    private bool UsesMinerStrikes => partRig && attackController && profile.attacks.Length == 3;

    private float StrikeRange => !UsesMinerStrikes ? attackRange :
        nextSwing == 2 ? 1.38f : nextSwing == 1 ? 1.18f : 1f;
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
        bodyCollider = movement ? movement.GetComponent<Collider2D>() : null;
        partRig = GetComponentInParent<EnemyPartRig>();
        stateMachine = GetComponentInParent<EnemyPatrolStateMachine>();
        playerDetector = GetComponentInParent<EnemyPlayerDetector>();
        characterStagger = GetComponentInParent<CharacterStagger>();
        health = GetComponentInParent<EnemyHealth>();
        profile = health ? health.Profile : null;
        if (profile)
        {
            attackDamage = profile.attackDamage;
            attackCooldown = profile.cooldown;
            if (animator && profile.attacks != null && profile.attacks.Length > 0)
            {
                attackController = new AnimatorOverrideController(animator.runtimeAnimatorController);
                animator.runtimeAnimatorController = attackController;
            }
        }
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
        if (attackController) Destroy(attackController);
    }

    internal void InterruptStrike()
    {
        if (attackInProgress || isCoolingDown) CancelAttack();
    }

    private void FixedUpdate()
    {
        if (activeChargeAttack && chargePhase == ChargePhase.Dash)
        {
            UpdateChargeDash();
            return;
        }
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
        if (limb == EnemyLimbCondition2D.Limb.LeftArm && attackInProgress && !activeChargeAttack) CancelAttack();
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
            InterruptStrike();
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
        float currentAttackRange = useChargeAttack ? chargeTriggerRange : StrikeRange;
        float currentVerticalAttackDistance = useChargeAttack
            ? chargeMaximumVerticalAttackDistance
            : maximumVerticalAttackDistance;
        Vector2 displacement = target.position - movement.transform.position;
        if (!useChargeAttack && UsesMinerStrikes && profile.throwClip && partRig.droppedPickaxe
            && health.CurrentHealth <= health.MaximumHealth * profile.throwHealthFraction
            && Mathf.Abs(displacement.x) >= profile.minimumThrowRange
            && Mathf.Abs(displacement.x) <= profile.maximumThrowRange
            && Mathf.Abs(displacement.y) <= 1.2f && stateMachine.CanAttack(playerDetector.CurrentTarget))
        {
            var body = playerDetector.CurrentTarget.BodyCollider;
            if (body && body.enabled)
            {
                Vector2 shoulder = bodyCollider.bounds.center + Vector3.up * .32f;
                Vector2 aim = body.bounds.center;
                if (gameObject.scene.GetPhysicsScene2D().Raycast(shoulder, aim - shoulder,
                    Vector2.Distance(aim, shoulder), LayerMask.GetMask("Wall", "Ground"))) return;
                throwAim = aim;
                throwStarted = false;
                throwing = true;
                StartAttack(target);
                return;
            }
        }
        if (Mathf.Abs(displacement.x) > currentAttackRange
            || Mathf.Abs(displacement.y) > currentVerticalAttackDistance)
        {
            return;
        }

        if (!stateMachine.CanAttack(playerDetector.CurrentTarget)) return;
        if (useChargeAttack)
        {
            if (finalChargePending || movement.HasUnsafeStepAhead()) return;
            StartChargeAttack(target);
        }
        else
        {
            StartAttack(target);
        }
    }

    // Sample after Animator has posed the wrist. The projectile starts at
    // the rendered tool, even if a frame skips over the release instant.
    private void LateUpdate()
    {
        if (!attackInProgress || activeChargeAttack || !animator || !partRig) return;
        var state = animator.GetCurrentAnimatorStateInfo(0);
        float start = throwing ? .52f : strike == Strike.Overhead ? .48f : strike == Strike.Sweep ? .34f : .29f;
        float end = throwing ? .67f : strike == Strike.Overhead ? .77f : strike == Strike.Sweep ? .64f : .53f;
        partRig.Swing(state.shortNameHash == AttackState && state.normalizedTime >= start && state.normalizedTime < end);
        if (!throwing) return;
        if (state.shortNameHash != AttackState)
        {
            if (throwStarted) FinishAttackInternal();
            return;
        }

        throwStarted = true;
        if (state.normalizedTime >= .67f && HasUsableHeldAxe() && !health.IsDead)
            partRig.ThrowTool(throwAim, profile.throwDamage * effectiveDamageMultiplier);
        if (state.normalizedTime >= .96f) FinishAttackInternal();
    }

    /// <summary>Enables the configured attack trigger collider; called by the axe attack animation at the strike frame.</summary>
    public void EnableAttackHitbox()
    {
        if (attackInProgress
            && !activeChargeAttack
            && attackHitbox != null
            && (health == null || !health.IsDead)
            && (characterStagger == null || !characterStagger.IsStaggered))
        {
            if (throwing) return;
            if (UsesMinerStrikes)
            {
                if (!HasUsableHeldAxe()) return;
                float reach = strike == Strike.Thrust ? 1.38f : strike == Strike.Sweep ? 1.18f : 1f;
                float height = strike == Strike.Overhead ? 1.36f : strike == Strike.Sweep ? .52f : .32f;
                float centre = strike == Strike.Thrust ? 1.12f : strike == Strike.Sweep ? .85f : .72f;
                Vector3 origin = attackHitbox.transform.InverseTransformPoint(bodyCollider.bounds.center);
                attackHitbox.offset = new Vector2(origin.x + reach * .5f,
                    origin.y - bodyCollider.bounds.extents.y / Mathf.Abs(transform.lossyScale.y) + centre);
                attackHitbox.size = new Vector2(reach, height);
            }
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

            var victim = damageable as PlayerHealth;
            float before = victim ? victim.CurrentHealth : 0f;
            damageable.ReceiveDamage(currentAttackDamage, hitPoint, hitDirection);
            if (partRig && victim && victim.CurrentHealth < before)
                MinerParticles.PlayerImpact(this, hitPoint, hitDirection);
            return;
        }
    }

    private void HandleChargeContact(Collider2D other)
    {
        Rigidbody2D targetBody = other.attachedRigidbody;
        Transform targetKey = targetBody != null ? targetBody.transform : other.transform.root;
        if (partRig && other.GetComponentInParent<PlayerHealth>() is PlayerHealth defender &&
            (defender.IsDead || defender.IsInvulnerable)) return;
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
            var chargedPlayer = damageable as PlayerHealth;
            float before = chargedPlayer ? chargedPlayer.CurrentHealth : 0f;
            damageable.ReceiveDamage(currentAttackDamage, hitPoint, hitDirection);
            if (partRig && chargedPlayer && chargedPlayer.CurrentHealth < before)
                MinerParticles.PlayerImpact(this, shoulderHit, hitDirection);
        }

        if (playerTarget != null)
        {
            PlayerHealth playerHealth = playerTarget.GetComponent<PlayerHealth>();
            IKnockdownReceiver2D knockdownReceiver = playerTarget.GetComponent<IKnockdownReceiver2D>();
            if ((playerHealth == null || !playerHealth.IsDead) && knockdownReceiver != null)
            {
                knockdownReceiver.TryKnockdown(shoulderHit, Vector2.right * chargeFacingSign, 0f);
            }

            if (partRig && movement)
            {
                if (activeFinalCharge) CompleteChargeAttack();
                else
                {
                    FinishAttackInternal();
                    movement.TryKnockdown(shoulderHit, Vector2.left * chargeFacingSign, 3.8f);
                }
                return;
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
        throwing = false;
        if (partRig) partRig.Swing(false);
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
        if (attackController)
        {
            int index = throwing ? 0 : nextSwing;
            strike = (Strike)index;
            var swing = throwing ? profile.throwClip : profile.attacks[index];
            if (!throwing) nextSwing = (index + 1) % profile.attacks.Length;
            if (swing) attackController["EnemyHuman_Attack"] = swing;
        }
        movement.FaceTarget(target);
        movement.SetAttackFacingLocked(true);
        movement.SetAttackPaused(true);
        if (!throwing)
        {
            float step = !UsesMinerStrikes ? attackLungeDistance :
                strike == Strike.Thrust ? .27f : strike == Strike.Sweep ? .11f : .05f;
            if (!movement.HasObstacleAhead()) movement.StartAttackLunge(step, attackLungeDuration);
        }
        hitTargets.Clear();
        chargeKnockbackTargets.Clear();
        attackInProgress = true;
        activeChargeAttack = false;
        activeFinalCharge = false;
        isCoolingDown = false;
        currentAttackDamage = attackDamage * effectiveDamageMultiplier;
        float currentAttackCooldown = attackCooldown * effectiveCooldownMultiplier;
        if (UsesMinerStrikes)
        {
            currentAttackDamage *= strike == Strike.Overhead ? 1.2f : strike == Strike.Thrust ? .72f : 1f;
            currentAttackCooldown *= throwing ? 1.35f : strike == Strike.Overhead ? 1.18f :
                strike == Strike.Thrust ? .82f : 1f;
        }
        nextAttackTime = Time.time + currentAttackCooldown;
        animator.SetBool(CombatIdleParameter, false);
        animator.SetBool(WalkingParameter, false);
        animator.ResetTrigger(AttackTriggerParameter);
        animator.SetTrigger(AttackTriggerParameter);
    }

    private void StartChargeAttack(Transform target)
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
        activeFinalCharge = finalChargePending;
        finalChargePending = false;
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
            || playerDetector.CurrentTarget == null
            || (stateMachine && !stateMachine.CanAttack(playerDetector.CurrentTarget)))
        {
            return false;
        }

        Transform target = playerDetector.CurrentTarget.transform;
        Vector2 gap = target.position - movement.transform.position;
        if (Mathf.Abs(gap.x) > chargeTriggerRange || Mathf.Abs(gap.y) > chargeMaximumVerticalAttackDistance ||
            movement.IsKnockedDown || movement.HasUnsafeStepAhead()) return false;
        StartChargeAttack(target);
        return attackInProgress && activeFinalCharge;
    }

    private bool HasUsableHeldAxe()
    {
        if (animator == null || (limbCondition != null && limbCondition.HasLostLeftArm))
        {
            return false;
        }

        if (partRig && partRig.pickaxe)
            return partRig.pickaxe.enabled && partRig.pickaxe.gameObject.activeInHierarchy;
        Transform heldAxe = animator.transform.Find(HeldAxePath);
        if (heldAxe == null || !heldAxe.gameObject.activeInHierarchy)
        {
            return false;
        }

        Renderer axeRenderer = heldAxe.GetComponentInChildren<Renderer>(true);
        return axeRenderer != null && axeRenderer.enabled && axeRenderer.gameObject.activeInHierarchy;
    }

    private void UpdateChargeDash()
    {
        if (!TryHandleChargePlayerOverlap()) CheckForOverlappingChargeTarget();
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

        chargePhaseRemaining -= Time.fixedDeltaTime;
        if (chargePhaseRemaining <= 0f || Mathf.Abs(movement.transform.position.x - dashStartX) >= maximumChargeDistance
            || movement.HasUnsafeStepAhead())
        {
            BeginChargeRecovery();
            return;
        }
        if (chargeHitPlayer)
        {
            chargePostHitElapsed += Time.fixedDeltaTime;
            if (chargePostHitElapsed >= chargePostHitMaximumDuration)
            {
                BeginChargeRecovery();
            }
        }
    }

    private void UpdateChargeAttack()
    {
        if (chargePhase == ChargePhase.Dash) return;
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
                    return;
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

        // Measure shoulder contact from the body, independent of the animated pickaxe.
        Transform enemyRoot = movement != null ? movement.transform : transform.root;
        float facingSign = movement != null && movement.FacingDirection < 0 ? -1f : 1f;
        Bounds bodyBounds = bodyCollider ? bodyCollider.bounds : new Bounds(enemyRoot.position, Vector3.zero);
        float forwardEdge = bodyBounds.center.x + facingSign * ChargeContactForwardReach;
        float backEdge = bodyBounds.center.x - facingSign * ChargeContactBackReach;
        float reachMinX = Mathf.Min(forwardEdge, backEdge);
        float reachMaxX = Mathf.Max(forwardEdge, backEdge);
        float reachMinY = bodyBounds.min.y + ChargeContactBottomMargin;
        float reachMaxY = bodyBounds.min.y + ChargeContactHeight;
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
        dashStartX = movement.transform.position.x;
        chargePhaseRemaining = maximumChargeDistance / chargeSpeed + .12f;
        if (animator != null)
        {
            animator.speed = originalAnimatorSpeed * Mathf.Max(1f, chargeAnimatorSpeedMultiplier);
            animator.SetBool(ChargeWindupParameter, false);
            animator.SetBool(ChargeDashParameter, true);
            animator.SetBool(WalkingParameter, false);
            animator.SetBool(ChasingParameter, false);
        }

        movement.StartAttackCharge(chargeSpeed);
        // The pickaxe trigger extends beyond the shoulder. Use the body
        // overlap for Miner so a dodge can clear the attack.
        attackHitbox.enabled = !partRig;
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
        throwing = false;
        if (partRig) partRig.Swing(false);
        if (animator && attackInProgress) animator.ResetTrigger(AttackTriggerParameter);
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
