using UnityEngine;

/// <summary>Moves a visible bullet, applies damage to damageable hits, and stops at the first collision.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class BulletProjectile2D : MonoBehaviour
{
    private const float MinimumDirectionSqrMagnitude = 0.0001f;
    private const float DefaultLifetime = 3f;
    private const string UnlitShaderName = "Universal Render Pipeline/2D/Sprite-Unlit-Default";

    [Header("Projectile fallback values")]
    [Min(0.01f)] public float defaultSpeed = 28f;
    [Min(0.01f)] public float defaultRange = 25f;
    public LayerMask defaultCollisionLayers;

    [Header("Visibility")]
    public Color projectileColor = new Color(1f, 0.9f, 0.32f, 1f);
    [Min(0.1f)] public float visualLength = 0.42f;
    [Min(0.02f)] public float visualThickness = 0.14f;
    [Min(0.01f)] public float trailDuration = 0.14f;
    [Min(0.01f)] public float trailWidth = 0.12f;
    [Min(0.01f)] public float impactVisibleDuration = 0.35f;
    [Min(0f)] public float collisionGraceDistance;
    [SerializeField] private Sprite bulletHole;
    private const int MarkLimit = 96;
    private static readonly System.Collections.Generic.Queue<SpriteRenderer> marks = new(MarkLimit);
    public bool logProjectileDebug;
    public string sortingLayerName = "Player";
    public int sortingOrder = 5;

    private Vector2 direction;
    private float speed;
    private float remainingDistance;
    private float remainingLifetime;
    private float travelledDistance;
    private float impactDamage;
    private float impactStagger;
    private float criticalChance;
    private float criticalMultiplier = 1f;
    private float shotPower = 1f;
    private LayerMask collisionLayers;
    private Transform ownerRoot;
    private SpriteRenderer spriteRenderer;
    private TrailRenderer trailRenderer;
    private Material runtimeUnlitMaterial;
    private bool isInitialized;

    /// <summary>Launches this projectile with damage, critical-hit settings, weapon impact power, stagger impact, and collision filtering.</summary>
    public void Initialize(Vector2 travelDirection, float travelSpeed, float maximumDistance, LayerMask layers, Transform owner, float damageAmount, float staggerImpactAmount, float criticalChanceAmount, float criticalDamageMultiplier, float shotPowerAmount)
    {
        if (travelDirection.sqrMagnitude < MinimumDirectionSqrMagnitude)
        {
            travelDirection = Vector2.right;
        }

        EnsureVisuals();
        direction = travelDirection.normalized;
        speed = Mathf.Max(0.01f, travelSpeed > 0f ? travelSpeed : defaultSpeed);
        remainingDistance = Mathf.Max(0.01f, maximumDistance > 0f ? maximumDistance : defaultRange);
        remainingLifetime = Mathf.Min(DefaultLifetime, remainingDistance / speed + 0.25f);
        travelledDistance = 0f;
        collisionLayers = layers.value == 0 ? defaultCollisionLayers : layers;
        ownerRoot = owner;
        impactDamage = Mathf.Max(0f, damageAmount);
        impactStagger = Mathf.Max(0f, staggerImpactAmount);
        criticalChance = Mathf.Clamp01(criticalChanceAmount);
        criticalMultiplier = Mathf.Max(1f, criticalDamageMultiplier);
        shotPower = Mathf.Max(0f, shotPowerAmount);
        transform.right = direction;
        spriteRenderer.enabled = true;
        spriteRenderer.color = projectileColor;
        if (trailRenderer != null)
        {
            trailRenderer.Clear();
            trailRenderer.emitting = true;
        }

        isInitialized = true;
    }

    private void Awake()
    {
        if (defaultCollisionLayers.value == 0)
        {
            defaultCollisionLayers = LayerMask.GetMask("Ground", "Wall");
        }

        EnsureVisuals();
    }

    private void EnsureVisuals()
    {
        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }

        transform.localScale = new Vector3(visualLength, visualThickness, 1f);
        spriteRenderer.color = projectileColor;
        spriteRenderer.sortingLayerName = sortingLayerName;
        spriteRenderer.sortingOrder = sortingOrder;
        spriteRenderer.enabled = true;

        Shader unlitShader = Shader.Find(UnlitShaderName);
        if (unlitShader != null && (runtimeUnlitMaterial == null || runtimeUnlitMaterial.shader != unlitShader))
        {
            if (runtimeUnlitMaterial != null)
            {
                Destroy(runtimeUnlitMaterial);
            }

            runtimeUnlitMaterial = new Material(unlitShader);
            spriteRenderer.material = runtimeUnlitMaterial;
        }

        if (trailRenderer == null)
        {
            trailRenderer = GetComponent<TrailRenderer>();
            if (trailRenderer == null)
            {
                trailRenderer = gameObject.AddComponent<TrailRenderer>();
            }
        }

        trailRenderer.time = trailDuration;
        trailRenderer.startWidth = trailWidth;
        trailRenderer.endWidth = trailWidth * 0.15f;
        trailRenderer.startColor = new Color(1f, .73f, .26f, .72f);
        trailRenderer.endColor = new Color(projectileColor.r, projectileColor.g, projectileColor.b, 0f);
        trailRenderer.alignment = LineAlignment.View;
        trailRenderer.textureMode = LineTextureMode.Stretch;
        trailRenderer.sortingLayerName = sortingLayerName;
        trailRenderer.sortingOrder = sortingOrder - 1;
        trailRenderer.emitting = false;

        if (runtimeUnlitMaterial != null)
        {
            trailRenderer.material = runtimeUnlitMaterial;
        }
        else if (spriteRenderer.sharedMaterial != null)
        {
            trailRenderer.material = spriteRenderer.sharedMaterial;
        }
    }

    private void Update()
    {
        if (!isInitialized)
        {
            return;
        }

        remainingLifetime -= Time.deltaTime;
        if (remainingLifetime <= 0f || remainingDistance <= 0f || speed <= 0f)
        {
            FinishProjectile();
            return;
        }

        Vector3 startPosition = transform.position;
        float stepDistance = Mathf.Min(speed * Time.deltaTime, remainingDistance);
        bool mayCollide = travelledDistance >= collisionGraceDistance;
        if (mayCollide)
        {
            RaycastHit2D[] hits = Physics2D.RaycastAll(startPosition, direction, stepDistance, collisionLayers);
            System.Array.Sort(hits, (left, right) => left.distance.CompareTo(right.distance));

            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D hitCollider = hits[i].collider;
                if (hitCollider == null || IsOwnedByShooter(hitCollider.transform))
                {
                    continue;
                }

                transform.position = hits[i].point;
                MarkSurface(hits[i]);
                ApplyDamage(hitCollider, hits[i].point);
                if (logProjectileDebug)
                {
                    Debug.Log($"[BulletProjectile2D] Projectile stopped by {hitCollider.name} after travelling {travelledDistance + hits[i].distance:F2} world units.", this);
                }

                FinishProjectile();
                return;
            }
        }

        transform.position = startPosition + (Vector3)(direction * stepDistance);
        travelledDistance += stepDistance;
        remainingDistance -= stepDistance;
        if (logProjectileDebug && travelledDistance <= stepDistance + 0.0001f)
        {
            Debug.Log($"[BulletProjectile2D] Projectile moving {direction} at {speed:F1} units/second.", this);
        }
    }

    private void MarkSurface(RaycastHit2D hit)
    {
        var surface = hit.collider;
        if (!bulletHole || surface.isTrigger || hit.fraction <= 0 ||
            (surface.gameObject.layer != LayerMask.NameToLayer("Wall") &&
             surface.gameObject.layer != LayerMask.NameToLayer("Ground"))) return;
        var id = surface.GetComponentInParent<SurfaceIdentifier>();
        if (id && (id.SurfaceType == SurfaceType.Water || id.SurfaceType == SurfaceType.Snow ||
                   id.SurfaceType == SurfaceType.Mud || id.SurfaceType == SurfaceType.Grass)) return;

        // Keep the crater centre inside the solid, even on sloped edges.
        var point = hit.point - hit.normal * .055f;
        if (!surface.OverlapPoint(point)) point = hit.point - hit.normal * .008f;
        foreach (var old in marks)
            if (old && old.transform.parent == surface.transform &&
                ((Vector2)old.transform.position - point).sqrMagnitude < .0016f) return;

        SpriteRenderer mark = marks.Count >= MarkLimit ? marks.Dequeue() : null;
        if (!mark) mark = new GameObject("Bullet hole").AddComponent<SpriteRenderer>();
        var t = mark.transform;
        t.SetParent(null, true);
        if (mark.gameObject.scene != surface.gameObject.scene)
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(mark.gameObject, surface.gameObject.scene);
        mark.gameObject.layer = surface.gameObject.layer;
        float variation = Mathf.Repeat(point.x * 17.31f + point.y * 43.81f, 1f);
        t.SetPositionAndRotation(new Vector3(point.x, point.y, surface.transform.position.z),
            Quaternion.Euler(0, 0, variation * 360f));
        t.localScale = Vector3.one * ((.16f + .055f * variation) / bulletHole.bounds.size.x);
        t.SetParent(surface.transform, true);
        mark.sprite = bulletHole;
        var wall = surface.GetComponentInParent<Renderer>();
        mark.sortingLayerID = wall ? wall.sortingLayerID : SortingLayer.NameToID("Ground");
        mark.sortingOrder = wall ? wall.sortingOrder + 2 : 8;
        marks.Enqueue(mark);
    }

    private void FinishProjectile()
    {
        isInitialized = false;
        spriteRenderer.enabled = false;
        if (trailRenderer != null)
        {
            trailRenderer.emitting = false;
        }

        Destroy(gameObject, Mathf.Max(impactVisibleDuration, trailDuration));
    }

    private bool IsOwnedByShooter(Transform hitTransform)
    {
        return ownerRoot != null && (hitTransform == ownerRoot || hitTransform.IsChildOf(ownerRoot));
    }

    private void ApplyDamage(Collider2D hitCollider, Vector2 hitPoint)
    {
        MonoBehaviour[] components = hitCollider.GetComponentsInParent<MonoBehaviour>(true);
        IDamageable2D damageable = null;
        IHitReactionReceiver2D hitReaction = null;
        PlayerHealth playerHealth = null;
        for (int i = 0; i < components.Length; i++)
        {
            if (playerHealth == null && components[i] is PlayerHealth playerHealthComponent)
            {
                playerHealth = playerHealthComponent;
            }

            if (damageable == null && components[i] is IDamageable2D damageableComponent)
            {
                damageable = damageableComponent;
            }

            if (hitReaction == null && components[i] is IHitReactionReceiver2D reactionComponent)
            {
                hitReaction = reactionComponent;
            }

            if (damageable != null && hitReaction != null && playerHealth != null)
            {
                break;
            }
        }

        if (playerHealth != null && playerHealth.IsInvulnerable)
        {
            return;
        }

        if (damageable == null || impactDamage <= 0f)
        {
            return;
        }

        HitRegionMarker regionMarker = HitRegionMarker.FindAtHitPoint(hitCollider, damageable, hitPoint);
        CharacterHitRegion hitRegion = regionMarker != null ? regionMarker.Region : CharacterHitRegion.Torso;
        float regionDamageMultiplier = regionMarker != null ? regionMarker.DamageMultiplier : 1f;
        EnemyHealth targetHealth = damageable as EnemyHealth;
        if (hitRegion == CharacterHitRegion.Head && targetHealth &&
            targetHealth.TryGetComponent<EnemyPartRig>(out var gear) && gear.BreakHelmet(direction))
        {
            targetHealth.GetComponent<CharacterStagger>()?.ReceiveHitReaction(impactStagger, hitPoint, direction, hitRegion);
            return;
        }
        CombatHitData hitData = new CombatHitData(
            impactDamage,
            regionDamageMultiplier,
            criticalChance,
            criticalMultiplier,
            hitRegion,
            hitPoint,
            direction,
            targetHealth != null ? targetHealth.CurrentHealth : 0f,
            targetHealth != null ? targetHealth.MaximumHealth : 0f);

        if (hitData.FinalDamage <= 0f)
        {
            return;
        }

        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] is IHitRegionDamageReceiver2D regionDamageReceiver)
            {
                regionDamageReceiver.ReceiveHitRegionDamage(hitData);
            }
        }

        if (targetHealth != null)
        {
            targetHealth.ReceiveDamage(hitData, shotPower, EnemyHealth.ImpactKind.Bullet);
        }
        else
        {
            damageable.ReceiveDamage(hitData.FinalDamage, hitPoint, direction);
        }

        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] is IHitReactionReceiver2D hitReactionReceiver)
            {
                hitReactionReceiver.ReceiveHitReaction(impactStagger, hitPoint, direction, hitRegion);
            }
        }
    }

    private void OnDestroy()
    {
        if (runtimeUnlitMaterial != null)
        {
            Destroy(runtimeUnlitMaterial);
        }
    }
}
