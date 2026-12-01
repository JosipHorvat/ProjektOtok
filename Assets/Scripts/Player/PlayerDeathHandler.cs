using UnityEngine;

/// <summary>Locks player gameplay and activates the player ragdoll once on lethal damage.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerHealth))]
public sealed class PlayerDeathHandler : MonoBehaviour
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
    private PlayerKnifeAimController knifeAimController;
    private Rigidbody2D rootBody;
    private Collider2D rootMovementCollider;
    private PlayerRagdoll2D ragdoll;
    private Vector2 lastHitPoint;
    private Vector2 lastHitDirection;
    private bool hasHandledDeath;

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

        if (knifeAimController == null)
        {
            knifeAimController = GetComponent<PlayerKnifeAimController>();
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

    private void HandleDamaged(float damage, Vector2 hitPoint, Vector2 hitDirection)
    {
        lastHitPoint = hitPoint;
        lastHitDirection = hitDirection;
    }

    private void HandleDeath()
    {
        if (hasHandledDeath)
        {
            return;
        }

        hasHandledDeath = true;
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

        if (knifeAimController != null)
        {
            knifeAimController.enabled = false;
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

        if (ragdoll == null || !ragdoll.Activate(lastHitPoint, lastHitDirection))
        {
            if (animator != null)
            {
                animator.enabled = false;
            }

            Debug.LogError($"{nameof(PlayerDeathHandler)} on '{name}' could not activate the player ragdoll. Gameplay remains permanently locked.", this);
        }
    }
}
