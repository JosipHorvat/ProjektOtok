using UnityEngine;

// World-space bursts stay behind as the player runs, turns or changes weapon.
[DisallowMultipleComponent, RequireComponent(typeof(Player))]
public sealed class PlayerEffects : MonoBehaviour
{
    [SerializeField] private Shader shader;
    [SerializeField] private Texture2D clouds, flare, flame;
    [SerializeField, Range(0, 2)] private float dust = 1.35f;
    [SerializeField, Range(1, 2)] private float runBoost = 1.55f;
    [SerializeField, Range(0, 2)] private float smoke = 1;
    [SerializeField, Range(0, 2)] private float flash = 1;
    private enum Layer { Dust, Grit, Smoke, Glow, Flame, Splash }
    private readonly ParticleSystem[] emitters = new ParticleSystem[(int)Layer.Splash + 1];
    private readonly Material[] materials = new Material[(int)Layer.Splash + 1];
    private Player player;
    private float lastRollX, nextStep;
    private uint seed = 12763;

    private float Roll()
    {
        seed = unchecked(seed * 1664525u + 1013904223u);
        return (seed >> 8) / 16777216f;
    }

    private void OnEnable()
    {
        player = GetComponent<Player>();
        player.JumpTakeoff += Jump;
        player.Landed += Land;
        player.QuickStepAnimationRequested += Dodge;
    }

    private void OnDisable()
    {
        if (player)
        {
            player.JumpTakeoff -= Jump;
            player.Landed -= Land;
            player.QuickStepAnimationRequested -= Dodge;
        }
        foreach (var ps in emitters) if (ps) ps.Clear(false);
    }

    private void OnDestroy()
    {
        foreach (var m in materials)
            if (m)
            {
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
            }
    }

    private ParticleSystem Create(Layer layer)
    {
        int i = (int)layer;
        bool cloud = layer == Layer.Dust || layer == Layer.Smoke;
        var go = new GameObject("FX " + layer);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        var mat = materials[i] = new Material(shader);
        mat.mainTexture = cloud || layer == Layer.Splash ? clouds : layer == Layer.Flame ? flame : flare;
        renderer.sharedMaterial = mat;
        renderer.sortingLayerName = "Player";
        renderer.sortingOrder = layer == Layer.Dust ? -2 : 1101 + i;
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = 96;
        main.startSize3D = true;
        main.gravityModifier = layer == Layer.Splash ? 1f : layer == Layer.Grit ? .68f : 0f;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;
        if (cloud || layer == Layer.Splash)
        {
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = sheet.numTilesY = 2;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, .999f);
        }
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, cloud
            ? AnimationCurve.EaseInOut(0,.35f,1,1.28f) : AnimationCurve.EaseInOut(0,1,1,.12f));
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[]{new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1)},
            new[]{new GradientAlphaKey(1,cloud ? .12f : .32f), new GradientAlphaKey(0,1)});
        fade.color = gradient;
        ps.Play(false);
        return ps;
    }

    private void Puff(Layer layer, Vector2 position, Vector2 velocity, Color tint,
        float width, float height, float life, float angle = 0)
    {
        if (!shader || width <= 0 || tint.a <= 0) return;
        int i = (int)layer;
        if (!emitters[i]) emitters[i] = Create(layer);
        emitters[i].Emit(new ParticleSystem.EmitParams {
            position = position, velocity = velocity, startColor = tint,
            startSize3D = new Vector3(width, height, 1), startLifetime = life, rotation = angle
        }, 1);
    }

    public void Footstep()
    {
        if (!isActiveAndEnabled || Time.time < nextStep || !player.rb || !player.HasGroundContact || player.IsOnLadder) return;
        float speed = player.rb.linearVelocity.x;
        if (Mathf.Abs(speed) < .35f) return;
        nextStep = Time.time + .085f;
        float run = Mathf.InverseLerp(.5f, 1f, player.AnimationNormalizedLocomotionSpeed);
        float power = Mathf.Lerp(.38f, 1.05f, Mathf.InverseLerp(1.6f, 5f, Mathf.Abs(speed)));
        Ground(-Mathf.Sign(speed), power * Mathf.Lerp(1f, runBoost, run));
    }

    private void Jump() => Ground(0, 1.15f);
    private void Land(float speed)
    {
        if (speed > 1.3f) Ground(0, Mathf.Lerp(.55f,1.65f,Mathf.InverseLerp(1.3f,12,speed)));
    }

    private void Dodge(PlayerDefensiveAction action)
    {
        lastRollX = transform.position.x;
        bool roll = action == PlayerDefensiveAction.ForwardTumble;
        Ground(roll ? -player.facingDir : player.facingDir, roll ? 1f : 1.28f);
    }

    private void LateUpdate()
    {
        if (player.stateMachine == null || player.stateMachine.CurrentState != player.quickStepState ||
            player.ActiveDefensiveAction != PlayerDefensiveAction.ForwardTumble || !player.HasGroundContact) return;
        float dx = transform.position.x - lastRollX;
        if (Mathf.Abs(dx) < .34f) return;
        lastRollX = transform.position.x;
        if (Mathf.Abs(dx) < 1.5f) Ground(-Mathf.Sign(dx), .54f);
    }

    private void Ground(float side, float power)
    {
        if (dust <= 0 || !player.BodyCollider || !player.BodyCollider.enabled) return;
        var b = player.BodyCollider.bounds;
        var origin = new Vector2(b.center.x + side * b.extents.x * .48f,b.min.y + .28f);
        var hit = gameObject.scene.GetPhysicsScene2D().Raycast(origin,Vector2.down,.62f,player.whatIsGround);
        if (!hit || hit.normal.y < .35f) return;
        var id = hit.collider.GetComponentInParent<SurfaceIdentifier>();
        var surface = id ? id.SurfaceType : SurfaceType.Default;
        bool water = surface == SurfaceType.Water;
        bool mud = surface == SurfaceType.Mud;
        Color tint = new Color(.86f, .86f, .86f, .51f);
        Vector2 tangent = new(hit.normal.y,-hit.normal.x);
        int count = Mathf.CeilToInt(power * dust * (side == 0 ? 6 : 4));
        for (int i = 0; i < count; i++)
        {
            float sign = side == 0 ? (i % 2 == 0 ? -1 : 1) : side;
            Vector2 along = tangent * sign;
            Vector2 pos = hit.point + hit.normal * .03f + along * Roll() * .065f;
            if (water || mud)
            {
                float lift = (water ? 1.3f : .85f) + Roll() * (water ? 1.24f : .8f);
                float size = water ? .032f + Roll() * .046f : .052f + Roll() * .064f;
                Vector2 velocity = along * (.45f + Roll() * (water ? 1.95f : 1.1f)) + hit.normal * lift;
                Color liquid = water ? new Color(.72f,.91f,1f,.88f) : new Color(.36f,.21f,.12f,.96f);
                Puff(Layer.Splash, pos, velocity, liquid, size, size * (water ? 1.8f : 1.05f),
                    2f * lift / 9.81f, -Vector2.SignedAngle(Vector2.up, velocity));
                continue;
            }
            float w = (.21f + Roll() * .245f) * Mathf.Sqrt(power);
            Puff(Layer.Dust,pos,along * (.53f + Roll() * power) + hit.normal * (.17f + Roll() * .43f),
                tint,w,w*.72f,.28f+Roll()*.19f,-Vector2.SignedAngle(Vector2.right,tangent));
            Puff(Layer.Grit,pos,along * (.48f + Roll() * 1.6f) + hit.normal * (.6f + Roll() * .85f),
                tint,.105f,.09f,.18f + Roll() * .14f);
        }
    }

    public bool Shot(Vector2 muzzle, Vector2 direction, bool rifle)
    {
        if (!isActiveAndEnabled || !shader || !clouds || !flare || !flame) return false;
        float angle = -Mathf.Atan2(direction.y,direction.x) * Mathf.Rad2Deg;
        float length = (rifle ? .84f : .61f) * (.88f + Roll() * .24f) * flash;
        Puff(Layer.Glow,muzzle,Vector2.zero,new Color(1,.53f,.12f,.88f),length,length,.096f);
        Puff(Layer.Flame,muzzle + direction * length * .31f,direction * .7f,
            new Color(1,.58f,.12f,1),length,length*.57f,.081f,angle);
        Puff(Layer.Glow,muzzle + direction * length * .22f,Vector2.zero,
            new Color(1,.96f,.71f,1),length*1.72f,length*.48f,.069f,angle);
        for (int i=0;i<(rifle ? 2 : 3);i++)
        {
            Vector2 v = direction * (.23f + Roll() * .56f) + Vector2.up * (.35f + Roll() * .46f);
            float w = (.18f + .17f * Roll()) * smoke;
            Puff(Layer.Smoke,muzzle + direction * (.04f+i*.055f),v,
                new Color(.83f,.8f,.73f,rifle ? .29f : .39f),w,w*.86f,.36f+Roll()*.27f,Roll()*360);
        }
        return true;
    }
}