using UnityEngine;

[DefaultExecutionOrder(31010)]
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
    private float blinkClock;
    private float nextBlink = 2.4f;

    private Vector3 gripRestPosition;
    private Quaternion gripRestRotation;

    private void Awake()
    {
        movement = GetComponent<Rigidbody2D>();
        Transform grip = mainHandLayers[2].transform;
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
        if (farEyeLayers != null) Show(farEyeLayers, closed ? 1 : 0);
        Show(mouthLayers, (int)mouth);
        var weapon = body.weapons.CurrentWeapon;
        bool held = weapon && weapon.transform.parent == body.heldSocket;
        bool support = held && weapon.IsSupportHandActive(body.weapons.IsAiming,
            movement && Mathf.Abs(movement.linearVelocity.x) > .1f);
        Transform grip = mainHandLayers[2].transform;
        if (held && mainHand == HandPose.Automatic)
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
        else
        {
            grip.SetLocalPositionAndRotation(gripRestPosition, gripRestRotation);
        }
        Show(mainHandLayers, Resolve(mainHand, held ? HandPose.Grip : HandPose.Open));
        Show(farHandLayers, Resolve(farHand, support ? HandPose.Support : HandPose.Open));
    }

    private static int Resolve(HandPose selected, HandPose automatic) =>
        (int)(selected == HandPose.Automatic ? automatic : selected) - 1;

    private static void Show(SpriteRenderer[] layers, int selected)
    {
        for (int i = 0; i < layers.Length; i++)
            if (layers[i]) layers[i].enabled = i == selected;
    }
}
