using UnityEngine;

/// <summary>Locks player gameplay and activates the player ragdoll once on lethal damage.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerHealth))]
public sealed class PlayerDeathHandler : MonoBehaviour, IKnockdownReceiver2D
{
    [Header("References")]
    [Tooltip("Optional Animator on the player rig. The ragdoll handoff disables it.")]
    [SerializeField] private Animator animator;

    private PlayerHealth health;
    private Player player;
    private PlayerInputReader inputReader;
    private PlayerMeleeAttackController meleeAttackController;
    private WeaponFireController weaponFireController;
    private PlayerReloadController[] reloadControllers;
    private Rigidbody2D rootBody;
    private Collider2D rootMovementCollider;
    private PlayerRagdoll2D ragdoll;
    private Vector2 lastHitPoint;
    private Vector2 lastHitDirection;
    private Vector2 lethalMomentum;
    private bool hasHandledDeath;
    private bool isChargeKnockdownActive;
    private bool playerWasEnabled;
    private bool rootBodyWasSimulated;
    private bool rootMovementColliderWasEnabled;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        if (health == null)
        {
            Debug.LogError($"{nameof(PlayerDeathHandler)} on '{name}' requires a {nameof(PlayerHealth)} component.", this);
            return;
        }

        health.Damaged += HandleDamaged;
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
            health.Damaged -= HandleDamaged;
            health.Died -= HandleDeath;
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

        if (weaponFireController == null)
        {
            weaponFireController = GetComponent<WeaponFireController>();
        }

        if (reloadControllers == null || reloadControllers.Length == 0)
        {
            reloadControllers = GetComponentsInChildren<PlayerReloadController>(true);
        }

        if (rootBody == null)
        {
            rootBody = GetComponent<Rigidbody2D>();
        }

        if (rootMovementCollider == null)
        {
            rootMovementCollider = GetComponent<Collider2D>();
        }

        if (ragdoll == null)
        {
            ragdoll = GetComponent<PlayerRagdoll2D>();
        }

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }
    }

    private void Update()
    {
        if (isChargeKnockdownActive && ragdoll != null && !ragdoll.IsKnockdownActive)
        {
            RestorePlayerAfterChargeKnockdown();
        }
    }

    /// <summary>Whether the player is currently ragdolled by a nonlethal knockdown.</summary>
    public bool IsKnockedDown => ragdoll != null && ragdoll.IsKnockdownActive;

    /// <inheritdoc />
    public bool TryKnockdown(Vector2 hitPoint, Vector2 hitDirection, float impulse)
    {
        CacheReferences();
        if (health != null && health.IsInvulnerable)
        {
            return false;
        }

        return TryBeginChargeKnockdown(hitPoint, hitDirection, impulse);
    }

    /// <summary>Temporarily gives the player rig to the ragdoll after a nonlethal heavy impact.</summary>
    public bool TryBeginChargeKnockdown(Vector2 hitPoint, Vector2 hitDirection, float impulse = 0f)
    {
        CacheReferences();
        if (hasHandledDeath || health == null || health.IsDead || health.IsInvulnerable || ragdoll == null || ragdoll.IsKnockdownActive)
        {
            return false;
        }

        Vector2 momentum = rootBody ? rootBody.linearVelocity : Vector2.zero;
        playerWasEnabled = player != null && player.enabled;
        rootBodyWasSimulated = rootBody != null && rootBody.simulated;
        rootMovementColliderWasEnabled = rootMovementCollider != null && rootMovementCollider.enabled;
        player?.SetHitStaggered(true);
        inputReader?.SetTemporaryGameplayInputLocked(true);

        if (rootBody != null)
        {
            rootBody.linearVelocity = Vector2.zero;
            rootBody.angularVelocity = 0f;
            rootBody.simulated = false;
        }

        if (rootMovementCollider != null)
        {
            rootMovementCollider.enabled = false;
        }

        if (player != null)
        {
            player.enabled = false;
        }

        if (!ragdoll.ActivateKnockdown(hitPoint, hitDirection, impulse, momentum))
        {
            RestorePlayerAfterChargeKnockdown();
            return false;
        }

        isChargeKnockdownActive = true;
        return true;
    }

    private void RestorePlayerAfterChargeKnockdown()
    {
        isChargeKnockdownActive = false;
        if (health == null || health.IsDead)
        {
            return;
        }

        if (rootBody != null)
        {
            rootBody.simulated = rootBodyWasSimulated;
            rootBody.position = transform.position;
            rootBody.linearVelocity = Vector2.zero;
            rootBody.angularVelocity = 0f;
        }

        if (rootMovementCollider != null)
        {
            rootMovementCollider.enabled = rootMovementColliderWasEnabled;
        }

        if (player != null)
        {
            player.enabled = playerWasEnabled;
            if (playerWasEnabled)
            {
                player.SetHitStaggered(false);
            }
        }

        inputReader?.SetTemporaryGameplayInputLocked(false);
    }

    private void HandleDamaged(float damage, Vector2 hitPoint, Vector2 hitDirection)
    {
        lastHitPoint = hitPoint;
        lastHitDirection = hitDirection;
        // Died subscribers can lock movement and zero the body in any order.
        if (health.CurrentHealth <= 0f && rootBody && rootBody.simulated)
            lethalMomentum = rootBody.linearVelocity;
    }

    private void HandleDeath()
    {
        if (hasHandledDeath)
        {
            return;
        }

        hasHandledDeath = true;
        isChargeKnockdownActive = false;
        inputReader?.SetPermanentGameplayInputLocked();
        player?.SetDeathLocked();

        if (meleeAttackController != null)
        {
            meleeAttackController.CancelMeleeAttack();
            meleeAttackController.enabled = false;
        }

        if (weaponFireController != null)
        {
            weaponFireController.enabled = false;
        }

        if (reloadControllers != null)
        {
            for (int index = 0; index < reloadControllers.Length; index++)
            {
                if (reloadControllers[index] != null)
                {
                    reloadControllers[index].enabled = false;
                }
            }
        }

        if (rootBody != null)
        {
            rootBody.linearVelocity = Vector2.zero;
            rootBody.angularVelocity = 0f;
            rootBody.simulated = false;
        }

        if (rootMovementCollider != null)
        {
            rootMovementCollider.enabled = false;
        }

        if (player != null)
        {
            player.enabled = false;
        }

        if (ragdoll == null || !ragdoll.Activate(lastHitPoint, lastHitDirection, lethalMomentum, health.BlastLaunchSpeed))
        {
            if (animator != null)
            {
                animator.enabled = false;
            }

            Debug.LogError($"{nameof(PlayerDeathHandler)} on '{name}' could not activate the player ragdoll. Gameplay remains permanently locked.", this);
        }
    }
}
