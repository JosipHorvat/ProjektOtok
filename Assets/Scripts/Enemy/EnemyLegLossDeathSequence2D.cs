using UnityEngine;

/// <summary>Triggers the normal enemy death flow once both legs have been lost.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyHealth))]
[RequireComponent(typeof(EnemyLimbCondition2D))]
public sealed class EnemyLegLossDeathSequence2D : MonoBehaviour
{
    private EnemyHealth health;
    private EnemyLimbCondition2D limbCondition;
    private Vector2 lastHitPoint;
    private Vector2 lastHitDirection = Vector2.down;
    private bool deathPending;

    private void Awake()
    {
        health = GetComponent<EnemyHealth>();
        limbCondition = GetComponent<EnemyLimbCondition2D>();
    }

    private void OnEnable()
    {
        limbCondition.LimbLost += HandleLimbLost;
        health.Damaged += HandleDamaged;

        if (limbCondition.RemainingLegCount == 0)
        {
            deathPending = true;
        }
    }

    private void OnDisable()
    {
        if (limbCondition != null)
        {
            limbCondition.LimbLost -= HandleLimbLost;
        }

        if (health != null)
        {
            health.Damaged -= HandleDamaged;
        }
    }

    private void LateUpdate()
    {
        if (!deathPending || health == null || health.IsDead)
        {
            return;
        }

        deathPending = false;
        if (health.CurrentHealth > 0f)
        {
            health.ReceiveDamage(
                health.CurrentHealth,
                lastHitPoint,
                lastHitDirection,
                health.LastDamageImpactPower);
        }
    }

    private void HandleLimbLost(EnemyLimbCondition2D condition, EnemyLimbCondition2D.Limb limb)
    {
        if (condition.RemainingLegCount == 0)
        {
            deathPending = true;
        }
    }

    private void HandleDamaged(float damage, Vector2 hitPoint, Vector2 hitDirection)
    {
        lastHitPoint = hitPoint;
        if (hitDirection.sqrMagnitude > Mathf.Epsilon)
        {
            lastHitDirection = hitDirection.normalized;
        }
    }
}
