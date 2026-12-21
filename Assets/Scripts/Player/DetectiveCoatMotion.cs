using UnityEngine;

// Apply secondary motion before the PSB mesh is skinned at +10.
[DefaultExecutionOrder(5)]
public sealed class DetectiveCoatMotion : MonoBehaviour
{
    public Transform back, lining, front, tie;

    private Vector3 previousPosition;
    private Vector2 travel;
    private float phase;
    private float airborneLift;
    private Player player;
    private PlayerRagdoll2D ragdoll;
    private float restPhase;
    private float previousForward;

    private void Awake()
    {
        player = GetComponentInParent<Player>();
        ragdoll = GetComponentInParent<PlayerRagdoll2D>();
    }
    private readonly float[] angles = new float[4];
    private readonly float[] velocities = new float[4];
    private readonly Quaternion[] rest = new Quaternion[4];

    private Vector3 WaistPosition => back && back.parent ? back.parent.position : transform.position;

    private void OnEnable()
    {
        previousPosition = WaistPosition;
        travel = Vector2.zero;
        phase = restPhase = airborneLift = previousForward = 0f;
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

    private void LateUpdate()
    {
        Vector3 position = WaistPosition;
        Vector3 delta = position - previousPosition;
        previousPosition = position;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Keep a teleport or respawn from whipping the coat across the body.
        if (delta.sqrMagnitude > 1f)
        {
            travel = Vector2.zero;
            previousForward = 0f;
            delta = Vector3.zero;
        }
        Vector2 measured = (Vector2)delta / dt;
        float previousFallSpeed = Mathf.Max(0f, -travel.y);
        travel = Vector2.Lerp(travel, measured, 1f - Mathf.Exp(-18f * dt));
        float forward = Vector2.Dot(travel, transform.right);
        bool down = ragdoll && ragdoll.IsKnockdownActive;
        bool climbing = player && player.IsOnLadder;
        float speed = Mathf.Abs(forward);
        float acceleration = Mathf.Clamp((forward - previousForward) / dt, -55f, 55f);
        previousForward = forward;
        restPhase = Mathf.Repeat(restPhase + dt * 2.45f, 2f * Mathf.PI);
        phase = Mathf.Repeat(phase + speed * dt * 3.4f, 2f * Mathf.PI);
        float ripple = Mathf.Sin(phase) * Mathf.InverseLerp(1.2f, 6f, speed);
        bool airborne = player && !player.HasGroundContact && !player.IsOnLadder &&
            !player.IsGameplayMovementLocked;
        float liftTarget = airborne ? Mathf.Lerp(27f, 9f, Mathf.InverseLerp(-5f, 13f, travel.y)) : 0f;
        airborneLift = Mathf.Lerp(airborneLift, liftTarget, 1f - Mathf.Exp(-9f * dt));
        float sprint = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3.8f, 8f, forward));
        float sway = Mathf.Sin(restPhase) * (1f - Mathf.Clamp01(speed / 2f));
        float trail = Mathf.Clamp(-forward * 3.8f - sprint * 16f - acceleration * .13f, -52f, 26f);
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
        float flare = Mathf.Min(airborneLift, 64f + trail);
        float landing = down || climbing ? 0f : Mathf.Max(0f, previousFallSpeed - Mathf.Max(0f, -travel.y));
        Swing(back, 0, trail - flare + ripple * 3.8f + sway * 1.4f, 16f, landing, dt);
        Swing(lining, 1, trail * .79f - flare * .85f - ripple * 1.9f + sway, 19f, landing * .78f, dt);
        Swing(tie, 3, trail * .34f - flare * .25f - ripple * 2f - sway * .8f, 20f, landing * .35f, dt);
        Swing(front, 2, trail * .43f - flare * .42f + ripple + sway * .55f, 23f, landing * .38f, dt);
    }

    private void Swing(Transform panel, int index, float target, float frequency, float landing, float dt)
    {
        if (!panel) return;
        // Exact damped spring step preserves the same follow-through at different frame rates.
        float decay = .65f * frequency;
        float oscillation = Mathf.Sqrt(frequency * frequency - decay * decay);
        float offset = angles[index] - target;
        float velocity = velocities[index] - Mathf.Min(landing, 15f) * 10f;
        float sin = Mathf.Sin(oscillation * dt);
        float cos = Mathf.Cos(oscillation * dt);
        float envelope = Mathf.Exp(-decay * dt);
        angles[index] = target + envelope * (offset * cos + (velocity + decay * offset) / oscillation * sin);
        velocities[index] = envelope * (velocity * cos - (decay * velocity + frequency * frequency * offset) / oscillation * sin);
        panel.localRotation = rest[index] * Quaternion.AngleAxis(angles[index], Vector3.forward);
    }
}
