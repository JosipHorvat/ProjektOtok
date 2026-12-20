using UnityEngine;

/// <summary>Runs a committed forward tumble or backward hop, then recovers into locomotion.</summary>
public sealed class PlayerQuickStepState : PlayerState
{
    private int movementDirection = -1;
    private PlayerDefensiveAction defensiveAction;
    private float elapsedTime;
    // Render between physics ticks just like the interpolated Rigidbody2D.
    private float Duration => defensiveAction == PlayerDefensiveAction.ForwardTumble
        ? player.TumbleDuration : player.BackwardHopTotalDuration;
    public float Progress => Mathf.Clamp01(
        (elapsedTime - Time.fixedDeltaTime + Time.time - Time.fixedTime) / Duration);

    public PlayerQuickStepState(Player player, PlayerStateMachine stateMachine)
        : base(player, stateMachine)
    {
    }

    /// <summary>Configures the action and locked world direction for the next defensive move.</summary>
    public void SetDefensiveAction(PlayerDefensiveAction action, int direction)
    {
        defensiveAction = action;
        movementDirection = direction < 0 ? -1 : 1;
    }

    /// <summary>Starts the selected defensive animation and initializes its action timing.</summary>
    public override void Enter()
    {
        base.Enter();
        elapsedTime = 0f;
        player.TriggerQuickStepAnimation(defensiveAction);

        if (defensiveAction == PlayerDefensiveAction.ForwardTumble)
        {
            player.BeginTumble();
        }
        else
        {
            player.SetVerticalVelocity(player.BackwardHopVerticalImpulse);
        }
    }

    /// <summary>Completes the committed action, handing airborne hops to the air state.</summary>
    public override void Update()
    {
        base.Update();
        bool grounded = player.HasGroundContact;
        if (defensiveAction == PlayerDefensiveAction.ForwardTumble && !grounded)
        {
            stateMachine.ChangeState(player.airState);
            return;
        }

        if (elapsedTime < Duration || TryStartBufferedJump()) return;

        if (!grounded)
        {
            stateMachine.ChangeState(player.airState);
            return;
        }

        stateMachine.ChangeState(
            Mathf.Abs(player.MoveInput.x) > HorizontalInputThreshold
                ? player.moveState
                : player.idleState);
    }

    /// <summary>Applies the committed travel profile through the ground or backward-hop motor.</summary>
    public override void FixedUpdate()
    {
        if (defensiveAction == PlayerDefensiveAction.ForwardTumble)
        {
            if (player.HasGroundContact)
            {
                float step = Mathf.Min(Time.fixedDeltaTime, player.TumbleDuration - elapsedTime);
                float midpoint = (elapsedTime + step * 0.5f) / player.TumbleDuration;
                float speed = player.GetTumbleSpeed(midpoint) * step / Time.fixedDeltaTime;
                player.ApplyQuickStepMovement(movementDirection, speed);
                elapsedTime = Mathf.Min(player.TumbleDuration, elapsedTime + step);
                UpdateTumbleInvulnerability();
            }

            return;
        }

        // Integrate the linear recovery ramp even when a tick straddles the landing.
        float travel = player.BackwardHopTravelDuration;
        float end = Mathf.Min(elapsedTime + Time.fixedDeltaTime, Duration);
        float fullSpeedTime = Mathf.Max(0f, Mathf.Min(end, travel) - elapsedTime);
        float recoveryStart = Mathf.Max(elapsedTime, travel);
        float effectiveTime = fullSpeedTime;
        if (end > recoveryStart)
        {
            float midpoint = (recoveryStart + end) * 0.5f;
            effectiveTime += (end - recoveryStart) * (1f - Mathf.InverseLerp(travel, Duration, midpoint));
        }

        player.ApplyBackwardHopMovement(movementDirection * effectiveTime / Time.fixedDeltaTime,
            player.BackwardHopSpeed);
        elapsedTime = end;
    }

    /// <summary>Stops any active tumble immunity and discards stale input when this state exits.</summary>
    public override void Exit()
    {
        player.SetTumbleInvulnerabilityActive(false);
        if (defensiveAction == PlayerDefensiveAction.ForwardTumble)
        {
            player.EndTumble();
        }

        player.ClearQuickStepInput();
        player.StartDefensiveActionRearmRecovery();
    }

    /// <summary>Performs the same cleanup if the player component is disabled mid-action.</summary>
    public void CancelActiveAction()
    {
        player.SetTumbleInvulnerabilityActive(false);
        player.CancelTumble();
        player.ClearQuickStepInput();
    }

    private void UpdateTumbleInvulnerability()
    {
        float windowStart = player.TumbleInvulnerabilityStart;
        float windowEnd = windowStart + player.TumbleInvulnerabilityDuration;
        bool isInvulnerable = elapsedTime >= windowStart && elapsedTime < windowEnd;
        player.SetTumbleInvulnerabilityActive(isInvulnerable);
    }
}
