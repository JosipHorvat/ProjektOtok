using System.Collections.Generic;
using UnityEngine;

/// <summary>Resolves the nearest exposed body contact once per character, before any ragdoll changes colliders.</summary>
public static class KnockdownBlast2D
{
    private struct Contact
    {
        public Vector2 point;
        public float distance;
        public IDamageable2D health;
        public IKnockdownReceiver2D receiver;
    }

    public static int Detonate(Vector2 center, float radius, float maximumLaunchSpeed, float damage = 0f, int cover = 0)
    {
        if (radius <= 0f) return 0;
        var contacts = new Dictionary<Component, Contact>();
        foreach (var hit in Physics2D.OverlapCircleAll(center, radius))
        {
            // Exclude detection ranges, interaction prompts and attack volumes.
            if (hit.isTrigger && !hit.GetComponent<HitRegionMarker>()) continue;
            var health = hit.GetComponentInParent<IDamageable2D>();
            var receiver = hit.GetComponentInParent<IKnockdownReceiver2D>();
            var actor = health as Component ?? receiver as Component;
            if (!actor) continue;
            Vector2 point = hit.ClosestPoint(center);
            float distance = Vector2.Distance(point, center);
            if (contacts.TryGetValue(actor, out var previous) && previous.distance <= distance) continue;
            if (cover != 0 && distance > .001f && Physics2D.Linecast(center, point, cover)) continue;
            contacts[actor] = new Contact { point = point, distance = distance, health = health, receiver = receiver };
        }

        int launched = 0;
        foreach (var pair in contacts)
        {
            Component actor = pair.Key;
            Contact hit = pair.Value;
            if (!actor) continue;
            var player = actor as PlayerHealth;
            var enemy = actor as EnemyHealth;
            if ((player && (player.IsInvulnerable || player.IsDead)) || (enemy && enemy.IsDead)) continue;

            var body = actor.GetComponent<Collider2D>();
            Vector2 offset = (body ? (Vector2)body.bounds.center : (Vector2)actor.transform.position) - center;
            var patrol = actor.GetComponent<EnemyPatrolMovement>();
            float facing = patrol ? patrol.FacingDirection : Mathf.Sign(actor.transform.right.x);
            float side = Mathf.Abs(offset.x) < .065f ? -facing : Mathf.Sign(offset.x);
            bool fromBehind = side * facing > 0;
            float proximity = 1f - Mathf.Clamp01(hit.distance / radius);
            float elevation = offset.normalized.y;
            float lift = Mathf.Lerp(.04f, .86f, Mathf.Clamp01(elevation)) + Mathf.Min(0, elevation) * .32f;
            Vector2 direction = new Vector2(side * Mathf.Max(.35f, Mathf.Abs(offset.normalized.x)), lift).normalized;
            float speed = maximumLaunchSpeed * Mathf.Lerp(.44f, 1f, proximity) * (fromBehind ? 1f : .89f);
            float amount = damage * Mathf.Lerp(.5f, 1f, proximity);

            // PlayerHealth rejects damage once the knockdown has begun.
            if (amount > 0f)
            {
                if (enemy) enemy.ReceiveDamage(amount, hit.point, direction, speed / 10f);
                else if (player) player.ReceiveBlastDamage(amount, hit.point, direction, speed);
                else hit.health?.ReceiveDamage(amount, hit.point, direction);
            }
            if ((player && player.IsDead) || (enemy && enemy.IsDead)) continue;
            if (hit.receiver != null && !hit.receiver.IsKnockedDown &&
                hit.receiver.TryKnockdown(hit.point, direction, speed)) launched++;
        }
        return launched;
    }
}
