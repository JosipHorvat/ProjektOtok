using UnityEngine;

/// <summary>Interrupts player gameplay briefly after each accepted hit.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerHealth))]
public sealed class PlayerHitStagger : MonoBehaviour
{
    private const string HurtAnimatorTrigger = "Hurt";
    private const string HurtAnimatorLayer = "HitReaction";
    private const float DefaultStaggerDuration = 0.15f;
    private const float HurtAnimationDuration = 0.28f;
    private const float HurtLayerFadeDuration = 0.08f;
    private const float MinimumStaggerDuration = 0.01f;

    [Header("References")]
    [Tooltip("Player health source. If empty, this object is searched for PlayerHealth.")]
    [SerializeField] private PlayerHealth health;
    [Tooltip("Player movement controller. If empty, this object is searched for Player.")]
    [SerializeField] private Player player;
    [Tooltip("Optional committed melee action to cancel when the player is hit.")]
    [SerializeField] private PlayerMeleeAttackController meleeAttackController;

    [Header("Stagger")]
    [Tooltip("Duration of the temporary gameplay interruption after an accepted hit, in seconds.")]
    [SerializeField, Min(MinimumStaggerDuration)] private float staggerDuration = DefaultStaggerDuration;

    private PlayerInputReader inputReader;
    private PlayerRagdoll2D ragdoll;
    private Animator animator;
    private float staggerTimeRemaining;
    private float hurtAnimationTimeRemaining;
    private int hurtAnimatorLayerIndex = -1;
    private bool deathLocked;
    private bool hasHurtAnimatorTrigger;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        if (health == null)
        {
            Debug.LogError($"{nameof(PlayerHitStagger)} on '{name}' requires a {nameof(PlayerHealth)} component.", this);
            return;
        }

        health.Damaged += HandleDamage;
        health.Died += HandleDeath;
        if (health.IsDead)
        {
            HandleDeath();
        }
    }

    private void OnDisable()
    {
        if (health != null)
        {
            health.Damaged -= HandleDamage;
            health.Died -= HandleDeath;
        }

        staggerTimeRemaining = 0f;
        hurtAnimationTimeRemaining = 0f;
        SetHurtLayerWeight(0f);
        if (!deathLocked && (health == null || !health.IsDead))
        {
            player?.SetHitStaggered(false);
            inputReader?.SetTemporaryGameplayInputLocked(false);
        }
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        if (ragdoll != null && ragdoll.IsKnockdownActive)
        {
            staggerTimeRemaining = 0f;
            hurtAnimationTimeRemaining = 0f;
            SetHurtLayerWeight(0f);
            return;
        }

        if (!deathLocked && staggerTimeRemaining > 0f)
        {
            staggerTimeRemaining -= deltaTime;
            if (staggerTimeRemaining <= 0f)
            {
                staggerTimeRemaining = 0f;
                player?.SetHitStaggered(false);
                inputReader?.SetTemporaryGameplayInputLocked(false);
            }
        }

        if (hurtAnimationTimeRemaining <= 0f || hurtAnimatorLayerIndex < 0 || animator == null)
        {
            return;
        }

        hurtAnimationTimeRemaining = Mathf.Max(0f, hurtAnimationTimeRemaining - deltaTime);
        float layerWeight = hurtAnimationTimeRemaining > HurtLayerFadeDuration
            ? 1f
            : hurtAnimationTimeRemaining / HurtLayerFadeDuration;
        SetHurtLayerWeight(layerWeight);
        if (hurtAnimationTimeRemaining <= 0f)
        {
            SetHurtLayerWeight(0f);
        }
    }

    private void CacheReferences()
    {
        if (health == null)
        {
            health = GetComponent<PlayerHealth>();
        }

        if (player == null)
        {
            player = GetComponent<Player>();
        }

        if (inputReader == null)
        {
            inputReader = GetComponent<PlayerInputReader>();
        }

        if (meleeAttackController == null)
        {
            meleeAttackController = GetComponent<PlayerMeleeAttackController>();
        }

        if (ragdoll == null)
        {
            ragdoll = GetComponent<PlayerRagdoll2D>();
        }

        CacheAnimatorReference();
    }

    private void CacheAnimatorReference()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }

        hasHurtAnimatorTrigger = false;
        hurtAnimatorLayerIndex = -1;
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return;
        }

        hurtAnimatorLayerIndex = animator.GetLayerIndex(HurtAnimatorLayer);
        if (hurtAnimatorLayerIndex >= 0)
        {
            animator.SetLayerWeight(hurtAnimatorLayerIndex, 0f);
        }

        int hurtTriggerHash = Animator.StringToHash(HurtAnimatorTrigger);
        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == hurtTriggerHash && parameters[i].type == AnimatorControllerParameterType.Trigger)
            {
                hasHurtAnimatorTrigger = true;
                return;
            }
        }
    }

    private void HandleDamage(float damage, Vector2 hitPoint, Vector2 hitDirection)
    {
        if (deathLocked || health == null || health.IsDead)
        {
            return;
        }

        staggerTimeRemaining = Mathf.Max(MinimumStaggerDuration, staggerDuration);
        player?.SetHitStaggered(true);
        if (player == null)
        {
            inputReader?.SetTemporaryGameplayInputLocked(true);
        }

        if (hasHurtAnimatorTrigger && hurtAnimatorLayerIndex >= 0 && animator != null && animator.isActiveAndEnabled)
        {
            animator.ResetTrigger(HurtAnimatorTrigger);
            animator.SetLayerWeight(hurtAnimatorLayerIndex, 1f);
            hurtAnimationTimeRemaining = HurtAnimationDuration + HurtLayerFadeDuration;
            animator.SetTrigger(HurtAnimatorTrigger);
        }

        meleeAttackController?.CancelMeleeAttack();
    }

    private void HandleDeath()
    {
        deathLocked = true;
        staggerTimeRemaining = 0f;
        hurtAnimationTimeRemaining = 0f;
        SetHurtLayerWeight(0f);
        player?.SetDeathLocked();
        inputReader?.SetPermanentGameplayInputLocked();
        meleeAttackController?.CancelMeleeAttack();
    }

    private void SetHurtLayerWeight(float weight)
    {
        if (animator != null && hurtAnimatorLayerIndex >= 0)
        {
            animator.SetLayerWeight(hurtAnimatorLayerIndex, weight);
        }
    }
}
