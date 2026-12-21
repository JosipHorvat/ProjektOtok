using UnityEngine;

/// <summary>Owns player movement and controls while attached to a ladder.</summary>
public sealed class PlayerLadderState : PlayerState
{
    private const float ClimbInputDeadZone = 0.1f;
    private const float LadderJumpAwaySpeed = 2.5f;

    private LadderClimbVolume ladder;
    private int dismountDirection;
    private float drive;
    private float restY;
    private bool settling;

    public PlayerLadderState(Player player, PlayerStateMachine stateMachine)
        : base(player, stateMachine)
    {
    }

    /// <summary>Snaps to the ladder and activates ladder-only visuals and equipment handling.</summary>
    public override void Enter()
    {
        base.Enter();
        ladder = player.ActiveLadder;

        if (ladder == null)
        {
            return;
        }

        drive = 0f;
        settling = false;
        player.AlignToLadder(ladder);
        dismountDirection = -player.facingDir;
        rb.linearVelocity = Vector2.zero;
        player.SetLadderVisualMode(true);
        player.SetLadderGroundCollisionMode(true);
    }

    /// <summary>Handles jump-off, ladder endpoint exits, and the ladder animation direction.</summary>
    public override void Update()
    {
        base.Update();

        if (ladder == null || !ladder.isActiveAndEnabled)
        {
            stateMachine.ChangeState(player.airState);
            return;
        }

        if (player.InputReader != null && player.InputReader.HasBufferedJump(player.jumpBufferTime))
        {
            player.InputReader.ConsumeJumpBuffer();
            player.SetFacingDirection(dismountDirection);
            player.SetHorizontalVelocity(dismountDirection * LadderJumpAwaySpeed);
            stateMachine.ChangeState(player.jumpState);
            return;
        }

        float climbInput = ReadClimbInput();
        if (climbInput < 0f && ladder.IsAtEndpoint(player, false))
        {
            ExitAtEndpoint();
            return;
        }

        // At a bare top stay supported until the player descends or jumps away.
        if (climbInput > 0f && rb.position.y >= ladder.GetRootYLimits(player).y - .001f)
            climbInput = 0f;
        player.SetLadderClimbAnimationInput(climbInput);
    }

    /// <summary>Moves vertically along the trigger bounds and holds horizontal alignment.</summary>
    public override void FixedUpdate()
    {
        if (ladder == null)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        float climbInput = ReadClimbInput();
        Vector2 limits = ladder.GetRootYLimits(player);
        Vector2 currentPosition = rb.position;
        float dt = Time.fixedDeltaTime;
        float nextY;
        if (climbInput == 0f)
        {
            // Finish the weight transfer once, without oscillating between adjacent grips.
            if (!settling)
            {
                restY = ladder.GetNearestRungRootY(player);
                settling = true;
            }
            drive = 0f;
            float distance = restY - currentPosition.y;
            nextY = Mathf.Abs(distance) < .002f ? restY :
                currentPosition.y + distance * (1f - Mathf.Exp(-21f * dt));
        }
        else
        {
            settling = false;
            if (drive * climbInput < 0f) drive = 0f;
            drive = Mathf.MoveTowards(drive, climbInput, dt / .085f);
            // Load at each hand plant, then accelerate through the pull.
            float phase = ladder.RungPosition(player) * Mathf.PI * 2f;
            float pull = 1f - .26f * Mathf.Cos(phase);
            nextY = currentPosition.y + drive * ladder.ClimbSpeed * pull * dt;
        }
        nextY = Mathf.Clamp(nextY, limits.x, limits.y);

        rb.linearVelocity = Vector2.zero;
        rb.MovePosition(new Vector2(ladder.GetPlayerRootX(player, player.facingDir), nextY));
    }

    private void ExitAtEndpoint()
    {
        if (Mathf.Abs(xInput) > HorizontalInputThreshold)
        {
            player.SetFacingDirection(xInput > 0f ? 1 : -1);
        }

        player.ExitLadderAtEndpoint(ladder, dismountDirection);
    }

    private float ReadClimbInput()
    {
        float climbInput = player.InputReader != null ? player.InputReader.ClimbInput : 0f;
        return Mathf.Abs(climbInput) <= ClimbInputDeadZone ? 0f : climbInput;
    }

    /// <summary>Restores ordinary animation and weapon handling when leaving the ladder.</summary>
    public override void Exit()
    {
        player.SetLadderGroundCollisionMode(false);
        player.SuppressAirborneLadderGrabUntilClimbReleased();
        player.SetLadderVisualMode(false);

        player.ReleaseActiveLadder();
        ladder = null;
        base.Exit();
    }
}
