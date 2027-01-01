using UnityEngine;

/// <summary>Gives a spawned casing a brief physical ejection before it settles on the ground.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public sealed class ShellCasing2D : MonoBehaviour
{
    private const float DefaultLifetime = 3.5f;
    private const float MinimumLifetime = 0.1f;
    private const float DefaultSpin = 360f;

    [Min(0.1f)] public float lifetime = DefaultLifetime;

    private Rigidbody2D body;
    private bool initialized;

    /// <summary>Applies a world-space ejection velocity and rotation to this casing.</summary>
    public void Initialize(Vector2 ejectionVelocity, float spinDegreesPerSecond)
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        body.linearVelocity = ejectionVelocity;
        body.angularVelocity = spinDegreesPerSecond != 0f ? spinDegreesPerSecond : DefaultSpin;
        initialized = true;
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        body.excludeLayers = ~LayerMask.GetMask("Ground", "Wall");
        body.gravityScale = 1.35f;
    }

    private bool bounced;
    private void OnCollisionEnter2D(Collision2D contact)
    {
        if (bounced || contact.contactCount == 0) return;
        Vector2 normal = contact.GetContact(0).normal;
        if (normal.y < .45f) return;
        bounced = true;
        float speed = Mathf.Abs(Vector2.Dot(normal, contact.relativeVelocity));
        body.linearVelocity += normal * Mathf.Min(1.65f, speed * .29f);
        body.angularVelocity *= .48f;
    }

    private void Start()
    {
        if (!initialized)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        Destroy(gameObject, Mathf.Max(MinimumLifetime, lifetime));
    }
}
