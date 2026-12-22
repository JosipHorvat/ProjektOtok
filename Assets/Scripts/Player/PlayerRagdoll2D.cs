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
    private Transform hip;
    private WeaponHoldController weaponHold;
    private Transform leftHand, rightHand, frontBoot, rearBoot;
    private Transform braceHand => armedRise ? rightHand : leftHand;
    private Transform freeHand => armedRise ? leftHand : rightHand;
    private bool armedRise;
    private Quaternion landedUpperArm;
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
    private Quaternion landedPelvisRotation;
    private float recoveryFloor;
    private bool recoveryPoseApplied;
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
        if (isGettingUp)
        {
            RestoreClipPose();
            UpdateGetUpCompletion();
        }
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
            if (definition.Path == "root/pelvis/hip") hip = boneTransform;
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
        armedRise = weaponHold && weaponHold.HasFallGrip;
        landedUpperArm = freeHand.parent.parent.rotation;
        landedPelvisRotation = pelvisTransform.rotation;
        recoveryFloor = recoveryRootY + knockdownRootColliderBottomOffset;
        foreach (var bone in ragdollBones)
        {
            bone.LandedPosition = bone.Transform == frontBoot || bone.Transform == rearBoot
                ? bone.InitialLocalPosition : bone.Transform.localPosition;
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
        GetUpAnimationRequested.Invoke(landedFaceUp);
        if (isGettingUp) RiseStarted?.Invoke();
    }

    private void LateUpdate()
    {
        if (isGettingUp && rigAnimator && rigAnimator.isActiveAndEnabled) ApplyRisePose();
        // Runs after the arm solver and get-up pose, before the hand sprites and skinning.
        if (weaponHold) weaponHold.FollowFallGrip(!isActive && !isGettingUp && !IsFatalFall);
    }

    private void ApplyRisePose()
    {
        var state = rigAnimator.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash != PlayerAnimatorIds.GetUpFaceUp &&
            state.fullPathHash != PlayerAnimatorIds.GetUpFaceDown) return;

        float phase = Mathf.Clamp01(state.normalizedTime);
        float blend = Ramp(phase, 0.04f, 0.46f);
        float support = Mathf.SmoothStep(1f, 0f, (phase - 0.72f) / 0.28f);
        // Keep ownership through the final frame. Both clips end in a weapon pose.
        // The chest starts the rise. Stay folded over the planted legs briefly
        // before opening the shoulders at the end of the push.
        float effort = Ramp(phase, 0.06f, 0.37f) * (1f - Ramp(phase, 0.50f, 0.76f));
        float lead = state.fullPathHash == PlayerAnimatorIds.GetUpFaceUp ? 1f : -1f;
        float drive = Ramp(phase, 0.35f, 0.60f) * (1f - Ramp(phase, 0.60f, 0.89f));
        float settle = Ramp(phase, 0.78f, 0.89f) * (1f - Ramp(phase, 0.89f, 1f));

        foreach (var bone in ragdollBones)
        {
            Transform joint = bone.Transform;
            bone.ClipPosition = joint.localPosition;
            bone.ClipRotation = joint.localRotation;
            if (joint == pelvisTransform) continue;
            joint.localPosition = Vector3.Lerp(bone.LandedPosition, bone.ClipPosition, blend);
            joint.localRotation = Quaternion.Slerp(bone.LandedRotation, bone.ClipRotation, blend);
            if (bone.Body == chestBody)
                joint.localRotation *= Quaternion.Euler(0f, 0f, lead * 16f * effort - 15f * drive + 4f * settle);
            if (bone.BoneName == "neck_1")
                joint.localRotation *= Quaternion.Euler(0f, 0f, lead * 12f * effort + 8f * drive - 4f * settle);
        }
        recoveryPoseApplied = true;
        // The clip pivots around its authored root. Keep the hips over the landing
        // point instead of sweeping sideways as the spine turns upright.
        // The hand takes the initial load. Shift over the lead boot, compress
        // briefly, then extend the legs before the shoulders finish settling.
        float facing = Mathf.Sign(skeletonRoot.TransformVector(Vector3.right).x);
        float scale = skeletonRoot.TransformVector(Vector3.up).magnitude;
        float tuck = Ramp(phase, 0.075f, 0.44f);
        float push = Ramp(phase, 0.46f, 0.93f);
        float compression = Ramp(phase, .32f, .46f) * (1f - Ramp(phase, .46f, .61f));
        Vector3 hips = pelvisTransform.position;
        float crouchY = Mathf.Lerp(landedPelvis.y, recoveryFloor + 0.60f * scale, tuck);
        hips.y = Mathf.Lerp(crouchY, hips.y, push) + scale * (.024f * settle - .045f * compression);
        hips.x = Mathf.Lerp(landedPelvis.x + facing * scale * (0.09f * drive - lead * 0.04f * effort),
            hips.x, Ramp(phase, 0.56f, 0.96f));
        pelvisTransform.SetPositionAndRotation(hips,
            Quaternion.Slerp(landedPelvisRotation, pelvisTransform.rotation, blend));
        ShapeGetUpLegs(phase);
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
        float plant = Ramp(phase, 0.05f, 0.44f);
        float trail = Ramp(phase, 0.12f, 0.53f);
        Vector2 front = Vector2.Lerp(landedFrontBoot, anchor + new Vector2(0.20f * facing, 0.079f) * scale, plant);
        Vector2 rear = Vector2.Lerp(landedRearBoot, anchor + new Vector2(-0.25f * facing, 0.13f) * scale, trail);
        front.y += scale * 0.08f * Mathf.Sin(Mathf.PI * plant);
        rear.y += scale * 0.06f * Mathf.Sin(Mathf.PI * trail);
        Reach(frontBoot, front, facing, Ramp(phase, 0.04f, 0.24f) * (1f - Ramp(phase, 0.77f, 0.99f)), 0f);
        Reach(rearBoot, rear, facing, Ramp(phase, 0.09f, 0.30f) * (1f - Ramp(phase, 0.72f, 0.98f)), -21f);

        float brace = Ramp(phase, 0.01f, 0.16f);
        Vector2 palm = anchor + new Vector2(lead * 0.30f * facing, 0.065f) * scale;
        float peel = Ramp(phase, 0.42f, 0.78f);
        Vector2 ready = (Vector2)chestBody.transform.position + new Vector2(-0.09f * facing, -0.30f) * scale;
        // The elbow starts on the open side of the torso. Straighten through
        // the push before bringing the forearm back into guard.
        float elbowSide = Mathf.Lerp(-lead, -1f, Ramp(phase, 0.31f, 0.45f));
        Reach(braceHand, Vector2.Lerp(palm, ready, peel), elbowSide * facing, brace, -64f * peel);
        ShapeFreeArm(phase);

        KeepLimbAboveGround(frontBoot, scale);
        KeepLimbAboveGround(rearBoot, scale);
        KeepLimbAboveGround(braceHand, scale);
        KeepLimbAboveGround(freeHand, scale);
        SmoothRiseLimbs(phase);
        SupportWrist(braceHand, scale);
        SupportWrist(freeHand, scale);
    }

    private void ShapeFreeArm(float phase)
    {
        // Draw the elbow beside the ribs, letting the wrist follow the forearm.
        Transform elbow = freeHand.parent;
        Transform shoulder = elbow.parent;
        float draw = Ramp(phase, 0.05f, 0.53f);
        float curl = Ramp(phase, 0.19f, 0.52f) * (1f - Ramp(phase, 0.58f, 0.95f));
        Quaternion down = skeletonRoot.rotation * Quaternion.Euler(0f, 0f, -86f - 19f * curl);
        shoulder.rotation = Quaternion.Slerp(landedUpperArm, down, draw);
        elbow.localRotation = Quaternion.Slerp(elbow.localRotation,
            Quaternion.Euler(0f, 0f, 14f + 48f * curl), draw);
        freeHand.localRotation = Quaternion.Slerp(freeHand.localRotation,
            Quaternion.Euler(0f, 0f, -6f), Ramp(phase, 0.10f, 0.48f));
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

    private void SmoothRiseLimbs(float phase)
    {
        // A ground-constrained elbow or knee can switch IK branches when a
        // target passes underneath it. Limit travel in world space, parent first.
        // Use clip progress, not frame count, so pause and slow motion still work.
        float step = Mathf.Max(0f, phase - previousRisePhase);
        previousRisePhase = phase;
        float release = Ramp(phase, 0.73f, 1f);
        foreach (var bone in ragdollBones)
        {
            if (!bone.IsLimb) continue;
            Transform joint = bone.Transform;
            if (bone.IsArm)
            {
                // Interpolate to a stable endpoint instead of fading the solve
                // against an animated arm crossing the +/-180 degree seam.
                float relax = Ramp(phase, bone.BoneName.EndsWith("_l") ? 0.71f : 0.63f, 1f);
                joint.localRotation = Quaternion.Slerp(joint.localRotation, RestingArmRotation(bone), relax);
            }
            Quaternion desired = joint.rotation;
            Quaternion limited = Quaternion.RotateTowards(bone.LastRiseRotation, desired, 405f * step);
            joint.rotation = Quaternion.Slerp(limited, desired, release);
            bone.LastRiseRotation = joint.rotation;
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

    private void ShapeGetUpLegs(float phase)
    {
        // The two clips rotate the hip in opposite directions. Define the crouch
        // in character space so both knees fold forward regardless of facing.
        Vector3 axis = skeletonRoot.InverseTransformVector(hip.TransformVector(Vector3.right));
        float hipAngle = Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg;
        foreach (var bone in ragdollBones)
        {
            float angle;
            bool front;
            switch (bone.BoneName)
            {
                case "thigh_l": angle = -25f - hipAngle; front = true; break;
                case "thigh_r": angle = -48f - hipAngle; front = false; break;
                case "calf_l": angle = -91f; front = true; break;
                case "calf_r": angle = -102f; front = false; break;
                case "foot_01_l": angle = 106f; front = true; break;
                case "foot_01_r": angle = 102f; front = false; break;
                default: continue;
            }
            float tuck = Mathf.SmoothStep(0f, 1f, (phase - (front ? 0.06f : 0.12f)) / 0.45f);
            bool knee = bone.BoneName == "calf_l" || bone.BoneName == "calf_r";
            if (knee)
            {
                // Fold before the thigh swings under the body. Otherwise a straight
                // leg sweeps through the floor and pushes the hips up too early.
                tuck = Mathf.SmoothStep(0f, 1f, (phase - 0.04f) / 0.31f);
                angle -= 15f * Mathf.SmoothStep(1f, 0f, (phase - 0.34f) / 0.20f);
            }
            float stand = Mathf.SmoothStep(0f, 1f, (phase - (front ? 0.51f : 0.55f)) / (front ? 0.49f : 0.45f));
            Quaternion crouch = Quaternion.Slerp(bone.LandedRotation, Quaternion.Euler(0f, 0f, angle), tuck);
            Quaternion target = bone.ClipRotation;
            if (knee)
            {
                float bend = Mathf.DeltaAngle(0f, target.eulerAngles.z);
                target = Quaternion.Euler(0f, 0f, Mathf.Min(0f, bend));
            }
            bone.Transform.localRotation = Quaternion.Slerp(crouch, target, stand);
        }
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
        public readonly bool IsArm, IsLimb;
        public Quaternion LastRiseRotation;
        public readonly Transform Transform;
        public readonly Rigidbody2D Body;
        public readonly CapsuleCollider2D Collider;
        public readonly HingeJoint2D Joint;
        public readonly Vector3 InitialLocalPosition;
        public readonly Quaternion InitialLocalRotation;
        public Vector3 LandedPosition, ClipPosition;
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
            IsLimb = IsArm || definition.Path.Contains("/thigh_");
            Transform = transform;
            Body = body;
            Collider = collider;
            Joint = joint;
            InitialLocalPosition = transform.localPosition;
            InitialLocalRotation = transform.localRotation;
        }
    }
}
