using UnityEngine;

/// <summary>Tilts the player's visual hierarchy for slopes and adds a subtle speed-scaled forward lean.</summary>
[DefaultExecutionOrder(-25)]
public sealed class PlayerSlopeVisuals : MonoBehaviour
{
    [SerializeField] private float maximumVisualTilt = 12f;
    [SerializeField] private float tiltSmoothTime = 0.08f;

    [Header("Forward movement lean")]
    [Tooltip("Maximum forward visual lean at the player's maximum horizontal speed.")]
    [SerializeField, Min(0f)] private float maximumForwardLean = 2.5f;

    private const float MinimumSpeedDenominator = 0.01f;

    private Player player;
    private Animator gaitAnimator;
    private Quaternion authoredLocalRotation;
    private Quaternion appliedLocalRotation;
    private bool hasAppliedTilt;
    private float currentTilt;
    private float tiltVelocity;
    private Vector3 standingPivot;
    private Vector3 posePosition, poseScale;
    private bool posed;
    private float previousVelocity, weightShift;
    private float impactLean;
    private float landingTime = float.NegativeInfinity;
    private float landingWeight;
    private WeaponFireController fire;
    private PlayerMeleeAttackController melee;

    private void OnEnable()
    {
        fire = GetComponentInChildren<WeaponFireController>(true);
        melee = GetComponentInParent<PlayerMeleeAttackController>();
        if (player != null) player.Landed += OnLanded;
        if (fire != null) fire.ShotFired += OnShot;
        if (melee != null) melee.DamageApplied += OnStrike;
    }

    private void OnShot(WeaponDefinition weapon) => impactLean = Mathf.Min(2f, Mathf.Max(0f, impactLean) + 1.4f);
    private float punchContact = float.NegativeInfinity;

    private void OnStrike(bool hit)
    {
        if (melee && melee.IsPunching)
        {
            punchContact = hit ? Time.time : float.NegativeInfinity;
            return;
        }

        impactLean = hit ? -3.5f : -1.5f;
    }

    private void OnLanded(float speed)
    {
        landingTime = Time.time;
        landingWeight = Mathf.InverseLerp(6f, 20f, speed);
    }

    private void Start()
    {
        var capsule = player.BodyCollider;
        standingPivot = transform.InverseTransformPoint(capsule.transform.TransformPoint(capsule.offset));
    }

    private void Awake()
    {
        player = GetComponentInParent<Player>();
        if (player != null) gaitAnimator = player.GetComponentInChildren<Animator>(true);
    }

    private void Update()
    {
        // Remove only our previous contribution before the normal-mode Animator evaluates.
        RestoreAuthoredRotation();
    }

    private void LateUpdate()
    {
        if (player == null || player.IsGameplayMovementLocked || player.IsOnLadder)
        {
            previousVelocity = weightShift = currentTilt = tiltVelocity = impactLean = 0f;
            return;
        }

        float targetTilt = 0f;
        bool isWalkingOnSlope = player.HasGroundContact
            && Mathf.Abs(player.MoveInput.x) > PlayerState.HorizontalInputThreshold;

        if (isWalkingOnSlope)
        {
            float facingAdjustedSlopeAngle = player.CurrentGroundInfo.Angle * player.facingDir;
            targetTilt = Mathf.Clamp(facingAdjustedSlopeAngle, -maximumVisualTilt, maximumVisualTilt);
        }

        float tangentX = player.HasGroundContact ? Mathf.Max(0.1f, player.CurrentGroundInfo.Tangent.x) : 1f;
        float horizontalSpeed = Mathf.Abs(player.rb.linearVelocity.x) / tangentX;
        float maximumSpeed = Mathf.Max(player.moveSpeed, MinimumSpeedDenominator);
        float normalizedSpeed = Mathf.Clamp01(horizontalSpeed / maximumSpeed);
        float speedWeightedLean = Mathf.SmoothStep(0f, 1f, normalizedSpeed);
        // The parent already mirrors local rotation on a facing change.
        float velocity = player.rb.linearVelocity.x / tangentX;
        float forward = velocity * player.facingDir;
        weightShift = Mathf.Clamp(weightShift + (velocity - previousVelocity) * 1.15f, -5f, 5f)
            * Mathf.Exp(-10f * Time.deltaTime);
        previousVelocity = velocity;
        bool aiming = player.InputReader.FocusAimHeld;
        float run = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, player.AnimationNormalizedLocomotionSpeed));
        bool stride = !aiming && player.HasGroundContact && player.stateMachine.CurrentState == player.moveState;
        float lean = stride ? maximumForwardLean + 7f * run
            : maximumForwardLean + 4f * Mathf.Clamp01((horizontalSpeed - maximumSpeed) / maximumSpeed);
        targetTilt -= (speedWeightedLean * lean * Mathf.Sign(forward) + weightShift * player.facingDir)
            * (aiming ? 0.25f : 1f);

        // Shift into the leap on ascent, then open the torso before landing.
        if (!player.HasGroundContact && !aiming)
            targetTilt -= player.RunningJumpBlend * Mathf.Lerp(-4f, 4f,
                Mathf.InverseLerp(-9f, 12f, player.rb.linearVelocity.y));
        currentTilt = Mathf.SmoothDampAngle(currentTilt, targetTilt, ref tiltVelocity, tiltSmoothTime);
        // Animator has evaluated; tilt before weapon targets (-20), foot placement (-15),
        // and IKManager2D (-10), so no solved foot is shifted afterward.
        authoredLocalRotation = transform.localRotation;
        float angle = currentTilt + impactLean;
        float sinceLanding = Time.time - landingTime;
        float compressionWeight = 0f;
        if (sinceLanding < 0.24f && player.HasGroundContact && !aiming
            && (player.stateMachine.CurrentState == player.idleState || player.stateMachine.CurrentState == player.moveState))
        {
            float settle = Mathf.SmoothStep(0f, 1f, sinceLanding / 0.055f)
                * Mathf.SmoothStep(1f, 0f, (sinceLanding - 0.055f) / 0.185f);
            compressionWeight = landingWeight * settle;
            angle -= Mathf.Lerp(4f, 6f, run) * compressionWeight;
        }
        impactLean *= Mathf.Exp(-17f * Time.deltaTime);
        posePosition = transform.localPosition;
        poseScale = transform.localScale;
        Vector3 pivot = Vector3.zero;
        // Absorb a hard landing through the knees before leg IK pins the boots.
        Vector3 offset = Vector3.down * (.046f * compressionWeight);
        if (melee != null && melee.IsPunching && player.HasGroundContact)
        {
            // Keep the torso upright. The clip drives the step and the shoulder.
            angle = Mathf.Lerp(angle, isWalkingOnSlope ? Mathf.Clamp(
                player.CurrentGroundInfo.Angle * player.facingDir, -maximumVisualTilt, maximumVisualTilt) : 0f, .85f);
            float contact = Time.time - punchContact;
            if (contact < .15f)
            {
                float power = melee.PunchNumber == 3 ? 1.35f : melee.PunchNumber == 2 ? 1.12f : 1f;
                float rebound = Mathf.SmoothStep(0f, 1f, contact / .05f)
                    * Mathf.SmoothStep(1f, 0f, (contact - .05f) / .10f);
                offset.x += power * (.022f * Mathf.Exp(-45f * contact) - .026f * rebound);
                offset.y -= power * .012f * rebound;
            }
        }
        if (stride)
        {
            var turn = player.moveState.TurnPose;
            // Sit behind the planted boot, then drive the shoulders over the new lead leg.
            // These offsets are local to the already mirrored parent and precede foot IK.
            angle += 8f * turn.Plant - 4.5f * turn.Push;
            offset.y += -.072f * turn.Plant + .012f * turn.Push;
            offset.x += -.042f * turn.Plant + .024f * turn.Push;
        }
        if (stride
            && gaitAnimator != null && gaitAnimator.isActiveAndEnabled && gaitAnimator.runtimeAnimatorController != null)
        {
            var gait = gaitAnimator.GetCurrentAnimatorStateInfo(0);
            if (gait.IsName("Player_ArmedLocomotion") || gait.IsName("Player_UnarmedLocomotion"))
            {
                // Settle into each contact, with a slower alternating upper-body swing.
                float phase = gait.normalizedTime * 2f * Mathf.PI;
                float compression = Mathf.Cos(2f * phase - 0.6f);
                angle += speedWeightedLean * (Mathf.Sin(phase) * 0.4f
                    - compression * Mathf.Lerp(0.12f, 0.65f, run));
                offset.y -= speedWeightedLean * compression * Mathf.Lerp(0.003f, 0.012f, run);
            }
        }
        if (player.stateMachine.CurrentState == player.quickStepState)
        {
            pivot = standingPivot;
            float t = player.quickStepState.Progress;
            float envelope = Mathf.SmoothStep(0f, 1f, t / 0.22f)
                * Mathf.SmoothStep(0f, 1f, (1f - t) / 0.24f);
            if (player.ActiveDefensiveAction == PlayerDefensiveAction.ForwardTumble)
            {
                // Keep the middle of the roll close to constant angular speed.
                float turn = Mathf.Lerp(t, Mathf.SmoothStep(0f, 1f, t), 0.68f);
                angle = Mathf.Lerp(angle, 0f, envelope) - 360f * turn;
                float arc = Mathf.Sin(Mathf.PI * t);

                offset.y = envelope * (-0.38f + 0.08f * arc);
            }
            else
            {
                // Lead with the shoulders, tuck through flight and catch the landing over the boots.
                float launch = Mathf.SmoothStep(0f, 1f, t / .18f)
                    * (1f - Mathf.SmoothStep(0f, 1f, (t - .22f) / .37f));
                float catchWeight = Mathf.SmoothStep(0f, 1f, (t - .46f) / .26f)
                    * (1f - Mathf.SmoothStep(0f, 1f, (t - .72f) / .28f));
                angle += 11f * launch - 7f * catchWeight;
                offset.y += .035f * launch - .025f * catchWeight;
            }
        }
        appliedLocalRotation = authoredLocalRotation * Quaternion.Euler(0f, 0f, angle);
        transform.localPosition = posePosition + offset
            + authoredLocalRotation * Vector3.Scale(poseScale, pivot)
            - appliedLocalRotation * Vector3.Scale(transform.localScale, pivot);
        posed = true;
        transform.localRotation = appliedLocalRotation;
        hasAppliedTilt = true;
    }

    private void RestoreAuthoredRotation()
    {
        if (posed)
        {
            transform.localPosition = posePosition;
            posed = false;
        }
        // Preserve an Animator or another owner's replacement rather than restoring a stale base.
        if (hasAppliedTilt && transform.localRotation == appliedLocalRotation)
        {
            transform.localRotation = authoredLocalRotation;
        }

        hasAppliedTilt = false;
    }

    private void OnDisable()
    {
        if (player != null) player.Landed -= OnLanded;
        punchContact = landingTime = float.NegativeInfinity;
        if (fire != null) fire.ShotFired -= OnShot;
        if (melee != null) melee.DamageApplied -= OnStrike;
        impactLean = previousVelocity = weightShift = 0f;
        RestoreAuthoredRotation();
        currentTilt = 0f;
        tiltVelocity = 0f;
    }
}
