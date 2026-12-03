using System;

/// <summary>Owns the current player movement state.</summary>
public sealed class PlayerStateMachine
{
    /// <summary>Raised after a state is entered, including initialization.</summary>
    public event Action<PlayerState, PlayerState> StateChanged;

    public PlayerState CurrentState { get; private set; }

    /// <summary>Enters the initial state.</summary>
    public void Initialize(PlayerState startState)
    {
        CurrentState = startState;
        CurrentState.Enter();
        StateChanged?.Invoke(null, CurrentState);
    }

    /// <summary>Exits the previous state and enters the requested state.</summary>
    public void ChangeState(PlayerState newState)
    {
        PlayerState previousState = CurrentState;
        CurrentState.Exit();
        CurrentState = newState;
        CurrentState.Enter();
        StateChanged?.Invoke(previousState, CurrentState);
    }
}
