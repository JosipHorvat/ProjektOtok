using UnityEngine;

[DefaultExecutionOrder(3)]
public sealed class PlayerMinePlacement : MonoBehaviour
{
    private Player player;
    private MineKneelPose pose;
    private ItemInstance placing;
    private Vector2 destination, normal;
    private float elapsed;
    private bool placed;
    public bool IsPlacing => placing != null;
    private PlayerItemInventory owner;
    private ItemInstance selected;
    private SpriteRenderer ghost;
    private SpriteRenderer held;
    private float draw, ready, stride;
    public bool Holding => held && held.enabled;
    private readonly Collider2D[] nearby = new Collider2D[16];
    public bool Equipped => selected != null;

    private void Awake()
    {
        player = GetComponent<Player>();
        owner = GetComponent<PlayerItemInventory>();
        ghost = new GameObject("Placement preview").AddComponent<SpriteRenderer>();
        ghost.transform.SetParent(transform,false);
        ghost.enabled = false;
        held = new GameObject("Mine in palm").AddComponent<SpriteRenderer>();
        held.transform.SetParent(transform,false);
        held.sortingOrder = 17; // Above the sleeve and behind the near fingers.
        held.enabled = false;
    }

    private void OnEnable()
    {
        owner.Changed += Refresh;
        Refresh(owner);
    }

    private void OnDisable()
    {
        owner.Changed -= Refresh;
        ghost.enabled = false;
        held.enabled = false;
        draw = ready = 0f;
        placing = null;
        pose?.Restore();
    }

    private void Refresh(PlayerItemInventory inventory)
    {
        selected = null;
        var items = inventory.Inventory.Items;
        for (int i=0; i<items.Count; i++)
            if (items[i].IsEquipped && items[i].Definition is DeployableDefinition)
            {
                selected = items[i];
                break;
            }
        if (selected == null)
        {
            ghost.enabled = held.enabled = false;
            draw = ready = 0f;
        }
    }

    private void Update() => pose?.Restore();

    private void LateUpdate()
    {
        ghost.enabled = false;
        held.enabled = false;
        var input = player.InputReader;
        if (!input || input.HasRangedWeapon || input.IsMeleeAttackCommitted || player.IsOnLadder ||
            player.IsGameplayMovementLocked || player.stateMachine.CurrentState == player.quickStepState)
        {
            placing = null;
            draw = ready = 0f;
            return;
        }
        if (IsPlacing)
        {
            AdvancePlacement();
            return;
        }
        if (selected == null) return;
        var data = (DeployableDefinition)selected.Definition;
        if (!data.DeployedPrefab || !data.DeployedPrefab.TryGetComponent<SpriteRenderer>(out var art)) return;
        pose ??= new MineKneelPose(player);
        held.sprite = art.sprite;
        held.sortingLayerID = art.sortingLayerID;
        draw = Mathf.MoveTowards(draw,1f,Time.deltaTime*6.5f);
        ready = Mathf.MoveTowards(ready,input.FocusAimHeld ? 1f : 0f,Time.deltaTime*8f);
        float motion = Mathf.Clamp01(player.AnimationNormalizedLocomotionSpeed);
        stride += Time.deltaTime * Mathf.Lerp(2.7f,12f,motion);
        pose.Carry(Mathf.SmoothStep(0,1,draw),ready,Mathf.Sin(stride)*(.32f+motion));
        ShowInPalm(0f);
        if (!input.FocusAimHeld) return;
        var bounds = player.BodyCollider.bounds;
        Vector2 feet = new Vector2(bounds.center.x,bounds.min.y);
        float dx = player.facingDir * Mathf.Min(1f,data.PlacementRange);
        if (input.AimUsesGamepad)
        {
            if (input.HasGamepadAimInput) dx = input.AimInput.x * data.PlacementRange;
        }
        else if (Camera.main)
        {
            var cam = Camera.main;
            var cursor = input.AimInput;
            dx = cam.ScreenToWorldPoint(new Vector3(cursor.x,cursor.y,
                Mathf.Abs(cam.transform.position.z-transform.position.z))).x - feet.x;
        }
        if (Mathf.Abs(dx) > .15f) player.SetFacingDirection(dx < 0 ? -1 : 1);
        // Keep the preview within a kneeling arm's reach even on a slope.
        float range = data.PlacementRange;
        dx = Mathf.Clamp(dx,-range,range);
        Vector2 candidate = feet + Vector2.right * dx;
        var floor = Physics2D.Raycast(candidate + Vector2.up * .7f,Vector2.down,1.4f,player.whatIsGround);
        if (floor && Mathf.Abs(dx) > range * floor.normal.y)
        {
            dx = Mathf.Sign(dx) * range * floor.normal.y;
            candidate = feet + Vector2.right * dx;
            floor = Physics2D.Raycast(candidate + Vector2.up * .7f,Vector2.down,1.4f,player.whatIsGround);
        }
        Vector2 point = floor ? floor.point : candidate;
        Vector2 up = floor ? floor.normal : Vector2.up;
        bool valid = floor && player.HasGroundContact && up.y >= .8f &&
            Mathf.Abs(dx) >= bounds.extents.x + .26f && Vector2.Distance(feet,point) <= data.PlacementRange + .01f &&
            !Physics2D.Linecast(bounds.center,point + up * .13f,player.whatIsGround) && IsClear(point,up);
        ghost.sprite = art.sprite;
        ghost.sortingLayerID = art.sortingLayerID;
        ghost.sortingOrder = 35;
        ghost.transform.SetPositionAndRotation(point,FloorRotation(up));
        float alpha = .72f + .12f*Mathf.Sin(Time.time*8f);
        ghost.color = valid ? new Color(.38f,1f,.48f,alpha) : new Color(1f,.18f,.15f,alpha);
        ghost.enabled = true;
        if (!valid || !input.FireThrowPressedThisFrame) return;
        placing = selected;
        placed = false;
        destination = point;
        normal = up;
        elapsed = 0;
        player.SetHorizontalVelocity(0);
        input.ConsumeJumpBuffer();
        input.ClearQuickStepInput();
    }

    private Quaternion FloorRotation(Vector2 up) =>
        Quaternion.FromToRotation(Vector3.up,up) * transform.rotation;

    private void ShowInPalm(float release)
    {
        // The deployed sprite pivots at its base. Ease that base onto the floor
        // as the wrist turns, keeping the visible item continuous until contact.
        Vector3 palm = pose.Palm + pose.Wrist * new Vector3(.075f,-.062f,0);
        Quaternion tilt = pose.Wrist;
        if (release > 0f)
        {
            palm = Vector3.Lerp(palm,destination,release);
            tilt = Quaternion.Slerp(tilt,FloorRotation(normal),release);
        }
        held.transform.SetPositionAndRotation(palm,tilt);
        float scale = Mathf.Lerp(.84f,1f,release);
        held.transform.localScale = Vector3.one * scale;
        held.color = new Color(1f,1f,1f,IsPlacing ? 1f : Mathf.Clamp01(draw*2f));
        held.enabled = true;
    }

    private void AdvancePlacement()
    {
        const float contact = .38f;
        var bounds = player.BodyCollider.bounds;
        Vector2 feet = new Vector2(bounds.center.x,bounds.min.y);
        var data = (DeployableDefinition)placing.Definition;
        if (!player.HasGroundContact || (!placed && (selected != placing ||
            Vector2.Distance(feet,destination) > data.PlacementRange + .16f)))
        {
            placing = null;
            return;
        }

        elapsed += Time.deltaTime;
        if (elapsed >= .68f && placed)
        {
            placing = null;
            return;
        }
        if (!placed) elapsed = Mathf.Min(contact,elapsed);
        pose.Apply(feet,destination,normal,elapsed);
        if (placed) return;
        var rotation = FloorRotation(normal);
        float release = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.275f,contact,elapsed));
        ShowInPalm(release);
        if (elapsed < contact) return;
        held.enabled = false;
        var ground = Physics2D.Raycast(destination + normal*.08f,-normal,.16f,player.whatIsGround);
        if (!ground || !IsClear(destination,normal) ||
            Physics2D.Linecast(bounds.center,destination+normal*.13f,player.whatIsGround) ||
            !owner.Inventory.TryConsumeEquipment(placing))
        {
            placing = null;
            return;
        }
        placed = true;
        draw = ready = 0f;
        Instantiate(data.DeployedPrefab,destination,rotation);
    }

    private bool IsClear(Vector2 point, Vector2 up)
    {
        var tangent = Vector2.Perpendicular(up) * .17f;
        for (int side=-1; side<=1; side+=2)
            if (!Physics2D.Raycast(point + tangent * side + up*.07f,-up,.14f,player.whatIsGround)) return false;
        var filter = new ContactFilter2D { useTriggers = true };
        int count = Physics2D.OverlapCircle(point+up*.09f,.24f,filter,nearby);
        for (int i=0; i<count; i++)
            if (nearby[i].GetComponent<PressureMine>() || nearby[i].GetComponent<EnemyHealth>()) return false;
        return count < nearby.Length;
    }
}
