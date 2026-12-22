using System;
using UnityEngine;

/// <summary>Stores player health and publishes accepted damage and death events.</summary>
[DisallowMultipleComponent]
public sealed class PlayerHealth : MonoBehaviour, IDamageable2D, IDamageFeedbackSource, ISaveManager
{
    private const float DefaultMaximumHealth = 100f;
    private const float MinimumMaximumHealth = 1f;

    [Header("Health")]
    [Tooltip("Maximum and starting health for this player instance.")]
    [SerializeField, Min(MinimumMaximumHealth)] private float maximumHealth = DefaultMaximumHealth;

    private float currentHealth;
    private int healthBonus;
    public event Action Healed;

    internal bool TryHeal(HealingItemDefinition kit)
    {
        if (!kit || IsDead || currentHealth <= 0f || (ragdoll && ragdoll.IsKnockdownActive)) return false;
        if (currentHealth >= maximumHealth && (!kit.UsableAtFullHealth || kit.MaximumHealthBonus == 0)) return false;
        float limit = maximumHealth + kit.MaximumHealthBonus;
        float next = kit.RestoreAll ? limit : Mathf.Min(limit, currentHealth + kit.HealthRestored);
        if (next <= currentHealth && limit <= maximumHealth) return false;

        healthBonus += kit.MaximumHealthBonus;
        maximumHealth = limit;
        currentHealth = next;
        HealthChanged?.Invoke(currentHealth, maximumHealth);
        Healed?.Invoke();
        return true;
    }
    private PlayerRagdoll2D ragdoll;
    private bool tumbleInvulnerabilityActive;

    /// <summary>The maximum health assigned to this player.</summary>
    public float MaximumHealth => maximumHealth;

    /// <summary>The player's current health.</summary>
    public float CurrentHealth => currentHealth;

    /// <summary>Whether the player has already died.</summary>
    public bool IsDead { get; private set; }

    /// <summary>Whether the player is currently protected by the tumble window.</summary>
    public bool IsInvulnerable => tumbleInvulnerabilityActive;

    /// <summary>Raised after health changes, with current and maximum health values.</summary>
    public event Action<float, float> HealthChanged;

    /// <summary>Raised when positive damage is accepted, before Died on a lethal hit.</summary>
    public event Action<float, Vector2, Vector2> Damaged;

    /// <summary>Raised once when health reaches zero.</summary>
    public event Action Died;

    private void Awake()
    {
        maximumHealth = Mathf.Max(MinimumMaximumHealth, maximumHealth);
        currentHealth = maximumHealth;
        IsDead = false;
        ragdoll = GetComponent<PlayerRagdoll2D>();
    }

    private void OnValidate()
    {
        maximumHealth = Mathf.Max(MinimumMaximumHealth, maximumHealth);
    }

    private void OnDisable()
    {
        tumbleInvulnerabilityActive = false;
    }

    /// <summary>Enables or clears the narrowly scoped tumble invulnerability window.</summary>
    public void SetTumbleInvulnerabilityActive(bool active)
    {
        tumbleInvulnerabilityActive = active && !IsDead;
    }

    /// <summary>Restores saved health, treating missing or depleted legacy/death saves as a fresh full-health player.</summary>
    public void LoadData(GameData data)
    {
        if (data == null)
        {
            return;
        }

        float baseHealth = Mathf.Max(MinimumMaximumHealth, maximumHealth - healthBonus);
        healthBonus = Mathf.Max(0, data.playerHealthBonus);
        maximumHealth = baseHealth + healthBonus;
        currentHealth = data.playerCurrentHealth > 0f
            ? Mathf.Clamp(data.playerCurrentHealth, 0f, maximumHealth)
            : maximumHealth;
        if (currentHealth <= 0f)
        {
            currentHealth = maximumHealth;
        }

        IsDead = false;
        tumbleInvulnerabilityActive = false;
        HealthChanged?.Invoke(currentHealth, maximumHealth);
    }

    /// <summary>Copies current player health into the active slot before JSON serialization.</summary>
    public void SaveData(ref GameData data)
    {
        if (data == null)
        {
            data = new GameData();
        }

        data.playerHealthBonus = healthBonus;
        data.playerCurrentHealth = IsDead || currentHealth <= 0f
            ? maximumHealth
            : Mathf.Clamp(currentHealth, 0f, maximumHealth);
    }


    internal float BlastLaunchSpeed { get; private set; }

    internal void ReceiveBlastDamage(float damage, Vector2 point, Vector2 direction, float speed)
    {
        BlastLaunchSpeed = speed;
        try { ReceiveDamage(damage, point, direction); }
        finally { BlastLaunchSpeed = 0f; }
    }

    /// <summary>Applies incoming damage, ignoring invalid damage and hits after death.</summary>
    public void ReceiveDamage(float damage, Vector2 hitPoint, Vector2 hitDirection)
    {
        if (ragdoll == null)
        {
            ragdoll = GetComponent<PlayerRagdoll2D>();
        }

        if (IsDead || IsInvulnerable || damage <= 0f || (ragdoll != null && ragdoll.IsKnockdownActive))
        {
            return;
        }

        currentHealth = Mathf.Max(0f, currentHealth - damage);
        HealthChanged?.Invoke(currentHealth, maximumHealth);
        Damaged?.Invoke(damage, hitPoint, hitDirection);

        if (currentHealth <= 0f)
        {
            IsDead = true;
            tumbleInvulnerabilityActive = false;
            Died?.Invoke();
        }
    }
}
