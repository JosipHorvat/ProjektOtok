using UnityEngine;

/// <summary>Runs a committed forward dash or backward hop, then recovers into locomotion.</summary>
public sealed class PlayerQuickStepState : PlayerState
{
    private int movementDirection = -1;
    private PlayerDefensiveAction defensiveAction;
    private float elapsedTime;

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

        if (defensiveAction == PlayerDefensiveAction.BackwardHop)
        {
            player.SetVerticalVelocity(player.BackwardHopVerticalImpulse);
        }
    }

    /// <summary>Completes the committed action, handing airborne hops to the air state.</summary>
    public override void Update()
    {
        base.Update();
        elapsedTime += Time.deltaTime;

        if (defensiveAction == PlayerDefensiveAction.ForwardDash)
        {
            UpdateDashInvulnerability();

            if (!player.HasGroundContact)
            {
                stateMachine.ChangeState(player.airState);
                return;
            }

            if (elapsedTime < player.QuickStepTotalDuration)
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
        float travelDuration = defensiveAction == PlayerDefensiveAction.ForwardDash
            ? player.QuickStepTravelDuration
            : player.BackwardHopTravelDuration;
        float totalDuration = defensiveAction == PlayerDefensiveAction.ForwardDash
            ? player.QuickStepTotalDuration
            : player.BackwardHopTotalDuration;

        float movementBlend = 1f;
        if (elapsedTime >= travelDuration)
        {
            movementBlend = totalDuration > travelDuration
                ? 1f - Mathf.InverseLerp(travelDuration, totalDuration, elapsedTime)
                : 0f;
        }

        float committedInput = movementDirection * Mathf.Clamp01(movementBlend);
        if (defensiveAction == PlayerDefensiveAction.ForwardDash)
        {
            if (player.HasGroundContact)
            {
                player.ApplyQuickStepMovement(committedInput, player.QuickStepSpeed);
            }

            return;
        }

        player.ApplyBackwardHopMovement(committedInput, player.BackwardHopSpeed);
    }

    /// <summary>Stops any active dash immunity and discards stale input when this state exits.</summary>
    public override void Exit()
    {
        player.SetDashInvulnerabilityActive(false);
        player.ClearQuickStepInput();
        player.StartDefensiveActionRearmRecovery();
    }

    /// <summary>Performs the same cleanup if the player component is disabled mid-action.</summary>
    public void CancelActiveAction()
    {
        player.SetDashInvulnerabilityActive(false);
        player.ClearQuickStepInput();
    }

    private void UpdateDashInvulnerability()
    {
        float windowStart = player.ForwardDashInvulnerabilityStart;
        float windowEnd = windowStart + player.ForwardDashInvulnerabilityDuration;
        bool isInvulnerable = elapsedTime >= windowStart && elapsedTime < windowEnd;
        player.SetDashInvulnerabilityActive(isInvulnerable);
    }
}
