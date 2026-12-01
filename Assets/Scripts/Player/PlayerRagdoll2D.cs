using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.U2D.IK;

/// <summary>Builds a dormant 2D ragdoll on the lowercase player rig and activates it on death.</summary>
[DisallowMultipleComponent]
public sealed class PlayerRagdoll2D : MonoBehaviour
{
    private const float SettleLinearSpeedThreshold = 0.04f;
    private const float SettleAngularSpeedThreshold = 1.5f;
    private const float DefaultDeathImpulse = 1.5f;
    private const float DefaultMaximumDeathImpulse = 3f;
    private const float DefaultUpwardImpulseBias = 0.12f;
    private const float DefaultSettleDuration = 0.6f;

    [Header("Death response")]
    [Tooltip("Capped impulse applied at the lethal hit location on the nearest ragdoll body.")]
    [SerializeField, Min(0f)] private float deathImpulse = DefaultDeathImpulse;
    [Tooltip("Maximum magnitude of the death impulse, in impulse units.")]
    [SerializeField, Min(0f)] private float maximumDeathImpulse = DefaultMaximumDeathImpulse;
    [Tooltip("Small upward bias added to the lethal hit direction.")]
    [SerializeField, Range(0f, 0.5f)] private float upwardImpulseBias = DefaultUpwardImpulseBias;
    [Tooltip("Seconds the complete rig must remain almost motionless before its pose is frozen.")]
    [SerializeField, Min(0.1f)] private float settleDuration = DefaultSettleDuration;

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
    private Animator rigAnimator;
    private Transform skeletonRoot;
    private Rigidbody2D chestBody;
    private bool isInitialized;
    private bool activationAttempted;
    private bool isActive;
    private float settleTimer;

    private void Awake()
    {
        InitializeRagdoll();
    }

    private void FixedUpdate()
    {
        if (!isActive || !isInitialized)
        {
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

    /// <summary>Enables the configured rig physics once and applies a capped impulse from the lethal hit.</summary>
    public bool Activate(Vector2 hitPoint, Vector2 hitDirection)
    {
        if (activationAttempted)
        {
            return false;
        }

        activationAttempted = true;
        DisableRigDrivers();
        if (!isInitialized)
        {
            return false;
        }

        isActive = true;
        for (int index = 0; index < ragdollBones.Count; index++)
        {
            RagdollBone bone = ragdollBones[index];
            bone.Body.linearVelocity = Vector2.zero;
            bone.Body.angularVelocity = 0f;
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
            float deathPoseJointAngle = bone.Joint.jointAngle;
            bone.Joint.limits = new JointAngleLimits2D
            {
                min = Mathf.Clamp(deathPoseJointAngle + bone.Definition.MinimumJointAngle, -180f, 180f),
                max = Mathf.Clamp(deathPoseJointAngle + bone.Definition.MaximumJointAngle, -180f, 180f)
            };
            bone.Joint.enabled = true;
        }

        Physics2D.SyncTransforms();
        ApplyDeathImpulse(hitPoint, hitDirection);
        return true;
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

        Behaviour[] rigBehaviours = skeletonRoot.GetComponentsInChildren<Behaviour>(true);
        for (int index = 0; index < rigBehaviours.Length; index++)
        {
            Behaviour rigBehaviour = rigBehaviours[index];
            if (rigBehaviour is Animator
                || rigBehaviour is IKManager2D
                || rigBehaviour is LimbSolver2D
                || rigBehaviour is WeaponHoldController
                || rigBehaviour is PlayerLocomotionIKController
                || rigBehaviour is PlayerSquash
                || rigBehaviour is PlayerSlopeVisuals
                || rigBehaviour is PlayerReloadController)
            {
                rigBehaviour.enabled = false;
            }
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
    }

    private void ApplyDeathImpulse(Vector2 hitPoint, Vector2 hitDirection)
    {
        if (ragdollBones.Count == 0 || deathImpulse <= 0f || maximumDeathImpulse <= 0f)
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

        impulseDirection = (impulseDirection.normalized + Vector2.up * upwardImpulseBias).normalized;
        float scaledImpulse = Mathf.Min(deathImpulse, maximumDeathImpulse);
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
        }
    }
}
