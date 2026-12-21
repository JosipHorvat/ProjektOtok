using UnityEngine;

/// <summary>Player state used while horizontal movement input is active.</summary>
public sealed class PlayerMoveState : PlayerGroundedState
{
    private float turnStart = float.NegativeInfinity;
    private float turnStrength;

    // Visual only. Facing and the ground motor respond on the input frame.
    public (float Plant, float Push) TurnPose
    {
        get
        {
            float t = Time.time - turnStart;
            if (t >= .24f || !IsCurrentState || !player.HasGroundContact ||
                player.IsGameplayMovementLocked || player.InputReader.FocusAimHeld ||
                player.InputReader.IsMeleeAttackCommitted) return default;

            float plant = Mathf.SmoothStep(.35f, 1f, t / .045f)
                * Mathf.SmoothStep(1f, 0f, (t - .045f) / .075f);
            float push = Mathf.SmoothStep(0f, 1f, (t - .05f) / .075f)
                * Mathf.SmoothStep(1f, 0f, (t - .125f) / .115f);
            return (turnStrength * plant, turnStrength * push);
        }
    }

    private void FaceMovement()
    {
        int previous = player.facingDir;
        player.CheckIfShouldFlip(InputDirection);
        if (previous == player.facingDir || !player.HasGroundContact) return;

        float incoming = previous * rb.linearVelocity.x;
        turnStrength = Mathf.Lerp(.32f, 1f, Mathf.InverseLerp(0f, player.moveSpeed * 1.8f, incoming));
        turnStart = Time.time;
    }

    public PlayerMoveState(Player player, PlayerStateMachine stateMachine)
        : base(player, stateMachine)
    {
    }

    public override void Enter()
    {
        base.Enter();
        // State objects are reused. Never steer the first physics tick with the last stride.
        xInput = player.MoveInput.x;
        turnStart = float.NegativeInfinity;
        FaceMovement();
    }

    public override void Update()
    {
        base.Update();

        if (stateMachine.CurrentState != this)
        {
            return;
        }

        bool movingTowardFacingWall =
           InputDirection == player.facingDir &&
           player.IsAnyWallDetected();

        if (movingTowardFacingWall)
        {
            stateMachine.ChangeState(player.idleState);
            return;
        }

        if (Mathf.Abs(xInput) <= PlayerState.HorizontalInputThreshold)
        {
            stateMachine.ChangeState(player.idleState);
            return;
        }

        FaceMovement();
    }

    public override void FixedUpdate()
    {
        player.ApplyGroundMovement(xInput);
    }
}
