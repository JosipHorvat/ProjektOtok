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
        if (!damageBands) damageBands = MakeBlastSprite(false);
        if (!wave) wave = MakeBlastSprite(true);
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
        KnockdownBlast2D.Detonate(point, radius, 16f, definition.Damage, ground);
        StartCoroutine(ShowBlast(radius));
    }

    private static Sprite damageBands;
    private static Sprite wave;

    // Damage is continuous. These contours divide its radius into equal thirds.
    private static Sprite MakeBlastSprite(bool front)
    {
        const int size = 384;
        const float half = size * .5f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x + .5f - half, y + .5f - half).magnitude / half;
            if (r >= 1f) continue;
            Color color;
            if (front)
            {
                float rim = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.83f,.99f,r));
                color = Color.Lerp(new Color(1f,.42f,.07f,.04f),new Color(1f,.91f,.64f,.95f),rim);
            }
            else
            {
                int zone = Mathf.Min(2,(int)(r * 3f));
                float edge = (zone+1)/3f - r;
                color = zone == 0 ? new Color(1f,.19f,.045f,.55f) :
                        zone == 1 ? new Color(1f,.055f,.025f,.36f) : new Color(.92f,.025f,.08f,.21f);
                color = Color.Lerp(color,new Color(1f,.78f,.34f,.9f),Mathf.Pow(1f-r,12f));
                // Dark keyline and warm inner rim stay legible on both bright and dark terrain.
                float stroke = Mathf.Clamp01((.032f-edge)*half);
                float highlight = Mathf.Clamp01((.012f-Mathf.Abs(edge-.017f))*half);
                color = Color.Lerp(color,new Color(.39f,.015f,.04f,.79f),stroke);
                color = Color.Lerp(color,Color.Lerp(new Color(1f,.91f,.55f,1f),
                    new Color(1f,.36f,.20f,1f),zone*.5f),highlight);
            }
            color.a *= Mathf.Clamp01((1f-r)*half);
            pixels[y * size + x] = color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        var sprite = Sprite.Create(texture,new Rect(0,0,size,size),Vector2.one*.5f,half,0,SpriteMeshType.FullRect);
        sprite.name = front ? "Blast wave" : "Blast contours";
        return sprite;
    }

    private System.Collections.IEnumerator ShowBlast(float radius)
    {
        var pulse = new GameObject("Pressure wave").AddComponent<SpriteRenderer>();
        pulse.transform.SetParent(transform,false);
        pulse.sprite = wave;
        pulse.sortingLayerID = art.sortingLayerID;
        pulse.sortingOrder = art.sortingOrder + 1;
        art.sprite = damageBands;
        transform.rotation = Quaternion.identity;
        const float expand = .18f, holdUntil = .63f, duration = 1.05f;
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            float growth = Mathf.Clamp01(t / expand);
            transform.localScale = Vector3.one * (radius * (1f - (1f-growth)*(1f-growth)));
            art.color = new Color(1,1,1,1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(holdUntil,duration,t)));
            pulse.transform.localScale = Vector3.one * Mathf.Lerp(.25f,1f,Mathf.Clamp01(t/.28f));
            pulse.color = new Color(1,1,1,1f-Mathf.InverseLerp(.23f,.42f,t));
            yield return null;
        }
        Destroy(gameObject);
    }
}
