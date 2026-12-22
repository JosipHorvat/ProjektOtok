using UnityEngine;

/// <summary>Base behavior shared by all player states.</summary>
public abstract class PlayerState
{
    public const float HorizontalInputThreshold = 0.01f;

    protected readonly PlayerStateMachine stateMachine;
    protected readonly Player player;
    protected Rigidbody2D rb;
    protected float xInput;
    protected bool HasMovementInput => Mathf.Abs(xInput) > HorizontalInputThreshold;
    protected int InputDirection => HasMovementInput ? (xInput > 0f ? 1 : -1) : 0;
    protected bool IsCurrentState => stateMachine.CurrentState == this;

    protected PlayerState(Player player, PlayerStateMachine stateMachine)
    {
        this.player = player;
        this.stateMachine = stateMachine;
    }

    /// <summary>Initializes shared state references.</summary>
    public virtual void Enter()
    {
        rb = player.rb;
        xInput = player.MoveInput.x;
    }

    /// <summary>Reads shared player input.</summary>
    public virtual void Update()
    {
        xInput = player.MoveInput.x;
    }

    protected bool TryStartBufferedJump()
    {
        if (player.InputReader == null || !player.InputReader.HasBufferedJump(player.jumpBufferTime))
        {
            return false;
        }

        bool hasGroundContact = player.HasGroundContact;
        bool canUseCoyoteJump = !hasGroundContact && player.CanUseCoyoteJump();
       
        if (!hasGroundContact && !canUseCoyoteJump)
        {
            return false;
        }

        player.InputReader.ConsumeJumpBuffer();
        player.ClearQuickStepInput();
        player.ConsumeCoyoteJump();
        stateMachine.ChangeState(player.jumpState);
        return true;
    }

    internal void Land(float impactSpeed)
    {
        player.StopAtGround();
        player.MarkGrounded();
        player.TriggerLandingSquash(impactSpeed);

        if (TryStartBufferedJump())
        {
            return;
        }

        bool hasMovementInput = player.HasLiveMovementInput;

        if (!hasMovementInput)
        {
            player.SetHorizontalVelocity(0f);
        }

        stateMachine.ChangeState(
            hasMovementInput
                ? player.moveState
                : player.idleState);
    }

    /// <summary>Applies state-specific physics movement.</summary>
    public virtual void FixedUpdate()
    {
    }

    /// <summary>Exits this state.</summary>
    public virtual void Exit()
    {
    }
}
