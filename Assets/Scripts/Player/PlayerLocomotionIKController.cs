using UnityEngine;
using UnityEngine.U2D.IK;

/// <summary>Configures leg IK and adds terrain-relative offsets to animated targets before the 2D IK manager solves.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-15)]
public sealed class PlayerLocomotionIKController : MonoBehaviour
{
    private const string LeftLegSolverPath = "IKSolvers/Solver_LegL";
    private const string RightLegSolverPath = "IKSolvers/Solver_LegR";
    private const string LeftFootSolverPath = "IKSolvers/Solver_FootL";
    private const string RightFootSolverPath = "IKSolvers/Solver_FootR";

    [Header("Leg and foot IK solvers")]
    [SerializeField] private LimbSolver2D leftLegSolver;
    [SerializeField] private LimbSolver2D rightLegSolver;
    [SerializeField] private LimbSolver2D leftFootSolver;
    [SerializeField] private LimbSolver2D rightFootSolver;

    [Header("IK weights")]
    [Tooltip("When enabled, the leg IK forces the ankle effector to the leg target rotation.")]
    [SerializeField] private bool constrainAnkleRotation;
    [Tooltip("Leg solver influence. Lower values blend more of the original animated leg pose back in.")]
    [SerializeField, Range(0f, 1f)] private float legIkWeight = 1f;
    [Tooltip("Foot solver influence. Lower values blend more of the original animated foot pose back in.")]
    [SerializeField, Range(0f, 1f)] private float footIkWeight = 1f;

    private const float MinimumLength = 0.0001f;
    private const int ProbeCapacity = 16;

    [Header("Terrain foot placement")]
    [Tooltip("Adds terrain-relative corrections to the existing animated leg and toe targets.")]
    [SerializeField] private bool enableFootPlacement = true;
    [Tooltip("Height above each animated toe from which to cast down, in world units.")]
    [SerializeField, Min(0f)] private float footProbeLift = 0.6f;
    [Tooltip("Extra distance below each animated toe to search for walkable terrain.")]
    [SerializeField, Min(0f)] private float footProbeDepth = 0.9f;
    [Tooltip("Maximum world-space vertical correction to either foot; never changes the pelvis.")]
    [SerializeField, Min(0f)] private float maximumFootOffset = 0.35f;
    [Tooltip("Reject foot samples steeper than this angle. Match the motor's walkable slope limit.")]
    [SerializeField, Range(0f, 89f)] private float maximumFootSlope = 50f;
    [Tooltip("Fraction of measured leg length available to procedural placement, avoiding straight-knee singularities.")]
    [SerializeField, Range(0.5f, 1f)] private float maximumLegReach = 0.92f;
    [Tooltip("Minimum planted ankle-to-toe target spacing as a fraction of the foot IK chain length. Values below 1 preserve a small bend to avoid a fully extended IK singularity.")]
    [SerializeField, Range(0.85f, 0.999f)] private float minimumFootTargetReach = 0.96f;
    [Tooltip("Exponential response of terrain corrections while the animated toe is near stance height.")]
    [SerializeField, Min(0f)] private float stanceResponse = 18f;
    [Tooltip("Exponential response during swing and when blending back to animation in air or on probe loss.")]
    [SerializeField, Min(0f)] private float releaseResponse = 12f;
    [Tooltip("Ignore tiny support-offset changes during stance to keep collider seam noise from shaking the toes.")]
    [SerializeField, Min(0f)] private float offsetNoiseDeadZone = 0.015f;
    [Tooltip("Hold the last correction briefly through a missed toe probe while the player remains grounded.")]
    [SerializeField, Min(0f)] private float supportLossGracePeriod = 0.04f;
    [Tooltip("Animated lift above the starting toe clearance at which terrain adaptation fades out completely.")]
    [SerializeField, Min(0.001f)] private float swingReleaseHeight = 0.25f;

    [Header("Terrain ankle rotation")]
    [Tooltip("Rotate the animated ankle-to-toe target vector with the surface. Disabled preserves authored foot rotation.")]
    [SerializeField] private bool alignFeetToGround;
    [Tooltip("Maximum additive world-space ankle tilt; respects the animated ankle-to-toe shape.")]
    [SerializeField, Range(0f, 60f)] private float maximumAnkleTilt = 25f;

    private sealed class FootPlacement
    {
        internal LimbSolver2D LegSolver;
        internal Transform Ankle;
        internal Transform Toe;
        internal float RestClearance;
        internal float RestToeY;
        internal float RestAnkleX;
        internal float ToeChainLength;
        internal float Offset;
        internal float Tilt;
        internal float SupportLossTime;
        internal Vector3 AnimatedAnklePosition;
        internal Vector3 AnimatedToePosition;
        internal Quaternion AnimatedAnkleRotation;
        internal Quaternion AnimatedToeRotation;
        internal float StanceShift;
        internal Vector3 PlantedToePosition;
        internal float PreviousToeLocalX;
        internal bool HasPreviousToeLocalX;
        internal bool IsPlanted;
        internal bool HasAppliedPose;
    }

    private readonly RaycastHit2D[] probeHits = new RaycastHit2D[ProbeCapacity];
    private Player player;
    private float idleStance;
    private FootPlacement leftPlacement;
    private FootPlacement rightPlacement;

    private void Awake()
    {
        player = GetComponentInParent<Player>();
        if (TryResolveSolverReferences())
        {
            ApplySolverSettings();
        }
    }

    private void Start()
    {
        // Player caches its collider in Awake, after this component's earlier Awake order.
        leftPlacement = CreatePlacement(leftLegSolver, leftFootSolver);
        rightPlacement = CreatePlacement(rightLegSolver, rightFootSolver);
        gameObject.AddComponent<PlayerShoePose>().Initialize(this, leftFootSolver, rightFootSolver);
    }

    internal int ShoeFacing => player.facingDir;
    internal bool StabilizeShoes => enableFootPlacement && footIkWeight > 0f && player != null
        && !player.IsGameplayMovementLocked && !player.IsOnLadder && player.stateMachine != null
        && (player.stateMachine.CurrentState == player.idleState
            || player.stateMachine.CurrentState == player.moveState
            || player.stateMachine.CurrentState == player.jumpState
            || player.stateMachine.CurrentState == player.airState)
        && (player.InputReader == null || !player.InputReader.IsMeleeAttackCommitted);

    private FootPlacement CreatePlacement(LimbSolver2D legSolver, LimbSolver2D footSolver)
    {
        if (player == null || legSolver == null || footSolver == null)
        {
            return null;
        }

        Transform ankle = legSolver.GetChain(0).target;
        Transform toe = footSolver.GetChain(0).target;
        if (ankle == null || toe == null || ankle == toe)
        {
            return null;
        }

        // A spawn or checkpoint can move the rig before the physics bounds catch up.
        // Measure the rest pose in the same transform space as the animated targets.
        var capsule = player.BodyCollider;
        float soleHeight = capsule
            ? capsule.transform.TransformPoint(capsule.offset - Vector2.up * (capsule.size.y * .5f)).y
            : player.transform.position.y;
        float toeChainLength = GetChainLength(footSolver);
        return new FootPlacement
        {
            LegSolver = legSolver,
            Ankle = ankle,
            Toe = toe,
            RestClearance = toe.position.y - soleHeight,
            RestToeY = toe.localPosition.y,
            RestAnkleX = ankle.localPosition.x,
            ToeChainLength = toeChainLength
        };
    }

    private static float GetChainLength(LimbSolver2D solver)
    {
        float[] lengths = solver.GetChain(0).lengths;
        if (lengths == null)
        {
            return 0f;
        }

        float totalLength = 0f;
        foreach (float length in lengths)
        {
            totalLength += length;
        }
        return totalLength;
    }

    private void Update()
    {
        // Normal-mode Animator evaluates after Update. Restore the untouched local pose first,
        // including channels absent from a clip; never subtract a world offset after a facing flip.
        RestoreAnimatedPose(leftPlacement);
        RestoreAnimatedPose(rightPlacement);
    }

    private void LateUpdate()
    {
        // Package IKManager2D.LateUpdate runs at -10; this component runs at -15.
        // Do not invoke UpdateManager here: that would solve every arm/leg twice per frame.
        bool canPlace = enableFootPlacement && player != null && player.HasGroundContact
            && !player.IsOnLadder && player.stateMachine != null
            && (player.stateMachine.CurrentState == player.idleState
                || player.stateMachine.CurrentState == player.moveState)
            && (player.InputReader == null || !player.InputReader.IsMeleeAttackCommitted);
        bool canConstrainLegReach = player != null && !player.IsGameplayMovementLocked
            && !player.IsOnLadder && player.stateMachine != null
            && (player.stateMachine.CurrentState == player.idleState
                || player.stateMachine.CurrentState == player.moveState
                || player.stateMachine.CurrentState == player.jumpState
                || player.stateMachine.CurrentState == player.airState
                || player.stateMachine.CurrentState == player.quickStepState)
            && (player.InputReader == null || !player.InputReader.IsMeleeAttackCommitted);
        bool resting = canPlace && player.stateMachine.CurrentState == player.idleState &&
            player.AnimationNormalizedLocomotionSpeed < .08f;
        idleStance = canPlace ? Mathf.MoveTowards(idleStance, resting ? 1f : 0f, Time.deltaTime * 6f) : 0f;
        UpdateFoot(leftPlacement, canPlace, canConstrainLegReach);
        UpdateFoot(rightPlacement, canPlace, canConstrainLegReach);
    }

    private void OnDisable()
    {
        RestoreAnimatedPose(leftPlacement);
        RestoreAnimatedPose(rightPlacement);
        ResetPlacement(leftPlacement);
        ResetPlacement(rightPlacement);
    }

    private static void ResetPlacement(FootPlacement foot)
    {
        if (foot == null)
        {
            return;
        }

        foot.Offset = 0f;
        foot.Tilt = 0f;
        foot.SupportLossTime = 0f;
        foot.IsPlanted = false;
        foot.StanceShift = 0f;
        foot.HasPreviousToeLocalX = false;
    }

    private static void RestoreAnimatedPose(FootPlacement foot)
    {
        if (foot == null || !foot.HasAppliedPose)
        {
            return;
        }

        if (foot.Ankle != null)
        {
            foot.Ankle.localPosition = foot.AnimatedAnklePosition;
            foot.Ankle.localRotation = foot.AnimatedAnkleRotation;
        }
        if (foot.Toe != null)
        {
            foot.Toe.localPosition = foot.AnimatedToePosition;
            foot.Toe.localRotation = foot.AnimatedToeRotation;
        }
        foot.HasAppliedPose = false;
    }

    private void UpdateFoot(FootPlacement foot, bool canPlace, bool canConstrainLegReach)
    {
        if (foot == null || foot.Ankle == null || foot.Toe == null)
        {
            return;
        }

        foot.AnimatedAnklePosition = foot.Ankle.localPosition;
        foot.AnimatedToePosition = foot.Toe.localPosition;
        foot.AnimatedAnkleRotation = foot.Ankle.localRotation;
        foot.AnimatedToeRotation = foot.Toe.localRotation;

        Vector3 anklePosition = foot.Ankle.position;
        Vector3 toePosition = foot.Toe.position;
        // A step measured along a slope covers less horizontal distance.
        if (canPlace)
        {
            float speed = player.AnimationNormalizedLocomotionSpeed;
            float run = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, speed));
            float projection = player.CurrentGroundInfo.Tangent.x;
            float shift = (anklePosition.x - player.transform.position.x) * (projection - 1f);
            // Keep the rear boot under the hips and set the leading foot slightly ahead.
            shift += player.facingDir * (foot == leftPlacement ? .014f : .039f) * idleStance * projection;
            // Extend both ends of the stride around each ankle's neutral position.
            float extension = Mathf.Min(1f, speed * 2f) * Mathf.Lerp(0.065f, 0.24f, run);
            shift += foot.Ankle.parent.TransformVector(Vector3.right *
                (foot.AnimatedAnklePosition.x - foot.RestAnkleX)).x * extension * projection;
            anklePosition.x += shift;
            toePosition.x += shift;
            // Fold the heel under the body in recovery.
            float swing = Mathf.SmoothStep(0f, 1f,
                (foot.AnimatedAnklePosition.y - foot.RestToeY) / 0.24f);
            float trailing = Mathf.InverseLerp(0.18f, -0.32f, foot.AnimatedAnklePosition.x);
            Vector3 lift = new Vector3(player.facingDir * 0.047f, 0.085f * trailing, 0f) * (run * swing);
            anklePosition += lift;
            toePosition += lift;
        }
        RaycastHit2D animatedToeGroundHit = default;
        bool hasAnimatedToeGround = canPlace && TrySampleGround(toePosition, out animatedToeGroundHit);
        UpdatePlantedFootTarget(foot, toePosition, canPlace, hasAnimatedToeGround);
        // Lock only horizontal travel. The terrain probe owns height, including
        // changes in body elevation on inclines. Ease out through toe-off.
        foot.StanceShift = foot.IsPlanted
            ? Mathf.Clamp(foot.PlantedToePosition.x - toePosition.x, -0.16f, 0.16f)
            : Mathf.MoveTowards(foot.StanceShift, 0f, 2.8f * Time.deltaTime);
        if (!canPlace) foot.StanceShift = 0f;
        anklePosition.x += foot.StanceShift;
        toePosition.x += foot.StanceShift;
        if (canConstrainLegReach)
        {
            Vector3 correction = ConstrainLegTargetToReach(foot, anklePosition);
            anklePosition += correction;
            toePosition += correction;
        }
        float desiredOffset = 0f;
        float desiredTilt = 0f;
        float stanceWeight = 0f;
        RaycastHit2D hit = default;
        bool hasSupportSample = canPlace && TrySampleGround(toePosition, out hit);
        if (hasSupportSample)
        {
            foot.SupportLossTime = 0f;
            // Detect swing in animation space so a downhill step still plants.
            float animatedLift = Mathf.Max(0f, foot.AnimatedToePosition.y - foot.RestToeY);
            stanceWeight = 1f - Mathf.SmoothStep(0f, 1f,
                animatedLift / Mathf.Max(swingReleaseHeight, MinimumLength));
            float ankleGround = hit.point.y + (toePosition.x - anklePosition.x)
                * hit.normal.x / Mathf.Max(hit.normal.y, MinimumLength);
            desiredOffset = Mathf.Clamp(ankleGround + foot.RestClearance + animatedLift - anklePosition.y,
                -maximumFootOffset, maximumFootOffset) * stanceWeight;
            if (stanceWeight > 0.5f && Mathf.Abs(desiredOffset - foot.Offset) <= offsetNoiseDeadZone)
            {
                // Ignore small support noise without suppressing meaningful slope changes.
                desiredOffset = foot.Offset;
            }
            if (alignFeetToGround)
            {
                float surfaceAngle = Mathf.Atan2(-hit.normal.x, hit.normal.y) * Mathf.Rad2Deg;
                Vector3 span = toePosition - anklePosition;
                float footAngle = Mathf.Atan2(span.y * player.facingDir, Mathf.Abs(span.x)) * Mathf.Rad2Deg;
                desiredTilt = Mathf.Clamp(surfaceAngle - footAngle, -maximumAnkleTilt, maximumAnkleTilt) * stanceWeight;
            }
        }
        else if (canPlace)
        {
            foot.SupportLossTime += Time.deltaTime;
            if (foot.SupportLossTime <= supportLossGracePeriod)
            {
                // Bridge only brief raycast gaps while still grounded; state/ground exits release immediately.
                desiredOffset = foot.Offset;
                desiredTilt = foot.Tilt;
            }
        }
        else
        {
            foot.SupportLossTime = 0f;
        }

        // Keep the shoe extended through recovery too, when the heel is raised.
        float runWeight = canPlace ? Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(0.5f, 1f, player.AnimationNormalizedLocomotionSpeed)) : 0f;
        Vector3 ankleToToe = toePosition - anklePosition;
        float targetDistance = ankleToToe.magnitude;
        float strideWeight = canPlace ? Mathf.SmoothStep(0f, 1f,
            player.AnimationNormalizedLocomotionSpeed / 0.25f) : 0f;
        float reachWeight = Mathf.Max(stanceWeight, strideWeight);
        float minimumTargetDistance = foot.ToeChainLength * Mathf.Lerp(minimumFootTargetReach,
            Mathf.Max(minimumFootTargetReach, 0.999f), strideWeight);
        if (strideWeight > 0f && targetDistance <= MinimumLength)
        {
            ankleToToe = Vector3.right * player.facingDir * minimumTargetDistance;
            toePosition = anklePosition + ankleToToe;
            targetDistance = minimumTargetDistance;
        }
        if (reachWeight > 0f && targetDistance > MinimumLength
            && targetDistance < minimumTargetDistance)
        {
            float correctedDistance = Mathf.Lerp(targetDistance, minimumTargetDistance, reachWeight);
            toePosition = anklePosition + ankleToToe * (correctedDistance / targetDistance);
        }

        float response = Mathf.Lerp(releaseResponse, stanceResponse, stanceWeight);
        float blend = 1f - Mathf.Exp(-Mathf.Max(0f, response) * Time.deltaTime);
        foot.Offset = Mathf.Lerp(foot.Offset, desiredOffset, blend);
        foot.Tilt = Mathf.LerpAngle(foot.Tilt, desiredTilt, blend);
        float offset = ClampOffsetToReach(foot, anklePosition, foot.Offset);
        float shoeTilt = foot.Tilt;
        if (strideWeight > 0f)
        {
            // Limit toe curl relative to the terrain, mirrored for left-facing strides.
            int facing = player.facingDir;
            Vector2 tangent = player.CurrentGroundInfo.Tangent;
            float slope = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg * facing;
            float pitch = Mathf.Atan2(ankleToToe.y, ankleToToe.x * facing) * Mathf.Rad2Deg
                + shoeTilt * facing;
            float relative = Mathf.DeltaAngle(slope, pitch);
            float toeDown = Mathf.Lerp(-21f, -32f, runWeight);
            float limited = Mathf.Clamp(relative, Mathf.Lerp(toeDown, -6f, stanceWeight),
                Mathf.Lerp(15f, 6f, stanceWeight));
            shoeTilt += (limited - relative) * facing * strideWeight;
        }
        Quaternion tilt = Quaternion.Euler(0f, 0f, shoeTilt);
        Vector3 placedAnkle = anklePosition + Vector3.up * offset;
        foot.Ankle.position = placedAnkle;
        foot.Toe.position = placedAnkle + tilt * (toePosition - anklePosition);
        foot.Ankle.rotation = tilt * foot.Ankle.rotation;
        foot.Toe.rotation = tilt * foot.Toe.rotation;
        foot.HasAppliedPose = true;
    }

    private void UpdatePlantedFootTarget(FootPlacement foot, Vector3 toePosition,
        bool canPlace, bool hasGroundSample)
    {
        float localToeX = foot.Toe.localPosition.x;
        float localToeDelta = foot.HasPreviousToeLocalX ? localToeX - foot.PreviousToeLocalX : 0f;
        foot.PreviousToeLocalX = localToeX;
        foot.HasPreviousToeLocalX = true;

        // The stance travels in the opposite direction when backing away.
        float travel = player.rb.linearVelocity.x * player.facingDir;
        localToeDelta *= Mathf.Sign(travel);
        bool moving = Mathf.Abs(travel) > 0.1f && canPlace && player.AnimationNormalizedLocomotionSpeed > 0.08f;
        if (!moving || !hasGroundSample)
        {
            foot.IsPlanted = false;
            return;
        }

        float animatedClearanceError = foot.AnimatedToePosition.y - foot.RestToeY;
        if (foot.IsPlanted)
        {
            // The authored gait moves the target backward during stance and forward during swing.
            // Release before lift-off so the solver never drags a planted foot through the air.
            // StanceShift already limits reach. Replanting mid-stance snaps the foot forward.
            if (animatedClearanceError > 0.055f || localToeDelta > 0.001f)
                foot.IsPlanted = false;
        }
        else if (animatedClearanceError <= 0.035f && localToeDelta < -0.001f)
        {
            foot.IsPlanted = true;
            foot.PlantedToePosition = toePosition;
        }
    }

    private float ClampOffsetToReach(FootPlacement foot, Vector3 anklePosition, float offset)
    {
        IKChain2D chain = foot.LegSolver.GetChain(0);
        float[] lengths = chain.lengths;
        if (chain.rootTransform == null || lengths == null)
        {
            return 0f;
        }

        float reach = 0f;
        foreach (float length in lengths)
        {
            reach += length;
        }
        reach *= maximumLegReach;
        Vector3 relative = anklePosition - chain.rootTransform.position;
        float verticalReachSquared = reach * reach - relative.x * relative.x - relative.z * relative.z;
        if (verticalReachSquared <= MinimumLength)
        {
            return 0f;
        }

        float verticalReach = Mathf.Sqrt(verticalReachSquared);
        // Include the authored height in the interval so blending out never alters animation
        // just because an existing clip itself exceeds the conservative procedural reach.
        float lower = Mathf.Min(-verticalReach, relative.y);
        float upper = Mathf.Max(verticalReach, relative.y);
        return Mathf.Clamp(relative.y + offset, lower, upper) - relative.y;
    }

    private Vector3 ConstrainLegTargetToReach(FootPlacement foot, Vector3 anklePosition)
    {
        IKChain2D chain = foot.LegSolver.GetChain(0);
        float[] lengths = chain.lengths;
        if (chain.rootTransform == null || lengths == null)
        {
            return Vector3.zero;
        }

        float reach = 0f;
        foreach (float length in lengths)
        {
            reach += length;
        }
        reach *= maximumLegReach;
        Vector3 relative = anklePosition - chain.rootTransform.position;
        float distance = relative.magnitude;
        if (distance <= reach || distance <= MinimumLength)
        {
            return Vector3.zero;
        }

        // Keep the authored stride direction, but never ask the two-bone solver to
        // stretch beyond its measured chain. Move the toe target by the same amount.
        return relative * (reach / distance) - relative;
    }

    private bool TrySampleGround(Vector3 toePosition, out RaycastHit2D groundHit)
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(player.whatIsGround);
        filter.useTriggers = false;
        Vector2 origin = (Vector2)toePosition + Vector2.up * footProbeLift;
        int count = Physics2D.Raycast(origin, Vector2.down, filter, probeHits,
            footProbeLift + footProbeDepth);
        groundHit = default;
        float nearestDistance = float.PositiveInfinity;
        for (int index = 0; index < count; index++)
        {
            RaycastHit2D hit = probeHits[index];
            if (hit.collider == null || hit.distance <= MinimumLength
                || hit.collider.transform.IsChildOf(player.transform)
                || Vector2.Angle(hit.normal, Vector2.up) > maximumFootSlope
                || hit.distance >= nearestDistance)
            {
                continue;
            }

            groundHit = hit;
            nearestDistance = hit.distance;
        }
        return groundHit.collider != null;
    }

    private bool TryResolveSolverReferences()
    {
        if (leftLegSolver == null)
        {
            Transform solverTransform = transform.Find(LeftLegSolverPath);
            leftLegSolver = solverTransform != null ? solverTransform.GetComponent<LimbSolver2D>() : null;
        }

        if (rightLegSolver == null)
        {
            Transform solverTransform = transform.Find(RightLegSolverPath);
            rightLegSolver = solverTransform != null ? solverTransform.GetComponent<LimbSolver2D>() : null;
        }

        if (leftFootSolver == null)
        {
            Transform solverTransform = transform.Find(LeftFootSolverPath);
            leftFootSolver = solverTransform != null ? solverTransform.GetComponent<LimbSolver2D>() : null;
        }

        if (rightFootSolver == null)
        {
            Transform solverTransform = transform.Find(RightFootSolverPath);
            rightFootSolver = solverTransform != null ? solverTransform.GetComponent<LimbSolver2D>() : null;
        }

        return leftLegSolver != null || rightLegSolver != null ||
               leftFootSolver != null || rightFootSolver != null;
    }

    private void ApplySolverSettings()
    {
        float clampedLegWeight = Mathf.Clamp01(legIkWeight);
        float clampedFootWeight = Mathf.Clamp01(footIkWeight);

        if (leftLegSolver != null)
        {
            leftLegSolver.constrainRotation = constrainAnkleRotation;
            leftLegSolver.weight = clampedLegWeight;
        }

        if (rightLegSolver != null)
        {
            rightLegSolver.constrainRotation = constrainAnkleRotation;
            rightLegSolver.weight = clampedLegWeight;
        }

        if (leftFootSolver != null)
        {
            leftFootSolver.weight = clampedFootWeight;
        }

        if (rightFootSolver != null)
        {
            rightFootSolver.weight = clampedFootWeight;
        }
    }
}
