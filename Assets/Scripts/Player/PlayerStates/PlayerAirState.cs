/// <summary>Handles horizontal air control, coyote jumps, falling, and landing transitions.</summary>
public sealed class PlayerAirState : PlayerState
{
    public PlayerAirState(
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
        player.ClearQuickStepInput();
    }

    public override void Update()
    {
        base.Update();

        player.CheckIfShouldFlip(InputDirection);

        // A grounded result is finalized in FixedUpdate so buffered jumps
        // are handled by Land instead of competing with the landing transition.
        if (player.HasGroundContact)
        {
            return;
        }

        // A jump pressed shortly after leaving a ledge can still use coyote time.
        // A buffered press that misses coyote time remains available for landing.
        TryStartBufferedJump();
    }

    public override void FixedUpdate()
    {
        player.ApplyAirMovement(xInput);
        player.ApplyGravity(false, false);
    }
}
