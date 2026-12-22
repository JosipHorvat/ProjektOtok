using UnityEngine;

// Follow the solved ankle-to-toe direction without bending the drawn sole.
[DefaultExecutionOrder(4)] // After the get-up pose, before SpriteSkin.
public sealed class DetectiveBootPose : MonoBehaviour
{
    public Transform toe;
    private PlayerRagdoll2D fall;
    private Transform ankle, calf;
    private Vector3 ankleAnchor, soleOffset;
    private bool anchored;

    private void Awake()
    {
        fall = GetComponentInParent<PlayerRagdoll2D>();
        ankle = transform.parent;
        calf = ankle.parent;
        ankleAnchor = ankle.localPosition;
        soleOffset = transform.localPosition;
    }

    private void LateUpdate()
    {
        if (fall && (fall.IsKnockdownActive || fall.IsFatalFall))
        {
            // Interpolated rigidbodies can separate slightly at impact. Correct
            // only the shoe artwork, never move the simulated ankle or calf.
            Vector3 socket = calf.TransformPoint(ankleAnchor);
            transform.position = socket + ankle.TransformVector(soleOffset);
            float bend = Mathf.DeltaAngle(90f, ankle.localEulerAngles.z);
            transform.localRotation = Quaternion.Euler(0,0,Mathf.Clamp(bend,-30f,32f) - bend);
            anchored = true;
            return;
        }
        if (anchored)
        {
            transform.localPosition = soleOffset;
            anchored = false;
        }
        if (!toe) return;
        Vector3 direction = ankle.InverseTransformPoint(toe.position);
        if (direction.sqrMagnitude < 0.000001f) return;
        transform.localRotation = Quaternion.Euler(0, 0,
            Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
    }
}
