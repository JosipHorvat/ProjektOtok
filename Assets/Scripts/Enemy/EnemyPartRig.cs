using UnityEngine;

// Keep the named renderers used by the hit and severing systems. The artist
// can edit each child anchor independently without modifying the animation.
[DefaultExecutionOrder(12)]
public sealed class EnemyPartRig : MonoBehaviour
{
    [System.Serializable]
    public struct Part
    {
        public Transform anchor;
        public SpriteRenderer art;
        public SpriteRenderer parentPart;
    }

    public Part[] parts;
    public SpriteRenderer helmet;
    public Sprite brokenHelmet;
    public SpriteRenderer pickaxe;
    public GameObject droppedPickaxe;
    [Header("Impact particles")]
    [SerializeField] private Shader particleShader;
    [SerializeField] private Material directionalBlood;
    [SerializeField] private Material radialBlood;
    [SerializeField] private ParticleSystem bloodJet;
    [SerializeField] private ParticleSystem bloodSplash;
    [SerializeField, Range(0, 2)] private float bloodIntensity = 1;
    [SerializeField, Range(0, 2)] private float sporeIntensity = 1;
    [Header("Impact audio")]
    [SerializeField] private UnityEngine.Audio.AudioMixerGroup effectsBus;
    [SerializeField] private AudioClip[] impacts;
    [SerializeField] private AudioClip[] splashes;
    [SerializeField, Range(0, 1)] private float impactVolume = .7f;
    private AudioSource hitSound, spraySound;
    private int impactIndex;
    private float nextImpactSound;

    private AudioSource ImpactSource()
    {
        var channel = gameObject.AddComponent<AudioSource>();
        channel.playOnAwake = false;
        channel.outputAudioMixerGroup = effectsBus;
        channel.spatialBlend = .65f;
        channel.dopplerLevel = 0;
        channel.rolloffMode = AudioRolloffMode.Linear;
        channel.minDistance = 9;
        channel.maxDistance = 24;
        return channel;
    }

    private void PlayImpact(bool heavy)
    {
        if (!Application.isPlaying || impactVolume <= 0 || Time.time < nextImpactSound ||
            impacts == null || impacts.Length == 0) return;
        nextImpactSound = Time.time + .06f;
        if (!hitSound) hitSound = ImpactSource();
        if (!spraySound) spraySound = ImpactSource();
        var clip = impacts[impactIndex % impacts.Length];
        hitSound.pitch = (heavy ? .74f : .91f) + .043f * (impactIndex % 4);
        if (clip) hitSound.PlayOneShot(clip, impactVolume);
        if (splashes != null && splashes.Length > 0)
        {
            var wet = splashes[impactIndex % splashes.Length];
            spraySound.pitch = heavy ? .91f : 1.16f;
            if (wet) spraySound.PlayOneShot(wet, impactVolume * (heavy ? .78f : .48f));
        }
        impactIndex++;
    }

    private EnemyHealth health;
    private EnemyLimbCondition2D limbs;
    private EnemyLimbVisuals2D wounds;
    private Collider2D body;
    private float nextSpore;
    private SpriteRenderer exposedWound;
    private EnemyMeleeAttack melee;
    private EnemyPatrolMovement movement;
    private Transform wrist;
    private float carryWeight, appliedAngle;
    private Animator animator;
    private float chaseBlend;
    private Vector3 gripPosition;
    private Quaternion gripRotation;
    private bool gripAdjusted;
    private static readonly int Chasing = Animator.StringToHash("IsChasing");

    private void Update() => RestoreGrip();

    private void RestoreGrip()
    {
        if (wrist && appliedAngle != 0f) wrist.Rotate(0, 0, -appliedAngle);
        if (gripAdjusted && pickaxe)
            pickaxe.transform.SetLocalPositionAndRotation(gripPosition, gripRotation);
        gripAdjusted = false;
        appliedAngle = 0f;
    }

    private void PoseGrip()
    {
        if (!wrist || !pickaxe || !pickaxe.enabled || !pickaxe.gameObject.activeInHierarchy || !health || health.IsDead) return;
        bool swinging = melee && melee.IsAttacking;
        float target = swinging ? 0f : movement && movement.IsKnockedDown ? movement.RiseProgress : 1f;
        carryWeight = Mathf.MoveTowards(carryWeight, target, Time.deltaTime * (swinging ? 12f : 5f));
        // Lift the whole grip only when the head hangs near the boots.
        float angle = -Mathf.Sign(wrist.lossyScale.x) * pickaxe.transform.eulerAngles.z;
        float lift = Mathf.Clamp(Mathf.DeltaAngle(112f, angle) * .76f, 0, 42) * carryWeight;
        appliedAngle = lift * .2f;
        wrist.Rotate(0, 0, appliedAngle);

        // The chase clip points the forearm forward. Pivot the handle inside
        // the closed palm so the butt clears the sleeve without bending the wrist.
        bool chasing = animator && animator.runtimeAnimatorController && animator.GetBool(Chasing);
        chaseBlend = Mathf.MoveTowards(chaseBlend, chasing ? 1f : 0f, Time.deltaTime * 5f);
        float tilt = lift - appliedAngle + 43f * Mathf.SmoothStep(0f, 1f, chaseBlend) * carryWeight;
        if (tilt <= 0f) return;
        Transform tool = pickaxe.transform;
        gripPosition = tool.localPosition;
        gripRotation = tool.localRotation;
        Vector3 palm = gripPosition - gripRotation * Vector3.up * (.13f * tool.localScale.y);
        Quaternion rotation = Quaternion.AngleAxis(tilt, Vector3.forward);
        tool.SetLocalPositionAndRotation(palm + rotation * (gripPosition - palm), rotation * gripRotation);
        gripAdjusted = true;
    }

    private void OnEnable()
    {
        MinerParticles.EnsurePool(this, particleShader, directionalBlood, radialBlood);
        health = GetComponent<EnemyHealth>();
        melee = GetComponentInChildren<EnemyMeleeAttack>(true);
        movement = GetComponent<EnemyPatrolMovement>();
        animator = GetComponentInChildren<Animator>(true);
        wrist = pickaxe ? pickaxe.transform.parent : null;
        carryWeight = 1f;
        body = GetComponent<Collider2D>();
        limbs = GetComponent<EnemyLimbCondition2D>();
        wounds = GetComponentInChildren<EnemyLimbVisuals2D>(true);
        if (limbs) limbs.LimbLost += OnSever;
        health.ImpactVisuals += OnDamage;
        health.Died += DropTool;
    }

    private void OnDisable()
    {
        Swing(false);
        RestoreGrip();
        if (limbs) limbs.LimbLost -= OnSever;
        if (!health) return;
        health.ImpactVisuals -= OnDamage;
        health.Died -= DropTool;
    }

    private TrailRenderer bladeTrail;
    private Transform bleedingMark;
    private float bleedUntil, nextDrip;

    private void StartBleeding(Transform bone, SpriteRenderer skin, Vector2 point)
    {
        bleedingMark = MinerParticles.Marks(this)?.Wound(bone, skin, point);
        bleedUntil = Time.time + 1.65f;
        nextDrip = Time.time + .21f;
    }

    internal void Swing(bool active)
    {
        if (!pickaxe || !pickaxe.enabled) active = false;
        if (active && !bladeTrail) bladeTrail = MinerParticles.BladeTrail(pickaxe);
        if (!bladeTrail || bladeTrail.emitting == active) return;
        if (active) bladeTrail.Clear();
        bladeTrail.emitting = active;
    }

    private void BulletWound(CharacterHitRegion region, Vector2 hit)
    {
        if (bloodIntensity <= 0 || !health || health.IsDead) return;
        string first = "Torso", second = "pelvis";
        switch (region)
        {
            case CharacterHitRegion.Head: first = second = "Head"; break;
            case CharacterHitRegion.LeftArm:
            case CharacterHitRegion.WeaponArm: first = "HandLTop"; second = "HandLBot"; break;
            case CharacterHitRegion.RightArm: first = "ArmRTop"; second = "ArmRBot"; break;
            case CharacterHitRegion.LeftLeg:
            case CharacterHitRegion.RightLeg:
                bool left = region == CharacterHitRegion.LeftLeg;
                Transform boot = null;
                foreach (var p in parts)
                    if (p.art && p.art.name == (left ? "LegLBot" : "LegRBot")) boot = p.anchor;
                if (!boot || !animator) return;
                var top = animator.transform.Find(left ? "LegLTop" : "LegRTop");
                if (!top) return;
                Transform shin = boot.parent.parent;
                StampSegment(top.GetComponent<SpriteRenderer>(), shin.parent, shin, boot.parent, hit);
                return;
        }
        Part nearest = default;
        float best = float.PositiveInfinity;
        foreach (var p in parts)
        {
            if (!p.art || !p.anchor || !p.art.enabled || (p.art.name != first && p.art.name != second)) continue;
            float distance = ((Vector2)p.anchor.position - hit).sqrMagnitude;
            if (distance < best) { nearest = p; best = distance; }
        }
        if (!nearest.anchor) return;
        Vector2 centre = nearest.anchor.position;
        Vector2 mark = centre + Vector2.ClampMagnitude(hit - centre, first == "Torso" ? .127f : .064f);
        StartBleeding(nearest.anchor, nearest.art, mark);
    }

    private void StampSegment(SpriteRenderer skin, Transform thigh, Transform knee, Transform ankle, Vector2 hit)
    {
        Vector2 a = Closest(thigh.position, knee.position, hit);
        Vector2 b = Closest(knee.position, ankle.position, hit);
        bool upper = (hit - a).sqrMagnitude < (hit - b).sqrMagnitude;
        StartBleeding(upper ? thigh : knee, skin, upper ? a : b);
    }

    private static Vector2 Closest(Vector2 start, Vector2 end, Vector2 hit)
    {
        Vector2 line = end - start;
        float t = Vector2.Dot(hit - start, line) / Mathf.Max(.0001f, line.sqrMagnitude);
        return start + line * Mathf.Clamp(t, .14f, .86f);
    }

    private float nextStain;
    private int severFrame = -1;

    private void OnDamage(float amount, Vector2 point, Vector2 direction,
        CharacterHitRegion? region, EnemyHealth.ImpactKind kind)
    {
        bool fatal = health.CurrentHealth <= 0;
        Vector2 centre = body && body.enabled ? body.bounds.center : transform.position;
        if (fatal)
            MinerParticles.Emit(this, MinerParticles.Kind.Spore, centre, Vector2.up, Mathf.RoundToInt(24 * sporeIntensity));

        // Limb damage is resolved before health. Don't stack a second burst on the stump.
        if (severFrame == Time.frameCount) return;
        PlayImpact(amount >= 30 || fatal);
        if (bloodIntensity <= 0) return;
        if ((point - centre).sqrMagnitude > 1.44f) point = centre;
        Vector2 axis = direction.sqrMagnitude > .001f ? direction.normalized : Vector2.up;
        if (kind == EnemyHealth.ImpactKind.Punch)
        {
            MinerParticles.Emit(this, MinerParticles.Kind.Blood, point, axis, 1);
            return;
        }

        bool bullet = kind == EnemyHealth.ImpactKind.Bullet;
        bool blade = kind == EnemyHealth.ImpactKind.Blade;
        bool head = region == CharacterHitRegion.Head;
        bool leg = region == CharacterHitRegion.LeftLeg || region == CharacterHitRegion.RightLeg;
        bool heavy = fatal || head || (!blade && amount >= 38);
        if (bullet && region.HasValue)
        {
            bleedingMark = null;
            BulletWound(region.Value, point);
            if (bleedingMark) point = bleedingMark.position;
        }
        // A stab sheds blood on withdrawal. Projectiles carry it along their flight path.
        if (blade) axis = -axis;
        axis.y += (head ? .22f : leg ? -.32f : blade ? -.18f : .04f) * Mathf.Abs(axis.x);
        axis.Normalize();
        float strength = Mathf.Sqrt(bloodIntensity) * (blade ? .53f : .78f) *
            (heavy ? 1.28f : leg ? .86f : 1f);
        int drops = Mathf.Clamp(Mathf.RoundToInt((heavy ? 9 : 6) * strength), 1, 13);
        MinerParticles.Emit(this, MinerParticles.Kind.Blood, point, axis, drops);
        if (bullet) MinerParticles.Emit(this, MinerParticles.Kind.Blood, point, -axis, 1);
        MinerParticles.Spray(this, point, axis, strength, blade ? null : bloodJet, heavy ? bloodSplash : null);
        if (fatal || Time.time >= nextStain)
        {
            nextStain = Time.time + .23f;
            MinerParticles.Marks(this)?.Splatter(point, axis, strength, heavy && !blade);
        }
    }

    private void OnSever(EnemyLimbCondition2D condition, EnemyLimbCondition2D.Limb limb)
    {
        PlayImpact(true);
        exposedWound = wounds ? wounds.GetPart(limb) : null;
        if (!exposedWound) return;
        severFrame = Time.frameCount;
        Vector2 point = exposedWound.transform.position;
        Vector2 outward = body ? point - (Vector2)body.bounds.center : Vector2.up;
        MinerParticles.Emit(this, MinerParticles.Kind.Blood, point, outward, Mathf.RoundToInt(10 * Mathf.Sqrt(bloodIntensity)));
        MinerParticles.Emit(this, MinerParticles.Kind.Spore, point, outward, Mathf.RoundToInt(12 * sporeIntensity));
        if (bloodIntensity > 0)
        {
            float strength = 1.32f * Mathf.Sqrt(bloodIntensity);
            MinerParticles.Spray(this, point, outward, strength, bloodJet, bloodSplash);
            MinerParticles.Marks(this)?.Splatter(point, outward, strength, true);
        }
        nextSpore = Time.time + .6f;
    }

    private void LateUpdate()
    {
        if (bleedingMark && Time.time < bleedUntil && Time.time >= nextDrip)
        {
            nextDrip = Time.time + .28f;
            if (bleedingMark.IsChildOf(transform) && bleedingMark.GetComponent<MeshRenderer>().enabled)
                MinerParticles.Emit(this, MinerParticles.Kind.Drip, bleedingMark.position, Vector2.down, 1);
        }
        if (exposedWound && exposedWound.enabled && !health.IsDead && Time.time >= nextSpore && sporeIntensity > 0)
        {
            MinerParticles.Emit(this, MinerParticles.Kind.Spore, exposedWound.transform.position, Vector2.up, 1);
            nextSpore = Time.time + .65f / sporeIntensity;
        }
        PoseGrip();
        foreach (var part in parts)
        {
            if (!part.art || !part.anchor) continue;
            if (part.parentPart && !part.parentPart.enabled) part.art.enabled = false;
            if (part.art.enabled)
                part.art.transform.SetPositionAndRotation(part.anchor.position, part.anchor.rotation);
        }
    }

    public bool BreakHelmet(Vector2 direction)
    {
        if (!helmet || !helmet.enabled || !health || health.IsDead) return false;
        Vector2 crown = helmet.bounds.center;
        MinerParticles.Emit(this, MinerParticles.Kind.Metal, crown, direction, 9);
        MinerParticles.Emit(this, MinerParticles.Kind.Spark, crown, -direction, 13);
        helmet.enabled = false;
        var debris = new GameObject("Broken helmet");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(debris, gameObject.scene);
        debris.layer = LayerMask.NameToLayer("Ignore Raycast");
        debris.transform.SetPositionAndRotation(helmet.transform.position, helmet.transform.rotation);
        debris.transform.localScale = helmet.transform.lossyScale;
        var art = debris.AddComponent<SpriteRenderer>();
        art.sprite = brokenHelmet;
        art.sortingLayerID = helmet.sortingLayerID;
        art.sortingOrder = helmet.sortingOrder;
        var body = debris.AddComponent<Rigidbody2D>();
        body.linearVelocity = new Vector2(direction.x * 2f, 3f);
        body.angularVelocity = -360f * direction.x;
        var box = debris.AddComponent<BoxCollider2D>();
        box.includeLayers = LayerMask.GetMask("Ground");
        box.excludeLayers = ~box.includeLayers.value;
        if (Application.isPlaying) Destroy(debris, 6f);
        GetComponent<EnemyHitFlinch2D>()?.PlayFlinch(CharacterHitRegion.Head, direction);
        return true;
    }

    public void ThrowTool(Vector2 target, float damage)
    {
        var tool = DetachTool();
        if (tool) tool.AddComponent<MinerPickaxeFlight>().Launch(target, damage);
    }

    private void DropTool() => DetachTool();

    private GameObject DetachTool()
    {
        if (!pickaxe || !pickaxe.enabled || !pickaxe.gameObject.activeInHierarchy || !droppedPickaxe) return null;
        Swing(false);
        pickaxe.enabled = false;
        var drop = Instantiate(droppedPickaxe, pickaxe.transform.position, pickaxe.transform.rotation);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(drop, gameObject.scene);
        if (Application.isPlaying) Destroy(drop, 15f);
        return drop;
    }
}
