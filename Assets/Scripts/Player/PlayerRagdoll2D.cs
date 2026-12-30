using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.U2D.IK;

/// <summary>Builds a dormant 2D ragdoll for lethal hits and temporary bull-rush knockdowns.</summary>
[DisallowMultipleComponent]
public sealed class PlayerRagdoll2D : MonoBehaviour
{
    private const float SettleLinearSpeedThreshold = 0.04f;
    private const float SettleAngularSpeedThreshold = 1.5f;
    private const float DefaultDeathImpulse = 1.5f;
    private const float DefaultMaximumDeathImpulse = 3f;
    private const float DefaultUpwardImpulseBias = 0.12f;
    private const float DefaultSettleDuration = 0.6f;
    private const float DefaultKnockdownLaunchSpeed = 8.2f;
    private const float DefaultMaximumKnockdownLaunchSpeed = 25f;
    private const float DefaultKnockdownUpwardBias = 0.6f;
    private const float DefaultKnockdownSpinSpeed = 180f;
    private const float DefaultKnockdownJointLimitScale = 0.8f;

    private const float DefaultKnockdownGravityScale = 2.2f;
    private const float KnockdownAngularDamping = 0.3f;
    private const float DefaultAngularDamping = 2.2f;
    private const float DefaultLinearDamping = 0.2f;
    private const float DefaultKnockdownMinimumDuration = 0.35f;
    private const float DefaultKnockdownMaximumDuration = 4f;
    private const float DefaultKnockdownSettleDuration = 0.30f;
    private const float GetUpTimeoutSeconds = 3f;
    private const string GroundLayerName = "Ground";

    [Header("Death response")]
    [Tooltip("Capped impulse applied at the lethal hit location on the nearest ragdoll body.")]
    [SerializeField, Min(.01f)] private float boneSizeRatio = 1f;
    [SerializeField, Min(0f)] private float deathImpulse = DefaultDeathImpulse;
    [Tooltip("Maximum magnitude of the death impulse, in impulse units.")]
    [SerializeField, Min(0f)] private float maximumDeathImpulse = DefaultMaximumDeathImpulse;
    [Tooltip("Small upward bias added to the lethal hit direction.")]
    [SerializeField, Range(0f, 0.5f)] private float upwardImpulseBias = DefaultUpwardImpulseBias;
    [Tooltip("Seconds the complete rig must remain almost motionless before its pose is frozen.")]
    [SerializeField, Min(0.1f)] private float settleDuration = DefaultSettleDuration;

    [Header("Bull-rush knockdown")]
    [Tooltip("Speed in units per second given to every ragdoll bone at launch, so the whole body flies as one. Raise for a bigger blast.")]
    [SerializeField, Min(0f)] private float knockdownLaunchSpeed = DefaultKnockdownLaunchSpeed;
    [Tooltip("Hard cap for the launch speed, including values requested by explosions.")]
    [SerializeField, Min(0f)] private float maximumKnockdownLaunchSpeed = DefaultMaximumKnockdownLaunchSpeed;
    [Tooltip("Upward contribution added to the launch direction. 1 launches at 45 degrees from a horizontal hit; higher values go steeper.")]
    [SerializeField, Range(0f, 10f)] private float knockdownUpwardBias = DefaultKnockdownUpwardBias;
    [Tooltip("Spin applied to the torso at launch, in degrees per second.")]
    [SerializeField, Min(0f)] private float knockdownSpinSpeed = DefaultKnockdownSpinSpeed;
    [Tooltip("Multiplier on joint angle limits while knocked down; higher values make the body floppier.")]
    [SerializeField, Range(0.3f, 6f)] private float knockdownJointLimitScale = DefaultKnockdownJointLimitScale;
    [Tooltip("Gravity multiplier while knocked down; higher values give a snappier, punchier arc.")]
    [SerializeField, Range(1f, 5f)] private float knockdownGravityScale = DefaultKnockdownGravityScale;

    [Tooltip("Minimum time the player remains ragdolled, in seconds.")]
    [SerializeField, Min(0.1f)] private float knockdownMinimumDuration = DefaultKnockdownMinimumDuration;
    [Tooltip("Maximum time before the temporary knockdown is recovered, even if ground contact is not detected.")]
    [SerializeField, Min(0.2f)] private float knockdownMaximumDuration = DefaultKnockdownMaximumDuration;
    [Tooltip("Seconds the torso rests on the ground before the get-up begins.")]
    [SerializeField, Min(0.05f)] private float knockdownSettleDuration = DefaultKnockdownSettleDuration;

    // The player sprite rig stores each bone segment along local +X; collider axes and offsets follow that bone space.
    private static readonly BoneDefinition[] BoneDefinitions =
    {
        new BoneDefinition("root/pelvis", null, 0.34f, 0.28f, 0.02f, 0f, CapsuleDirection2D.Horizontal, 0.9f, -180f, 180f),
        new BoneDefinition("root/pelvis/abdomen", "root/pelvis", 0.30f, 0.20f, 0.08f, 0f, CapsuleDirection2D.Horizontal, 0.8f, -20f, 20f),
        new BoneDefinition("root/pelvis/abdomen/chest", "root/pelvis/abdomen", 0.34f, 0.22f, 0.08f, 0f, CapsuleDirection2D.Horizontal, 1.1f, -20f, 20f),
        new BoneDefinition("root/pelvis/abdomen/chest/neck_1", "root/pelvis/abdomen/chest", 0.22f, 0.14f, 0.08f, 0f, CapsuleDirection2D.Horizontal, 0.25f, -25f, 25f),
        new BoneDefinition("root/pelvis/abdomen/chest/neck_1/head_1", "root/pelvis/abdomen/chest/neck_1", 0.32f, 0.28f, 0.02f, 0f, CapsuleDirection2D.Horizontal, 0.45f, -30f, 30f),
        new BoneDefinition("root/pelvis/abdomen/chest/shoulder_l", "root/pelvis/abdomen/chest", 0.22f, 0.18f, 0.04f, 0f, CapsuleDirection2D.Horizontal, 0.18f, -45f, 45f),
        new BoneDefinition("root/pelvis/abdomen/chest/shoulder_l/arm_l", "root/pelvis/abdomen/chest/shoulder_l", 0.34f, 0.14f, 0.16f, 0f, CapsuleDirection2D.Horizontal, 0.28f, -55f, 55f),
        new BoneDefinition("root/pelvis/abdomen/chest/shoulder_l/arm_l/forearm_l", "root/pelvis/abdomen/chest/shoulder_l/arm_l", 0.32f, 0.13f, 0.15f, 0f, CapsuleDirection2D.Horizontal, 0.20f, -75f, 75f),
        new BoneDefinition("root/pelvis/abdomen/chest/shoulder_l/arm_l/forearm_l/hand_l", "root/pelvis/abdomen/chest/shoulder_l/arm_l/forearm_l", 0.20f, 0.12f, 0.09f, 0f, CapsuleDirection2D.Horizontal, 0.12f, -30f, 30f),
        new BoneDefinition("root/pelvis/abdomen/chest/shoulder_r", "root/pelvis/abdomen/chest", 0.22f, 0.18f, 0.04f, 0f, CapsuleDirection2D.Horizontal, 0.18f, -45f, 45f),
        new BoneDefinition("root/pelvis/abdomen/chest/shoulder_r/arm_r", "root/pelvis/abdomen/chest/shoulder_r", 0.34f, 0.14f, 0.16f, 0f, CapsuleDirection2D.Horizontal, 0.28f, -55f, 55f),
        new BoneDefinition("root/pelvis/abdomen/chest/shoulder_r/arm_r/forearm_r", "root/pelvis/abdomen/chest/shoulder_r/arm_r", 0.32f, 0.13f, 0.15f, 0f, CapsuleDirection2D.Horizontal, 0.20f, -75f, 75f),
        new BoneDefinition("root/pelvis/abdomen/chest/shoulder_r/arm_r/forearm_r/hand_r", "root/pelvis/abdomen/chest/shoulder_r/arm_r/forearm_r", 0.20f, 0.12f, 0.09f, 0f, CapsuleDirection2D.Horizontal, 0.12f, -30f, 30f),
        new BoneDefinition("root/pelvis/hip", "root/pelvis", 0.30f, 0.24f, 0.02f, 0f, CapsuleDirection2D.Horizontal, 0.34f, -35f, 35f),
        new BoneDefinition("root/pelvis/hip/thigh_l", "root/pelvis/hip", 0.40f, 0.17f, 0.20f, 0f, CapsuleDirection2D.Horizontal, 0.34f, -45f, 45f),
        new BoneDefinition("root/pelvis/hip/thigh_l/calf_l", "root/pelvis/hip/thigh_l", 0.38f, 0.13f, 0.19f, 0f, CapsuleDirection2D.Horizontal, 0.24f, -60f, 60f),
        new BoneDefinition("root/pelvis/hip/thigh_l/calf_l/foot_01_l", "root/pelvis/hip/thigh_l/calf_l", 0.255f, 0.128f, 0.075f, 0f, CapsuleDirection2D.Horizontal, 0.19f, -19f, 22f),
        new BoneDefinition("root/pelvis/hip/thigh_r", "root/pelvis/hip", 0.40f, 0.17f, 0.20f, 0f, CapsuleDirection2D.Horizontal, 0.34f, -45f, 45f),
        new BoneDefinition("root/pelvis/hip/thigh_r/calf_r", "root/pelvis/hip/thigh_r", 0.38f, 0.13f, 0.19f, 0f, CapsuleDirection2D.Horizontal, 0.24f, -60f, 60f),
        new BoneDefinition("root/pelvis/hip/thigh_r/calf_r/foot_01_r", "root/pelvis/hip/thigh_r/calf_r", 0.255f, 0.128f, 0.075f, 0f, CapsuleDirection2D.Horizontal, 0.19f, -19f, 22f),
    };

    private readonly List<RagdollBone> ragdollBones = new List<RagdollBone>();
    private readonly List<Behaviour> rigDriversToRestore = new List<Behaviour>();
    private Animator rigAnimator;
    private Transform skeletonRoot;
    private Transform rigPoseRoot;
    private Vector3 initialRigPoseRootLocalPosition;
    private Quaternion initialRigPoseRootLocalRotation;
    private Transform pelvisTransform;
    private Rigidbody2D pelvisBody;
    private WeaponHoldController weaponHold;
    private Transform leftHand, rightHand, frontBoot, rearBoot;
    private Transform braceHand => armedRise ? rightHand : leftHand;
    private Transform freeHand => armedRise ? leftHand : rightHand;
    private bool armedRise;
    private Quaternion landedUpperArm, landedForearm, landedWrist;
    private Vector3 standingPelvis;
    private Rigidbody2D chestBody;
    private bool isInitialized;
    private bool isActive;
    private bool isKnockdown;
    private bool isGettingUp;
    private bool hasLoggedGetUpRecoveryWarning;
    private float getUpElapsed;
    private PlayerAnimationController animationController;
    private float settleTimer;
    private float supportedTime;
    private readonly ContactPoint2D[] supportContacts = new ContactPoint2D[8];
    private bool falling;
    private bool torsoLanded;
    private float fallAge;
    private float fallFacing;
    private bool fallingForward;
    private float collapseDirection;
    private HingeJoint2D leftElbow, rightElbow, spine, neck;
    public event System.Action<Transform> FatalFallStarted;
    public bool IsFatalFall { get; private set; }
    public bool IsBracingForImpact => isActive && !isGettingUp && (fallAge < .16f ||
        (torsoLanded && supportedTime > 0f && supportedTime < .14f));
    private HingeJoint2D leftShin, rightShin, leftArm, rightArm;
    private float groundHold;
    private Vector3 landedPelvis;
    private Vector2 landedFrontBoot, landedRearBoot;
    private Quaternion frontThighStart, rearThighStart, frontShinStart, rearShinStart;
    private Quaternion frontSoleStart, rearSoleStart;
    private Vector2 standingFrontBoot, standingRearBoot;
    private Quaternion landedPelvisRotation;
    private float recoveryFloor;
    private bool recoveryPoseApplied;
    private const float RiseExitDuration = .16f;
    private bool hasRiseSample, blendingRiseExit;
    private float riseExitTime;
    private float previousRisePhase;
    private Vector3 knockdownPelvisOffset;
    private Vector3 knockdownRootPosition;
    private float knockdownRootColliderBottomOffset;
    private float fallStrength;

    /// <summary>Whether a nonlethal bull-rush ragdoll currently owns player control.</summary>
    public bool IsKnockdownActive => (isActive && isKnockdown) || isGettingUp;

    /// <summary>Raised when a nonlethal knockdown begins; the argument is the transform that tracks the flying body.</summary>
    public event System.Action<Transform> KnockdownStarted;
    public event System.Action KnockdownLanded;
    public event System.Action RiseStarted;

    /// <summary>Raised after the player has been restored from a nonlethal knockdown.</summary>
    public event System.Action KnockdownEnded;

    /// <summary>Requests the authored get-up matching the landed pose.</summary>
    public event System.Action<bool> GetUpAnimationRequested;
    /// <summary>Requests the neutral recovery pose.</summary>
    public event System.Action RecoveryPoseRequested;

    private void Awake()
    {
        knockdownLaunchSpeed = knockdownLaunchSpeed > 0f ? knockdownLaunchSpeed : DefaultKnockdownLaunchSpeed;
        maximumKnockdownLaunchSpeed = Mathf.Max(knockdownLaunchSpeed, maximumKnockdownLaunchSpeed);
        knockdownMinimumDuration = Mathf.Max(0.1f, knockdownMinimumDuration);
        knockdownMaximumDuration = Mathf.Max(knockdownMinimumDuration, knockdownMaximumDuration);
        knockdownSettleDuration = Mathf.Max(0.05f, knockdownSettleDuration);
        var capsule = GetComponent<CapsuleCollider2D>();
        if (capsule)
            knockdownRootColliderBottomOffset = transform.TransformVector(
                capsule.offset - Vector2.up * (capsule.size.y * .5f)).y;
        animationController = GetComponentInChildren<PlayerAnimationController>(true);
        InitializeRagdoll();
    }

    private void OnEnable()
    {
        if (animationController != null)
            animationController.FullBodyActionFinished += HandleFullBodyActionFinished;
    }

    private void OnDisable()
    {
        if (animationController != null)
            animationController.FullBodyActionFinished -= HandleFullBodyActionFinished;
    }

    private void Update()
    {
        // Capture the rendered pose, including the final shoe adjustments,
        // before restoring the animator's inputs for the next evaluation.
        if (isGettingUp && recoveryPoseApplied)
        {
            foreach (var bone in ragdollBones)
            {
                bone.ExitPosition = bone.Transform.localPosition;
                bone.ExitRotation = bone.Transform.localRotation;
            }
            hasRiseSample = true;
        }
        RestoreClipPose();
        if (isGettingUp) UpdateGetUpCompletion();
    }

    private void FixedUpdate()
    {
        if (!isActive || !isInitialized || isGettingUp)
        {
            return;
        }

        bool supported = UpdateFall();
        if (isKnockdown)
        {
            UpdateKnockdownRecovery(supported);
            return;
        }

        if (!supported || !AreAllBodiesSettled())
        {
            settleTimer = 0f;
            return;
        }

        settleTimer += Time.fixedDeltaTime;
        if (settleTimer >= settleDuration)
        {
            FreezeRagdollPose();
        }
    }

    /// <summary>Enables the configured rig physics and applies a capped impulse from the lethal hit.</summary>
    public bool Activate(Vector2 hitPoint, Vector2 hitDirection, Vector2 momentum = default, float blastSpeed = 0f)
    {
        if (!isInitialized)
        {
            DisableRigDrivers();
            return false;
        }
        if (IsFatalFall) return true;
        IsFatalFall = true;
        isKnockdown = false;
        settleTimer = 0f;
        bool inFlight = isActive && !isGettingUp;
        if (isGettingUp)
        {
            isGettingUp = false;
            recoveryPoseApplied = false;
        }
        if (!inFlight)
        {
            DisableRigDrivers();
            EnableRagdollPhysics();
        }

        // A lethal follow-up must preserve the ongoing fall instead of relaunching the body.
        if (inFlight && torsoLanded) return true;
        float mass = 0f;
        foreach (var bone in ragdollBones) mass += bone.Body.mass;
        float impulse = Mathf.Min(deathImpulse, maximumDeathImpulse);
        if (hitDirection.sqrMagnitude < .0001f) hitDirection = Vector2.left * Mathf.Sign(transform.right.x);
        Vector2 axis = (hitDirection.normalized + Vector2.up * Mathf.Min(.16f, upwardImpulseBias)).normalized;
        if (inFlight)
        {
            foreach (var bone in ragdollBones) bone.Body.linearVelocity += axis * (impulse / mass);
            return true;
        }

        Vector2 carry = new Vector2(Mathf.Clamp(momentum.x * .55f, -3.6f, 3.6f), Mathf.Clamp(momentum.y, -16f, 4f));
        LaunchRagdoll(hitPoint, axis, blastSpeed > 0f ? blastSpeed : impulse / mass, carry);
        FatalFallStarted?.Invoke(pelvisTransform);
        return true;
    }

    /// <summary>Temporarily activates the ragdoll and launches the whole body, restoring the animated rig after landing.</summary>
    /// <param name="launchSpeedOverride">Launch speed in units per second; zero or less uses the configured speed.</param>
    public bool ActivateKnockdown(Vector2 hitPoint, Vector2 hitDirection, float launchSpeedOverride = 0f, Vector2 momentum = default)
    {
        if (!isInitialized || isActive || IsFatalFall || pelvisTransform == null)
        {
            return false;
        }

        isKnockdown = true;
        settleTimer = 0f;
        knockdownRootPosition = transform.position;
        knockdownPelvisOffset = pelvisTransform.position - transform.position;
        DisableRigDrivers();
        EnableRagdollPhysics();
        float launchSpeed = launchSpeedOverride > 0f ? launchSpeedOverride : knockdownLaunchSpeed;
        fallStrength = Mathf.InverseLerp(6f, 16f, launchSpeed);
        groundHold = Mathf.Lerp(0.30f, 0.46f, Mathf.InverseLerp(9f, 25f, launchSpeed));
        Vector2 carry = Vector2.ClampMagnitude(momentum * .22f, 2f);
        LaunchRagdoll(hitPoint, hitDirection, Mathf.Min(launchSpeed, maximumKnockdownLaunchSpeed), carry);
        KnockdownStarted?.Invoke(pelvisTransform);
        return true;
    }

    private void LaunchRagdoll(Vector2 hitPoint, Vector2 launchDirection, float launchSpeed, Vector2 carry)
    {
        fallFacing = Mathf.Sign(transform.right.x);
        if (launchDirection.sqrMagnitude < .0001f) launchDirection = Vector2.left * fallFacing;
        Vector2 direction = launchDirection.normalized;
        if (isKnockdown)
        {
            // Keep a heavy horizontal shove low, even when the attacker supplies lift.
            direction.y = Mathf.Clamp(direction.y + knockdownUpwardBias, -1f, .52f);
        }
        Vector2 velocity = direction.normalized * launchSpeed + carry;
        if (isKnockdown)
        {
            velocity.y = Mathf.Min(velocity.y, Mathf.Lerp(4.5f, 6.4f, fallStrength));
            velocity = Vector2.ClampMagnitude(velocity, maximumKnockdownLaunchSpeed);
        }
        collapseDirection = Mathf.Abs(velocity.x) > .25f ? Mathf.Sign(velocity.x) :
            Mathf.Abs(direction.x) > .15f ? Mathf.Sign(direction.x) : -fallFacing;
        fallingForward = collapseDirection * fallFacing > 0f;
        if ((hitPoint - pelvisBody.position).sqrMagnitude > 6.25f) hitPoint = chestBody.position;
        // Distribute the blow around the contact point. Subtract the mass-weighted
        // average below so the added recoil does not change overall launch speed.
        float mass = 0f;
        float weightedHit = 0f;
        Vector2 bodyCenter = Vector2.zero;
        foreach (var bone in ragdollBones)
        {
            Rigidbody2D body = bone.Body;
            mass += body.mass;
            bodyCenter += body.worldCenterOfMass * body.mass;
            float distance = (body.worldCenterOfMass - hitPoint).sqrMagnitude;
            bone.HitWeight = 1f / (1f + distance * 10f);
            weightedHit += bone.HitWeight * body.mass;
        }
        bodyCenter /= mass;
        weightedHit /= mass;
        Vector2 lever = hitPoint - bodyCenter;
        // The local flinch follows the blow even while momentum carries the body past it.
        Vector2 axis = isKnockdown ? velocity.normalized : direction;
        float torque = lever.x * axis.y - lever.y * axis.x;
        float spin = Mathf.Clamp(-0.74f * axis.x + 1.35f * torque, -1.18f, 1.18f);
        float flight = 2f * Mathf.Max(0f, velocity.y) /
            Mathf.Max(0.1f, -Physics2D.gravity.y * knockdownGravityScale);
        float angularSpeed = spin * Mathf.Min(knockdownSpinSpeed, 105f / Mathf.Max(0.1f, flight));
        if (!isKnockdown)
        {
            float highHit = Mathf.InverseLerp(-.25f, .52f, lever.y);
            float tipSpeed = Mathf.Lerp(65f, 145f, highHit);
            float airborne = Mathf.InverseLerp(2.5f, 4.5f, velocity.y);
            angularSpeed = -collapseDirection * tipSpeed * Mathf.Lerp(1f, .6f, airborne);
        }
        float angularSpeedRadians = angularSpeed * Mathf.Deg2Rad;
        float recoil = Mathf.Min(4.5f, launchSpeed * 0.36f);
        if (!isKnockdown) recoil = Mathf.Min(2.4f, launchSpeed * 1.65f);
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            var bone = ragdollBones[index];
            Rigidbody2D body = bone.Body;
            Vector2 offset = body.worldCenterOfMass - bodyCenter;
            Vector2 tangential = new Vector2(-offset.y, offset.x) * angularSpeedRadians;
            float reaction = bone.HitWeight - weightedHit;
            body.linearVelocity = velocity + tangential + axis * (recoil * reaction);
            body.angularVelocity = angularSpeed * (1f + 0.85f * reaction);
        }
    }

    private void EnableRagdollPhysics()
    {
        blendingRiseExit = hasRiseSample = recoveryPoseApplied = false;
        if (weaponHold) weaponHold.BeginFallGrip(leftHand);
        fallAge = supportedTime = 0f;
        torsoLanded = falling = false;
        isActive = true;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            RagdollBone bone = ragdollBones[index];
            bone.Body.linearVelocity = Vector2.zero;
            bone.Body.angularVelocity = 0f;
            bone.Body.gravityScale = isKnockdown ? knockdownGravityScale : 1.32f;
            bone.Body.angularDamping = isKnockdown ? KnockdownAngularDamping : DefaultAngularDamping;
            bone.Body.linearDamping = isKnockdown ? 0f : DefaultLinearDamping;
            bone.Body.simulated = true;
            bone.Collider.enabled = true;
        }

        DisableRagdollSelfCollisions();

        for (int index = 0; index < ragdollBones.Count; index++)
        {
            RagdollBone bone = ragdollBones[index];
            if (bone.Definition.ParentPath == null)
            {
                continue;
            }

            Rigidbody2D connectedBody = bone.Joint.connectedBody;
            bone.Joint.connectedAnchor = connectedBody.transform.InverseTransformPoint(bone.Transform.position);
            float poseJointAngle = bone.Joint.jointAngle;
            float limitScale = isKnockdown ? knockdownJointLimitScale : .86f;
            // The detective has a rigid sole. Keep the ankle near neutral even
            // when the hit caught the foot at the extreme of a stride.
            if (bone.Transform == frontBoot || bone.Transform == rearBoot)
            {
                limitScale = Mathf.Min(limitScale, 1f);
                bone.Joint.connectedAnchor = bone.InitialLocalPosition;
            }
            bone.Joint.limits = new JointAngleLimits2D
            {
                min = Mathf.Clamp(poseJointAngle + bone.Definition.MinimumJointAngle * limitScale, -180f, 180f),
                max = Mathf.Clamp(poseJointAngle + bone.Definition.MaximumJointAngle * limitScale, -180f, 180f)
            };
            bone.Joint.enabled = true;
        }

        Physics2D.SyncTransforms();
    }

    private bool InitializeRagdoll()
    {
        rigAnimator = GetComponentInChildren<Animator>(true);
        if (rigAnimator == null)
        {
            Debug.LogError($"{nameof(PlayerRagdoll2D)} on '{name}' could not find the player rig Animator; the death ragdoll cannot initialize.", this);
            return false;
        }

        skeletonRoot = rigAnimator.transform;
        weaponHold = GetComponentInChildren<WeaponHoldController>(true);
        rigPoseRoot = skeletonRoot.Find("root");
        if (rigPoseRoot == null)
        {
            Debug.LogError($"{nameof(PlayerRagdoll2D)} on '{name}' could not find the rig root beneath '{skeletonRoot.name}'.", this);
            return false;
        }

        initialRigPoseRootLocalPosition = rigPoseRoot.localPosition;
        initialRigPoseRootLocalRotation = rigPoseRoot.localRotation;
        Transform[] boneTransforms = new Transform[BoneDefinitions.Length];
        StringBuilder missingPaths = new StringBuilder();
        for (int index = 0; index < BoneDefinitions.Length; index++)
        {
            boneTransforms[index] = skeletonRoot.Find(BoneDefinitions[index].Path);
            if (boneTransforms[index] == null)
            {
                if (missingPaths.Length > 0)
                {
                    missingPaths.Append(", ");
                }

                missingPaths.Append(BoneDefinitions[index].Path);
            }
        }

        if (missingPaths.Length > 0)
        {
            Debug.LogError($"{nameof(PlayerRagdoll2D)} on '{name}' could not initialize: player rig bone path(s) not found beneath '{skeletonRoot.name}': {missingPaths}.", this);
            return false;
        }

        Dictionary<string, Rigidbody2D> bodiesByPath = new Dictionary<string, Rigidbody2D>();
        int playerLayer = gameObject.layer;
        for (int index = 0; index < BoneDefinitions.Length; index++)
        {
            BoneDefinition definition = BoneDefinitions[index];
            Transform boneTransform = boneTransforms[index];
            boneTransform.gameObject.layer = playerLayer;
            switch (boneTransform.name)
            {
                case "hand_l": leftHand = boneTransform; break;
                case "hand_r": rightHand = boneTransform; break;
                case "foot_01_r": frontBoot = boneTransform; break;
                case "foot_01_l": rearBoot = boneTransform; break;
            }

            Rigidbody2D body = boneTransform.GetComponent<Rigidbody2D>();
            if (body == null)
            {
                body = boneTransform.gameObject.AddComponent<Rigidbody2D>();
            }

            body.bodyType = RigidbodyType2D.Dynamic;
            body.mass = definition.Mass;
            body.gravityScale = 1f;
            body.linearDamping = DefaultLinearDamping;
            body.angularDamping = DefaultAngularDamping;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.constraints = RigidbodyConstraints2D.None;
            body.simulated = false;

            CapsuleCollider2D collider = boneTransform.GetComponent<CapsuleCollider2D>();
            if (collider == null)
            {
                collider = boneTransform.gameObject.AddComponent<CapsuleCollider2D>();
            }

            collider.direction = definition.ColliderDirection;
            collider.size = definition.ColliderDirection == CapsuleDirection2D.Vertical
                ? new Vector2(definition.ColliderWidth, definition.ColliderLength)
                : new Vector2(definition.ColliderLength, definition.ColliderWidth);
            collider.size *= boneSizeRatio;
            collider.offset = new Vector2(definition.ColliderOffsetX, definition.ColliderOffsetY) * boneSizeRatio;
            collider.isTrigger = false;
            collider.enabled = false;

            HingeJoint2D joint = boneTransform.GetComponent<HingeJoint2D>();
            if (joint == null)
            {
                joint = boneTransform.gameObject.AddComponent<HingeJoint2D>();
            }

            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = Vector2.zero;
            joint.enableCollision = false;
            joint.useLimits = true;
            joint.limits = new JointAngleLimits2D
            {
                min = definition.MinimumJointAngle,
                max = definition.MaximumJointAngle
            };
            joint.enabled = false;

            switch (boneTransform.name)
            {
                case "chest": spine = joint; break;
                case "neck_1": neck = joint; break;
                case "forearm_l": leftElbow = joint; break;
                case "forearm_r": rightElbow = joint; break;
                case "calf_l": leftShin = joint; break;
                case "calf_r": rightShin = joint; break;
                case "arm_l": leftArm = joint; break;
                case "arm_r": rightArm = joint; break;
            }
            bodiesByPath.Add(definition.Path, body);
            ragdollBones.Add(new RagdollBone(definition, boneTransform, body, collider, joint));
            if (definition.Path == "root/pelvis")
            {
                pelvisTransform = boneTransform;
                pelvisBody = body;
            }

            if (definition.Path == "root/pelvis/abdomen/chest")
            {
                chestBody = body;
            }
        }

        for (int index = 0; index < ragdollBones.Count; index++)
        {
            RagdollBone bone = ragdollBones[index];
            if (bone.Definition.ParentPath == null)
            {
                continue;
            }

            if (!bodiesByPath.TryGetValue(bone.Definition.ParentPath, out Rigidbody2D connectedBody))
            {
                Debug.LogError($"{nameof(PlayerRagdoll2D)} on '{name}' has no ragdoll body for parent path '{bone.Definition.ParentPath}'.", this);
                return false;
            }

            bone.Joint.connectedBody = connectedBody;
            bone.Joint.connectedAnchor = connectedBody.transform.InverseTransformPoint(bone.Transform.position);
        }

        isInitialized = chestBody != null;
        if (!isInitialized)
        {
            Debug.LogError($"{nameof(PlayerRagdoll2D)} on '{name}' did not initialize its chest rigidbody.", this);
        }

        return isInitialized;
    }

    private void DisableRagdollSelfCollisions()
    {
        for (int firstIndex = 0; firstIndex < ragdollBones.Count; firstIndex++)
        {
            Collider2D firstCollider = ragdollBones[firstIndex].Collider;
            for (int secondIndex = firstIndex + 1; secondIndex < ragdollBones.Count; secondIndex++)
            {
                Collider2D secondCollider = ragdollBones[secondIndex].Collider;
                Physics2D.IgnoreCollision(firstCollider, secondCollider, true);
            }
        }
    }


    private void DisableRigDrivers()
    {
        if (skeletonRoot == null)
        {
            return;
        }

        rigDriversToRestore.Clear();
        Behaviour[] rigBehaviours = skeletonRoot.GetComponentsInChildren<Behaviour>(true);
        for (int index = 0; index < rigBehaviours.Length; index++)
        {
            Behaviour rigBehaviour = rigBehaviours[index];
            if (rigBehaviour.enabled && IsRigDriver(rigBehaviour))
            {
                rigDriversToRestore.Add(rigBehaviour);
                rigBehaviour.enabled = false;
            }
        }
    }

    private static bool IsRigDriver(Behaviour behaviour)
    {
        return behaviour is Animator
            || behaviour is IKManager2D
            || behaviour is LimbSolver2D
            || behaviour is WeaponHoldController
            || behaviour is PlayerLocomotionIKController
            || behaviour is PlayerSquash
            || behaviour is PlayerSlopeVisuals
            || behaviour is PlayerReloadController;
    }

    private void RestoreRigDrivers()
    {
        for (int index = 0; index < rigDriversToRestore.Count; index++)
        {
            if (rigDriversToRestore[index] != null)
            {
                rigDriversToRestore[index].enabled = true;
            }
        }

        rigDriversToRestore.Clear();
    }

    private bool UpdateFall()
    {
        fallAge += Time.fixedDeltaTime;
        bool hasGroundContact = HasGroundContact(out Vector2 torsoNormal);
        if (IsFatalFall && !torsoLanded && torsoNormal.sqrMagnitude == 0f && fallAge < .52f)
            ShapeCollapse(hasGroundContact);
        if (isKnockdown && !torsoLanded && torsoNormal.sqrMagnitude == 0f && fallAge < .31f)
        {
            // Brief asymmetric knee buckle and protective reach. Release before impact.
            float bend = fallFacing * (1f - Ramp(fallAge, .08f, .24f));
            float reach = fallFacing * Ramp(fallAge, .04f, .12f) * (1f - Ramp(fallAge, .16f, .31f));
            // Chest takes the first impulse. Tuck the chin and trail the far leg
            // before reaching out to brace, mirrored for a backwards fall.
            float recoil = (1f - Ramp(fallAge, .045f, .145f)) * (.45f + .55f * fallStrength);
            float tuck = Ramp(fallAge,.06f,.15f) * (1f - Ramp(fallAge,.19f,.31f));
            Flex(spine, -collapseDirection * .92f * recoil + fallFacing * .34f * tuck);
            Flex(neck, collapseDirection * .28f * recoil - fallFacing * .32f * tuck);
            Flex(leftShin, (fallingForward ? -.35f : -.14f) * bend);
            Flex(rightShin, (fallingForward ? -.16f : -.39f) * bend);
            bool armed = weaponHold && weaponHold.HasFallGrip;
            Flex(leftArm, reach * (armed ? .10f : fallingForward ? .48f : -.22f));
            Flex(rightArm, reach * (armed && fallingForward ? .48f : fallingForward ? .28f : .16f));
        }
        if (!torsoLanded && torsoNormal.sqrMagnitude > 0f)
        {
            torsoLanded = true;
            KnockdownLanded?.Invoke();
            // Friction acts along the support surface. Preserve the normal
            // collision response and relative limb motion from the physics solve.
            Vector2 tangent = Vector2.Perpendicular(torsoNormal);
            Vector2 sliding = (pelvisBody.linearVelocity + chestBody.linearVelocity) * 0.5f;
            float impact = Mathf.InverseLerp(2f, 14f, sliding.magnitude);
            float brake = Mathf.Clamp(Vector2.Dot(sliding, tangent) * Mathf.Lerp(.48f, .32f, impact), -5f, 5f);
            foreach (var bone in ragdollBones)
                bone.Body.linearVelocity -= tangent * brake;
        }
        if (!falling && pelvisBody.linearVelocity.y < -0.5f)
        {
            falling = true;
            foreach (var bone in ragdollBones)
                bone.Body.gravityScale = isKnockdown ? knockdownGravityScale * 1.18f : 1.65f;
        }
        // Let the first impact breathe, then brake progressively while supported.
        // A heel brushing the ground must not brake the entire fall.
        hasGroundContact &= torsoLanded || (isKnockdown && fallAge > 1f) ||
            (IsFatalFall && fallAge > 1f && chestBody.position.y - pelvisBody.position.y < .18f);
        float previousSupport = supportedTime;
        supportedTime = hasGroundContact ? supportedTime + Time.fixedDeltaTime : 0f;
        const float settleTime = .16f;
        if (supportedTime != previousSupport && (previousSupport < settleTime || !hasGroundContact))
        {
            float damping = Ramp(supportedTime, .02f, settleTime);
            foreach (var bone in ragdollBones)
            {
                bone.Body.linearDamping = isKnockdown ? 8f * damping : Mathf.Lerp(DefaultLinearDamping, 5f, damping);
                bone.Body.angularDamping = isKnockdown ? KnockdownAngularDamping + 6f * damping :
                    Mathf.Lerp(DefaultAngularDamping, 7f, damping);
            }
        }
        return hasGroundContact;
    }

    private void ShapeCollapse(bool supported)
    {
        // Recoil through the chest first. The head trails, then tucks as the spine yields.
        float recoil = 1f - Ramp(fallAge, .055f, .16f);
        float fold = Ramp(fallAge, .09f, .22f) * (1f - Ramp(fallAge, .28f, .43f));
        Flex(spine, -collapseDirection * 1.25f * recoil - fallFacing * .82f * fold);
        Flex(neck, collapseDirection * .18f * recoil - fallFacing * .16f * fold);

        // Let the knees give way in sequence. Release the arms before they hit the floor.
        float buckle = fallFacing * (1f - Ramp(fallAge, .13f, .32f));
        Flex(rightShin, -.76f * buckle);
        Flex(leftShin, -.45f * buckle * Ramp(fallAge, .045f, .14f));
        float reach = fallFacing * Ramp(fallAge, .025f, .12f) * (1f - Ramp(fallAge, .18f, .35f));
        bool armed = weaponHold && weaponHold.HasFallGrip;
        // The near hand draws inward. The free arm reaches only for a forward fall.
        Flex(leftElbow, reach * (armed ? .09f : .21f));
        Flex(rightElbow, reach * (fallingForward ? .06f : .22f));
        Flex(leftArm, reach * (armed ? .08f : fallingForward ? .42f : -.28f));
        Flex(rightArm, reach * (fallingForward ? .78f : .44f));

        // A planted foot supplies the pivot. Stop driving the tip as the torso levels out.
        if (!supported || chestBody.position.y - pelvisBody.position.y < .16f) return;
        float weight = Ramp(fallAge, .04f, .15f) * (1f - Ramp(fallAge, .31f, .52f));
        float tippingSpeed = (chestBody.linearVelocity.x - pelvisBody.linearVelocity.x) * collapseDirection;
        float force = Mathf.Clamp((.85f - tippingSpeed) * 9f, 0f, 7f) * weight;
        Vector2 pull = Vector2.right * (collapseDirection * force);
        chestBody.AddForce(pull);
        pelvisBody.AddForce(-pull);
    }

    private static void Flex(HingeJoint2D limb, float torque)
    {
        // Equal and opposite torques rotate the joint without adding net momentum.
        limb.attachedRigidbody.AddTorque(torque);
        limb.connectedBody.AddTorque(-torque);
    }

    private void UpdateKnockdownRecovery(bool hasGroundContact)
    {
        // A twitching wrist or boot should not hold the player until the timeout.
        if (fallAge >= knockdownMinimumDuration && hasGroundContact
            && IsReadyToRise(pelvisBody) && IsReadyToRise(chestBody))
        {
            settleTimer += Time.fixedDeltaTime;
        }
        else
        {
            settleTimer = 0f;
        }

        if ((supportedTime >= groundHold && settleTimer >= knockdownSettleDuration)
            || fallAge >= knockdownMaximumDuration)
        {
            RecoverFromKnockdown(hasGroundContact);
        }
    }

    private static bool IsReadyToRise(Rigidbody2D body) =>
        body != null && body.simulated && body.linearVelocity.sqrMagnitude < 0.45f * 0.45f
        && Mathf.Abs(body.angularVelocity) < 38f;

    private bool HasGroundContact(out Vector2 torsoNormal)
    {
        torsoNormal = Vector2.zero;
        int groundLayer = LayerMask.NameToLayer(GroundLayerName);
        if (groundLayer < 0 || pelvisBody.linearVelocity.y >= 1f)
        {
            return false;
        }

        var filter = new ContactFilter2D();
        filter.SetLayerMask(1 << groundLayer);
        filter.useTriggers = false;
        bool supported = false;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            var bone = ragdollBones[index];
            bool torso = bone.Body == pelvisBody || bone.Body == chestBody;
            if (supported && !torso) continue;
            Collider2D boneCollider = bone.Collider;
            if (!boneCollider.enabled) continue;
            int count = boneCollider.GetContacts(filter, supportContacts);
            for (int j = 0; j < count; j++)
            {
                // Brushing a wall or pushing off with a toe is not a landing.
                if (supportContacts[j].normal.y <= 0.45f) continue;
                supported = true;
                if (torso)
                {
                    torsoNormal = supportContacts[j].normal;
                    return true;
                }
            }
        }

        return supported;
    }

    private void RecoverFromKnockdown(bool hasGroundContact)
    {
        if (!IsKnockdownActive)
        {
            return;
        }

        float recoveryRootX = pelvisTransform.position.x - knockdownPelvisOffset.x;
        float lowestBoneY = float.PositiveInfinity;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            lowestBoneY = Mathf.Min(lowestBoneY, ragdollBones[index].Collider.bounds.min.y);
        }

        // Keep the player root aligned with the landed body without changing the ragdoll's visible pose.
        float recoveryRootY = float.IsInfinity(lowestBoneY)
            ? knockdownRootPosition.y
            : lowestBoneY - knockdownRootColliderBottomOffset;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            RagdollBone bone = ragdollBones[index];
            bone.Body.linearVelocity = Vector2.zero;
            bone.Body.angularVelocity = 0f;
            bone.Joint.enabled = false;
            bone.Collider.enabled = false;
            bone.Body.simulated = false;
        }

        landedPelvis = pelvisTransform.position;
        landedFrontBoot = frontBoot.position;
        landedRearBoot = rearBoot.position;
        frontThighStart = frontBoot.parent.parent.rotation;
        rearThighStart = rearBoot.parent.parent.rotation;
        frontShinStart = frontBoot.parent.rotation;
        rearShinStart = rearBoot.parent.rotation;
        frontSoleStart = frontBoot.rotation;
        rearSoleStart = rearBoot.rotation;
        armedRise = weaponHold && weaponHold.HasFallGrip;
        landedUpperArm = freeHand.parent.parent.rotation;
        landedForearm = freeHand.parent.rotation;
        landedWrist = freeHand.rotation;
        landedPelvisRotation = pelvisTransform.rotation;
        recoveryFloor = recoveryRootY + knockdownRootColliderBottomOffset;
        foreach (var bone in ragdollBones)
        {
            bone.LandedRotation = bone.Transform.localRotation;
            bone.LastRiseRotation = bone.Transform.rotation;
        }

        transform.position = new Vector3(recoveryRootX, recoveryRootY, knockdownRootPosition.z);
        pelvisTransform.SetPositionAndRotation(landedPelvis, landedPelvisRotation);

        Physics2D.SyncTransforms();
        settleTimer = 0f;
        if (!hasGroundContact)
        {
            // Preserve the timeout safety net without playing a floor pose in midair.
            CompleteKnockdownRecovery();
            return;
        }
        BeginAuthoredGetUp();
    }

    private void BeginAuthoredGetUp()
    {
        // Both clips point the spine along local X, in opposite directions.
        Vector3 spine = skeletonRoot.InverseTransformVector(chestBody.position - (Vector2)landedPelvis);
        bool landedFaceUp = Mathf.Abs(spine.x) > 0.05f ? spine.x > 0f : pelvisTransform.up.y >= 0f;
        isGettingUp = true;
        previousRisePhase = 0f;
        getUpElapsed = 0f;
        // Leave IK disabled while the get-up clip owns the full pose.
        if (rigAnimator) rigAnimator.enabled = true;
        if (rigAnimator == null || !rigAnimator.isActiveAndEnabled || rigAnimator.runtimeAnimatorController == null)
        {
            WarnGetUpRecovery("could not enable the player Animator for get-up.");
            CompleteKnockdownRecovery();
            return;
        }

        if (GetUpAnimationRequested == null)
        {
            WarnGetUpRecovery("has no animation controller listening for get-up.");
            CompleteKnockdownRecovery();
            return;
        }

        // Clear physics offsets on unkeyed joints. LateUpdate restores the landed
        // silhouette over the first evaluated clip frame, before sprite skinning.
        ResetRigToInitialPose();
        standingPelvis = pelvisTransform.position;
        standingFrontBoot = frontBoot.position;
        standingRearBoot = rearBoot.position;
        GetUpAnimationRequested.Invoke(landedFaceUp);
        if (isGettingUp) RiseStarted?.Invoke();
    }

    private void LateUpdate()
    {
        if (isGettingUp && rigAnimator && rigAnimator.isActiveAndEnabled) ApplyRisePose();
        else if (blendingRiseExit) BlendRiseExit(Time.deltaTime);
        // Runs after the arm solver and get-up pose, before the hand sprites and skinning.
        if (weaponHold) weaponHold.FollowFallGrip(!isActive && !isGettingUp && !IsFatalFall);
    }

    // Blend after IK into the actual moving target. Keep the root free so
    // movement resumes immediately, and never feed the blend back into IK.
    private void BlendRiseExit(float delta)
    {
        if (riseExitTime >= RiseExitDuration)
        {
            blendingRiseExit = false;
            return;
        }

        float t = Ramp(riseExitTime, 0f, RiseExitDuration);
        foreach (var bone in ragdollBones)
        {
            Transform joint = bone.Transform;
            bone.ClipPosition = joint.localPosition;
            bone.ClipRotation = joint.localRotation;
            joint.SetLocalPositionAndRotation(
                Vector3.Lerp(bone.ExitPosition, bone.ClipPosition, t),
                Quaternion.Slerp(bone.ExitRotation, bone.ClipRotation, t));
        }
        recoveryPoseApplied = true;
        riseExitTime += delta;
    }

    private void ApplyRisePose()
    {
        var state = rigAnimator.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash != PlayerAnimatorIds.GetUpFaceUp &&
            state.fullPathHash != PlayerAnimatorIds.GetUpFaceDown) return;

        float phase = Mathf.Clamp01(state.normalizedTime);
        bool rollsFromBack = state.fullPathHash == PlayerAnimatorIds.GetUpFaceDown;
        float blend = Ramp(phase, .025f, .37f);
        float support = 1f - Ramp(phase, .76f, .98f);
        float brace = Ramp(phase, .01f, .145f);
        float gather = Ramp(phase, .12f, .48f);
        float drive = Ramp(phase, .58f, .94f);
        float settle = Ramp(phase, .82f, .91f) * (1f - Ramp(phase, .91f, 1f));
        float lean = Ramp(phase, .21f, .54f) * (1f - Ramp(phase, .68f, .97f));

        foreach (var bone in ragdollBones)
        {
            Transform joint = bone.Transform;
            // Only the pelvis translates during recovery. In particular the get-up
            // clips leave chest translation unkeyed. Never feed an additive hurt
            // offset back into the next frame or the torso can fold inside out.
            bone.ClipPosition = joint == pelvisTransform ? joint.localPosition : bone.InitialLocalPosition;
            bone.ClipRotation = joint.localRotation;
            if (joint == pelvisTransform) continue;
            joint.localPosition = bone.InitialLocalPosition;

            // Look up before pushing off, then let the chest follow the hips.
            // Pose the spine from its neutral angles so recoil cannot compound it.
            float bend;
            switch (bone.BoneName)
            {
                case "abdomen": bend = -5f * lean; break;
                case "chest": bend = -7f * lean + 3f * settle; break;
                case "neck_1":
                    bend = (rollsFromBack ? -15f : 12f) * brace * (1f - gather) + 8f * lean;
                    break;
                case "head_1":
                    bend = (rollsFromBack ? -8f : 6f) * brace * (1f - gather) + 5f * lean - 4f * settle;
                    break;
                default:
                    joint.localRotation = Quaternion.Slerp(bone.LandedRotation, bone.ClipRotation, blend);
                    continue;
            }
            float follow = bone.BoneName == "head_1" || bone.BoneName == "neck_1" ? brace : blend;
            Quaternion target = bone.InitialLocalRotation * Quaternion.Euler(0f, 0f, bend);
            joint.localRotation = Quaternion.Slerp(bone.LandedRotation, target, follow);
        }
        recoveryPoseApplied = true;
        float facing = Mathf.Sign(skeletonRoot.TransformVector(Vector3.right).x);
        float scale = skeletonRoot.TransformVector(Vector3.up).magnitude;

        // Roll onto the hip or press off the palm. Keep the pelvis low until the
        // first sole has planted, then shift forward before extending the knees.
        float seat = Ramp(phase, .055f, rollsFromBack ? .31f : .335f);
        float load = Ramp(phase, .265f, .49f);
        float compression = Ramp(phase, .45f, .565f) * (1f - Ramp(phase, .565f, .7f));
        float height = Mathf.Lerp(landedPelvis.y, recoveryFloor + (rollsFromBack ? .22f : .51f) * scale, seat);
        height = Mathf.Lerp(height, recoveryFloor + .49f * scale, load);
        Vector3 hips = landedPelvis;
        hips.y = Mathf.Lerp(height, standingPelvis.y, drive) + (.014f * settle - .042f * compression) * scale;
        float shift = (rollsFromBack ? -.09f : -.12f) * seat + .16f * Ramp(phase, .36f, .64f);
        hips.x = Mathf.Lerp(landedPelvis.x + facing * scale * shift, standingPelvis.x, drive);
        // Keep the chest low while the palm bears weight. On the back, roll
        // through a seated position before moving the shoulders over the knee.
        float pitch = rollsFromBack
            ? Mathf.Lerp(149f, 55f, Ramp(phase, .22f, .54f))
            : Mathf.Lerp(21f, 53f, Ramp(phase, .29f, .56f));
        Quaternion folded = skeletonRoot.rotation * Quaternion.Euler(0, 0, pitch - 5f * compression);
        Quaternion upright = Quaternion.Slerp(folded, pelvisTransform.rotation, Ramp(phase, .64f, .97f));
        pelvisTransform.SetPositionAndRotation(hips,
            Quaternion.Slerp(landedPelvisRotation, upright, Ramp(phase, .02f, .24f)));
        // Resolve trunk penetration before planting limbs. A passing wrist or
        // toe must never lift the entire character off the floor.
        float bottom = float.PositiveInfinity;
        foreach (var bone in ragdollBones)
        {
            if (bone.Body != pelvisBody && bone.Body != chestBody && bone.BoneName != "head_1") continue;
            var shape = bone.Definition;
            Transform joint = bone.Transform;
            float radius = shape.ColliderWidth * 0.5f;
            float halfSegment = Mathf.Max(0f, shape.ColliderLength * 0.5f - radius);
            Vector3 center = joint.TransformPoint(shape.ColliderOffsetX, shape.ColliderOffsetY, 0f);
            Vector3 axis = joint.TransformVector(Vector3.right);
            bottom = Mathf.Min(bottom, center.y - Mathf.Abs(axis.y) * halfSegment - radius * axis.magnitude);
        }
        pelvisTransform.position += Vector3.up * (Mathf.Max(0f, recoveryFloor - bottom) * support);
        Vector2 anchor = new Vector2(landedPelvis.x, recoveryFloor);
        PlaceRecoveryLeg(frontBoot, true, rollsFromBack, phase, facing, scale, anchor);
        PlaceRecoveryLeg(rearBoot, false, rollsFromBack, phase, facing, scale, anchor);

        ShapeSupportArm(phase, rollsFromBack, facing, scale, anchor, brace);
        ShapeFreeArm(phase, lean, rollsFromBack);
        if (armedRise && weaponHold) weaponHold.AlignRecoveryGrip(Ramp(phase, .04f, .34f));

        SmoothRiseArms(phase);
        // The limited arc can still pass through the floor between two valid targets.
        KeepLimbAboveGround(frontBoot, scale);
        KeepLimbAboveGround(rearBoot, scale);
        KeepLimbAboveGround(braceHand, scale);
        KeepLimbAboveGround(freeHand, scale);
        SupportWrist(braceHand, scale);
        SupportWrist(freeHand, scale);
        foreach (var bone in ragdollBones)
            if (bone.IsArm) bone.LastRiseRotation = bone.Transform.rotation;
    }

    private void ShapeSupportArm(float phase, bool back, float facing, float scale, Vector2 anchor, float brace)
    {
        Transform hand = braceHand;
        Transform elbow = hand.parent;
        Vector2 shoulder = elbow.parent.position;
        // Hold one contact until the shoulder lifts. Let the elbow fold before
        // the hand swings forward for balance, then drop it as the legs drive.
        float contact = back ? -.34f : Mathf.Lerp(.07f, .34f, Ramp(phase, .055f, .235f));
        Vector2 palm = anchor + new Vector2(contact * facing, .075f) * scale;
        float lift = Ramp(phase, back ? .15f : .225f, back ? .35f : .46f);
        float swing = Ramp(phase, back ? .39f : .33f, .61f);
        float drop = Ramp(phase, .58f, .84f);
        float length = Vector2.Distance(shoulder, elbow.position) + Vector2.Distance(elbow.position, hand.position);
        float forward = Mathf.Lerp(back ? -.12f : .10f, .65f, swing) - .31f * drop;
        float down = .86f - .42f * swing + .39f * drop;
        Vector2 carry = shoulder + new Vector2(facing * forward, -down) * length;
        Vector2 target = Vector2.Lerp(palm, carry, lift);
        float pitch = -28f * lift + 32f * swing - 43f * drop;
        Reach(hand, target, -facing, brace, pitch);
    }

    private void ShapeFreeArm(float phase, float lean, bool back)
    {
        Transform elbow = freeHand.parent;
        // Stagger the elbow, forearm and wrist. The near arm stays tucked
        // during the push, then opens as the player comes out of the crouch.
        float draw = Ramp(phase, .015f, back ? .38f : .32f);
        float fold = Ramp(phase, back ? .08f : .055f, back ? .36f : .37f);
        float tuck = Ramp(phase, .19f, .48f) * (1f - Ramp(phase, .53f, .79f));
        float extend = Ramp(phase, .54f, .79f);
        Quaternion basis = skeletonRoot.rotation;
        float upper = -81f - 18f * lean - 9f * tuck + 19f * extend;
        float lower = armedRise ? -19f + 32f * tuck - 5f * extend : -52f + 43f * tuck;
        float wrist = armedRise ? -26f + 17f * tuck : lower - 6f;
        elbow.parent.rotation = Quaternion.Slerp(landedUpperArm, basis * Quaternion.Euler(0, 0, upper), draw);
        elbow.rotation = Quaternion.Slerp(landedForearm, basis * Quaternion.Euler(0, 0, lower), fold);
        freeHand.rotation = Quaternion.Slerp(landedWrist, basis * Quaternion.Euler(0, 0, wrist), fold);
    }

    private Quaternion RestingArmRotation(RagdollBone bone)
    {
        if (armedRise) return bone.InitialLocalRotation;
        // Local joint angles sampled from Player_Idle_Unarmed.
        float angle = bone.BoneName switch
        {
            "arm_l" => 92f,
            "arm_r" => -94f,
            "forearm_l" => 8f,
            "forearm_r" => 10f,
            _ => -2f
        };
        return Quaternion.Euler(0f, 0f, angle);
    }

    private void SupportWrist(Transform hand, float scale)
    {
        float clearance = recoveryFloor + 0.06f * scale - hand.position.y;
        if (clearance <= 0f) return;
        // Lift the elbow instead of flipping the forearm when the wrist passes
        // directly underneath it. Preserve the direction of the palm.
        Transform elbow = hand.parent;
        Quaternion orientation = elbow.rotation;
        RaiseSegment(elbow.parent, elbow.position, elbow.position.y + clearance);
        elbow.rotation = orientation;
    }

    private void SmoothRiseArms(float phase)
    {
        // A ground-constrained elbow or knee can switch IK branches when a
        // target passes underneath it. Limit travel in world space, parent first.
        // Use clip progress, not frame count, so pause and slow motion still work.
        float step = Mathf.Max(0f, phase - previousRisePhase);
        previousRisePhase = phase;
        float release = Ramp(phase, 0.73f, 1f);
        foreach (var bone in ragdollBones)
            if (bone.IsArm) bone.SolvedArmRotation = bone.Transform.rotation;
        foreach (var bone in ragdollBones)
        {
            if (!bone.IsArm) continue;
            Transform joint = bone.Transform;
            float relax = Ramp(phase, bone.BoneName.EndsWith("_l") ? .765f : .72f, 1f);
            // Preserve each solved world angle while limiting its parent. Otherwise
            // the same lag is applied again at the elbow and again at the wrist.
            joint.rotation = bone.SolvedArmRotation;
            joint.localRotation = Quaternion.Slerp(joint.localRotation, RestingArmRotation(bone), relax);
            Quaternion desired = joint.rotation;
            Quaternion limited = Quaternion.RotateTowards(bone.LastRiseRotation, desired, (joint == freeHand ? 1020f : 820f) * step);
            joint.rotation = Quaternion.Slerp(limited, desired, release);
        }
    }

    private void KeepLimbAboveGround(Transform tip, float scale)
    {
        // During the handoff the animation and IK can each be valid while the
        // interpolated arc crosses the floor. Rotate each segment about its base.
        Transform middle = tip.parent;
        RaiseSegment(middle.parent, middle.position, recoveryFloor + 0.06f * scale);
        RaiseSegment(middle, tip.position, recoveryFloor + 0.06f * scale);
        RaiseSegment(tip, tip.TransformPoint(0.15f, 0f, 0f), recoveryFloor + 0.04f * scale);
    }

    private static void RaiseSegment(Transform pivot, Vector2 end, float floor)
    {
        if (end.y >= floor) return;
        Vector2 v = end - (Vector2)pivot.position;
        float length = v.magnitude;
        if (length < 0.001f) return;
        float y = Mathf.Clamp(floor - pivot.position.y, -length, length);
        Vector2 raised = new Vector2(Mathf.Sign(v.x) * Mathf.Sqrt(Mathf.Max(0f, length * length - y * y)), y);
        pivot.Rotate(Vector3.forward, Vector2.SignedAngle(v, raised), Space.World);
    }

    private static float Ramp(float phase, float start, float end) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, phase));

    // Two-link solve while the regular IK manager is disabled. Reach stops just
    // short of full extension so the knee/elbow cannot invert at the limit.
    private void Reach(Transform tip, Vector2 target, float bendSide, float weight, float tipPitch)
    {
        if (weight <= 0f || tip == null) return;
        Transform middle = tip.parent;
        Transform root = middle.parent;
        Vector2 upper = middle.position - root.position;
        Vector2 lower = tip.position - middle.position;
        Vector2 delta = target - (Vector2)root.position;
        float a = upper.magnitude, b = lower.magnitude;
        if (a < 0.001f || b < 0.001f || delta.sqrMagnitude < 0.000001f) return;
        float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + 0.001f, (a + b) * 0.997f);
        float shoulder = Mathf.Acos(Mathf.Clamp((a*a + d*d - b*b) / (2f*a*d), -1f, 1f)) * Mathf.Rad2Deg;
        float joint = Mathf.Acos(Mathf.Clamp((d*d - a*a - b*b) / (2f*a*b), -1f, 1f)) * Mathf.Rad2Deg;
        float turn = Vector2.SignedAngle(upper, delta) + bendSide * shoulder;
        float fold = -bendSide * joint - Vector2.SignedAngle(upper, lower);
        root.Rotate(Vector3.forward, Mathf.DeltaAngle(0f, turn) * weight, Space.World);
        middle.Rotate(Vector3.forward, Mathf.DeltaAngle(0f, fold) * weight, Space.World);
        Vector2 desired = skeletonRoot.TransformVector(Quaternion.Euler(0f, 0f, tipPitch) * Vector3.right);
        tip.Rotate(Vector3.forward, Vector2.SignedAngle(tip.TransformVector(Vector3.right), desired) * weight, Space.World);
    }

    // Start from the actual fallen angles. Blending from the clip here used
    // to send a boot through the air when the hip rolled across 180 degrees.
    private void PlaceRecoveryLeg(Transform boot, bool front, bool onBack, float phase,
        float facing, float scale, Vector2 anchor)
    {
        Transform shin = boot.parent;
        Transform thigh = shin.parent;
        float kneel = Ramp(phase, .095f, .37f);
        Quaternion basis = skeletonRoot.rotation;
        Quaternion start = front ? frontThighStart : rearThighStart;
        thigh.rotation = Quaternion.Slerp(start, basis * Quaternion.Euler(0, 0, -93f), onBack ? 0f : kneel);
        shin.rotation = Quaternion.Slerp(front ? frontShinStart : rearShinStart,
            basis * Quaternion.Euler(0, 0, -175f), onBack ? 0f : kneel);
        boot.rotation = front ? frontSoleStart : rearSoleStart;

        float gather = front ? Ramp(phase, .06f, .40f) : Ramp(phase, .17f, .57f);
        float plant = front ? Ramp(phase, .315f, .56f) : Ramp(phase, .39f, .59f);
        Vector2 goal = anchor + new Vector2((front ? .265f : -.39f) * facing, front ? .115f : .17f) * scale;
        float footRoll = Ramp(phase, .6f, .82f);
        if (!front) goal += new Vector2(.18f * facing, -.055f) * (scale * footRoll);
        if (onBack)
        {
            goal = Vector2.Lerp(front ? landedFrontBoot : landedRearBoot, goal, gather);
            goal.y += (front ? .04f : .095f) * scale * Mathf.Sin(Mathf.PI * gather);
            plant = Ramp(phase, .025f, .19f);
        }
        // Keep the lead sole fixed until the rear toe comes under the hips.
        Vector2 rest = front ? standingFrontBoot : standingRearBoot;
        goal = Vector2.Lerp(goal, rest, Ramp(phase, front ? .81f : .76f, .98f));
        Reach(boot, goal, facing, plant, front ? 0f : -28f * (1f - footRoll));
    }

    private void RestoreClipPose()
    {
        if (!recoveryPoseApplied) return;
        foreach (var bone in ragdollBones)
            bone.Transform.SetLocalPositionAndRotation(bone.ClipPosition, bone.ClipRotation);
        recoveryPoseApplied = false;
    }

    private void UpdateGetUpCompletion()
    {
        if (rigAnimator == null || !rigAnimator.isActiveAndEnabled || rigAnimator.runtimeAnimatorController == null)
        {
            WarnGetUpRecovery("lost its active Animator while the authored get-up was running.");
            CompleteKnockdownRecovery();
            return;
        }

        getUpElapsed += Time.deltaTime;
        if (getUpElapsed >= GetUpTimeoutSeconds)
        {
            WarnGetUpRecovery("timed out waiting for the authored get-up.");
            CompleteKnockdownRecovery();
        }
    }

    private void HandleFullBodyActionFinished(PlayerAnimationAction action, bool completedNormally)
    {
        if (!isGettingUp || (action != PlayerAnimationAction.GetUpFaceUp && action != PlayerAnimationAction.GetUpFaceDown))
            return;
        if (!completedNormally)
            WarnGetUpRecovery("could not complete the authored get-up.");
        CompleteKnockdownRecovery();
    }

    private void CompleteKnockdownRecovery()
    {
        RestoreClipPose();
        isGettingUp = false;
        isActive = false;
        isKnockdown = false;
        blendingRiseExit = hasRiseSample && rigAnimator && rigAnimator.isActiveAndEnabled;
        riseExitTime = 0f;
        hasRiseSample = false;
        FinishRecovery();
    }

    private void WarnGetUpRecovery(string message)
    {
        if (hasLoggedGetUpRecoveryWarning)
        {
            return;
        }

        hasLoggedGetUpRecoveryWarning = true;
        Debug.LogWarning($"{nameof(PlayerRagdoll2D)} on '{name}' {message} Gameplay control will be restored without the authored get-up animation.", this);
    }

    private void FinishRecovery()
    {
        RecoveryPoseRequested?.Invoke();

        ResetRigToInitialPose();
        RestoreRigDrivers();
        Physics2D.SyncTransforms();
        KnockdownEnded?.Invoke();
    }

    private void ResetRigToInitialPose()
    {
        if (rigPoseRoot != null)
        {
            rigPoseRoot.localPosition = initialRigPoseRootLocalPosition;
            rigPoseRoot.localRotation = initialRigPoseRootLocalRotation;
        }

        for (int index = 0; index < ragdollBones.Count; index++)
        {
            RagdollBone bone = ragdollBones[index];
            bone.Transform.localPosition = bone.InitialLocalPosition;
            bone.Transform.localRotation = bone.IsArm ? RestingArmRotation(bone) : bone.InitialLocalRotation;
        }
    }

    private bool AreAllBodiesSettled()
    {
        // Joint correction can keep light extremities vibrating after the torso has settled.
        bool resting = torsoLanded && supportedTime > 1.2f &&
            pelvisBody.linearVelocity.sqrMagnitude < .0016f && chestBody.linearVelocity.sqrMagnitude < .0016f;
        float linearThreshold = resting ? .12f : SettleLinearSpeedThreshold;
        float angularThreshold = resting ? 16f : SettleAngularSpeedThreshold;
        bool foundSimulatedBody = false;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            Rigidbody2D body = ragdollBones[index].Body;
            if (!body.simulated)
            {
                continue;
            }

            foundSimulatedBody = true;
            if (body.linearVelocity.sqrMagnitude > linearThreshold * linearThreshold
                || Mathf.Abs(body.angularVelocity) > angularThreshold)
            {
                return false;
            }
        }

        return foundSimulatedBody;
    }

    private void FreezeRagdollPose()
    {
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            Rigidbody2D body = ragdollBones[index].Body;
            if (!body.simulated)
            {
                continue;
            }

            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.simulated = false;
        }

        isActive = false;
        isKnockdown = false;
    }

    private sealed class BoneDefinition
    {
        public readonly string Path;
        public readonly string ParentPath;
        public readonly float ColliderLength;
        public readonly float ColliderWidth;
        public readonly float ColliderOffsetX;
        public readonly float ColliderOffsetY;
        public readonly CapsuleDirection2D ColliderDirection;
        public readonly float Mass;
        public readonly float MinimumJointAngle;
        public readonly float MaximumJointAngle;

        public BoneDefinition(
            string path,
            string parentPath,
            float colliderLength,
            float colliderWidth,
            float colliderOffsetX,
            float colliderOffsetY,
            CapsuleDirection2D colliderDirection,
            float mass,
            float minimumJointAngle,
            float maximumJointAngle)
        {
            Path = path;
            ParentPath = parentPath;
            ColliderLength = colliderLength;
            ColliderWidth = colliderWidth;
            ColliderOffsetX = colliderOffsetX;
            ColliderOffsetY = colliderOffsetY;
            ColliderDirection = colliderDirection;
            Mass = mass;
            MinimumJointAngle = minimumJointAngle;
            MaximumJointAngle = maximumJointAngle;
        }
    }

    private sealed class RagdollBone
    {
        public readonly BoneDefinition Definition;
        public readonly string BoneName;
        public readonly bool IsArm;
        public Quaternion LastRiseRotation, SolvedArmRotation;
        public readonly Transform Transform;
        public readonly Rigidbody2D Body;
        public readonly CapsuleCollider2D Collider;
        public readonly HingeJoint2D Joint;
        public readonly Vector3 InitialLocalPosition;
        public readonly Quaternion InitialLocalRotation;
        public Vector3 ClipPosition, ExitPosition;
        public Quaternion ExitRotation;
        public float HitWeight;
        public Quaternion LandedRotation, ClipRotation;

        public RagdollBone(
            BoneDefinition definition,
            Transform transform,
            Rigidbody2D body,
            CapsuleCollider2D collider,
            HingeJoint2D joint)
        {
            Definition = definition;
            BoneName = transform.name;
            IsArm = definition.Path.Contains("/arm_");
            Transform = transform;
            Body = body;
            Collider = collider;
            Joint = joint;
            InitialLocalPosition = transform.localPosition;
            InitialLocalRotation = transform.localRotation;
        }
    }
}
