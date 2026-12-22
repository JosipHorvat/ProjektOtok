using UnityEngine;

// After the IK solve (-10), before hand art (6) and SpriteSkin deformation (10).
[DefaultExecutionOrder(2)]
public sealed class PlayerGrenadeController : MonoBehaviour
{
    [SerializeField] private Transform[] arms;
    private readonly Quaternion[] previous = new Quaternion[6];
    private Transform chest, abdomen;
    private Quaternion chestBase, abdomenBase;
    private float focus, grip, strength;
    private bool aimedThrow;
    private Player player;
    private PlayerItemInventory owner;
    private SpriteRenderer held;
    private GrenadeArc arc;
    private ItemInstance throwing;
    private float elapsed, nextThrow;
    private bool released, posed;
    private Vector2 direction;
    private const float Release = .43f;

    public ItemInstance Equipped { get; private set; }
    public bool Holding => Equipped != null && (throwing == null || !released) && !player.IsGameplayMovementLocked && !player.IsOnLadder &&
        !player.InputReader.IsMeleeAttackCommitted && player.stateMachine.CurrentState != player.quickStepState;
    public bool Pulling => throwing != null && elapsed >= .085f && elapsed < .22f;

    private void Awake()
    {
        chest = arms[0].parent.parent;
        abdomen = chest.parent;
        player = GetComponent<Player>();
        owner = GetComponent<PlayerItemInventory>();
        held = new GameObject("Held throwable").AddComponent<SpriteRenderer>();
        held.transform.SetParent(arms[2], false);
        held.transform.localPosition = new Vector3(.122f,.048f,0);
        held.transform.localScale = Vector3.one * .72f;
        held.sortingLayerID = -749520561;
        held.sortingOrder = 17;
        arc = new GrenadeArc(transform, held);
    }

    private void OnEnable()
    {
        owner.Changed += SelectItem;
        SelectItem(owner);
    }

    private void SelectItem(PlayerItemInventory inventory)
    {
        Equipped = null;
        var items = inventory.Inventory.Items;
        for (int i = 0; i < items.Count; i++)
            if (items[i].IsEquipped && items[i].Definition is ThrowableWeaponDefinition)
            {
                Equipped = items[i];
                break;
            }
    }

    private void OnDisable()
    {
        owner.Changed -= SelectItem;
        Restore();
        held.enabled = false;
        arc.Hide();
        throwing = null;
    }

    // Undo only the procedural layer before the Animator samples the next frame.
    private void Update() => Restore();

    private void Restore()
    {
        if (!posed) return;
        for (int i = 0; i < arms.Length; i++) arms[i].localRotation = previous[i];
        chest.localRotation = chestBase;
        abdomen.localRotation = abdomenBase;
        posed = false;
    }

    private Vector2 Aim(PlayerInputReader input)
    {
        strength = 11f;
        Vector2 fallback = new Vector2(player.facingDir, .62f).normalized;
        if (!input.FocusAimHeld) return fallback;
        Vector2 aim = input.AimInput;
        if (input.AimUsesGamepad)
        {
            if (aim.sqrMagnitude < .04f) return fallback;
            strength = Mathf.Lerp(4, 12, Mathf.InverseLerp(.2f,1,aim.magnitude));
            return aim.normalized;
        }

        var cam = Camera.main;
        if (!cam) return fallback;
        Vector3 cursor = cam.ScreenToWorldPoint(new Vector3(aim.x, aim.y,
            Mathf.Abs(cam.transform.position.z - transform.position.z)));
        Vector2 delta = cursor - arms[0].position;
        if (delta.sqrMagnitude < .04f) return fallback;

        // Solve for a point under the cursor, allowing for the extended arm at release.
        float flight = Mathf.Clamp(.32f + delta.magnitude * .065f, .34f, 1.12f);
        Vector2 travel = delta + Vector2.up * (.5f * GrenadeFlight.Gravity * flight * (flight + Time.fixedDeltaTime));
        strength = Mathf.Clamp((travel.magnitude - Reach) / flight, 1.5f, 12f);
        return travel.sqrMagnitude > .001f ? travel.normalized : fallback;
    }

    private float Reach => Vector3.Distance(arms[0].position, arms[1].position)
                         + Vector3.Distance(arms[1].position, arms[2].position) + .122f;

    private void LateUpdate()
    {
        held.enabled = false;
        var input = player.InputReader;
        if (input == null || player.IsGameplayMovementLocked || player.IsOnLadder ||
            player.stateMachine.CurrentState == player.quickStepState || input.IsMeleeAttackCommitted ||
            input.HasRangedWeapon || (throwing != null && !released && throwing != Equipped))
        {
            arc.Hide();
            throwing = null;
            grip = focus = 0;
            return;
        }
        if (throwing == null && Equipped == null)
        {
            arc.Hide();
            grip = focus = 0;
            return;
        }
        grip = Mathf.MoveTowards(grip,1,Time.deltaTime * 9f);
        focus = Mathf.MoveTowards(focus, (throwing == null ? input.FocusAimHeld : aimedThrow) ? 1 : 0,
            Time.deltaTime * 7f);
        if (throwing == null)
        {
            direction = Aim(input);
            if (Time.time >= nextThrow && input.FireThrowPressedThisFrame)
            {
                aimedThrow = input.FocusAimHeld;
                throwing = Equipped;
                elapsed = 0;
                released = false;
            }
        }
        else
        {
            elapsed += Time.deltaTime;
            if (!released && elapsed > Release) elapsed = Release;
        }

        if (throwing != null && elapsed >= .76f)
        {
            throwing = null;
            if (Equipped == null) return;
        }
        var item = (ThrowableWeaponDefinition)(throwing ?? Equipped).Definition;
        if (Mathf.Abs(direction.x) > .05f && (throwing != null || input.FocusAimHeld))
            player.SetFacingDirection(direction.x < 0 ? -1 : 1);
        float angle = Mathf.Atan2(direction.y, Mathf.Abs(direction.x)) * Mathf.Rad2Deg;
        Pose(throwing == null ? 0 : elapsed, angle);
        held.sprite = throwing != null && elapsed >= .13f ? item.ArmedSprite : item.InventoryIcon;
        held.enabled = throwing == null || !released;
        bool showArc = throwing == null ? input.FocusAimHeld : aimedThrow && !released && elapsed < Release;
        if (!showArc) arc.Hide();
        if (!showArc && (throwing == null || released || elapsed < Release)) return;
        Vector2 speed = direction * strength;
        Vector2 origin = arms[0].position;
        float reach = Reach;
        var wall = GrenadeFlight.Sweep(origin, direction, reach, player.whatIsGround);
        origin += direction * (wall ? Mathf.Max(0, wall.distance - .01f) : reach);
        if (showArc)
        {
            arc.Draw(origin, speed, player.whatIsGround, GrenadeFlight.Fuse(item));
            return;
        }
        released = true;
        held.enabled = false;
        if (!owner.Inventory.TryConsumeThrowable(throwing))
        {
            throwing = null;
            return;
        }
        GrenadeFlight.Launch(item, origin, speed, player.whatIsGround);
        nextThrow = Time.time + item.UseCooldown;
    }

    private void Pose(float t, float angle)
    {
        for (int i = 0; i < arms.Length; i++) previous[i] = arms[i].localRotation;
        chestBase = chest.localRotation;
        abdomenBase = abdomen.localRotation;
        posed = true;
        float pull = Ease(t,0,.115f);
        float wind = Ease(t,.155f,.32f);
        float drive = Ease(t,.265f,Release);
        float swing = Ease(t,.315f,Release);
        float follow = Ease(t,Release,.54f);
        float recover = Ease(t,.54f,.76f);
        float ready = focus * (1 - pull);
        float weight = grip * (1 - recover);
        float lean = ready * (4 - angle * .09f) + pull * 4 - wind * 18 + drive * 25 + follow * 7;
        abdomen.localRotation *= Quaternion.Euler(0,0,-lean * .38f * weight);
        chest.localRotation *= Quaternion.Euler(0,0,-lean * .62f * weight);

        // Cock the near arm, lead with the elbow, then let the wrist follow through.
        float upper = Mathf.Lerp(-55,-27 + angle * .25f,ready);
        float lower = Mathf.Lerp(24,56 + angle * .26f,ready);
        upper = Mathf.Lerp(Mathf.Lerp(upper,-14,pull),-155,wind);
        lower = Mathf.Lerp(Mathf.Lerp(lower,44,pull),99,wind);
        upper = Mathf.Lerp(upper,-228,Ease(t,.27f,.34f));
        upper = Mathf.Lerp(upper,angle-360,Ease(t,.34f,Release));
        Rotate(0,upper - follow * 32,weight);
        Rotate(1,Mathf.Lerp(lower,angle,swing)-follow*48,weight);
        Rotate(2,Mathf.Lerp(lower-15*wind,angle,swing)-follow*56,weight);

        // Sight with the free arm, reach for the ring, then counterbalance the throw.
        float point = Mathf.Clamp(angle,-47,62);
        float balance = Mathf.Max(ready, wind);
        Rotate(3,Mathf.Lerp(point-18,-83,drive),balance*weight);
        Rotate(4,Mathf.Lerp(point+12,-42,drive),balance*weight);
        Rotate(5,Mathf.Lerp(point+5,-55,drive),balance*weight);
        float support = pull * (1 - Ease(t,.19f,.30f));
        if (support > 0) PullPin(support, Ease(t,.13f,.21f));
    }

    private void PullPin(float weight, float pull)
    {
        // Aim the far palm at the ring using the animated shoulder as the pivot.
        Vector3 ring = held.transform.TransformPoint(new Vector3(-.07f,.09f,0));
        Vector2 delta = transform.InverseTransformDirection(ring - arms[3].position);
        delta += new Vector2(.19f,.08f) * pull;
        float a = Vector3.Distance(arms[3].position, arms[4].position);
        float b = Vector3.Distance(arms[4].position, arms[5].position) + .08f;
        float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a-b)+.001f, a+b-.001f);
        float axis = Mathf.Atan2(delta.y,delta.x) * Mathf.Rad2Deg;
        float elbow = axis - Mathf.Acos(Mathf.Clamp((a*a+d*d-b*b)/(2*a*d),-1,1)) * Mathf.Rad2Deg;
        float wrist = axis + Mathf.Acos(Mathf.Clamp((b*b+d*d-a*a)/(2*b*d),-1,1)) * Mathf.Rad2Deg;
        Rotate(3,elbow,weight);
        Rotate(4,wrist,weight);
        Rotate(5,wrist,weight);
    }

    private static float Ease(float t, float a, float b) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

    private void Rotate(int index, float angle, float weight)
    {
        Quaternion target = transform.rotation * Quaternion.Euler(0,0,angle);
        arms[index].rotation = Quaternion.Slerp(arms[index].rotation,target,weight);
    }
}
