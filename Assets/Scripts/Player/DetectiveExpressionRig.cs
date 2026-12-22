using UnityEngine;

// Select the visible layers after IK but before SpriteSkin deforms enabled renderers at +10.
[DefaultExecutionOrder(6)]
public sealed class DetectiveExpressionRig : MonoBehaviour
{
    public enum HandPose { Automatic, Open, Fist, Grip, Support }
    public enum EyePose { AutoBlink, Open, Closed }
    public enum MouthPose { Closed, Speaking, Teeth }

    public EyePose eyes;
    public MouthPose mouth;
    public HandPose mainHand, farHand;
    public SpriteRenderer[] eyeLayers, mouthLayers, mainHandLayers, farHandLayers;
    public SpriteRenderer[] farEyeLayers;
    [SerializeField] private WeaponHoldController weapons;
    private Rigidbody2D movement;
    private Player player;
    private PlayerRagdoll2D fall;
    private PlayerHitStagger stagger;
    private PlayerMeleeAttackController melee;
    private Transform grip, supportPalm;
    private SpriteRenderer supportArt;
    private Sprite openPalm;
    private int supportOrder;
    private Color supportColor;
    private Vector3 gripRestScale, supportRestScale, supportRestPosition;
    private Quaternion supportRestRotation;
    private float blinkClock;
    private PlayerGrenadeController grenades;
    private PlayerMinePlacement mines;
    private float nextBlink = 2.4f;

    private Vector3 gripRestPosition;
    private Quaternion gripRestRotation;

    private void Awake()
    {
        movement = GetComponent<Rigidbody2D>();
        player = GetComponentInParent<Player>();
        grenades = GetComponentInParent<PlayerGrenadeController>();
        mines = GetComponentInParent<PlayerMinePlacement>();
        fall = GetComponentInParent<PlayerRagdoll2D>();
        stagger = GetComponentInParent<PlayerHitStagger>();
        melee = GetComponentInParent<PlayerMeleeAttackController>();
        if (mainHandLayers == null || mainHandLayers.Length < 3 || !mainHandLayers[2])
            return;
        grip = mainHandLayers[2].transform;
        gripRestPosition = grip.localPosition;
        gripRestRotation = grip.localRotation;
        gripRestScale = grip.localScale;
        if (farHandLayers != null && farHandLayers.Length > 3 && farHandLayers[3])
        {
            supportArt = farHandLayers[3];
            openPalm = supportArt.sprite;
            supportOrder = supportArt.sortingOrder;
            supportColor = supportArt.color;
            supportPalm = supportArt.transform;
            supportRestScale = supportPalm.localScale;
            supportRestPosition = supportPalm.localPosition;
            supportRestRotation = supportPalm.localRotation;
        }
    }

    private void LateUpdate()
    {
        blinkClock += Time.deltaTime;
        if (blinkClock >= nextBlink + .115f)
        {
            blinkClock = 0f;
            nextBlink = 3.25f + Mathf.Sin(Time.time * 2.31f);
        }
        bool fatal = fall && fall.IsFatalFall;
        bool bracing = (fall && fall.IsBracingForImpact) || (stagger && stagger.IsFlinching);
        bool closed = eyes == EyePose.Closed ||
            (eyes == EyePose.AutoBlink && (fatal || bracing || blinkClock >= nextBlink));
        Show(eyeLayers, closed ? 1 : 0);
        Show(farEyeLayers, closed ? 1 : 0);
        MouthPose expression = fatal ? MouthPose.Closed : bracing && mouthLayers != null &&
            mouthLayers.Length > 2 && mouthLayers[2] ? MouthPose.Teeth : mouth;
        Show(mouthLayers, (int)expression);
        var weapon = weapons ? weapons.CurrentWeapon : null;
        bool held = weapon && weapons.IsWeaponInHand;
        bool support = held && !weapons.HasFallGrip && weapon.IsSupportHandActive(weapons.IsAiming,
            movement && Mathf.Abs(movement.linearVelocity.x) > .1f);
        bool pistol = held && weapon.Definition &&
            weapon.Definition.ammunitionType == WeaponDefinition.AmmunitionType.Pistol;
        if (supportPalm)
        {
            if (pistol && support && farHand == HandPose.Automatic)
            {
                // Cup the magazine with curled fingers, behind the weapon but above the coat.
                if (farHandLayers[1]) supportArt.sprite = farHandLayers[1].sprite;
                supportArt.sortingOrder = 15;
                supportArt.color = supportColor * new Color(.83f, .8f, .77f);
                FitPistolHand(supportPalm, supportRestScale, weapon.SupportGrip,
                    1.06f, 85f, new Vector2(.082f, .025f), new Vector2(.004f, -.038f));
            }
            else RestoreSupport();
        }
        if (grip && held && mainHand == HandPose.Automatic)
        {
            if (pistol)
                FitPistolHand(grip, gripRestScale, weapon.MainGrip,
                    1.10f, -3f, new Vector2(.052f, .015f), new Vector2(.050f, .009f));
            else
            {
                grip.localScale = gripRestScale;
                grip.rotation = weapon.transform.rotation;
                Vector3 center = weapon.MainGrip.position + weapon.transform.TransformVector(new Vector3(.012f, -.012f));
                grip.position = grip.parent.position + Vector3.ClampMagnitude(center - grip.parent.position, .055f);
            }
        }
        else RestoreGrip();
        HandPose nearPose = held ? HandPose.Grip : HandPose.Open;
        HandPose farPose = support ? HandPose.Support : HandPose.Open;
        if (mines && mines.Holding) nearPose = HandPose.Fist;
        if (grenades && grenades.Holding)
        {
            nearPose = HandPose.Fist;
            if (grenades.Pulling) farPose = HandPose.Fist;
        }
        if (melee && melee.IsPunching)
            nearPose = farPose = HandPose.Fist;
        else if (player && player.IsOnLadder && player.ActiveLadder)
        {
            // Each hand releases for the first ten frames of its 24-frame cycle.
            float phase = player.LadderCyclePhase;
            nearPose = LadderHand(phase);
            farPose = LadderHand(Mathf.Repeat(phase + .5f, 1f));
        }
        Show(mainHandLayers, Resolve(mainHand, nearPose));
        Show(farHandLayers, Resolve(farHand, farPose));
    }

    private void RestoreSupport()
    {
        if (!supportPalm) return;
        supportArt.sprite = openPalm;
        supportArt.sortingOrder = supportOrder;
        supportArt.color = supportColor;
        supportPalm.localScale = supportRestScale;
        supportPalm.SetLocalPositionAndRotation(supportRestPosition, supportRestRotation);
    }

    private void RestoreGrip()
    {
        if (!grip) return;
        grip.localScale = gripRestScale;
        grip.SetLocalPositionAndRotation(gripRestPosition, gripRestRotation);
    }

    private void OnDisable()
    {
        RestoreSupport();
        RestoreGrip();
    }

    // Lock the painted fingers to the grip. During draw and reload, keep the cuff
    // with its sleeve until the wrist reaches the weapon.
    private static void FitPistolHand(Transform art, Vector3 restScale, Transform anchor,
        float size, float angle, Vector2 palm, Vector2 cuffToPalm)
    {
        art.localScale = new Vector3(restScale.x * size, restScale.y * size, restScale.z);
        art.rotation = anchor.rotation * Quaternion.Euler(0f, 0f, angle);
        Vector3 seated = art.parent.position + art.TransformVector(cuffToPalm);
        art.position = seated + Vector3.ClampMagnitude(anchor.TransformPoint(palm) - seated, .068f);
    }

    private static HandPose LadderHand(float phase) =>
        phase > 1f / 24f && phase < 10f / 24f ? HandPose.Open : HandPose.Fist;

    private static int Resolve(HandPose selected, HandPose automatic) =>
        (int)(selected == HandPose.Automatic ? automatic : selected) - 1;

    private static void Show(SpriteRenderer[] layers, int selected)
    {
        if (layers == null) return;
        for (int i = 0; i < layers.Length; i++)
            if (layers[i] && layers[i].enabled != (i == selected))
                layers[i].enabled = i == selected;
    }
}
