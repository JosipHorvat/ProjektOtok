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
    private const float DefaultKnockdownLaunchSpeed = 9f;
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
    private const float DefaultKnockdownSettleDuration = 0.12f;
    private const float GetUpTimeoutSeconds = 3f;
    private const string GroundLayerName = "Ground";

    [Header("Death response")]
    [Tooltip("Capped impulse applied at the lethal hit location on the nearest ragdoll body.")]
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
    [Tooltip("How long the ragdoll must be settled on the ground before control returns.")]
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
        new BoneDefinition("root/pelvis/hip/thigh_l/calf_l/foot_01_l", "root/pelvis/hip/thigh_l/calf_l", 0.22f, 0.12f, 0.08f, 0f, CapsuleDirection2D.Horizontal, 0.12f, -30f, 30f),
        new BoneDefinition("root/pelvis/hip/thigh_l/calf_l/foot_01_l/foot_02_l", "root/pelvis/hip/thigh_l/calf_l/foot_01_l", 0.16f, 0.10f, 0.06f, 0f, CapsuleDirection2D.Horizontal, 0.07f, -20f, 20f),
        new BoneDefinition("root/pelvis/hip/thigh_r", "root/pelvis/hip", 0.40f, 0.17f, 0.20f, 0f, CapsuleDirection2D.Horizontal, 0.34f, -45f, 45f),
        new BoneDefinition("root/pelvis/hip/thigh_r/calf_r", "root/pelvis/hip/thigh_r", 0.38f, 0.13f, 0.19f, 0f, CapsuleDirection2D.Horizontal, 0.24f, -60f, 60f),
        new BoneDefinition("root/pelvis/hip/thigh_r/calf_r/foot_01_r", "root/pelvis/hip/thigh_r/calf_r", 0.22f, 0.12f, 0.08f, 0f, CapsuleDirection2D.Horizontal, 0.12f, -30f, 30f),
        new BoneDefinition("root/pelvis/hip/thigh_r/calf_r/foot_01_r/foot_02_r", "root/pelvis/hip/thigh_r/calf_r/foot_01_r", 0.16f, 0.10f, 0.06f, 0f, CapsuleDirection2D.Horizontal, 0.07f, -20f, 20f)
    };

    private readonly List<RagdollBone> ragdollBones = new List<RagdollBone>();
    private readonly List<Behaviour> rigDriversToRestore = new List<Behaviour>();
    private Animator rigAnimator;
    private Transform skeletonRoot;
    private Transform rigPoseRoot;
    private Vector3 initialRigPoseRootLocalPosition;
    private Quaternion initialRigPoseRootLocalRotation;
    private Transform pelvisTransform;
    private Rigidbody2D chestBody;
    private Collider2D rootMovementCollider;
    private bool isInitialized;
    private bool isActive;
    private bool isKnockdown;
    private bool isGettingUp;
    private bool hasLoggedGetUpRecoveryWarning;
    private float getUpElapsed;
    private PlayerAnimationController animationController;
    private float settleTimer;
    private float knockdownElapsed;
    private Vector3 knockdownPelvisOffset;
    private Vector3 knockdownRootPosition;
    private float knockdownRootColliderBottomOffset;

    /// <summary>Whether a nonlethal bull-rush ragdoll currently owns player control.</summary>
    public bool IsKnockdownActive => (isActive && isKnockdown) || isGettingUp;

    /// <summary>Raised when a nonlethal knockdown begins; the argument is the transform that tracks the flying body.</summary>
    public event System.Action<Transform> KnockdownStarted;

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
        rootMovementCollider = GetComponent<Collider2D>();
        knockdownRootColliderBottomOffset = rootMovementCollider != null
            ? rootMovementCollider.bounds.min.y - transform.position.y
            : 0f;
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
            UpdateGetUpCompletion();
        }
    }

    private void FixedUpdate()
    {
        if (!isActive || !isInitialized || isGettingUp)
        {
            return;
        }

        if (isKnockdown)
        {
            UpdateKnockdownRecovery();
            return;
        }

        if (!AreAllBodiesSettled())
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
    public bool Activate(Vector2 hitPoint, Vector2 hitDirection)
    {
        if (isActive)
        {
            isKnockdown = false;
            return true;
        }

        if (!isInitialized)
        {
            DisableRigDrivers();
            return false;
        }

        isKnockdown = false;
        DisableRigDrivers();
        EnableRagdollPhysics();
        ApplyImpactImpulse(hitPoint, hitDirection, deathImpulse, maximumDeathImpulse, upwardImpulseBias);
        return true;
    }

    /// <summary>Temporarily activates the ragdoll and launches the whole body, restoring the animated rig after landing.</summary>
    /// <param name="launchSpeedOverride">Launch speed in units per second; zero or less uses the configured speed.</param>
    public bool ActivateKnockdown(Vector2 hitPoint, Vector2 hitDirection, float launchSpeedOverride = 0f)
    {
        if (!isInitialized || isActive || pelvisTransform == null)
        {
            return false;
        }

        isKnockdown = true;
        knockdownElapsed = 0f;
        settleTimer = 0f;
        knockdownRootPosition = transform.position;
        knockdownPelvisOffset = pelvisTransform.position - transform.position;
        DisableRigDrivers();
        EnableRagdollPhysics();
        float launchSpeed = launchSpeedOverride > 0f ? launchSpeedOverride : knockdownLaunchSpeed;
        LaunchRagdoll(hitDirection, Mathf.Min(launchSpeed, maximumKnockdownLaunchSpeed));
        KnockdownStarted?.Invoke(pelvisTransform);
        return true;
    }

    private void LaunchRagdoll(Vector2 launchDirection, float launchSpeed)
    {
        if (ragdollBones.Count == 0 || launchSpeed <= 0f)
        {
            return;
        }

        if (launchDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            launchDirection = Vector2.up;
        }

        Vector2 velocity = (launchDirection.normalized + Vector2.up * knockdownUpwardBias).normalized * launchSpeed;
        // Rotate the whole body rigidly around its center so it keeps its human shape while tumbling.
        float spinSign = -Mathf.Sign(velocity.x == 0f ? 1f : velocity.x);
        float angularSpeed = spinSign * knockdownSpinSpeed;
        float angularSpeedRadians = angularSpeed * Mathf.Deg2Rad;
        Vector2 bodyCenter = pelvisTransform.position;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            Rigidbody2D body = ragdollBones[index].Body;
            Vector2 offset = body.worldCenterOfMass - bodyCenter;
            Vector2 tangential = new Vector2(-offset.y, offset.x) * angularSpeedRadians;
            body.linearVelocity = velocity + tangential;
            body.angularVelocity = angularSpeed;
        }
    }

    private void EnableRagdollPhysics()
    {
        isActive = true;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            RagdollBone bone = ragdollBones[index];
            bone.Body.linearVelocity = Vector2.zero;
            bone.Body.angularVelocity = 0f;
            bone.Body.gravityScale = isKnockdown ? knockdownGravityScale : 1f;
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
            float limitScale = isKnockdown ? knockdownJointLimitScale : 1f;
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

            Rigidbody2D body = boneTransform.GetComponent<Rigidbody2D>();
            if (body == null)
            {
                body = boneTransform.gameObject.AddComponent<Rigidbody2D>();
            }

            body.bodyType = RigidbodyType2D.Dynamic;
            body.mass = definition.Mass;
            body.gravityScale = 1f;
            body.linearDamping = 0.2f;
            body.angularDamping = 2.2f;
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
            collider.offset = new Vector2(definition.ColliderOffsetX, definition.ColliderOffsetY);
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

            bodiesByPath.Add(definition.Path, body);
            ragdollBones.Add(new RagdollBone(definition, boneTransform, body, collider, joint));
            if (definition.Path == "root/pelvis")
            {
                pelvisTransform = boneTransform;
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

    private void EnableAnimatorForGetUp()
    {
        if (rigAnimator == null)
        {
            return;
        }

        // The authored get-up owns the full visual pose; keep IK and procedural pose drivers disabled until it ends.
        for (int index = 0; index < rigDriversToRestore.Count; index++)
        {
            if (rigDriversToRestore[index] == rigAnimator)
            {
                rigAnimator.enabled = true;
                return;
            }
        }

        rigAnimator.enabled = true;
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

    private void UpdateKnockdownRecovery()
    {
        knockdownElapsed += Time.fixedDeltaTime;
        bool hasGroundContact = HasGroundContact();
        if (knockdownElapsed >= knockdownMinimumDuration && hasGroundContact && AreAllBodiesSettled())
        {
            settleTimer += Time.fixedDeltaTime;
        }
        else
        {
            settleTimer = 0f;
        }

        if (settleTimer >= knockdownSettleDuration
            || knockdownElapsed >= knockdownMaximumDuration)
        {
            RecoverFromKnockdown();
        }
    }

    private bool HasGroundContact()
    {
        int groundLayer = LayerMask.NameToLayer(GroundLayerName);
        if (groundLayer < 0)
        {
            return false;
        }

        int groundLayerMask = 1 << groundLayer;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            Collider2D boneCollider = ragdollBones[index].Collider;
            if (boneCollider.enabled && boneCollider.IsTouchingLayers(groundLayerMask))
            {
                return true;
            }
        }

        return false;
    }

    private void RecoverFromKnockdown()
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

        Vector3[] landedPositions = new Vector3[ragdollBones.Count];
        Quaternion[] landedRotations = new Quaternion[ragdollBones.Count];
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            landedPositions[index] = ragdollBones[index].Transform.position;
            landedRotations[index] = ragdollBones[index].Transform.rotation;
        }

        transform.position = new Vector3(recoveryRootX, recoveryRootY, knockdownRootPosition.z);
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            ragdollBones[index].Transform.SetPositionAndRotation(landedPositions[index], landedRotations[index]);
        }

        Physics2D.SyncTransforms();
        settleTimer = 0f;
        BeginAuthoredGetUp();
    }

    private void BeginAuthoredGetUp()
    {
        bool landedFaceUp = pelvisTransform.up.y >= 0f;
        isGettingUp = true;
        getUpElapsed = 0f;
        EnableAnimatorForGetUp();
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

        GetUpAnimationRequested.Invoke(landedFaceUp);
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
            bone.Transform.localRotation = bone.InitialLocalRotation;
        }
    }

    private bool AreAllBodiesSettled()
    {
        float linearThresholdSquared = SettleLinearSpeedThreshold * SettleLinearSpeedThreshold;
        bool foundSimulatedBody = false;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            Rigidbody2D body = ragdollBones[index].Body;
            if (!body.simulated)
            {
                continue;
            }

            foundSimulatedBody = true;
            if (body.linearVelocity.sqrMagnitude > linearThresholdSquared
                || Mathf.Abs(body.angularVelocity) > SettleAngularSpeedThreshold)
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

    private void ApplyImpactImpulse(Vector2 hitPoint, Vector2 hitDirection, float impulse, float maximumImpulse, float upwardBias)
    {
        if (ragdollBones.Count == 0 || impulse <= 0f || maximumImpulse <= 0f)
        {
            return;
        }

        RagdollBone impactBone = FindClosestRagdollBone(hitPoint);
        if (impactBone == null)
        {
            return;
        }

        Vector2 impulseDirection = hitDirection;
        if (impulseDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            impulseDirection = (Vector2)impactBone.Body.worldCenterOfMass - hitPoint;
        }

        if (impulseDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            impulseDirection = Vector2.up;
        }

        impulseDirection = (impulseDirection.normalized + Vector2.up * upwardBias).normalized;
        float scaledImpulse = Mathf.Min(impulse, maximumImpulse);
        Vector2 applicationPoint = impactBone.Collider.ClosestPoint(hitPoint);
        if ((applicationPoint - hitPoint).sqrMagnitude <= Mathf.Epsilon)
        {
            applicationPoint = hitPoint;
        }

        impactBone.Body.AddForceAtPosition(
            impulseDirection * scaledImpulse,
            applicationPoint,
            ForceMode2D.Impulse);
    }

    private RagdollBone FindClosestRagdollBone(Vector2 worldPoint)
    {
        RagdollBone closestBone = null;
        float closestDistanceSquared = float.PositiveInfinity;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            RagdollBone bone = ragdollBones[index];
            float distanceSquared = ((Vector2)bone.Body.worldCenterOfMass - worldPoint).sqrMagnitude;
            if (distanceSquared >= closestDistanceSquared)
            {
                continue;
            }

            closestDistanceSquared = distanceSquared;
            closestBone = bone;
        }

        return closestBone;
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
        public readonly Transform Transform;
        public readonly Rigidbody2D Body;
        public readonly CapsuleCollider2D Collider;
        public readonly HingeJoint2D Joint;
        public readonly Vector3 InitialLocalPosition;
        public readonly Quaternion InitialLocalRotation;

        public RagdollBone(
            BoneDefinition definition,
            Transform transform,
            Rigidbody2D body,
            CapsuleCollider2D collider,
            HingeJoint2D joint)
        {
            Definition = definition;
            Transform = transform;
            Body = body;
            Collider = collider;
            Joint = joint;
            InitialLocalPosition = transform.localPosition;
            InitialLocalRotation = transform.localRotation;
        }
    }
}
