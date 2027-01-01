using UnityEngine;

// The same dropped tool becomes ordinary debris after its first contact.
[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
public sealed class MinerPickaxeFlight : MonoBehaviour
{
    private readonly RaycastHit2D[] contacts = new RaycastHit2D[12];
    private Rigidbody2D body;
    private Vector2 velocity;
    private float damage, age;
    private ContactFilter2D filter;
    private const float Gravity = 8f;

    public void Launch(Vector2 target, float power)
    {
        body = GetComponent<Rigidbody2D>();
        body.simulated = false;
        damage = power;
        Vector2 delta = target - (Vector2)transform.position;
        float duration = Mathf.Clamp(Mathf.Abs(delta.x) / 8f, .34f, .85f);
        velocity = delta / duration + Vector2.up * (.5f * Gravity * duration);
        filter.SetLayerMask(LayerMask.GetMask("Player", "Ground", "Wall"));
        filter.useTriggers = false;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        age += dt;
        Vector2 origin = transform.position;
        Vector2 step = velocity * dt + Vector2.down * (.5f * Gravity * dt * dt);
        velocity.y -= Gravity * dt;
        transform.Rotate(0, 0, -Mathf.Sign(velocity.x) * 820f * dt);
        int count = gameObject.scene.GetPhysicsScene2D().CircleCast(origin, .145f,
            step.normalized, step.magnitude, filter, contacts);
        for (int i = 0; i < count; ++i)
        {
            var hit = contacts[i];
            var player = hit.collider.GetComponentInParent<Player>();
            bool showImpact = true;
            if (player)
            {
                if (hit.collider != player.BodyCollider || !player.TryGetComponent<PlayerHealth>(out var hp)
                    || hp.IsDead || hp.IsInvulnerable) continue;
                float before = hp.CurrentHealth;
                hp.ReceiveDamage(damage, hit.point, velocity.normalized);
                showImpact = hp.CurrentHealth < before;
            }
            transform.position += (Vector3)(step * hit.fraction);
            if (!player) MinerParticles.Emit(this, MinerParticles.Kind.Spark, hit.point, hit.normal, 12);
            else if (showImpact) MinerParticles.PlayerImpact(this, hit.point, velocity.normalized);
            Land();
            return;
        }
        transform.position += (Vector3)step;
        if (age > 2f) Land();
    }

    private void Land()
    {
        enabled = false;
        body.simulated = true;
        body.linearVelocity = new Vector2(-velocity.x * .09f, 1.1f);
        body.angularVelocity = Mathf.Sign(velocity.x) * 160f;
    }

}
