using UnityEngine;

// Follow the solved ankle-to-toe direction without bending the drawn sole.
[DefaultExecutionOrder(0)]
public sealed class DetectiveBootPose : MonoBehaviour
{
    public Transform toe;

    private void LateUpdate()
    {
        if (!toe) return;
        Vector3 direction = transform.parent.InverseTransformPoint(toe.position);
        if (direction.sqrMagnitude < 0.000001f) return;
        transform.localRotation = Quaternion.Euler(0, 0,
            Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
    }
}
