using UnityEngine;

// Apply secondary motion before the PSB mesh is skinned at +10.
[DefaultExecutionOrder(5)]
public sealed class DetectiveCoatMotion : MonoBehaviour
{
    public Transform back, lining, front, tie;

    [SerializeField, Range(0f, 1.5f)] private float motionStrength = 1f;
    [SerializeField, Range(.65f, 1.4f)] private float fabricStiffness = 1f;

    private Transform leftKnee, rightKnee;
    private Vector3 previousPosition;
    private Vector2 travel;
    private float airborneLift;
    private int facing;
    private bool falling;
    private Player player;
    private PlayerRagdoll2D ragdoll;
    private float restPhase;
    private float previousForward;
    private float relaxedHip;
    private float HipOffset => back && back.parent ? (back.parent.position.x - RootPosition.x) * Facing : 0f;

    private void Awake()
    {
        player = GetComponentInParent<Player>();
        ragdoll = GetComponentInParent<PlayerRagdoll2D>();
        // Sample the solved legs after IK, including stairs, backward strides and low poses.
        Transform pelvis = back && back.parent ? back.parent.parent : null;
        if (pelvis)
        {
            leftKnee = pelvis.Find("hip/thigh_l/calf_l");
            rightKnee = pelvis.Find("hip/thigh_r/calf_r");
        }
    }
    private readonly float[] angles = new float[4];
    private readonly float[] velocities = new float[4];
    private readonly Quaternion[] rest = new Quaternion[4];

    private Vector3 RootPosition => player ? player.transform.position : transform.position;
    private int Facing => player ? player.facingDir : (transform.right.x >= 0f ? 1 : -1);

    private void OnEnable()
    {
        previousPosition = RootPosition;
        facing = Facing;
        falling = false;
        relaxedHip = HipOffset;
        travel = Vector2.zero;
        restPhase = airborneLift = previousForward = 0f;
        System.Array.Clear(angles, 0, angles.Length);
        System.Array.Clear(velocities, 0, velocities.Length);
        rest[0] = back ? back.localRotation : Quaternion.identity;
        rest[1] = lining ? lining.localRotation : Quaternion.identity;
        rest[2] = front ? front.localRotation : Quaternion.identity;
        rest[3] = tie ? tie.localRotation : Quaternion.identity;
    }

    private void OnDisable()
    {
        if (back) back.localRotation = rest[0];
        if (lining) lining.localRotation = rest[1];
        if (front) front.localRotation = rest[2];
        if (tie) tie.localRotation = rest[3];
    }

    private static float ThighAngle(Transform knee, int direction)
    {
        if (!knee) return 0f;
        Vector3 leg = knee.position - knee.parent.position;
        return Mathf.Clamp(Mathf.Atan2(leg.x * direction, -leg.y) * Mathf.Rad2Deg, -75f, 75f);
    }

    private void LateUpdate() => SimulateCoat(Time.deltaTime);

    private void SimulateCoat(float dt)
    {
        Vector3 position = RootPosition;
        Vector3 delta = position - previousPosition;
        previousPosition = position;
        if (dt <= 0f) return;

        bool down = ragdoll && (ragdoll.IsKnockdownActive || ragdoll.IsFatalFall);
        bool climbing = player && player.IsOnLadder;
        bool airborne = player && !player.HasGroundContact && !climbing && !player.IsGameplayMovementLocked;
        bool turned = facing != Facing;
        facing = Facing;
        bool warped = delta.sqrMagnitude > Mathf.Max(1f, 900f * dt * dt) || dt > .15f;
        if (warped)
        {
            travel = Vector2.zero;
            airborneLift = previousForward = 0f;
            falling = false;
            System.Array.Clear(velocities, 0, velocities.Length);
            delta = Vector3.zero;
        }
        // Root motion supplies wind. Pelvis bob and mirrored hip offsets aren't travel.
        float fallSpeed = Mathf.Max(0f, -travel.y);
        travel = Vector2.Lerp(travel, (Vector2)delta / dt, 1f - Mathf.Exp(-21f * dt));
        float forward = travel.x * facing;
        float acceleration = turned ? 0f : Mathf.Clamp((forward - previousForward) / dt, -55f, 55f);
        previousForward = forward;
        float landing = falling && player && player.HasGroundContact && !down && !climbing
            ? Mathf.Clamp(fallSpeed - 2f, 0f, 14f) : 0f;
        falling = airborne && travel.y < -1f;
        float speed = Mathf.Abs(forward);
        restPhase = Mathf.Repeat(restPhase + dt * 2.45f, 2f * Mathf.PI);
        float sway = Mathf.Sin(restPhase) * (1f - Mathf.Clamp01(speed / 2f));
        float liftTarget = airborne ? Mathf.Lerp(24f, 5f, Mathf.InverseLerp(-7f, 11f, travel.y)) : 0f;
        airborneLift = Mathf.Lerp(airborneLift, liftTarget, 1f - Mathf.Exp(-(airborne ? 8f : 17f) * dt));

        float left = ThighAngle(leftKnee, facing);
        float right = ThighAngle(rightKnee, facing);
        float stride = Mathf.InverseLerp(.2f, 3.8f, speed);
        float ripple = (right - left) * .014f * stride;
        float kneePush = Mathf.Max(0f, Mathf.Max(left, right) - 13f);
        float rearKick = Mathf.Max(0f, -Mathf.Min(left, right) - 16f);
        float sprint = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 8.3f, forward));
        float trail = Mathf.Clamp(-forward * 3.35f - sprint * 9f - acceleration * .14f, -43f, 17f);
        // Follow a short lunge even if the motor stays planted during a punch.
        float hip = HipOffset;
        if (turned || warped || down || climbing) relaxedHip = hip;
        relaxedHip = Mathf.Lerp(relaxedHip, hip, 1f - Mathf.Exp(-10f * dt));
        trail -= Mathf.Clamp((hip - relaxedHip) * 32f, -10f, 10f);
        if (down || climbing) kneePush = rearKick = 0f;
        if (down)
        {
            // Let the coat settle against the body instead of following the tumbling waist.
            trail = Mathf.Clamp(trail * .23f, -10f, 8f);
            ripple = sway = 0f;
        }
        else if (climbing)
        {
            float effort = Mathf.Clamp01(Mathf.Abs(travel.y) / 1.5f);
            float cycle = player.LadderCyclePhase * Mathf.PI * 2f;
            float pull = Mathf.Sin(2f * cycle - .6f);
            trail = -5f - effort * ((travel.y < 0f ? 10f : 5f) + 3f * pull);
            ripple = effort * .95f * Mathf.Sin(cycle);
            sway *= 1f - effort;
        }
        else if (player && player.moveState != null)
        {
            var turn = player.moveState.TurnPose;
            // The hem carries past the hips before trailing the new stride.
            trail = Mathf.Clamp(trail + 15f * turn.Plant - 21f * turn.Push, -54f, 29f);
            ripple += 1.4f * (turn.Plant - turn.Push);
        }
        // A coat opens around the leading thigh. The rear tail trails the hips,
        // while the lining follows the shell with a small delay at the seam.
        float flare = down || climbing ? 0f : airborneLift;
        float tail = trail - flare - .21f * rearKick + ripple * 3f + sway;
        float lapel = trail * .24f - flare * .22f + kneePush * .56f + ripple * 1.8f + sway * .45f;
        float inner = .52f * tail + .23f * lapel - ripple * 2f + sway * .4f;
        Swing(back, 0, Mathf.Clamp(tail, -55f, 16f), 17f, landing, dt);
        Swing(lining, 1, Mathf.Clamp(inner, -37f, 15f), 14f, landing * .72f, dt);
        Swing(front, 2, Mathf.Clamp(lapel, -18f, 31f), 26f, landing * .4f, dt);
        Swing(tie, 3, trail * .35f - flare * .27f - ripple * 2f - sway * .8f, 22f, landing * .35f, dt);
    }

    private void Swing(Transform panel, int index, float target, float frequency, float landing, float dt)
    {
        if (!panel) return;
        // Exact damped spring step preserves the same follow-through at different frame rates.
        frequency *= fabricStiffness;
        target *= motionStrength;
        float decay = .72f * frequency;
        float oscillation = Mathf.Sqrt(frequency * frequency - decay * decay);
        float offset = angles[index] - target;
        float velocity = velocities[index] - landing * 13f * motionStrength;
        float sin = Mathf.Sin(oscillation * dt);
        float cos = Mathf.Cos(oscillation * dt);
        float envelope = Mathf.Exp(-decay * dt);
        angles[index] = target + envelope * (offset * cos + (velocity + decay * offset) / oscillation * sin);
        velocities[index] = envelope * (velocity * cos - (decay * velocity + frequency * frequency * offset) / oscillation * sin);
        panel.localRotation = rest[index] * Quaternion.AngleAxis(angles[index], Vector3.forward);
    }
}
