using UnityEngine;

/// <summary>Interrupts player gameplay briefly after each accepted hit.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerHealth))]
public sealed class PlayerHitStagger : MonoBehaviour
{
    private const float DefaultStaggerDuration = 0.15f;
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
    private float staggerTimeRemaining;
    private bool deathLocked;

    public bool IsFlinching => staggerTimeRemaining > 0f && !deathLocked;
    public bool HitFromBehind { get; private set; }
    public float ReactionWeight { get; private set; }

    /// <summary>Raised when a hit starts an authored hurt reaction.</summary>
    public event System.Action HurtReactionStarted;
    /// <summary>Raised when the hurt reaction must be cancelled.</summary>
    public event System.Action HurtReactionCancelled;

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
        HurtReactionCancelled?.Invoke();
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
            HurtReactionCancelled?.Invoke();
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
    }

    private void HandleDamage(float damage, Vector2 hitPoint, Vector2 hitDirection)
    {
        // Damaged runs before Died. A lethal hit must keep the original velocity and pose.
        if (deathLocked || health == null || health.IsDead || health.CurrentHealth <= 0f)
        {
            return;
        }

        // Incoming force travels in the facing direction for a strike from behind.
        HitFromBehind = player != null && hitDirection.normalized.x * player.facingDir > .15f;
        float severity = Mathf.Clamp01(damage / (health.MaximumHealth * .25f));
        ReactionWeight = Mathf.Lerp(.74f, 1f, severity);
        Rigidbody2D body = player ? player.rb : null;
        Vector2 incoming = body ? body.linearVelocity : Vector2.zero;
        bool onLadder = player && player.IsOnLadder;
        staggerTimeRemaining = Mathf.Max(MinimumStaggerDuration, staggerDuration);
        player?.SetHitStaggered(true);
        if (player == null)
        {
            inputReader?.SetTemporaryGameplayInputLocked(true);
        }

        meleeAttackController?.CancelMeleeAttack();
        if (body && body.simulated && !onLadder)
        {
            float recoil = hitDirection.normalized.x * Mathf.Lerp(.85f, 2.45f, severity);
            if (player.HasGroundContact && incoming.y <= .1f)
            {
                Vector2 tangent = player.CurrentGroundInfo.Tangent;
                body.linearVelocity = tangent * (recoil * Mathf.Sign(tangent.x));
            }
            else
            {
                // Keep the jump arc and falling speed through hit stun.
                body.linearVelocity = new Vector2(incoming.x * .55f + recoil, incoming.y);
            }
        }
        HurtReactionStarted?.Invoke();
    }

    private void HandleDeath()
    {
        deathLocked = true;
        staggerTimeRemaining = 0f;
        HurtReactionCancelled?.Invoke();
        player?.SetDeathLocked();
        inputReader?.SetPermanentGameplayInputLocked();
        meleeAttackController?.CancelMeleeAttack();
    }

}
