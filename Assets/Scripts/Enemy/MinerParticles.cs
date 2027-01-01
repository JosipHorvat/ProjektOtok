using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// One bounded set of world-space emitters per scene, shared by every Miner.
public sealed class MinerParticles : MonoBehaviour
{
    internal enum Kind { Blood, Metal, Dust, Spore, Spark, Drip, Directional, Radial }
    private static readonly Dictionary<Scene, MinerParticles> pools = new();
    private readonly ParticleSystem[] systems = new ParticleSystem[(int)Kind.Radial + 1];
    private Material material, directionalBlood, radialBlood;
    private MinerStains stains;
    internal static MinerStains Marks(Component source)
    {
        var pool = GetPool(source);
        return pool ? pool.stains ??= new MinerStains(pool.owner, pool.material) : null;
    }

    internal static void PlayerImpact(Component source, Vector2 point, Vector2 direction)
    {
        Emit(source, Kind.Blood, point, direction, 9);
        Marks(source)?.Splatter(point, direction, 1f, true);
    }

    internal static TrailRenderer BladeTrail(SpriteRenderer axe)
    {
        var pool = GetPool(axe);
        if (!pool) return null;
        var tip = new GameObject("Blade arc");
        tip.transform.SetParent(axe.transform, false);
        tip.transform.localPosition = new Vector3(0, .205f, 0);
        var trail = tip.AddComponent<TrailRenderer>();
        trail.emitting = false;
        trail.time = .145f;
        trail.minVertexDistance = .023f;
        trail.startWidth = .21f;
        trail.endWidth = .012f;
        trail.numCapVertices = 3;
        trail.sharedMaterial = pool.material;
        var block = new MaterialPropertyBlock();
        block.SetFloat("_Style", 8);
        trail.SetPropertyBlock(block);
        trail.sortingLayerID = axe.sortingLayerID;
        trail.sortingOrder = axe.sortingOrder - 1;
        trail.startColor = new Color(1f, .94f, .73f, .87f);
        trail.endColor = new Color(1f, .39f, .11f, 0);
        return trail;
    }
    private Scene owner;
    private uint seed = 12731;

    private void FixedUpdate() => stains?.Advance(Time.fixedDeltaTime);

    private void LateUpdate() => stains?.HideMissingParts();

    private void OnDestroy()
    {
        if (pools.TryGetValue(owner, out var current) && current == this) pools.Remove(owner);
        stains?.Dispose();
        if (material)
        {
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
    }

    // Keep visual variation independent of gameplay rolls.
    private float Sample()
    {
        seed = unchecked(seed * 1664525u + 1013904223u);
        return (seed >> 8) / 16777216f;
    }

    internal static void Emit(Component source, Kind kind, Vector2 point, Vector2 direction, int count)
    {
        if (count <= 0) return;
        var pool = GetPool(source);
        if (pool) pool.Burst(kind, point, direction, count);
    }

    private static MinerParticles GetPool(Component source)
    {
        return source && pools.TryGetValue(source.gameObject.scene, out var pool) ? pool : null;
    }

    internal static void EnsurePool(EnemyPartRig source, Shader shader, Material directional, Material radial)
    {
        if (GetPool(source)) return;
        Scene scene = source.gameObject.scene;
#if UNITY_EDITOR
        if (!Application.isPlaying && !UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(scene)) return;
#endif
        if (!shader || !directional || !radial)
        {
            Debug.LogError("Missing particle shader or blood materials on the Miner rig.", source);
            return;
        }
        var go = new GameObject("Miner particles");
        SceneManager.MoveGameObjectToScene(go, scene);
        var pool = go.AddComponent<MinerParticles>();
        pool.owner = scene;
        pool.material = new Material(shader);
        pool.directionalBlood = directional;
        pool.radialBlood = radial;
        pools[scene] = pool;
    }

    private ParticleSystem Create(Kind kind)
    {
        var go = new GameObject(kind.ToString());
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingLayerName = "Enemy";
        renderer.sortingOrder = kind == Kind.Dust ? -1 : 24;
        var block = new MaterialPropertyBlock();
        block.SetFloat("_Style", kind == Kind.Drip ? 0 : (int)kind);
        renderer.SetPropertyBlock(block);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 640;
        main.gravityModifier = kind == Kind.Spore || kind == Kind.Dust ? 0f : .91f;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        bool cloud = kind == Kind.Dust || kind == Kind.Spore;
        size.size = new ParticleSystem.MinMaxCurve(1f, cloud
            ? AnimationCurve.EaseInOut(0, .35f, 1, 1.3f)
            : AnimationCurve.EaseInOut(0, 1, 1, .12f));
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(1, cloud ? .15f : .62f), new GradientAlphaKey(0, 1) });
        fade.color = gradient;
        if (kind == Kind.Directional || kind == Kind.Radial)
        {
            bool jet = kind == Kind.Directional;
            renderer.sharedMaterial = jet ? directionalBlood : radialBlood;
            renderer.alignment = ParticleSystemRenderSpace.View;
            // The directional texture originates near its lower right corner.
            if (jet) renderer.pivot = new Vector3(-.365f, .365f, 0);
            main.maxParticles = 32;
            main.gravityModifier = 0f;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0, .14f, 5, 5), new Keyframe(.34f, .87f, .5f, .5f), new Keyframe(1, 1, 0, 0)));
        }
        ps.Play();
        return ps;
    }

    internal static void Spray(Component source, Vector2 point, Vector2 direction, float intensity, ParticleSystem jet, ParticleSystem splash)
    {
        if (intensity <= 0) return;
        var pool = GetPool(source);
        if (!pool) return;
        float angle = direction.sqrMagnitude < .001f ? 0 : Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        float scale = Mathf.Clamp(Mathf.Sqrt(intensity), .48f, 1.45f);
        pool.SprayLayer(Kind.Directional, point, 135f - angle + (pool.Sample() - .5f) * 28f,
            scale * (1.42f + pool.Sample() * .32f), jet ? .31f : .22f);
        pool.SprayLayer(Kind.Radial, point, pool.Sample() * 360f, scale * (splash ? .94f : .65f), .21f);
        pool.PlayImpact(jet, point, angle, scale, true);
        pool.PlayImpact(splash, point, angle, scale, false);
    }

    // A hit can outlive its victim. Keep each burst at the impact point.
    private readonly ParticleSystem[] jets = new ParticleSystem[8];
    private readonly ParticleSystem[] splashes = new ParticleSystem[8];
    private int nextJet, nextSplash;

    private void PlayImpact(ParticleSystem prefab, Vector2 point, float angle, float scale, bool directional)
    {
        if (!prefab) return;
        var slots = directional ? jets : splashes;
        int index = (directional ? nextJet++ : nextSplash++) & (slots.Length - 1);
        var effect = slots[index];
        if (!effect)
        {
            var holder = new GameObject(directional ? "Blood jet" : "Blood splash");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            effect = slots[index] = Instantiate(prefab, holder.transform, false);
            // The vendor's auto-destroy and camera effects are not used in this pool.
            foreach (var behaviour in effect.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour) behaviour.enabled = false;
            foreach (var ps in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.loop = false;
                main.playOnAwake = false;
                main.stopAction = ParticleSystemStopAction.None;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.simulationSpeed = .96f;
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(.46f, .012f, .026f, .88f), new Color(.71f, .026f, .038f, .96f));
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                renderer.sortingLayerName = "Enemy";
                renderer.sortingOrder = 32;
                if (renderer.renderMode == ParticleSystemRenderMode.Mesh)
                    renderer.alignment = ParticleSystemRenderSpace.View;
            }
            holder.SetActive(true);
        }
        effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var pivot = effect.transform.parent;
        pivot.SetPositionAndRotation(point, Quaternion.Euler(0, 0, angle) *
            (directional ? Quaternion.Euler(0, 90, 0) : Quaternion.identity));
        pivot.localScale = Vector3.one * (scale * (directional ? .65f : .46f));
        effect.Play(true);
    }

    private void SprayLayer(Kind kind, Vector2 point, float rotation, float size, float life)
    {
        var ps = systems[(int)kind];
        if (!ps) systems[(int)kind] = ps = Create(kind);
        ps.Emit(new ParticleSystem.EmitParams {
            position = point, velocity = Vector3.zero, startColor = Color.white,
            startLifetime = life, startSize = size, rotation = rotation
        }, 1);
    }

    private void Burst(Kind kind, Vector2 point, Vector2 direction, int count)
    {
        var ps = systems[(int)kind];
        if (!ps) systems[(int)kind] = ps = Create(kind);
        if (direction.sqrMagnitude < .001f) direction = Vector2.up;
        direction.Normalize();
        bool smallHit = kind == Kind.Blood && count == 1;
        if (kind != Kind.Drip) count *= kind == Kind.Blood || kind == Kind.Dust ? 3 : 2;
        for (int i = 0; i < count; ++i)
        {
            float t = Sample();
            Vector2 ray = Quaternion.Euler(0, 0, (Sample() - .5f) * (kind == Kind.Blood ? 58f : 112f)) * direction;
            Vector2 spawn = point;
            Vector2 velocity;
            float life, size;
            Color color;
            switch (kind)
            {
                case Kind.Drip:
                    velocity = new Vector2((t-.5f)*.16f, -.34f);
                    size = .034f + .024f*Sample();
                    life = .39f + .12f*t;
                    color = new Color(.53f, .008f, .018f);
                    break;
                case Kind.Dust:
                    float pace = Mathf.InverseLerp(6, 18, count);
                    bool grit = i % 3 == 0;
                    Vector2 normal = new Vector2(-direction.y, direction.x);
                    if (normal.y < 0) normal = -normal;
                    spawn += direction * ((Sample() - .28f) * .19f);
                    velocity = direction * (.11f + t * (.37f + .72f*pace)) +
                        normal * ((grit ? .31f : .07f) + Sample() * (.22f + pace*.22f));
                    size = grit ? .027f + .036f*Sample() : .085f + Sample()*(.13f + .085f*pace);
                    life = grit ? .18f : .21f + .19f*t + .08f*pace;
                    color = Color.Lerp(new Color(.54f,.4f,.27f,.52f), new Color(.93f,.81f,.65f,.38f), t);
                    break;
                case Kind.Spore:
                    velocity = ray * (.15f + t * .62f) + Vector2.up * .39f;
                    size = .055f + Sample() * .11f;
                    life = .68f + t * .87f;
                    color = Color.Lerp(new Color(.82f,.47f,.08f), new Color(1,.93f,.41f), Sample());
                    break;
                case Kind.Metal:
                    velocity = ray * (.9f + 2.8f * t) + Vector2.up * 1.7f;
                    size = .055f + Sample() * .09f;
                    life = .35f + .27f * t;
                    color = Color.Lerp(new Color(.34f,.19f,.11f), new Color(.93f,.62f,.22f), Sample());
                    break;
                case Kind.Spark:
                    velocity = ray * (1.7f + t * 3.2f) + Vector2.up * .5f;
                    size = .065f + Sample() * .11f;
                    life = .11f + .17f * t;
                    color = new Color(1, .39f + Sample() * .54f, .13f);
                    break;
                default:
                    velocity = ray * (1.22f + 3.85f * t) + Vector2.up * (.45f + Sample() * .84f);
                    size = .038f + Sample() * .082f;
                    life = .23f + t * .29f;
                    if (smallHit)
                    {
                        velocity *= .52f;
                        size *= .72f;
                        life *= .58f;
                    }
                    color = Color.Lerp(new Color(.29f,.006f,.015f), new Color(.72f,.025f,.034f), Sample());
                    break;
            }
            ps.Emit(new ParticleSystem.EmitParams {
                position = spawn, velocity = velocity, startColor = color, startSize = size,
                startLifetime = life, rotation = 90f - Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg,
                angularVelocity = kind == Kind.Metal ? (Sample() - .5f) * 1450f : 0f
            }, 1);
        }
    }
}
