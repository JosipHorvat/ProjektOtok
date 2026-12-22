using UnityEngine;

/// <summary>Handles variable-height jumps, jump cutting, and the transition into falling.</summary>
public sealed class PlayerJumpState : PlayerState
{
    private float jumpTime;
    private bool jumpCut;

    public PlayerJumpState(
        Player player,
        PlayerStateMachine stateMachine)
        : base(
            player,
            stateMachine)
    {
    }

    public override void Enter()
    {
        base.Enter();

        player.ResetJumpApexControl();
        jumpTime = 0f;
        jumpCut = false;
        player.TriggerJumpTakeoffStretch();

        player.LaunchJump();
        player.CheckIfShouldFlip(InputDirection);
    }

    public override void Update()
    {
        base.Update();

        player.CheckIfShouldFlip(InputDirection);

        if (!jumpCut &&
            player.InputReader != null &&
            (!player.InputReader.JumpHeld ||
             player.InputReader.JumpReleasedThisFrame))
        {
            CutJumpShort();
        }
    }

    public override void FixedUpdate()
    {
        // Count jump time in physics steps so the configured hold duration
        // stays consistent with the velocity changes below.
        if (!jumpCut)
        {
            jumpTime += Time.fixedDeltaTime;

            if (jumpTime >= Mathf.Max(0f, player.jumpTimeMax))
            {
                CutJumpShort();
            }
        }

        // Decide the falling transition only after Player refreshed support for
        // this physics step, not from a potentially stale render-frame sample.
        if (rb.linearVelocity.y <= 0f && !player.HasGroundContact)
        {
            stateMachine.ChangeState(player.airState);
        }

        player.ApplyAirMovement(xInput);
        player.ApplyGravity(false, jumpCut);
    }

    private void CutJumpShort()
    {
        jumpCut = true;

        if (rb.linearVelocity.y > 0f)
        {
            player.SetVerticalVelocity(
                rb.linearVelocity.y * player.JumpCutVelocityMultiplier);
        }
    }
}