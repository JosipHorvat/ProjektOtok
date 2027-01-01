using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

// Environmental marks and body wounds use separate budgets. Recycle the oldest
// stain instead of changing the map tiles or allocating an object for every drop.
internal sealed class MinerStains
{
    private readonly MeshRenderer[] stains = new MeshRenderer[192];
    private readonly MeshRenderer[] wounds = new MeshRenderer[64];
    private readonly Renderer[] owners = new Renderer[64];
    internal void HideMissingParts()
    {
        for (int i=0; i<wounds.Length; i++)
            if (wounds[i] && wounds[i].enabled && (!owners[i] || !owners[i].enabled))
                wounds[i].enabled = false;
    }

    private readonly List<Tilemap> backgrounds = new();
    private readonly MaterialPropertyBlock block = new();
    private readonly Material material;
    private readonly Mesh quad;
    private readonly Scene scene;
    private int nextStain, nextWound;
    private readonly int ground = LayerMask.GetMask("Ground", "Wall");

    internal MinerStains(Scene area, Material shared)
    {
        scene = area;
        material = shared;
        quad = new Mesh { name = "Blood decal" };
        quad.vertices = new[] { new Vector3(-.5f,-.5f), new Vector3(-.5f,.5f),
            new Vector3(.5f,.5f), new Vector3(.5f,-.5f) };
        quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        quad.triangles = new[] { 0,1,2,0,2,3 };
        foreach (var root in scene.GetRootGameObjects())
            foreach (var map in root.GetComponentsInChildren<Tilemap>(true))
                if (map.gameObject.layer == LayerMask.NameToLayer("Background")) backgrounds.Add(map);
    }

    internal void Dispose()
    {
        if (!quad) return;
        if (Application.isPlaying) Object.Destroy(quad);
        else Object.DestroyImmediate(quad);
    }

    private void Stamp(Transform parent, Renderer layer, Vector2 position, Vector2 size, float angle, int style, float edge = 0)
    {
        bool hole = style == 7;
        var entries = hole ? wounds : stains;
        int slot = hole ? nextWound : nextStain;
        if (hole) nextWound = (slot + 1) % entries.Length;
        else nextStain = (slot + 1) % entries.Length;
        var mark = entries[slot];
        if (!mark)
        {
            var obj = new GameObject(hole ? "Bullet wound" : "Blood stain");
            SceneManager.MoveGameObjectToScene(obj, scene);
            obj.AddComponent<MeshFilter>().sharedMesh = quad;
            mark = entries[slot] = obj.AddComponent<MeshRenderer>();
            mark.sharedMaterial = material;
        }
        if (hole) owners[slot] = layer;
        mark.enabled = true;
        mark.sortingLayerID = layer ? layer.sortingLayerID : SortingLayer.NameToID("Ground");
        mark.sortingOrder = layer ? layer.sortingOrder + 1 : 5;
        block.SetFloat("_Style", style);
        block.SetFloat("_Edge", edge);
        block.SetFloat("_Seed", Roll()*100f);
        block.SetFloat("_Born", Time.time);
        mark.SetPropertyBlock(block);
        var t = mark.transform;
        t.SetParent(null, false);
        t.SetPositionAndRotation(new Vector3(position.x, position.y, parent.position.z), Quaternion.Euler(0,0,angle));
        t.localScale = new Vector3(size.x, size.y, 1);
        t.SetParent(parent, true);
    }

    internal Transform Wound(Transform bone, SpriteRenderer skin, Vector2 point)
    {
        if (!bone || !skin || !skin.enabled) return null;
        float size = .098f + .012f * (nextWound % 4);
        int index = nextWound;
        Stamp(bone, skin, point, Vector2.one * size, nextWound * 113f, 7);
        return wounds[index].transform;
    }

    // Short ballistic sweeps keep fragments off the gameplay collision layers.
    private struct Fragment
    {
        public MeshRenderer art;
        public Vector2 velocity;
        public float spin, age, radius;
        public bool bounced, leavePool;
    }

    private readonly Fragment[] fragments = new Fragment[48];
    private int nextFragment;
    private readonly System.Random random = new System.Random();
    private float Roll() => (float)random.NextDouble();

    private void Scatter(Vector2 origin, Vector2 axis, float scale)
    {
        int count = scale > 1.4f ? 3 : 1 + random.Next(2);
        for (int i = 0; i < count; i++)
        {
            ref Fragment f = ref fragments[nextFragment];
            nextFragment = (nextFragment + 1) % fragments.Length;
            if (!f.art)
            {
                var obj = new GameObject("Flesh fragment");
                SceneManager.MoveGameObjectToScene(obj, scene);
                obj.AddComponent<MeshFilter>().sharedMesh = quad;
                f.art = obj.AddComponent<MeshRenderer>();
                f.art.sharedMaterial = material;
                f.art.sortingLayerName = "Enemy";
                f.art.sortingOrder = 20;
            }
            f.art.enabled = true;
            f.bounced = false;
            f.leavePool = i == 0;
            f.age = 0;
            f.radius = (.022f + .029f * Roll()) * Mathf.Sqrt(scale);
            f.velocity = axis * (.65f + 2.1f * Roll()) + Vector2.up * (.65f + Roll() * 1.6f);
            f.spin = (Roll() - .5f) * 950;
            var t = f.art.transform;
            t.SetParent(null, false);
            t.SetPositionAndRotation(origin, Quaternion.Euler(0,0,Roll()*360));
            t.localScale = new Vector3(3.2f*f.radius, 2.2f*f.radius, 1);
            block.SetFloat("_Style", 9);
            block.SetFloat("_Seed", Roll()*80);
            f.art.SetPropertyBlock(block);
        }
    }

    internal void Advance(float dt)
    {
        if (dt <= 0) return;
        var physics = scene.GetPhysicsScene2D();
        for (int i = 0; i < fragments.Length; i++)
        {
            ref Fragment f = ref fragments[i];
            if (!f.art || !f.art.enabled) continue;
            if (f.radius <= 0f) continue;
            f.age += dt;
            var t = f.art.transform;
            f.velocity.y -= 13f * dt;
            Vector2 step = f.velocity * dt;
            var hit = physics.CircleCast(t.position, f.radius, step.normalized, step.magnitude, ground);
            if (!hit)
            {
                t.position += (Vector3)step;
                t.Rotate(0,0,dt * f.spin);
                if (f.age > 2.5f) f.art.enabled = false;
                continue;
            }
            t.position = hit.point + hit.normal * (f.radius + .002f);
            if (hit.normal.y > .45f && (f.bounced || f.velocity.y > -1.6f))
            {
                t.position = hit.point + hit.normal * (f.radius * .53f);
                t.rotation = Quaternion.Euler(0,0,Vector2.SignedAngle(Vector2.up,hit.normal));
                t.localScale = new Vector3(f.radius*3.7f, f.radius*1.65f, 1);
                t.SetParent(hit.collider.transform, true);
                if (f.leavePool) Surface(hit, new Vector2(.32f + Roll() * .24f, .08f), false);
                f.radius = 0;
                continue;
            }
            f.velocity = Vector2.Reflect(f.velocity, hit.normal) * .27f;
            f.spin *= .45f;
            f.bounced = true;
        }
    }

    internal void Splatter(Vector2 point, Vector2 direction, float intensity, bool fragments)
    {
        Vector2 axis = direction.sqrMagnitude > .001f ? direction.normalized : Vector2.up;
        float scale = Mathf.Clamp(intensity, .55f, 1.9f);
        if (fragments) Scatter(point, axis, scale);
        // Keep the spray generous. Leave at most one permanent mark per burst.
        if (scale < 1.4f && Roll() < .33f) return;
        var physics = scene.GetPhysicsScene2D();
        Vector2 ray = (axis + Vector2.Perpendicular(axis) * (Roll() * .38f - .19f)).normalized;
        var side = physics.Raycast(point, ray, 3.8f, ground);
        if (side && Mathf.Abs(side.normal.x) > .6f && Roll() < .48f)
        {
            Surface(side, new Vector2(.31f + .23f*Roll(), .63f + .58f*Roll())*scale, true);
            return;
        }
        float distance = .14f + Roll() * .85f;
        if (side) distance = Mathf.Min(distance, side.distance * .8f);
        Vector2 centre = point + ray * distance;
        if (Roll() < .46f)
        {
            foreach (var map in backgrounds)
            {
                if (!map || !map.isActiveAndEnabled || !map.HasTile(map.WorldToCell(centre))) continue;
                Stamp(map.transform, map.GetComponent<TilemapRenderer>(), centre,
                    new Vector2(.66f + .63f*Roll(), .55f + .52f*Roll())*scale, 0, 5);
                return;
            }
        }
        var floor = physics.Raycast(centre, Vector2.down, 5, ground);
        if (floor && floor.normal.y > .4f)
            Surface(floor, new Vector2(.39f+.55f*Roll(),.09f+.1f*Roll())*scale, false);
    }

    private void Surface(RaycastHit2D hit, Vector2 size, bool wall)
    {
        float angle = Vector2.SignedAngle(Vector2.up, hit.normal);
        if (wall) angle += hit.normal.x > 0 ? 90 : -90;
        float inset = (wall ? size.x : size.y) * .17f;
        Stamp(hit.transform, hit.collider.GetComponent<Renderer>(), hit.point - hit.normal * inset, size, angle, wall ? 5 : 6, wall ? Mathf.Sign(hit.normal.x) : 0);
    }
}
