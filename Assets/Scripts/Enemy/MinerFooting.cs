using UnityEngine;

// Runs after the animator's IK, before hurtboxes and art follow the bones.
[DefaultExecutionOrder(3)]
[RequireComponent(typeof(EnemyPatrolMovement), typeof(EnemyLimbCondition2D))]
public sealed class MinerFooting : MonoBehaviour
{
    [SerializeField] private Transform leftSole, rightSole;
    [SerializeField] private LayerMask ground;
    [SerializeField, Min(.2f)] private float stride = 1.04f;
    [SerializeField, Range(.03f, .22f)] private float toeLift = .072f;

    private EnemyPatrolMovement movement;
    private EnemyLimbCondition2D limbs;
    private EnemyHealth health;
    private Transform pelvis, visual;
    private Collider2D capsule;
    private Leg left, right;
    private float lastX, phase, walking, pace;
    private Vector3 originalPelvis;
    private float centreX, heightCorrection;
    private bool posed;
    private float speedEstimate;
    private float support = 1f;

    private sealed class Leg
    {
        public readonly Transform sole, foot, shin, thigh;
        public Quaternion upper, lower, ankle;
        public Vector2 goal;
        public float pitch;
        public bool planted, swinging;
        private Vector3 hipHome;

        public Leg(Transform socket)
        {
            sole = socket;
            foot = sole.parent;
            shin = foot.parent;
            thigh = shin.parent;
        }

        public void Capture()
        {
            hipHome = thigh.localPosition;
            upper = thigh.localRotation;
            lower = shin.localRotation;
            ankle = foot.localRotation;
        }

        public void Restore()
        {
            thigh.localPosition = hipHome;
            thigh.localRotation = upper;
            shin.localRotation = lower;
            foot.localRotation = ankle;
        }
    }

    private void Awake() => BindRig();

    private void OnEnable()
    {
        // Recreate transient leg caches after an editor domain reload.
        if (left == null) BindRig();
    }

    private void BindRig()
    {
        if (!leftSole || !rightSole) { enabled = false; return; }
        movement = GetComponent<EnemyPatrolMovement>();
        limbs = GetComponent<EnemyLimbCondition2D>();
        health = GetComponent<EnemyHealth>();
        capsule = GetComponent<Collider2D>();
        left = new Leg(leftSole);
        right = new Leg(rightSole);
        pelvis = left.thigh.parent;
        visual = GetComponentInChildren<Animator>().transform;
        lastX = transform.position.x;
    }

    private void Update() => Restore();
    private void OnDisable() => Restore();

    private void Restore()
    {
        if (!posed) return;
        posed = false;
        if (health.IsDead) return;
        pelvis.localPosition = originalPelvis;
        left.Restore();
        right.Restore();
    }

    private void LateUpdate() => ApplyStep(Time.deltaTime);

    private void ApplyStep(float dt)
    {
        if (left == null || health.IsDead) return;
        float delta = transform.position.x - lastX;
        lastX = transform.position.x;
        if (!movement.enabled || movement.IsKnockedDown || limbs.RemainingLegCount == 0)
        {
            left.swinging = right.swinging = false;
            walking = pace = speedEstimate = support = heightCorrection = 0;
            return;
        }
        // Miner has a zero-offset Animator child. Only knockdown owns its
        // translation. Never allow drift to separate melee and body colliders.
        if (visual.parent == transform && visual.localPosition.sqrMagnitude > .000001f)
            visual.localPosition = Vector3.zero;
        float scale = Mathf.Max(.001f, Mathf.Abs(visual.lossyScale.y));
        float facing = Mathf.Sign(visual.lossyScale.x);
        float travel = Mathf.Abs(delta) / scale;
        if (travel > .35f) travel = delta = 0;
        if (dt > 0)
        {
            support = Mathf.MoveTowards(support, 1f, dt * 6f);
            speedEstimate = Mathf.Lerp(speedEstimate, travel / dt, 1f - Mathf.Exp(-22f * dt));
            float speed = speedEstimate;
            // Leave idle with the front foot planted and the trailing foot ready to lift.
            if (walking == 0 && speed > .08f) phase = .5f;
            pace = Mathf.MoveTowards(pace, Mathf.InverseLerp(1.45f, 2.7f, speed), dt * 5);
            walking = Mathf.MoveTowards(walking, travel > .0001f || speed > .45f ? 1f : 0f, dt * 5.5f);
        }

        float cycle = stride + .12f * pace;
        if (limbs.RemainingLegCount == 1) cycle *= .68f;
        phase = Mathf.Repeat(phase + delta * facing / (scale * cycle), 1f);
        // The capsule is offset from the flip pivot. Centre the hips and the
        // foot tracks on the same axis, independently of the mirrored artwork.
        Vector3 centre = transform.TransformPoint(capsule.offset);
        centreX = centre.x;
        float floor = centre.y - capsule.bounds.extents.y;
        originalPelvis = pelvis.localPosition;
        float mid = (left.thigh.position.x + right.thigh.position.x) * .5f;
        pelvis.position += Vector3.right * ((centreX - mid) * support);
        left.planted = right.planted = false;
        left.Capture();
        right.Capture();
        if (!limbs.HasLostLeftLeg && !limbs.HasLostRightLeg)
        {
            // Reduce the side-view rig's hip offset while transferring weight.
            Vector3 balance = Vector3.up * ((left.thigh.position.y - right.thigh.position.y) * .42f * walking * support);
            left.thigh.position -= balance;
            right.thigh.position += balance;
        }
        // Keep a small reserve of knee flexion through both contacts. The
        // animated pelvis already moves, so set a height relative to the body.
        float contact = .5f + .5f * Mathf.Cos(4f * Mathf.PI * phase);
        float height = .854f - .027f * contact - pace * (.012f + .009f * contact);
        float hipY = limbs.HasLostLeftLeg ? right.thigh.position.y :
            limbs.HasLostRightLeg ? left.thigh.position.y : Mathf.Max(left.thigh.position.y, right.thigh.position.y);
        float drop = (floor + height * scale - hipY) * walking;
        if (!limbs.HasLostLeftLeg)
            drop = Mathf.Min(drop, Target(left, phase, -.16f, floor, facing, scale, cycle));
        if (!limbs.HasLostRightLeg)
            drop = Mathf.Min(drop, Target(right, Mathf.Repeat(phase + .5f, 1f), .16f, floor, facing, scale, cycle));
        // Shorten an overextended step before forcing a deep squat.
        float target = left.planted || right.planted ? Mathf.Clamp(drop / scale, -.085f, .055f) : 0f;
        heightCorrection = Mathf.MoveTowards(heightCorrection, target, 1.15f * dt);
        pelvis.position += Vector3.up * (heightCorrection * scale * support);
        if (!limbs.HasLostLeftLeg && left.planted) Solve(left, facing, support);
        if (!limbs.HasLostRightLeg && right.planted) Solve(right, facing, support);
        posed = true;
    }

    private float Target(Leg leg, float t, float stance, float floor, float facing, float scale, float cycle)
    {
        // The stance foot travels backwards exactly as far as the body advances.
        float stanceTime = limbs.RemainingLegCount == 1 ? .66f : Mathf.Lerp(.55f, .5f, pace);
        float swing = Mathf.InverseLerp(stanceTime, 1f, t);
        float step = (.5f * stanceTime - t + Mathf.SmoothStep(0f, 1f, swing)) * cycle;
        // Walk clip leans forward relative to idle. Centre each stride under
        // its own hip, keeping the support point fixed in world space.
        float track = leg == left ? -.03f : .03f;
        float x = centreX + Mathf.Lerp(stance, track + step, walking) * facing * scale;
        float lift = Mathf.Sin(swing * Mathf.PI);
        // Clear the toe early, then lower the heel over a longer interval.
        float arc = lift * lift * (1.18f - .36f * swing) * walking;
        if (limbs.RemainingLegCount == 1) arc *= .32f;
        var hit = gameObject.scene.GetPhysicsScene2D().Raycast(new Vector2(x, floor + .36f * scale),
            Vector2.down, .69f * scale, ground);
        leg.planted = hit && hit.normal.y > .55f;
        bool landing = leg.swinging && swing <= .001f;
        leg.swinging = swing > .001f && walking > .65f;
        if (!leg.planted) return float.PositiveInfinity;
        if (landing && walking > .65f && speedEstimate > .28f && support >= .95f)
        {
            Vector2 trail = new Vector2(-hit.normal.y, hit.normal.x) * facing;
            MinerParticles.Emit(this, MinerParticles.Kind.Dust, hit.point + .025f * hit.normal,
                trail, 2 + Mathf.RoundToInt(pace * 4));
        }
        Vector2 tangent = new Vector2(hit.normal.y, -hit.normal.x);
        float roll = -10f * Mathf.Sin(2 * Mathf.PI * swing) * arc;
        leg.pitch = Vector2.SignedAngle(Vector2.right, tangent) + facing * roll;
        leg.goal = hit.point + hit.normal * (.137f * scale)
            + Vector2.up * ((toeLift + pace * .028f) * arc * scale);
        float reach = (Vector2.Distance(leg.thigh.position, leg.shin.position) +
                       Vector2.Distance(leg.shin.position, leg.foot.position)) * .995f;
        float dy = Mathf.Max(0, leg.thigh.position.y - .085f * scale - leg.goal.y);
        float span = Mathf.Sqrt(Mathf.Max(0, reach * reach - dy * dy));
        if (Mathf.Abs(hit.normal.x) > .05f) span = Mathf.Max(span, .15f * scale);
        float dx = Mathf.Clamp(leg.goal.x - leg.thigh.position.x, -span, span);
        leg.goal.x = leg.thigh.position.x + dx;
        return leg.goal.y + Mathf.Sqrt(Mathf.Max(0, reach * reach - dx * dx)) - leg.thigh.position.y;
    }

    private static void Solve(Leg leg, float facing, float weight)
    {
        Vector2 upper = leg.shin.position - leg.thigh.position;
        Vector2 lower = leg.foot.position - leg.shin.position;
        Vector2 delta = leg.goal - (Vector2)leg.thigh.position;
        float a = upper.magnitude, b = lower.magnitude;
        if (a < .001f || b < .001f) return;
        float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .001f, a + b);
        float bend = Mathf.Acos(Mathf.Clamp((a*a + d*d - b*b) / (2*a*d), -1, 1)) * Mathf.Rad2Deg;
        leg.thigh.Rotate(Vector3.forward, Vector2.SignedAngle(upper, delta) + facing * bend, Space.World);
        leg.shin.Rotate(Vector3.forward, Vector2.SignedAngle(leg.foot.position - leg.shin.position,
            leg.goal - (Vector2)leg.shin.position), Space.World);
        Vector2 soleAxis = leg.sole.TransformVector(Vector3.right) * facing;
        leg.foot.Rotate(Vector3.forward, leg.pitch - Vector2.SignedAngle(Vector2.right, soleAxis), Space.World);
        if (weight >= 1f) return;
        leg.thigh.localRotation = Quaternion.Slerp(leg.upper, leg.thigh.localRotation, weight);
        leg.shin.localRotation = Quaternion.Slerp(leg.lower, leg.shin.localRotation, weight);
        leg.foot.localRotation = Quaternion.Slerp(leg.ankle, leg.foot.localRotation, weight);
    }
}
