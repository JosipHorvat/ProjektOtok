using UnityEngine;

/// <summary>Plays surface-aware footsteps while the player moves on the ground.</summary>
public sealed class PlayerFootstepSFX : MonoBehaviour
{
    [Header("Surface Detection")]
    [SerializeField] private Transform footstepOrigin;
    [SerializeField] private LayerMask groundMask;
    [SerializeField, Min(0.05f)] private float surfaceCheckDistance = 0.5f;

    [Header("Random Footstep Players")]
    [SerializeField] private RandomAudioPlayer defaultFootsteps;
    [SerializeField] private RandomAudioPlayer groundFootsteps;
    [SerializeField] private RandomAudioPlayer concreteFootsteps;
    [SerializeField] private RandomAudioPlayer grassFootsteps;
    [SerializeField] private RandomAudioPlayer woodFootsteps;
    [SerializeField] private RandomAudioPlayer waterFootsteps;
    [SerializeField] private RandomAudioPlayer metalFootsteps;
    [SerializeField] private RandomAudioPlayer snowFootsteps;
    [SerializeField] private RandomAudioPlayer mudFootSteps;

    [Header("Automatic Footstep Timing")]
    [Tooltip("Minimum horizontal speed required to play grounded footsteps.")]
    [SerializeField, Min(0f)] private float minimumMovementSpeed = 0.25f;
    [Tooltip("Footstep interval while moving slowly.")]
    [SerializeField, Min(0.05f)] private float slowStepInterval = 0.45f;
    [Tooltip("Footstep interval at maximum horizontal speed.")]
    [SerializeField, Min(0.05f)] private float fastStepInterval = 0.28f;

    private Player player;
    private Animator gaitAnimator;
    private int lastContact;
    private float lastStepTime = float.NegativeInfinity;
    private bool climbing;
    private float stepTimer;
    private bool wasMovingOnGround;

    private void Awake()
    {
        player = GetComponentInParent<Player>();
        if (player != null) gaitAnimator = player.GetComponentInChildren<Animator>(true);

        if (footstepOrigin == null && player != null)
        {
            footstepOrigin = player.groundCheck;
        }

        if (groundMask.value == 0 && player != null)
        {
            groundMask = player.whatIsGround;
        }
    }

    private void LateUpdate()
    {
        if (player == null)
        {
            return;
        }

        if (player.IsOnLadder && player.ActiveLadder != null)
        {
            float rung = player.ActiveLadder.RungPosition(player);
            if (!climbing) lastContact = Mathf.RoundToInt(rung);
            // Hysteresis prevents repeated sounds near a rung while reversing.
            if (Mathf.Abs(rung - lastContact) >= 0.88f)
            {
                lastContact = Mathf.RoundToInt(rung);
                var sound = metalFootsteps != null ? metalFootsteps : defaultFootsteps;
                if (sound != null) sound.PlayRandomSound();
            }
            climbing = true;
            wasMovingOnGround = false;
            return;
        }
        climbing = false;
        float horizontalSpeed = player.rb != null
            ? Mathf.Abs(player.rb.linearVelocity.x)
            : 0f;
        bool isMovingOnGround = player.HasGroundContact && !player.IsGameplayMovementLocked
            && player.stateMachine != null && player.stateMachine.CurrentState == player.moveState
            && horizontalSpeed >= minimumMovementSpeed;
        if (!isMovingOnGround)
        {
            stepTimer = 0f;
            wasMovingOnGround = false;
            return;
        }

        if (gaitAnimator != null && gaitAnimator.isActiveAndEnabled && gaitAnimator.runtimeAnimatorController != null)
        {
            var state = gaitAnimator.GetCurrentAnimatorStateInfo(0);
            if (state.IsName("Player_ArmedLocomotion") || state.IsName("Player_UnarmedLocomotion"))
            {
                int contact = Mathf.FloorToInt(state.normalizedTime * 2f);
                if (!wasMovingOnGround || lastContact != contact) PlayFootstep();
                lastContact = contact;
                wasMovingOnGround = true;
                stepTimer = 0f;
                return;
            }
            wasMovingOnGround = false;
            return;
        }

        float stepInterval = GroundStepInterval();

        if (!wasMovingOnGround)
        {
            PlayFootstep();
            stepTimer = 0f;
            wasMovingOnGround = true;
            return;
        }

        stepTimer += Time.deltaTime;
        if (stepTimer >= stepInterval)
        {
            PlayFootstep();
            stepTimer = 0f;
        }
    }

    private float GroundStepInterval()
    {
        float run = player == null ? 0f : Mathf.InverseLerp(0.5f, 1f, player.AnimationNormalizedLocomotionSpeed);
        return Mathf.Lerp(slowStepInterval, fastStepInterval, run);
    }

    /// <summary>Detects the surface below the player and plays its assigned random footstep sound.</summary>
    public void PlayFootstep()
    {
        if (player != null && !player.HasGroundContact)
        {
            return;
        }

        if (Time.time - lastStepTime < 0.8f * GroundStepInterval())
            return;

        if (player && player.TryGetComponent<PlayerEffects>(out var effects)) effects.Footstep();
        SurfaceType surfaceType = DetectSurface();
        RandomAudioPlayer footstepPlayer = GetFootstepPlayer(surfaceType);

        if (footstepPlayer != null)
        {
            lastStepTime = Time.time;
            footstepPlayer.PlayNonRepeatingSound();
        }
    }

    private SurfaceType DetectSurface()
    {
        Vector2 origin = footstepOrigin != null
            ? footstepOrigin.position
            : transform.position;

        RaycastHit2D hit = Physics2D.Raycast(
            origin,
            Vector2.down,
            surfaceCheckDistance,
            groundMask);

        if (hit.collider == null)
        {
            return SurfaceType.Default;
        }

        SurfaceIdentifier identifier = hit.collider.GetComponent<SurfaceIdentifier>();

        if (identifier == null)
        {
            identifier = hit.collider.GetComponentInParent<SurfaceIdentifier>();
        }

        return identifier != null ? identifier.SurfaceType : SurfaceType.Default;
    }

    private RandomAudioPlayer GetFootstepPlayer(SurfaceType surfaceType)
    {
        RandomAudioPlayer surfacePlayer = surfaceType switch
        {
            SurfaceType.Concrete => concreteFootsteps,
            SurfaceType.Ground => groundFootsteps,
            SurfaceType.Grass => grassFootsteps,
            SurfaceType.Wood => woodFootsteps,
            SurfaceType.Water => waterFootsteps,
            SurfaceType.Metal => metalFootsteps,
            SurfaceType.Snow => snowFootsteps,
            SurfaceType.Mud => mudFootSteps,
            _ => defaultFootsteps
        };

        return surfacePlayer != null ? surfacePlayer : defaultFootsteps;
    }
}
