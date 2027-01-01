using UnityEngine;

/// <summary>Articulates the fall and the push out of the crouch after normal IK.</summary>
[DefaultExecutionOrder(8)]
[RequireComponent(typeof(EnemyPatrolMovement))]
public sealed class EnemyRecoveryPose : MonoBehaviour
{
    public Transform chest, neck, frontThigh, rearThigh, frontShin, rearShin, elbow, supportArm;
    private EnemyPatrolMovement movement;
    private Transform[] joints;
    private float[] offsets;

    private void Awake()
    {
        movement = GetComponent<EnemyPatrolMovement>();
        joints = new[] { chest, neck, frontThigh, rearThigh, frontShin, rearShin, elbow, supportArm };
        offsets = new float[joints.Length];
    }

    private void Update() => Restore();
    private void OnDisable() => Restore();

    private void Restore()
    {
        if (joints == null) return;
        for (int i = 0; i < joints.Length; ++i)
        {
            if (offsets[i] != 0 && joints[i]) joints[i].Rotate(0, 0, -offsets[i]);
            offsets[i] = 0;
        }
    }

    private void LateUpdate()
    {
        if (!movement.IsKnockedDown) return;
        float t = movement.RiseProgress;
        float fall = Mathf.SmoothStep(0, 1, movement.FallProgress);
        float tuck = fall * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f, .95f, t)));
        float push = Mathf.Sin(t * Mathf.PI);
        float plant = push * push;
        offsets[0] = -10 * tuck - 17 * push;
        offsets[1] = -8 * tuck + 13 * push;
        offsets[2] = 16 * tuck + 36 * plant;
        offsets[3] = 6 * tuck + 17 * push;
        offsets[4] = -24 * tuck - 41 * plant;
        offsets[5] = -12 * tuck - 30 * push;
        offsets[6] = 27 * tuck + 18 * push;
        offsets[7] = 18 * tuck + 35 * plant;
        for (int i = 0; i < joints.Length; ++i)
            if (joints[i]) joints[i].Rotate(0, 0, offsets[i]);
    }
}
