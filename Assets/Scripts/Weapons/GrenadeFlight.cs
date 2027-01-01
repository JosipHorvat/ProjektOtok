using UnityEngine;

// The preview and flight advance by the same fixed step, including the first bounce.
public sealed class GrenadeFlight : MonoBehaviour
{
    public const float Gravity = 18f;
    private ThrowableWeaponDefinition definition;
    private Vector2 velocity;
    private int ground;
    private float remaining;
    private SpriteRenderer art;

    public static void Launch(ThrowableWeaponDefinition item, Vector2 origin, Vector2 speed, int mask)
    {
        BlastVisual.Prepare(false);
        var go = item.ThrownPrefab ? Instantiate(item.ThrownPrefab) : new GameObject(item.DisplayName);
        go.transform.position = origin;
        if (!go.TryGetComponent<GrenadeFlight>(out var flight)) flight = go.AddComponent<GrenadeFlight>();
        flight.definition = item;
        flight.velocity = speed;
        flight.ground = mask;
        flight.remaining = Fuse(item);
        if (!go.TryGetComponent(out flight.art)) flight.art = go.AddComponent<SpriteRenderer>();
        flight.art.sprite = item.ArmedSprite;
        flight.art.sortingLayerID = -749520561;
        flight.art.sortingOrder = 33;
        go.transform.localScale = Vector3.one * .72f;
    }

    private static readonly int EnemyMask = LayerMask.GetMask("Enemy");
    private static readonly RaycastHit2D[] Hits = new RaycastHit2D[32];
    public static float Fuse(ThrowableWeaponDefinition item) => item.FuseDuration > 0 ? item.FuseDuration : 3f;

    // Keep this separate from the blast cover mask: enemies can deflect a throw
    // without shielding themselves from the eventual explosion.
    public static RaycastHit2D Sweep(Vector2 origin, Vector2 direction, float distance, int terrain)
    {
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(terrain | EnemyMask);
        int count = Physics2D.CircleCast(origin, .085f, direction, filter, Hits, distance);
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            var collider = hit.collider;
            if (collider.isTrigger && (!IsEnemy(collider) || !collider.TryGetComponent<HitRegionMarker>(out _)))
                continue;
            // A moving enemy can overlap the grenade between steps. Allow it to
            // leave the overlap instead of reflecting back into the same body.
            if (hit.distance == 0 && Vector2.Dot(origin - (Vector2)collider.bounds.center, direction) >= 0)
                continue;
            return hit;
        }
        return default;
    }

    private static bool IsEnemy(Collider2D collider) =>
        (EnemyMask & (1 << collider.gameObject.layer)) != 0;

    public static bool Step(ref Vector2 point, ref Vector2 speed, int mask)
    {
        float dt = Time.fixedDeltaTime;
        speed.y -= Gravity * dt;
        Vector2 delta = speed * dt;
        var hit = Sweep(point, delta.normalized, delta.magnitude, mask);
        if (!hit)
        {
            point += delta;
            return false;
        }

        bool enemy = IsEnemy(hit.collider);
        point = hit.centroid + hit.normal * .004f;
        float impact = Mathf.Max(0, -Vector2.Dot(speed, hit.normal));
        speed = Vector2.Reflect(speed, hit.normal) * (enemy ? .32f : .43f);
        if (enemy && impact > 2f && hit.normal.y > -.4f)
            speed.y = Mathf.Max(speed.y, Mathf.Min(2.6f, impact * .24f));
        if (speed.sqrMagnitude < .35f) speed = Vector2.zero;
        return enemy;
    }

    private void FixedUpdate()
    {
        Vector2 point = transform.position;
        Step(ref point, ref velocity, ground);
        transform.position = point;
        transform.Rotate(0, 0, -velocity.x * 55f * Time.fixedDeltaTime);
        remaining -= Time.fixedDeltaTime;
        art.color = remaining < .45f && Mathf.Repeat(remaining, .14f) < .07f ? Color.red : Color.white;
        if (remaining > 0) return;
        enabled = false;
        float radius = definition.EffectRadius;
        EnemyPatrolStateMachine.ReportNoise(gameObject, point, 35f);
        KnockdownBlast2D.Detonate(point, radius, 16f, definition.Damage, ground);
        StartCoroutine(BlastVisual.Show(art,radius,false));
    }

}
