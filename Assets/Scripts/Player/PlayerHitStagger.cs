using UnityEngine;

/// <summary>Interrupts player gameplay briefly after each accepted hit.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerHealth))]
public sealed class PlayerHitStagger : MonoBehaviour
{
    private const float DefaultStaggerDuration = 0.35f;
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
    private float staggerTimeRemaining;
    private bool deathLocked;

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
        if (!deathLocked && (health == null || !health.IsDead))
        {
            player?.SetHitStaggered(false);
            inputReader?.SetTemporaryGameplayInputLocked(false);
        }
    }

    private void Update()
    {
        if (deathLocked || staggerTimeRemaining <= 0f)
        {
            return;
        }

        staggerTimeRemaining -= Time.deltaTime;
        if (staggerTimeRemaining <= 0f)
        {
            staggerTimeRemaining = 0f;
            player?.SetHitStaggered(false);
            inputReader?.SetTemporaryGameplayInputLocked(false);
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

        meleeAttackController?.CancelMeleeAttack();
    }

    private void HandleDeath()
    {
        deathLocked = true;
        staggerTimeRemaining = 0f;
        player?.SetDeathLocked();
        inputReader?.SetPermanentGameplayInputLocked();
        meleeAttackController?.CancelMeleeAttack();
    }
}
