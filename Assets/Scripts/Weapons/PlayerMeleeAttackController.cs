using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Routes Q to the equipped melee weapon and unarmed fire to a three-hit punch chain.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]
public sealed class PlayerMeleeAttackController : MonoBehaviour
{
    private const string StandardSlashTrigger = PlayerAnimatorIds.MeleeSlashName;
    private const float ComboWindow = .32f;
    private const float RestartBuffer = .13f;
    private const float ReverseThreshold = .22f;
    // Impact times and heights follow the wrist at full extension in each clip.
    private static readonly (string State, float Impact, float Duration, float Damage,
        float Stagger, float Reach, float Height, float HitHold)[] Punches =
    {
        ("Player_Punch1", .14f, .36f, 4f,  8f, 1.23f, .36f, .052f),
        ("Player_Punch2", .16f, .395f, 5f,  8f, 1.28f, .46f, .068f),
        ("Player_Punch3", .19f, .445f, 8f, 22f, 1.32f, .54f, .078f)
    };
    private int punchIndex;
    private float comboExpires;
    private bool bufferedPunch;
    private MeleeWeaponDefinition equippedMelee;

    public bool IsPunching => isAttackCommitted && !equippedMelee;
    public int PunchNumber => IsPunching ? punchIndex : 0;

    /// <summary>Raised after committing the attack with its selected animation trigger.</summary>
    public event Action<string> AttackAnimationStarted;

    /// <summary>Raised when a committed attack completes or is cancelled.</summary>
    public event Action AttackAnimationEnded;

    /// <summary>Raised once when an attack's damage sweep completes.</summary>
    public event Action<bool> DamageApplied;
    private const float KnifeDrawNormalizedTime = 0.20f;
    private const float KnifeResheathNormalizedTime = 0.90f;
    private const float MinimumAttackRange = 0.05f;
    private const float MinimumAttackCooldown = 0.01f;
    private const float MinimumAttackDuration = 0.1f;
    private const float MinimumImpactNormalizedTime = 0.05f;
    private const float MaximumImpactNormalizedTime = 0.9f;
    private const float MinimumHitboxHeight = 0.3f;
    private const float AttackOriginVerticalOffsetScale = 0.2f;
    private const float DefaultAttackDuration = 0.6f;
    private const float DefaultImpactNormalizedTime = 0.48f;
    private const float AttackHeightScale = 0.6f;

    [Header("Committed attack timing")]
    [SerializeField, Min(MinimumAttackDuration)] private float committedAttackDuration = DefaultAttackDuration;
    [SerializeField, Range(MinimumImpactNormalizedTime, MaximumImpactNormalizedTime)] private float impactNormalizedTime = DefaultImpactNormalizedTime;

    private Player player;
    private PlayerInputReader inputReader;
    private WeaponFireController weaponFireController;
    private PlayerReloadController reloadController;
    private PlayerMeleeWeaponController meleeWeaponController;
    private WeaponHoldController weaponHoldController;
    private HeldWeapon weaponAtAttackStart;

    private readonly HashSet<IDamageable2D> damagedTargets = new HashSet<IDamageable2D>();
    private Vector2 attackDirection;
    private float activeDamage;
    private float activeCriticalChance;
    private float activeCriticalMultiplier = 1f;
    private float activeStaggerImpact;
    private float activeAttackRange;
    private float impactTime;
    private float attackStartTime;
    private float hitHold;
    private bool dealtDamage;
    public Vector2 ContactPoint { get; private set; }

    // Only the punching pose pauses on contact. Continue sampling input throughout.
    private float PoseTime => Time.time < impactTime ? Time.time : Mathf.Max(impactTime, Time.time - hitHold);
    public float PunchPhase => IsPunching
        ? Mathf.InverseLerp(attackStartTime, attackEndTime - hitHold, PoseTime) : 0f;

    // Signed phase: -1 starts the wind-up, zero is the damage sweep, +1 ends recovery.
    public float AttackPhase => Time.time < impactTime
        ? Mathf.InverseLerp(attackStartTime, impactTime, Time.time) - 1f
        : Mathf.InverseLerp(impactTime, attackEndTime - hitHold, PoseTime);
    private float knifeDrawTime;
    private float knifeResheathTime;
    private float attackEndTime;
    private float nextAttackTime;
    private bool isAttackCommitted;
    private bool isCompletingAttack;
    private bool hasAppliedDamage;
    private bool hasDrawnKnife;
    private bool hasResheathedKnife;
    private string activeAnimation = StandardSlashTrigger;

    /// <summary>Returns whether a committed melee slash is currently controlling the player.</summary>
    public bool IsAttackCommitted => isAttackCommitted;

    /// <summary>Returns the world-space facing direction selected for the current stab.</summary>
    public Vector2 AttackDirection => attackDirection;

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void OnDisable()
    {
        CancelMeleeAttack();
    }

    private void Update()
    {
        if (isAttackCommitted)
        {
            if (ShouldCancelAttack())
            {
                CancelMeleeAttack();
                return;
            }

            if (IsPunching)
            {
                // Read raw input before the movement state turns the player or the hit sweep runs.
                if (inputReader.MoveInput.x * attackDirection.x < -ReverseThreshold)
                {
                    // Release movement immediately. A landed hit still pays its contact hold.
                    nextAttackTime = hasAppliedDamage ? impactTime + hitHold : Time.time;
                    CancelMeleeAttack();
                    return;
                }

                // Early clicks chain punches 1 and 2. Only a fresh late press restarts after 3.
                float bufferOpens = punchIndex == Punches.Length
                    ? attackEndTime - RestartBuffer : impactTime - .06f;
                if (Time.time >= bufferOpens &&
                    inputReader.PunchFollowUpPressed(!meleeWeaponController.EquippedWeapon))
                    bufferedPunch = true;
            }
            else if (Time.time >= knifeResheathTime) SheatheMeleeKnife();
            else if (Time.time >= knifeDrawTime) DrawMeleeKnife();

            if (!hasAppliedDamage && Time.time >= impactTime)
            {
                ApplyMeleeDamage();
            }

            if (Time.time >= attackEndTime)
            {
                bool chain = IsPunching && bufferedPunch;
                CompleteAttack();
                if (chain) TryBeginAttackInternal(null);
            }

            return;
        }

        if (!inputReader) return;
        if (inputReader.MeleeAttackPressedThisFrame)
            TryBeginAttack(inputReader.MeleeAttackSourceThisFrame);
        else if (inputReader.FireThrowPressedThisFrame && weaponHoldController && !weaponHoldController.CurrentWeapon)
            TryBeginAttackInternal(null);
    }

    /// <summary>Draws the hand knife at the authored draw frame; ignored after resheathing or outside an active attack.</summary>
    public void DrawMeleeKnife()
    {
        if (!isAttackCommitted || !equippedMelee || hasDrawnKnife || hasResheathedKnife || Time.time >= knifeResheathTime)
        {
            return;
        }

        if (ShouldCancelAttack())
        {
            CancelMeleeAttack();
            return;
        }

        hasDrawnKnife = true;
        meleeWeaponController?.SetAttackVisualActive(true);
    }

    /// <summary>Hides the hand knife at the authored resheath frame and prevents later draw events or fallbacks from showing it again.</summary>
    public void SheatheMeleeKnife()
    {
        if (!isAttackCommitted || !equippedMelee)
        {
            return;
        }

        hasResheathedKnife = true;
        meleeWeaponController?.SetAttackVisualActive(false);
    }

    /// <summary>Cancels the committed stab, restores the gun and weapon animation layer, and hides the hand knife without applying pending damage.</summary>
    public void CancelMeleeAttack()
    {
        bufferedPunch = false;
        punchIndex = 0;
        comboExpires = 0f;
        CompleteAttack();
    }

    /// <summary>Animation event positioned at the stab's impact frame.</summary>
    public void AnimationEvent_ApplyMeleeDamage()
    {
        if (IsPunching) return;
        ApplyMeleeDamage();
    }

    /// <summary>Animation event called after the committed recovery portion of the stab.</summary>
    public void AnimationEvent_MeleeAttackFinished()
    {
        if (IsPunching) return;
        CompleteAttack();
    }

    /// <summary>Begins a facing-direction stab from Q or the existing gamepad melee button.</summary>
    public bool TryBeginAttack(MeleeAttackInputSource inputSource)
    {
        if (inputSource == MeleeAttackInputSource.None) return false;
        ResolveReferences();
        return TryBeginAttackInternal(meleeWeaponController ? meleeWeaponController.EquippedWeapon : null);
    }

    private bool TryBeginAttackInternal(MeleeWeaponDefinition weapon)
    {
        if (!isActiveAndEnabled || isAttackCommitted || isCompletingAttack ||
            player == null || !player.isActiveAndEnabled || player.IsGameplayMovementLocked || inputReader == null || !inputReader.isActiveAndEnabled ||
            meleeWeaponController == null || !meleeWeaponController.isActiveAndEnabled ||
            weaponHoldController != null && !weaponHoldController.isActiveAndEnabled ||
            inputReader.IsMeleeAttackCommitted ||
            (GameManager.Instance != null && GameManager.Instance.IsGameplayInputLocked) ||
            player.IsOnLadder ||
            reloadController != null && reloadController.IsReloading ||
            player.stateMachine != null && player.stateMachine.CurrentState == player.quickStepState ||
            Time.time < nextAttackTime)
        {
            return false;
        }

        equippedMelee = weapon;
        bufferedPunch = false;
        attackDirection = new Vector2(player.facingDir, 0f);
        attackStartTime = Time.time;
        hitHold = 0f;
        dealtDamage = false;
        if (weapon)
        {
            punchIndex = 0;
            activeDamage = weapon.Damage;
            activeStaggerImpact = weapon.StaggerImpact;
            activeCriticalChance = weapon.CriticalChance;
            activeCriticalMultiplier = weapon.CriticalMultiplier;
            activeAttackRange = Mathf.Max(MinimumAttackRange, weapon.AttackRange);
            activeAnimation = string.IsNullOrWhiteSpace(weapon.AttackAnimationTrigger)
                ? StandardSlashTrigger : weapon.AttackAnimationTrigger;
            float duration = Mathf.Max(MinimumAttackDuration, committedAttackDuration);
            attackEndTime = attackStartTime + duration;
            impactTime = attackStartTime + duration * Mathf.Clamp01(impactNormalizedTime);
            knifeDrawTime = attackStartTime + duration * KnifeDrawNormalizedTime;
            knifeResheathTime = attackStartTime + duration * KnifeResheathNormalizedTime;
            nextAttackTime = attackStartTime + Mathf.Max(MinimumAttackCooldown, weapon.AttackCooldown);
        }
        else
        {
            punchIndex = Time.time <= comboExpires && punchIndex < Punches.Length ? punchIndex + 1 : 1;
            var punch = Punches[punchIndex - 1];
            activeDamage = punch.Damage;
            activeStaggerImpact = punch.Stagger;
            activeCriticalChance = 0f;
            activeCriticalMultiplier = 1f;
            activeAttackRange = punch.Reach;
            activeAnimation = punch.State;
            impactTime = attackStartTime + punch.Impact;
            attackEndTime = attackStartTime + punch.Duration;
            comboExpires = attackEndTime + ComboWindow;
            nextAttackTime = attackEndTime;
        }
        hasAppliedDamage = false;
        hasDrawnKnife = false;
        hasResheathedKnife = false;
        weaponAtAttackStart = weaponHoldController != null ? weaponHoldController.CurrentWeapon : null;
        damagedTargets.Clear();
        isAttackCommitted = true;

        try
        {
            inputReader.SetMeleeAttackCommitted(true);
            inputReader.ConsumeJumpBuffer();
            weaponFireController?.NotifyMeleeAttackStarted();
            if (!isAttackCommitted) return false;
            meleeWeaponController.SetAttackVisualActive(false);
            weaponHoldController?.SetMeleeMode(true);
            if (!isAttackCommitted) return false;
            AttackAnimationStarted?.Invoke(activeAnimation);

            return isAttackCommitted;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
            CompleteAttack();
            return false;
        }
    }

    private void ApplyMeleeDamage()
    {
        if (!isAttackCommitted || hasAppliedDamage)
        {
            return;
        }

        if (ShouldCancelAttack())
        {
            CancelMeleeAttack();
            return;
        }

        hasAppliedDamage = true;
        Vector2 attackOrigin = GetAttackOrigin();
        Vector2 boxSize = new Vector2(
            activeAttackRange,
            IsPunching ? .54f : Mathf.Max(MinimumHitboxHeight, activeAttackRange * AttackHeightScale));
        Vector2 boxCenter = attackOrigin + attackDirection * (activeAttackRange * 0.5f);
        float boxAngle = Mathf.Atan2(attackDirection.y, attackDirection.x) * Mathf.Rad2Deg;
        Collider2D[] hitColliders = Physics2D.OverlapBoxAll(boxCenter, boxSize, boxAngle);

        ApplyDamageToColliders(hitColliders, boxCenter);
        if (dealtDamage && IsPunching)
        {
            hitHold = Punches[punchIndex - 1].HitHold;
            attackEndTime += hitHold;
            comboExpires += hitHold;
            nextAttackTime += hitHold;
        }
        DamageApplied?.Invoke(dealtDamage);
    }

    private void ApplyDamageToColliders(Collider2D[] hitColliders, Vector2 boxCenter)
    {
        for (int colliderIndex = 0; colliderIndex < hitColliders.Length; colliderIndex++)
        {
            Collider2D hitCollider = hitColliders[colliderIndex];
            if (hitCollider == null || hitCollider.transform == transform || hitCollider.transform.IsChildOf(transform))
            {
                continue;
            }

            IDamageable2D damageable = FindDamageable(hitCollider);
            if (damageable == null || !damagedTargets.Add(damageable))
            {
                continue;
            }

            Vector2 hitPoint = hitCollider.ClosestPoint(boxCenter + attackDirection * (activeAttackRange * 0.5f));
            HitRegionMarker regionMarker = HitRegionMarker.FindAtHitPoint(hitCollider, damageable, hitPoint);
            CharacterHitRegion hitRegion = regionMarker != null ? regionMarker.Region : CharacterHitRegion.Torso;
            float regionDamageMultiplier = regionMarker != null ? regionMarker.DamageMultiplier : 1f;
            EnemyHealth targetHealth = damageable as EnemyHealth;
            CombatHitData hitData = new CombatHitData(
                activeDamage,
                regionDamageMultiplier,
                activeCriticalChance,
                activeCriticalMultiplier,
                hitRegion,
                hitPoint,
                attackDirection,
                targetHealth != null ? targetHealth.CurrentHealth : 0f,
                targetHealth != null ? targetHealth.MaximumHealth : 0f);
            if (hitData.FinalDamage <= 0f)
            {
                continue;
            }

            if (!dealtDamage) ContactPoint = hitPoint;
            dealtDamage = true;
            NotifyHitRegionDamageReceivers(hitCollider, hitData);
            if (targetHealth != null)
            {
                targetHealth.ReceiveDamage(hitData);
            }
            else
            {
                damageable.ReceiveDamage(hitData.FinalDamage, hitPoint, attackDirection);
            }
            MonoBehaviour[] reactionComponents = hitCollider.GetComponentsInParent<MonoBehaviour>(true);
            for (int componentIndex = 0; componentIndex < reactionComponents.Length; componentIndex++)
            {
                if (reactionComponents[componentIndex] is IHitReactionReceiver2D hitReactionReceiver)
                {
                    hitReactionReceiver.ReceiveHitReaction(activeStaggerImpact, hitPoint, attackDirection, hitRegion);
                }
            }
        }
    }

    private Vector2 GetAttackOrigin()
    {
        if (player != null && player.BodyCollider != null)
        {
            Bounds bounds = player.BodyCollider.bounds;
            float height = IsPunching ? Punches[punchIndex - 1].Height : AttackOriginVerticalOffsetScale;
            return new Vector2(bounds.center.x, bounds.center.y + bounds.extents.y * height);
        }

        return transform.position;
    }

    private static IDamageable2D FindDamageable(Collider2D hitCollider)
    {
        MonoBehaviour[] components = hitCollider.GetComponentsInParent<MonoBehaviour>(true);
        for (int index = 0; index < components.Length; index++)
        {
            if (components[index] is IDamageable2D damageable)
            {
                return damageable;
            }
        }

        return null;
    }

    private static IHitReactionReceiver2D FindHitReactionReceiver(Collider2D hitCollider)
    {
        MonoBehaviour[] components = hitCollider.GetComponentsInParent<MonoBehaviour>(true);
        for (int index = 0; index < components.Length; index++)
        {
            if (components[index] is IHitReactionReceiver2D hitReaction)
            {
                return hitReaction;
            }
        }

        return null;
    }

    private static void NotifyHitRegionDamageReceivers(Collider2D hitCollider, CombatHitData hitData)
    {
        MonoBehaviour[] components = hitCollider.GetComponentsInParent<MonoBehaviour>(true);
        for (int index = 0; index < components.Length; index++)
        {
            if (components[index] is IHitRegionDamageReceiver2D regionDamageReceiver)
            {
                regionDamageReceiver.ReceiveHitRegionDamage(hitData);
            }
        }
    }

    private static CharacterHitRegion FindHitRegion(Collider2D hitCollider)
    {
        HitRegionMarker marker = hitCollider.GetComponentInParent<HitRegionMarker>();
        return marker != null ? marker.Region : CharacterHitRegion.Torso;
    }

    private bool ShouldCancelAttack()
    {
        return player == null || !player.isActiveAndEnabled || player.IsGameplayMovementLocked || player.IsOnLadder ||
            inputReader == null || !inputReader.isActiveAndEnabled || !inputReader.IsMeleeAttackCommitted ||
            meleeWeaponController == null || !meleeWeaponController.isActiveAndEnabled ||
            (equippedMelee && equippedMelee != meleeWeaponController.EquippedWeapon) ||
            weaponHoldController != null && (!weaponHoldController.isActiveAndEnabled ||
                weaponHoldController.CurrentWeapon != weaponAtAttackStart) ||
            reloadController != null && reloadController.IsReloading ||
            player.stateMachine != null && player.stateMachine.CurrentState == player.quickStepState ||
            GameManager.Instance != null && GameManager.Instance.IsGameplayInputLocked;
    }

    private void CompleteAttack()
    {
        if (isCompletingAttack) return;
        bool wasCommitted = isAttackCommitted;
        isAttackCommitted = false;
        isCompletingAttack = true;
        try
        {
            if (wasCommitted)
            {
                AttackAnimationEnded?.Invoke();
            }
        }
        finally
        {
            if (wasCommitted)
            {
                inputReader?.SetMeleeAttackCommitted(false);
                weaponHoldController?.SetMeleeMode(false);
            }

            meleeWeaponController?.SetAttackVisualActive(false);
            weaponAtAttackStart = null;
            equippedMelee = null;
            bufferedPunch = false;
            hasAppliedDamage = false;
            hasDrawnKnife = false;
            hasResheathedKnife = true;
            isCompletingAttack = false;
        }
    }

    private void ResolveReferences()
    {
        if (player == null)
        {
            player = GetComponent<Player>();
        }

        if (inputReader == null)
        {
            inputReader = GetComponent<PlayerInputReader>();
        }

        if (weaponFireController == null)
        {
            weaponFireController = GetComponent<WeaponFireController>();
        }

        if (reloadController == null)
        {
            reloadController = GetComponentInChildren<PlayerReloadController>(true);
        }

        if (meleeWeaponController == null)
        {
            meleeWeaponController = GetComponent<PlayerMeleeWeaponController>();
        }

        if (weaponHoldController == null)
        {
            weaponHoldController = GetComponentInChildren<WeaponHoldController>(true);
        }
    }
}
