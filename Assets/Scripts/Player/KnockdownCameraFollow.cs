using Unity.Cinemachine;
using UnityEngine;

/// <summary>Moves a Cinemachine camera's follow target onto the flying ragdoll during a knockdown and restores it afterward.</summary>
[DisallowMultipleComponent]
public sealed class KnockdownCameraFollow : MonoBehaviour
{
    [Tooltip("Cinemachine camera that normally follows the player. Automatically cached from this GameObject when left empty.")]
    [SerializeField] private CinemachineCamera targetCamera;
    [Tooltip("Player ragdoll that raises the knockdown events.")]
    [SerializeField] private PlayerRagdoll2D ragdoll;

    private Transform originalFollow;
    private Transform originalLookAt;
    private bool isRedirected;

    private void Awake()
    {
        if (targetCamera == null)
        {
            targetCamera = GetComponent<CinemachineCamera>();
        }
    }

    private void OnEnable()
    {
        if (ragdoll == null)
        {
            Debug.LogError($"{nameof(KnockdownCameraFollow)} on '{name}' requires a {nameof(PlayerRagdoll2D)} reference.", this);
            return;
        }

        ragdoll.KnockdownStarted += HandleKnockdownStarted;
        ragdoll.KnockdownEnded += HandleKnockdownEnded;
        ragdoll.FatalFallStarted += HandleKnockdownStarted;
    }

    private void OnDisable()
    {
        if (ragdoll != null)
        {
            ragdoll.KnockdownStarted -= HandleKnockdownStarted;
            ragdoll.KnockdownEnded -= HandleKnockdownEnded;
            ragdoll.FatalFallStarted -= HandleKnockdownStarted;
        }

        RestoreTargets();
    }

    private void HandleKnockdownStarted(Transform focus)
    {
        if (targetCamera == null || focus == null)
        {
            return;
        }

        if (!isRedirected)
        {
            originalFollow = targetCamera.Follow;
            originalLookAt = targetCamera.LookAt;
            isRedirected = true;
        }

        targetCamera.Follow = focus;
        targetCamera.LookAt = focus;
    }

    private void HandleKnockdownEnded()
    {
        RestoreTargets();
    }

    private void RestoreTargets()
    {
        if (!isRedirected || targetCamera == null)
        {
            return;
        }

        targetCamera.Follow = originalFollow;
        targetCamera.LookAt = originalLookAt;
        isRedirected = false;
    }
}
