using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Owns the player Animator's parameters, layers and explicitly played states.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(200)]
public sealed class PlayerAnimationController : MonoBehaviour
{
    private const float HurtAnimationDuration = .5f;
    private const float HurtLayerFadeDuration = .27f;
    private static readonly int FrontHurt = Animator.StringToHash("HitReaction.Player_Hurt");
    private static readonly int RearHurt = Animator.StringToHash("HitReaction.Player_HurtRear");
    private const float DefaultRestBreathWeight = 0.6f;
    private const float DefaultExertedBreathWeight = 1f;
    private const float DefaultRestBreathSpeed = 1f;
    private const float DefaultExertedBreathSpeed = 1.8f;
    private const float DefaultExertionRiseSeconds = 2.5f;
    private const float DefaultExertionRecoverySeconds = 4f;
    private const float DefaultLandImpactLightSpeed = 3f;
    private const float DefaultLandImpactHeavySpeed = 16f;
    private const float DefaultLandImpactMaximumWeight = 0.6f;
    private const float DefaultShotKickWeight = 0.5f;
    private const float DefaultMeleeImpactHitWeight = 0.8f;
    private const float DefaultMeleeImpactMissWeight = 0.35f;
    private const float ExertionMovementThreshold = 0.5f;

    [Header("Breathing")]
    [Tooltip("Breathing layer weight at rest.")]
    [SerializeField, Range(0f, 1f)] private float restBreathWeight = DefaultRestBreathWeight;
    [Tooltip("Breathing layer weight at full exertion.")]
    [SerializeField, Range(0f, 1f)] private float exertedBreathWeight = DefaultExertedBreathWeight;
    [Tooltip("Breathing playback speed at rest.")]
    [SerializeField, Min(0f)] private float restBreathSpeed = DefaultRestBreathSpeed;
    [Tooltip("Breathing playback speed at full exertion.")]
    [SerializeField, Min(0f)] private float exertedBreathSpeed = DefaultExertedBreathSpeed;
    [Tooltip("Seconds of movement needed to reach full exertion.")]
    [SerializeField, Min(0f)] private float exertionRiseSeconds = DefaultExertionRiseSeconds;
    [Tooltip("Seconds needed to recover from full exertion.")]
    [SerializeField, Min(0f)] private float exertionRecoverySeconds = DefaultExertionRecoverySeconds;

    [Header("Impulses")]
    [Tooltip("Landing speed below which no additive impact is played.")]
    [SerializeField, Min(0f)] private float landImpactLightSpeed = DefaultLandImpactLightSpeed;
    [Tooltip("Landing speed at which the impact reaches maximum weight.")]
    [SerializeField, Min(0f)] private float landImpactHeavySpeed = DefaultLandImpactHeavySpeed;
    [Tooltip("Maximum landing impulse layer weight.")]
    [SerializeField, Range(0f, 1f)] private float landImpactMaximumWeight = DefaultLandImpactMaximumWeight;
    [Tooltip("Shot impulse layer weight.")]
    [SerializeField, Range(0f, 1f)] private float shotKickWeight = DefaultShotKickWeight;
    [Tooltip("Melee impact layer weight on a hit.")]
    [SerializeField, Range(0f, 1f)] private float meleeImpactHitWeight = DefaultMeleeImpactHitWeight;
    [Tooltip("Melee impact layer weight on a miss.")]
    [SerializeField, Range(0f, 1f)] private float meleeImpactMissWeight = DefaultMeleeImpactMissWeight;

    private Animator animator;
    private Player player;
    private WeaponHoldController weaponHoldController;
    private WeaponFireController weaponFireController;
    private PlayerReloadController reloadController;
    private PlayerMeleeAttackController meleeController;
    private PlayerHitStagger hitStagger;
    private PlayerRagdoll2D ragdoll;
    private readonly Dictionary<int, AnimatorControllerParameterType> parameters = new Dictionary<int, AnimatorControllerParameterType>();
    private readonly Dictionary<int, bool> desiredBools = new Dictionary<int, bool>();
    private readonly Dictionary<int, float> desiredFloats = new Dictionary<int, float>();
    private readonly HashSet<string> warnings = new HashSet<string>();
    private int ladderLayer = -1;
    private int weaponActionsLayer = -1;
    private int hurtLayer = -1;
    private int breathingLayer = -1;
    private int impulseLayer = -1;
    private float hurtTimeRemaining;
    private float impulseWeight;
    private float exertion01;
    private float locomotionSpeed;
    private int automaticFireHash;
    private int reloadSpeedHash;
    private int reloadTriggerHash;
    private int reloadCancelHash;
    private int meleeTriggerHash;
    private int activeActionHash;
    private PlayerAnimationAction activeAction;
    private bool observedAction;
    private bool meleeSuppressed;
    private bool isInitialized;
    private bool isSubscribed;

    /// <summary>Raised when an authored get-up completes or fails.</summary>
    public event Action<PlayerAnimationAction, bool> FullBodyActionFinished;
    /// <summary>Whether a tracked get-up action is running.</summary>
    public bool IsFullBodyActionActive { get; private set; }

    private bool CanWrite => isInitialized && animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null;

    private void Awake()
    {
        CacheSources();
    }

    private void Start() => InitializeRuntime();

    private void CacheSources()
    {
        animator = GetComponent<Animator>();
        player = GetComponentInParent<Player>();
        if (player == null) return;

        weaponHoldController = player.GetComponentInChildren<WeaponHoldController>(true);
        weaponFireController = player.GetComponentInChildren<WeaponFireController>(true);
        reloadController = player.GetComponentInChildren<PlayerReloadController>(true);
        meleeController = player.GetComponentInChildren<PlayerMeleeAttackController>(true);
        hitStagger = player.GetComponentInChildren<PlayerHitStagger>(true);
        ragdoll = player.GetComponentInChildren<PlayerRagdoll2D>(true);
    }

    private bool InitializeRuntime()
    {
        CacheSources();
        if (animator == null || player == null || player.stateMachine == null)
        {
            return false;
        }

        parameters.Clear();
        if (animator.runtimeAnimatorController != null)
        {
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                parameters[parameter.nameHash] = parameter.type;
            }

            ladderLayer = FindLayer(PlayerAnimatorIds.LadderLayer);
            weaponActionsLayer = FindLayer(PlayerAnimatorIds.WeaponActionsLayer);
            hurtLayer = FindLayer(PlayerAnimatorIds.HitReactionLayer);
            breathingLayer = FindLayer(PlayerAnimatorIds.AdditiveBreathingLayer);
            impulseLayer = FindLayer(PlayerAnimatorIds.AdditiveImpulseLayer);
        }
        else WarnOnce("controller", "Animator has no runtime controller.");

        isInitialized = true;
        Subscribe();
        SynchronizeSources();
        return true;
    }

    private void OnEnable()
    {
        if (!isInitialized) return;
        Subscribe();
        SynchronizeSources();
    }

    private void OnDisable()
    {
        OnHurtCancelled();
        Unsubscribe();
        if (IsFullBodyActionActive) FinishAction(false);
    }

    private void Subscribe()
    {
        if (isSubscribed) return;
        isSubscribed = true;
        if (player != null)
        {
            if (player.stateMachine != null) player.stateMachine.StateChanged += OnStateChanged;
            player.QuickStepAnimationRequested += OnQuickStep;
            player.LadderVisualModeChanged += OnLadderMode;
            player.Landed += OnLanded;
        }
        else WarnOnce("player", "Player source is missing.");
        if (weaponHoldController != null)
        {
            weaponHoldController.AimAnimationChanged += OnAimChanged;
            weaponHoldController.RangedWeaponEquippedChanged += OnRangedChanged;
        }
        else WarnOnce("hold", "Weapon hold source is missing.");
        if (weaponFireController != null)
        {
            weaponFireController.ShotFired += OnShotFired;
            weaponFireController.AutomaticFireChanged += OnAutomaticFireChanged;
            weaponFireController.PendingFireCleared += OnPendingFireCleared;
        }
        else WarnOnce("fire", "Weapon fire source is missing.");
        if (reloadController != null)
        {
            reloadController.ReloadAnimationStarted += OnReloadStarted;
            reloadController.ReloadAnimationEnded += OnReloadEnded;
        }
        else WarnOnce("reload", "Reload source is missing.");
        if (meleeController != null)
        {
            meleeController.AttackAnimationStarted += OnAttackStarted;
            meleeController.AttackAnimationEnded += OnAttackEnded;
            meleeController.DamageApplied += OnDamageApplied;
        }
        else WarnOnce("melee", "Melee source is missing.");
        if (hitStagger != null)
        {
            hitStagger.HurtReactionStarted += OnHurtStarted;
            hitStagger.HurtReactionCancelled += OnHurtCancelled;
        }
        else WarnOnce("hurt", "Hit stagger source is missing.");
        if (ragdoll != null)
        {
            ragdoll.GetUpAnimationRequested += OnGetUpRequested;
            ragdoll.RecoveryPoseRequested += OnRecoveryRequested;
        }
        else WarnOnce("ragdoll", "Ragdoll source is missing.");
    }

    private void Unsubscribe()
    {
        if (!isSubscribed) return;
        isSubscribed = false;
        if (player != null)
        {
            if (player.stateMachine != null) player.stateMachine.StateChanged -= OnStateChanged;
            player.QuickStepAnimationRequested -= OnQuickStep;
            player.LadderVisualModeChanged -= OnLadderMode;
            player.Landed -= OnLanded;
        }
        if (weaponHoldController != null)
        {
            weaponHoldController.AimAnimationChanged -= OnAimChanged;
            weaponHoldController.RangedWeaponEquippedChanged -= OnRangedChanged;
        }
        if (weaponFireController != null)
        {
            weaponFireController.ShotFired -= OnShotFired;
            weaponFireController.AutomaticFireChanged -= OnAutomaticFireChanged;
            weaponFireController.PendingFireCleared -= OnPendingFireCleared;
        }
        if (reloadController != null)
        {
            reloadController.ReloadAnimationStarted -= OnReloadStarted;
            reloadController.ReloadAnimationEnded -= OnReloadEnded;
        }
        if (meleeController != null)
        {
            meleeController.AttackAnimationStarted -= OnAttackStarted;
            meleeController.AttackAnimationEnded -= OnAttackEnded;
            meleeController.DamageApplied -= OnDamageApplied;
        }
        if (hitStagger != null)
        {
            hitStagger.HurtReactionStarted -= OnHurtStarted;
            hitStagger.HurtReactionCancelled -= OnHurtCancelled;
        }
        if (ragdoll != null)
        {
            ragdoll.GetUpAnimationRequested -= OnGetUpRequested;
            ragdoll.RecoveryPoseRequested -= OnRecoveryRequested;
        }
    }

    private void SynchronizeSources()
    {
        if (player != null)
        {
            OnStateChanged(null, player.stateMachine != null ? player.stateMachine.CurrentState : null);
            OnLadderMode(player.IsOnLadder, player.facingDir > 0);
        }
        OnAimChanged(weaponHoldController != null && weaponHoldController.IsAiming);
        OnRangedChanged(weaponHoldController != null && weaponHoldController.CurrentWeapon != null);
        if (meleeController == null || !meleeController.IsAttackCommitted) OnAttackEnded();
        if (reloadController == null || !reloadController.IsReloading) OnReloadEnded();
        OnAutomaticFireChanged(null, false);
    }

    private void Update()
    {
        if (!isInitialized && !InitializeRuntime())
        {
            return;
        }

        if (!CanWrite)
        {
            if (IsFullBodyActionActive) FinishAction(false);
            return;
        }
        bool armed = weaponHoldController && weaponHoldController.CurrentWeapon;
        if (armed != GetDesiredBool(PlayerAnimatorIds.HasRangedWeapon)) OnRangedChanged(armed);
        if (player != null && player.isActiveAndEnabled && !player.IsGameplayMovementLocked && !IsFullBodyActionActive)
        {
            if (meleeController && meleeController.IsPunching) SetFloat(PunchPhase, meleeController.PunchPhase);
            SetFloat(PlayerAnimatorIds.VerticalVelocity, player.GetAnimationVerticalVelocity());
            SetFloat(PlayerAnimatorIds.RunSpeed, player.AnimationRunSpeedMultiplier);
            // The walk and run clips share a contact phase. Reverse the cycle for
            // aim strafing and compensate for the shorter distance travelled in focus.
            float direction = player.rb.linearVelocity.x * player.facingDir < -0.05f ? -1f : 1f;
            float speed = player.AnimationNormalizedLocomotionSpeed;
            // Two contacts per 0.6 s cycle. The run blend child already plays at 1.35x.
            float walkCadence = player.InputReader.FocusAimHeld ? 0.54f : 0.765f;
            float cadence = Mathf.Lerp(walkCadence, 0.74f, Mathf.InverseLerp(0.5f, 1f, speed));
            SetFloat(PlayerAnimatorIds.WalkPlaybackSpeed, direction * cadence);
            SetFloat(PlayerAnimatorIds.Climb, player.LadderClimbAnimationInput);
            if (player.IsOnLadder)
                SetFloat(PlayerAnimatorIds.ClimbPhase, player.LadderCyclePhase);
            locomotionSpeed = speed;
        }
        else if (player != null && !IsFullBodyActionActive)
        {
            // Stun and death stop movement updates, so do not leave the Animator on its last gait.
            locomotionSpeed = 0f;
        }
        foreach (KeyValuePair<int, bool> entry in desiredBools) WriteBool(entry.Key, entry.Value);
        foreach (KeyValuePair<int, float> entry in desiredFloats) WriteFloat(entry.Key, entry.Value);
        if (HasParameter(PlayerAnimatorIds.LocomotionSpeed, AnimatorControllerParameterType.Float))
            animator.SetFloat(PlayerAnimatorIds.LocomotionSpeed, locomotionSpeed,
                player != null ? player.LocomotionAnimationDampTime : 0f, Time.deltaTime);
        if (hurtTimeRemaining > 0f)
        {
            hurtTimeRemaining = Mathf.Max(0f, hurtTimeRemaining - Time.deltaTime);
            SetLayer(hurtLayer, Mathf.SmoothStep(0f, hitStagger.ReactionWeight, hurtTimeRemaining / HurtLayerFadeDuration));
        }
        UpdateBreathing();
        SetLayer(ladderLayer, GetDesiredBool(PlayerAnimatorIds.OnLadder) ? 1f : 0f);
        UpdateWeaponLayer();
        SetLayer(impulseLayer, impulseWeight);
        CheckActionCompletion();
    }

    private void LateUpdate()
    {
        if (CanWrite && meleeSuppressed) SetLayer(weaponActionsLayer, 0f);
    }

    private void UpdateBreathing()
    {
        bool exerting = locomotionSpeed > ExertionMovementThreshold;
        float duration = exerting ? exertionRiseSeconds : exertionRecoverySeconds;
        exertion01 = Mathf.MoveTowards(exertion01, exerting ? 1f : 0f,
            duration > 0f ? Time.deltaTime / duration : 1f);
        SetFloat(PlayerAnimatorIds.BreathSpeed, Mathf.Lerp(restBreathSpeed, exertedBreathSpeed, exertion01));
        float weight = GetDesiredBool(PlayerAnimatorIds.OnLadder) || IsFullBodyActionActive
            ? 0f : Mathf.Lerp(restBreathWeight, exertedBreathWeight, exertion01);
        SetLayer(breathingLayer, weight);
    }

    private void OnStateChanged(PlayerState previous, PlayerState current)
    {
        SetBool(PlayerAnimatorIds.Jump, player != null && (current == player.jumpState || current == player.airState));
    }
    private void OnQuickStep(PlayerDefensiveAction action)
    {
        int trigger = action == PlayerDefensiveAction.ForwardTumble
            ? PlayerAnimatorIds.Dash
            : PlayerAnimatorIds.QuickStep;
        ResetTrigger(trigger);
        SetTrigger(trigger);
    }
    private void OnLadderMode(bool climbing, bool facingRight)
    {
        SetBool(PlayerAnimatorIds.OnLadder, climbing);
        SetBool(PlayerAnimatorIds.LadderFacingRight, facingRight);
        SetFloat(PlayerAnimatorIds.Climb, 0f);
        SetLayer(ladderLayer, climbing ? 1f : 0f);
        UpdateWeaponLayer();
    }
    private void OnLanded(float speed) => PlayImpulse(PlayerAnimationImpulse.LandImpact, Mathf.InverseLerp(landImpactLightSpeed, landImpactHeavySpeed, speed));
    private void OnAimChanged(bool value) => SetBool(PlayerAnimatorIds.Aim, value);
    private static readonly int WeaponIdle = Animator.StringToHash("WeaponActions.Player_WeaponIdle");

    private void UpdateWeaponLayer()
    {
        // The masked override can retain the last grip even when its idle state has no clip.
        bool active = GetDesiredBool(PlayerAnimatorIds.HasRangedWeapon) && !meleeSuppressed &&
            !GetDesiredBool(PlayerAnimatorIds.OnLadder);
        SetLayer(weaponActionsLayer, active ? 1f : 0f);
    }

    private void OnRangedChanged(bool value)
    {
        bool removed = !value && GetDesiredBool(PlayerAnimatorIds.HasRangedWeapon);
        SetBool(PlayerAnimatorIds.HasRangedWeapon, value);
        UpdateWeaponLayer();
        if (!removed) return;

        SetBool(PlayerAnimatorIds.Aim, false);
        OnAutomaticFireChanged(null, false);
        ResetTrigger(PlayerAnimatorIds.Fire);
        if (CanWrite && animator.isInitialized && weaponActionsLayer >= 0 &&
            animator.HasState(weaponActionsLayer, WeaponIdle))
            animator.Play(WeaponIdle, weaponActionsLayer, 0f);
    }

    private void OnShotFired(WeaponDefinition definition)
    {
        if (definition != null && definition.Mode == WeaponDefinition.FireMode.SemiAutomatic)
            SetTrigger(HashName(definition.SemiAutomaticFireTrigger));
        PlayImpulse(PlayerAnimationImpulse.ShotKick, 1f);
    }
    private void OnPendingFireCleared(WeaponDefinition definition)
    {
        if (definition != null) ResetTrigger(HashName(definition.SemiAutomaticFireTrigger));
    }
    private void OnAutomaticFireChanged(WeaponDefinition definition, bool active)
    {
        int nextHash = definition != null ? HashName(definition.AutomaticFireBool) : 0;
        if (automaticFireHash != 0 && (automaticFireHash != nextHash || !active)) SetBool(automaticFireHash, false);
        automaticFireHash = nextHash;
        if (nextHash != 0) SetBool(nextHash, active);
    }
    private void OnReloadStarted(WeaponDefinition definition, WeaponDefinition.ReloadStyle style, float speed)
    {
        if (definition == null) return;
        reloadSpeedHash = HashName(definition.ReloadSpeedParameter);
        reloadCancelHash = HashName(definition.ReloadCancelTrigger);
        reloadTriggerHash = HashName(style == WeaponDefinition.ReloadStyle.MagazineSwap ? definition.MagazineReloadTrigger : definition.RoundByRoundReloadTrigger);
        if (reloadSpeedHash != 0) SetFloat(reloadSpeedHash, speed);
        ResetTrigger(reloadCancelHash);
        ResetTrigger(reloadTriggerHash);
        SetTrigger(reloadTriggerHash);
    }
    private void OnReloadEnded()
    {
        ResetTrigger(reloadTriggerHash);
        if (reloadCancelHash != 0) { ResetTrigger(reloadCancelHash); SetTrigger(reloadCancelHash); }
        if (reloadSpeedHash != 0) SetFloat(reloadSpeedHash, 1f);
        reloadTriggerHash = reloadCancelHash = reloadSpeedHash = 0;
    }
    private bool playingPunch;
    private static readonly int PunchPhase = Animator.StringToHash("PunchPhase");
    private void OnAttackStarted(string triggerName)
    {
        meleeSuppressed = true;
        SetLayer(weaponActionsLayer, 0f);
        playingPunch = meleeController && meleeController.IsPunching;
        if (playingPunch)
        {
            meleeTriggerHash = 0;
            SetFloat(PunchPhase, 0f);
            SetBool(PlayerAnimatorIds.MeleeAttackActive, true);
            int state = HashName("Base Layer." + triggerName);
            if (CanWrite && animator.HasState(0, state))
                animator.CrossFadeInFixedTime(state, .045f, 0, 0f);
            return;
        }
        meleeTriggerHash = HashName(triggerName);
        ResetTrigger(meleeTriggerHash);
        SetBool(PlayerAnimatorIds.MeleeAttackActive, true);
        SetTrigger(meleeTriggerHash);
    }
    private void OnAttackEnded()
    {
        if (playingPunch)
        {
            // Exit from guard so a direction change never mirrors an extended fist.
            SetFloat(PunchPhase, 1f);
            playingPunch = false;
        }
        ResetTrigger(meleeTriggerHash);
        meleeTriggerHash = 0;
        SetBool(PlayerAnimatorIds.MeleeAttackActive, false);
        meleeSuppressed = false;
        UpdateWeaponLayer();
    }
    private void OnDamageApplied(bool hit)
    {
        // Fists already have a contact hold and recoil. The slash impulse bends the spine again.
        if (!playingPunch)
            PlayImpulse(PlayerAnimationImpulse.MeleeImpact, hit ? meleeImpactHitWeight : meleeImpactMissWeight);
    }
    private void OnHurtStarted()
    {
        if (!CanWrite || hurtLayer < 0) return;
        ResetTrigger(PlayerAnimatorIds.Hurt);
        hurtTimeRemaining = HurtAnimationDuration;
        SetLayer(hurtLayer, hitStagger.ReactionWeight);
        int state = hitStagger.HitFromBehind ? RearHurt : FrontHurt;
        if (animator.HasState(hurtLayer, state))
            animator.CrossFadeInFixedTime(state, .025f, hurtLayer, 0f);
        else
            SetTrigger(PlayerAnimatorIds.Hurt);
    }

    private void OnHurtCancelled()
    {
        if (hurtTimeRemaining <= 0f) return;
        hurtTimeRemaining = 0f;
        ResetTrigger(PlayerAnimatorIds.Hurt);
        SetLayer(hurtLayer, 0f);
    }
    private void OnGetUpRequested(bool faceUp) => TryPlayFullBodyAction(faceUp ? PlayerAnimationAction.GetUpFaceUp : PlayerAnimationAction.GetUpFaceDown);
    private void OnRecoveryRequested() => TryPlayFullBodyAction(PlayerAnimationAction.Recovery);

    /// <summary>Attempts to play a full-body state; failed requests report completion synchronously.</summary>
    public bool TryPlayFullBodyAction(PlayerAnimationAction action)
    {
        int hash;
        switch (action)
        {
            case PlayerAnimationAction.GetUpFaceUp: hash = PlayerAnimatorIds.GetUpFaceUp; break;
            case PlayerAnimationAction.GetUpFaceDown: hash = PlayerAnimatorIds.GetUpFaceDown; break;
            case PlayerAnimationAction.Recovery: hash = PlayerAnimatorIds.Recovery; break;
            default: FullBodyActionFinished?.Invoke(action, false); return false;
        }
        if (IsFullBodyActionActive)
        {
            if (action == PlayerAnimationAction.Recovery)
            {
                IsFullBodyActionActive = false;
                observedAction = false;
            }
            else
            {
                FullBodyActionFinished?.Invoke(action, false);
                return false;
            }
        }
        if (!CanWrite || !animator.HasState(0, hash))
        {
            WarnOnce("state:" + hash, "Full-body state unavailable: " + action);
            FullBodyActionFinished?.Invoke(action, false);
            return false;
        }
        locomotionSpeed = 0f;
        if (HasParameter(PlayerAnimatorIds.LocomotionSpeed, AnimatorControllerParameterType.Float)) animator.SetFloat(PlayerAnimatorIds.LocomotionSpeed, 0f);
        SetBool(PlayerAnimatorIds.Jump, false);
        activeAction = action;
        activeActionHash = hash;
        observedAction = false;
        IsFullBodyActionActive = action != PlayerAnimationAction.Recovery;
        if (IsFullBodyActionActive) SetLayer(breathingLayer, 0f);
        animator.Play(hash, 0, 0f);
        return true;
    }

    private void CheckActionCompletion()
    {
        if (!IsFullBodyActionActive) return;
        AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
        bool transitioning = animator.IsInTransition(0);
        if (current.fullPathHash == activeActionHash)
        {
            observedAction = true;
            if (current.normalizedTime >= 1f && !transitioning) FinishAction(true);
            return;
        }
        if (transitioning && animator.GetNextAnimatorStateInfo(0).fullPathHash == activeActionHash)
        {
            observedAction = true;
            return;
        }
        if (observedAction && !transitioning) FinishAction(true);
    }
    private void FinishAction(bool completed)
    {
        if (!IsFullBodyActionActive) return;
        PlayerAnimationAction finished = activeAction;
        IsFullBodyActionActive = false;
        observedAction = false;
        FullBodyActionFinished?.Invoke(finished, completed);
    }

    /// <summary>Replaces the active additive impulse with a scaled one-shot.</summary>
    public void PlayImpulse(PlayerAnimationImpulse impulse, float intensity01)
    {
        if (intensity01 <= 0f || !CanWrite || impulseLayer < 0) return;
        int hash;
        float weight = Mathf.Clamp01(intensity01);
        switch (impulse)
        {
            case PlayerAnimationImpulse.LandImpact: hash = PlayerAnimatorIds.LandImpact; weight *= landImpactMaximumWeight; break;
            case PlayerAnimationImpulse.ShotKick: hash = PlayerAnimatorIds.ShotKick; weight *= shotKickWeight; break;
            case PlayerAnimationImpulse.MeleeImpact: hash = PlayerAnimatorIds.MeleeImpact; break;
            default: return;
        }
        if (!animator.HasState(impulseLayer, hash)) { WarnOnce("state:" + hash, "Additive impulse state unavailable: " + impulse); return; }
        impulseWeight = Mathf.Clamp01(weight);
        SetLayer(impulseLayer, impulseWeight);
        animator.Play(hash, impulseLayer, 0f);
    }

    private static int HashName(string name) => string.IsNullOrWhiteSpace(name) ? 0 : Animator.StringToHash(name);
    private int FindLayer(string name)
    {
        int index = animator.GetLayerIndex(name);
        if (index < 0) WarnOnce("layer:" + name, "Animator layer missing: " + name);
        return index;
    }
    private bool HasParameter(int hash, AnimatorControllerParameterType type)
    {
        if (hash == 0) return false;
        if (parameters.TryGetValue(hash, out AnimatorControllerParameterType actual) && actual == type) return true;
        WarnOnce("parameter:" + hash, "Animator parameter missing or has the wrong type: " + hash + " (" + type + ").");
        return false;
    }
    private void SetBool(int hash, bool value)
    {
        if (!HasParameter(hash, AnimatorControllerParameterType.Bool)) return;
        desiredBools[hash] = value;
        WriteBool(hash, value);
    }
    private void SetFloat(int hash, float value)
    {
        if (!HasParameter(hash, AnimatorControllerParameterType.Float)) return;
        desiredFloats[hash] = value;
        WriteFloat(hash, value);
    }
    private bool GetDesiredBool(int hash) => desiredBools.TryGetValue(hash, out bool value) && value;
    private void WriteBool(int hash, bool value) { if (CanWrite && HasParameter(hash, AnimatorControllerParameterType.Bool)) animator.SetBool(hash, value); }
    private void WriteFloat(int hash, float value) { if (CanWrite && HasParameter(hash, AnimatorControllerParameterType.Float)) animator.SetFloat(hash, value); }
    private void ResetTrigger(int hash) { if (CanWrite && HasParameter(hash, AnimatorControllerParameterType.Trigger)) animator.ResetTrigger(hash); }
    private void SetTrigger(int hash) { if (CanWrite && HasParameter(hash, AnimatorControllerParameterType.Trigger)) animator.SetTrigger(hash); }
    private void SetLayer(int index, float weight) { if (CanWrite && index >= 0) animator.SetLayerWeight(index, Mathf.Clamp01(weight)); }
    private void WarnOnce(string key, string message)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (warnings.Add(key)) Debug.LogWarning($"{nameof(PlayerAnimationController)} on '{name}': {message}", this);
#endif
    }
}
