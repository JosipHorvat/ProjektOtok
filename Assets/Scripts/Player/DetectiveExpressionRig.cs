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
    private PlayerMeleeAttackController melee;
    private Transform grip;
    private float blinkClock;
    private float nextBlink = 2.4f;

    private Vector3 gripRestPosition;
    private Quaternion gripRestRotation;

    private void Awake()
    {
        movement = GetComponent<Rigidbody2D>();
        player = GetComponentInParent<Player>();
        melee = GetComponentInParent<PlayerMeleeAttackController>();
        if (mainHandLayers == null || mainHandLayers.Length < 3 || !mainHandLayers[2])
            return;
        grip = mainHandLayers[2].transform;
        gripRestPosition = grip.localPosition;
        gripRestRotation = grip.localRotation;
    }

    private void LateUpdate()
    {
        blinkClock += Time.deltaTime;
        if (blinkClock >= nextBlink + .115f)
        {
            blinkClock = 0f;
            nextBlink = 3.25f + Mathf.Sin(Time.time * 2.31f);
        }
        bool closed = eyes == EyePose.Closed || eyes == EyePose.AutoBlink && blinkClock >= nextBlink;
        Show(eyeLayers, closed ? 1 : 0);
        Show(farEyeLayers, closed ? 1 : 0);
        Show(mouthLayers, (int)mouth);
        var weapon = body && body.weapons ? body.weapons.CurrentWeapon : null;
        bool held = weapon && body.heldSocket && weapon.transform.parent == body.heldSocket;
        bool support = held && weapon.IsSupportHandActive(body.weapons.IsAiming,
            movement && Mathf.Abs(movement.linearVelocity.x) > .1f);
        if (grip && held && weapon.MainGrip && mainHand == HandPose.Automatic)
        {
            if (weapon.Definition && weapon.Definition.ammunitionType == WeaponDefinition.AmmunitionType.Pistol)
            {
                // The enlarged grip sprite pivots in the palm. Keep its cuff inside the
                // sleeve and allow only a small correction toward the trigger during IK blends.
                Vector3 palm = grip.parent.position + weapon.transform.TransformVector(new Vector3(.060f, .034f));
                Vector3 target = weapon.MainGrip.position + weapon.transform.TransformVector(new Vector3(.026f, .018f));
                grip.position = palm + Vector3.ClampMagnitude(target - palm, .014f);
                grip.rotation = weapon.transform.rotation * Quaternion.Euler(0f, 0f, 17f);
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
