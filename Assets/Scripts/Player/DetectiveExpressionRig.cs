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
    public DetectiveCutoutRig body;
    private Rigidbody2D movement;
    private Player player;
    private PlayerRagdoll2D fall;
    private PlayerMeleeAttackController melee;
    private Transform grip, supportPalm;
    private Vector3 gripRestScale, supportRestScale, supportRestPosition;
    private Quaternion supportRestRotation;
    private float blinkClock;
    private float nextBlink = 2.4f;

    private Vector3 gripRestPosition;
    private Quaternion gripRestRotation;

    private void Awake()
    {
        movement = GetComponent<Rigidbody2D>();
        player = GetComponentInParent<Player>();
        fall = GetComponentInParent<PlayerRagdoll2D>();
        melee = GetComponentInParent<PlayerMeleeAttackController>();
        if (mainHandLayers == null || mainHandLayers.Length < 3 || !mainHandLayers[2])
            return;
        grip = mainHandLayers[2].transform;
        gripRestPosition = grip.localPosition;
        gripRestRotation = grip.localRotation;
        gripRestScale = grip.localScale;
        if (farHandLayers != null && farHandLayers.Length > 3 && farHandLayers[3])
        {
            supportPalm = farHandLayers[3].transform;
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
        bool bracing = fall && fall.IsBracingForImpact;
        bool closed = eyes == EyePose.Closed ||
            (eyes == EyePose.AutoBlink && (fatal || bracing || blinkClock >= nextBlink));
        Show(eyeLayers, closed ? 1 : 0);
        Show(farEyeLayers, closed ? 1 : 0);
        MouthPose expression = fatal ? MouthPose.Closed : bracing && mouthLayers != null &&
            mouthLayers.Length > 2 && mouthLayers[2] ? MouthPose.Teeth : mouth;
        Show(mouthLayers, (int)expression);
        var weapon = body && body.weapons ? body.weapons.CurrentWeapon : null;
        bool held = weapon && body.heldSocket && weapon.transform.parent == body.heldSocket;
        bool support = held && !body.weapons.HasFallGrip && weapon.IsSupportHandActive(body.weapons.IsAiming,
            movement && Mathf.Abs(movement.linearVelocity.x) > .1f);
        bool pistol = held && weapon.Definition &&
            weapon.Definition.ammunitionType == WeaponDefinition.AmmunitionType.Pistol;
        if (supportPalm)
        {
            if (pistol && support && farHand == HandPose.Automatic)
                FitPistolHand(supportPalm, supportRestScale, weapon.transform, 1.19f, 4f, new Vector2(.050f, .008f));
            else
            {
                supportPalm.localScale = supportRestScale;
                supportPalm.SetLocalPositionAndRotation(supportRestPosition, supportRestRotation);
            }
        }
        if (grip) grip.localScale = gripRestScale;
        if (grip && held && weapon.MainGrip && mainHand == HandPose.Automatic)
        {
            if (pistol)
            {
                FitPistolHand(grip, gripRestScale, weapon.transform, 1.10f, 2f, new Vector2(.050f, .009f));
            }
            else
            {
                grip.rotation = weapon.transform.rotation;
                Vector3 center = weapon.MainGrip.position + weapon.transform.TransformVector(new Vector3(.012f, -.012f));
                grip.position = grip.parent.position + Vector3.ClampMagnitude(center - grip.parent.position, .055f);
            }
        }
        else if (grip)
        {
            grip.SetLocalPositionAndRotation(gripRestPosition, gripRestRotation);
        }
        HandPose nearPose = held ? HandPose.Grip : HandPose.Open;
        HandPose farPose = support ? HandPose.Support : HandPose.Open;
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

    // Both sprites pivot at the centre of the palm. Pin the painted cuff to the
    // wrist after applying scale and aim, including when the rig faces left.
    private static void FitPistolHand(Transform art, Vector3 restScale, Transform pistol,
        float size, float angle, Vector2 cuffToPalm)
    {
        art.localScale = new Vector3(restScale.x * size, restScale.y * size, restScale.z);
        art.rotation = pistol.rotation * Quaternion.Euler(0f, 0f, angle);
        art.position = art.parent.position + art.TransformVector(cuffToPalm);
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
