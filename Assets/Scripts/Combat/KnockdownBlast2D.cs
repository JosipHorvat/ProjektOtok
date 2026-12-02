using System.Collections.Generic;
using UnityEngine;

/// <summary>Reusable radial blast that launches every <see cref="IKnockdownReceiver2D"/> and optionally damages every <see cref="IDamageable2D"/> in range.</summary>
public static class KnockdownBlast2D
{
    private const float MinimumFalloffScale = 0.25f;
    private const float MinimumDirectionSqrMagnitude = 0.0001f;

    /// <summary>Launches and damages everything within the radius; strength fades linearly with distance.</summary>
    /// <param name="center">World-space blast origin.</param>
    /// <param name="radius">Blast radius in world units.</param>
    /// <param name="maximumLaunchSpeed">Launch speed in units per second at the blast center.</param>
    /// <param name="damage">Damage applied to every damageable in range at the blast center; zero skips damage.</param>
    /// <returns>Number of receivers that were launched.</returns>
    public static int Detonate(Vector2 center, float radius, float maximumLaunchSpeed, float damage = 0f)
    {
        if (radius <= 0f)
        {
            return 0;
        }

        Collider2D[] colliders = Physics2D.OverlapCircleAll(center, radius);
        HashSet<Transform> processedRoots = new HashSet<Transform>();
        int launchedCount = 0;
        for (int index = 0; index < colliders.Length; index++)
        {
            Collider2D candidate = colliders[index];
            Transform root = candidate.attachedRigidbody != null ? candidate.attachedRigidbody.transform.root : candidate.transform.root;
            if (!processedRoots.Add(root))
            {
                continue;
            }

            Vector2 closestPoint = candidate.ClosestPoint(center);
            float distance = Vector2.Distance(center, closestPoint);
            float strength = Mathf.Lerp(1f, MinimumFalloffScale, Mathf.Clamp01(distance / radius));
            Vector2 direction = (Vector2)candidate.bounds.center - center;
            if (direction.sqrMagnitude <= MinimumDirectionSqrMagnitude)
            {
                direction = Vector2.up;
            }

            direction.Normalize();
            IDamageable2D damageable = candidate.GetComponentInParent<IDamageable2D>();
            if (damage > 0f && damageable != null)
            {
                damageable.ReceiveDamage(damage * strength, closestPoint, direction);
            }

            IKnockdownReceiver2D receiver = candidate.GetComponentInParent<IKnockdownReceiver2D>();
            if (receiver != null && !receiver.IsKnockedDown && receiver.TryKnockdown(closestPoint, direction, maximumLaunchSpeed * strength))
            {
                launchedCount++;
            }
        }

        return launchedCount;
    }
}
