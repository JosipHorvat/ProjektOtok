using UnityEngine;

/// <summary>Runs a committed forward tumble or backward hop, then recovers into locomotion.</summary>
public sealed class PlayerQuickStepState : PlayerState
{
    private int movementDirection = -1;
    private PlayerDefensiveAction defensiveAction;
    private float elapsedTime;
    // Render between physics ticks just like the interpolated Rigidbody2D.
    public float Progress => defensiveAction == PlayerDefensiveAction.ForwardTumble
        ? Mathf.Clamp01((elapsedTime - Time.fixedDeltaTime + Time.time - Time.fixedTime) / player.TumbleDuration)
        : Mathf.Clamp01(elapsedTime / player.BackwardHopTotalDuration);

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
        if (defensiveAction == PlayerDefensiveAction.BackwardHop)
            elapsedTime += Time.deltaTime;

        if (defensiveAction == PlayerDefensiveAction.ForwardTumble)
        {
            if (!player.HasGroundContact)
            {
                stateMachine.ChangeState(player.airState);
                return;
            }

            if (elapsedTime < player.TumbleDuration)
            {
                return;
            }
        }
        else
        {
            if (elapsedTime < player.BackwardHopTotalDuration)
            {
                return;
            }

            if (!player.HasGroundContact)
            {
                if (TryStartBufferedJump())
                {
                    return;
                }

                stateMachine.ChangeState(player.airState);
                return;
            }
        }

        if (TryStartBufferedJump())
        {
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

        float travelDuration = player.BackwardHopTravelDuration;
        float totalDuration = player.BackwardHopTotalDuration;

        float movementBlend = 1f;
        if (elapsedTime >= travelDuration)
        {
            movementBlend = totalDuration > travelDuration
                ? 1f - Mathf.InverseLerp(travelDuration, totalDuration, elapsedTime)
                : 0f;
        }

        float committedInput = movementDirection * Mathf.Clamp01(movementBlend);
        player.ApplyBackwardHopMovement(committedInput, player.BackwardHopSpeed);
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
