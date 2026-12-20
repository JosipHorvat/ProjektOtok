using UnityEngine;

public sealed class DetectiveCutoutRig : MonoBehaviour
{
    [System.Serializable]
    public struct Segment
    {
        public SpriteRenderer art;
        public Transform end;
    }

    public Segment[] segments;
    public SpriteRenderer relaxedHand;
    public SpriteRenderer grippingHand;
    public WeaponHoldController weapons;
    public Transform heldSocket;

#if UNITY_EDITOR
    // Draw the actual animated hierarchy, including the IK endpoints, in Scene view.
    private void OnDrawGizmosSelected()
    {
        Animator animator = GetComponentInChildren<Animator>();
        if (!animator) return;
        Transform root = animator.transform.Find("root");
        if (!root) return;
        Color previous = Gizmos.color;
        DrawChain(root);
        Gizmos.color = previous;
    }

    private static void DrawChain(Transform joint)
    {
        foreach (Transform child in joint)
        {
            if (!char.IsLower(child.name[0]) && !child.name.StartsWith("IK_Effector_")) continue;
            Vector3 start = joint.position;
            Vector3 end = child.position;
            Vector3 offset = Vector3.Cross(Vector3.forward, end - start).normalized * .012f;
            Gizmos.color = child.name.EndsWith("_r") ? Color.cyan : Color.green;
            Gizmos.DrawLine(start + offset, end);
            Gizmos.DrawLine(start - offset, end);
            Gizmos.DrawSphere(start, .013f);
            Gizmos.DrawWireSphere(end, .012f);
            DrawChain(child);
        }
    }
#endif
}
