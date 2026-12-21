using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Identifies which existing control initiated the melee attack action.</summary>
public enum MeleeAttackInputSource
{
    None,
    KeyboardQ,
    GamepadRightShoulder
}

/// <summary>Owns the generated input actions and exposes player input to gameplay systems.</summary>
[DefaultExecutionOrder(-100)]
public sealed class PlayerInputReader : MonoBehaviour
{
    private const float GamepadAimThresholdSqr = 0.04f;
    private const float MouseAimMovementThresholdSqr = 0.01f;
    private const string GamepadAimActionName = "GamepadAim";
    private const string GamepadRightStickBinding = "<Gamepad>/rightStick";

    private InputSystem_Actions inputActions;
    private InputAction grabLadderAction;
    private InputAction gamepadAimAction;
    private Player player;
    private WeaponHoldController weapons;
    public bool HasRangedWeapon => weapons && weapons.CurrentWeapon;
    // Only the combo buffer may read presses during a committed melee attack.
    public bool PunchFollowUpPressed(bool allowMeleeButton) =>
        CanUseGameplayActionInput && meleeAttackCommitted && inputActions != null &&
        ((!HasRangedWeapon && inputActions.Player.FireThrow.WasPressedThisFrame()) ||
         (allowMeleeButton && inputActions.Player.MeleeAttack.WasPressedThisFrame()));
    private Vector2 moveInput;
    private float lastJumpPressedTime = float.NegativeInfinity;
    private float quickStepPressStartedAt = float.NegativeInfinity;
    private float quickStepLastHeldDuration;
    // Jumping clears a potential dodge tap, but a held sprint must survive takeoff.
    private float runHeldSince;
    private float quickStepReleasedMovementIntent;
    private int quickStepReleasedFrame = -1;
    private float previousClimbInput;
    private bool climbUpPressedThisFrame;
    private bool quickStepPressTracked;
    private bool quickStepReleasePending;
    private bool meleeAttackCommitted;
    private bool aimSourceIsGamepad;
    private bool temporaryGameplayInputLocked;
    private bool permanentlyGameplayInputLocked;

    [SerializeField]
    private bool logInputDebug = true;

    /// <summary>Current movement input from the Player action map.</summary>
    public Vector2 MoveInput => moveInput;

    /// <summary>Mouse screen position or the gamepad right-stick aim vector, selected from the most recently used aim device.</summary>
    public Vector2 AimInput
    {
        get
        {
            if (!CanUseCombatInput || inputActions == null)
            {
                return Vector2.zero;
            }

            if (aimSourceIsGamepad)
            {
                return gamepadAimAction != null
                    ? gamepadAimAction.ReadValue<Vector2>()
                    : Vector2.zero;
            }

            return Mouse.current != null
                ? Mouse.current.position.ReadValue()
                : Vector2.zero;
        }
    }

    /// <summary>True while the most recently used aim device is a gamepad.</summary>
    public bool AimUsesGamepad => CanUseCombatInput && aimSourceIsGamepad;

    /// <summary>True while the gamepad right stick is deflected beyond its aim deadzone.</summary>
    public bool HasGamepadAimInput =>
        CanUseCombatInput &&
        gamepadAimAction != null &&
        gamepadAimAction.ReadValue<Vector2>().sqrMagnitude >= GamepadAimThresholdSqr;

    /// <summary>Returns true while the Fire/Throw action is held.</summary>
    public bool FireThrowHeld =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.FireThrow.IsPressed();

    /// <summary>Returns true during the frame in which Fire/Throw is pressed.</summary>
    public bool FireThrowPressedThisFrame =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.FireThrow.WasPressedThisFrame();

    /// <summary>Returns true while Focus Aim is held.</summary>
    public bool FocusAimHeld =>
        HasRangedWeapon && CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.FocusAim.IsPressed();

    /// <summary>Returns true during the frame in which Focus Aim is pressed.</summary>
    public bool FocusAimPressedThisFrame =>
        HasRangedWeapon && CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.FocusAim.WasPressedThisFrame();

    /// <summary>Returns true when the held Focus Aim action came from a gamepad.</summary>
    public bool FocusAimUsesGamepad =>
        FocusAimHeld &&
        inputActions != null &&
        inputActions.Player.FocusAim.activeControl?.device is Gamepad;



    /// <summary>Returns true during the frame in which Reload is pressed.</summary>
    public bool ReloadPressedThisFrame =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.Reload.WasPressedThisFrame();

    /// <summary>Returns true during the frame in which Melee Attack is pressed.</summary>
    public bool MeleeAttackPressedThisFrame =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.MeleeAttack.WasPressedThisFrame();

    /// <summary>Identifies whether Q or gamepad right shoulder triggered Melee Attack this frame.</summary>
    public MeleeAttackInputSource MeleeAttackSourceThisFrame
    {
        get
        {
            if (!MeleeAttackPressedThisFrame || inputActions == null)
            {
                return MeleeAttackInputSource.None;
            }

            InputControl activeControl = inputActions.Player.MeleeAttack.activeControl;
            if (activeControl == null)
            {
                return MeleeAttackInputSource.None;
            }

            if (activeControl.device is Gamepad &&
                activeControl.path.EndsWith("/rightShoulder", StringComparison.OrdinalIgnoreCase))
            {
                return MeleeAttackInputSource.GamepadRightShoulder;
            }

            if (activeControl.device is Keyboard &&
                activeControl.path.EndsWith("/q", StringComparison.OrdinalIgnoreCase))
            {
                return MeleeAttackInputSource.KeyboardQ;
            }

            return MeleeAttackInputSource.None;
        }
    }

    /// <summary>Returns true while a committed melee attack suppresses conflicting inputs.</summary>
    public bool IsMeleeAttackCommitted => meleeAttackCommitted;

    /// <summary>Returns true while Quick Step is held.</summary>
    public bool QuickStepHeld =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.QuickStep.IsPressed();

    /// <summary>Returns true during the frame in which Quick Step is pressed.</summary>
    public bool QuickStepPressedThisFrame =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.QuickStep.WasPressedThisFrame();

    /// <summary>Returns true during the frame in which Quick Step is released.</summary>
    public bool QuickStepReleasedThisFrame =>
        CanUseCombatInput && quickStepReleasedFrame == Time.frameCount;

    /// <summary>Returns the current or most recently completed Quick Step press duration.</summary>
    public float QuickStepHeldDuration =>
        QuickStepHeld
            ? Mathf.Max(0f, Time.unscaledTime - runHeldSince)
            : quickStepLastHeldDuration;

    /// <summary>Returns true while a Quick Step release is waiting to be consumed once.</summary>
    public bool QuickStepReleasePending => CanUseCombatInput && quickStepReleasePending;

    /// <summary>Consumes a short Quick Step release and returns its final duration and last non-neutral movement intent.</summary>
    public bool TryConsumeQuickStepRelease(float maximumEvadeDuration, out float heldDuration, out float horizontalIntent)
    {
        if (!QuickStepReleasePending)
        {
            heldDuration = 0f;
            horizontalIntent = 0f;
            return false;
        }

        heldDuration = quickStepLastHeldDuration;
        horizontalIntent = quickStepReleasedMovementIntent;
        quickStepReleasePending = false;
        return heldDuration < Mathf.Max(0f, maximumEvadeDuration);
    }

    /// <summary>Returns the current vertical climb input, intended for ladder contexts.</summary>
    public float ClimbInput =>
        CanReadGameplayInput && !meleeAttackCommitted && inputActions != null
            ? inputActions.Player.Climb.ReadValue<float>()
            : 0f;

    /// <summary>Returns true during the frame in which the upward climb input is pressed.</summary>
    public bool ClimbUpPressedThisFrame =>
        CanReadGameplayInput && !meleeAttackCommitted && climbUpPressedThisFrame;

    /// <summary>Returns true during the frame in which Interact is pressed.</summary>
    public bool InteractPressedThisFrame =>
        CanUseGameplayActionInput &&
        inputActions != null &&
        inputActions.Player.Interact.WasPressedThisFrame();

    /// <summary>Returns true while Interact is held.</summary>
    public bool InteractHeld =>
        CanUseGameplayActionInput &&
        inputActions != null &&
        inputActions.Player.Interact.IsPressed();

    /// <summary>Returns true during the frame in which the healing-item action is pressed.</summary>
    public bool UseHealingItemPressedThisFrame =>
        CanUseGameplayActionInput &&
        inputActions != null &&
        inputActions.Player.UseHealingItem.WasPressedThisFrame();

    /// <summary>Returns true when the direct ladder-grab key is pressed in a valid ladder overlap.</summary>
    public bool ExplicitLadderGrabPressedThisFrame =>
        IsLadderGrabBindingPressed &&
        player != null &&
        player.CanGrabAvailableLadder;

    /// <summary>Returns true when either the direct grab key or upward climb input requests attachment.</summary>
    public bool GrabLadderPressedThisFrame =>
        (IsLadderGrabBindingPressed || ClimbUpPressedThisFrame) &&
        player != null &&
        player.CanGrabAvailableLadder;

    /// <summary>Returns true during the frame in which quick slot 1 is selected.</summary>
    public bool SelectQuickSlot1PressedThisFrame =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.SelectQuickSlot1.WasPressedThisFrame();

    /// <summary>Returns true during the frame in which quick slot 2 is selected.</summary>
    public bool SelectQuickSlot2PressedThisFrame =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.SelectQuickSlot2.WasPressedThisFrame();

    /// <summary>Returns true during the frame in which previous equipment is selected.</summary>
    public bool SelectPreviousEquipmentPressedThisFrame =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.SelectPreviousEquipment.WasPressedThisFrame();

    /// <summary>Returns true during the frame in which next equipment is selected.</summary>
    public bool SelectNextEquipmentPressedThisFrame =>
        CanUseCombatInput &&
        inputActions != null &&
        inputActions.Player.SelectNextEquipment.WasPressedThisFrame();

    /// <summary>Returns -1 or 1 when the mouse wheel requests previous or next equipment.</summary>
    public int EquipmentScrollDirection
    {
        get
        {
            if (!CanUseCombatInput || inputActions == null ||
                !inputActions.Player.ScrollEquipment.WasPerformedThisFrame())
            {
                return 0;
            }

            float scroll = inputActions.Player.ScrollEquipment.ReadValue<Vector2>().y;
            return scroll > 0f ? 1 : scroll < 0f ? -1 : 0;
        }
    }

    /// <summary>Returns mouse-wheel input for equipment selection.</summary>
    public Vector2 ScrollEquipmentInput =>
        CanUseCombatInput && inputActions != null
            ? inputActions.Player.ScrollEquipment.ReadValue<Vector2>()
            : Vector2.zero;

    /// <summary>Returns true during the frame in which the inventory action is pressed.</summary>
    public bool OpenInventoryPressedThisFrame =>
        CanReadGameplayInput &&
        inputActions != null &&
        inputActions.Player.OpenInventory.WasPressedThisFrame();

    /// <summary>Returns true during the frame in which the map action is pressed.</summary>
    public bool OpenMapPressedThisFrame =>
        CanReadGameplayInput &&
        inputActions != null &&
        inputActions.Player.OpenMap.WasPressedThisFrame();

    /// <summary>Returns true during the frame in which the Pause action is pressed.</summary>
    public bool PausePressedThisFrame =>
        inputActions != null &&
        inputActions.Player.Pause.WasPressedThisFrame();

    /// <summary>Returns true while the Jump action is held.</summary>
    public bool JumpHeld =>
        CanReadGameplayInput &&
        !meleeAttackCommitted &&
        inputActions != null &&
        inputActions.Player.Jump.IsPressed();

    /// <summary>Returns true during the frame in which the Jump action is released.</summary>
    public bool JumpReleasedThisFrame =>
        CanReadGameplayInput &&
        !meleeAttackCommitted &&
        inputActions != null &&
        inputActions.Player.Jump.WasReleasedThisFrame();

    private bool CanReadGameplayInput =>
        !temporaryGameplayInputLocked &&
        !permanentlyGameplayInputLocked &&
        (GameManager.Instance == null ||
         !GameManager.Instance.IsGameplayInputLocked);

    private bool CanUseGameplayActionInput =>
        CanReadGameplayInput &&
        (player == null || !player.IsOnLadder);

    private bool CanUseCombatInput =>
        CanUseGameplayActionInput &&
        !meleeAttackCommitted;

    private bool IsLadderGrabBindingPressed =>
        CanReadGameplayInput &&
        !meleeAttackCommitted &&
        grabLadderAction != null &&
        grabLadderAction.WasPressedThisFrame();

    private void Awake()
    {
        player = GetComponent<Player>();
        weapons = GetComponentInChildren<WeaponHoldController>(true);
        inputActions = new InputSystem_Actions();
        gamepadAimAction = new InputAction(GamepadAimActionName, InputActionType.Value, GamepadRightStickBinding);
        grabLadderAction = inputActions.asset.FindAction("Player/GrabLadder", false);
        inputActions.Player.Aim.started += OnAimStarted;
        inputActions.Player.QuickStep.started += OnQuickStepStarted;
        inputActions.Player.QuickStep.canceled += OnQuickStepCanceled;
    }

    private void OnEnable()
    {
        inputActions?.Player.Enable();
        gamepadAimAction?.Enable();
    }

    private void OnDisable()
    {
        inputActions?.Player.Disable();
        gamepadAimAction?.Disable();
        ClearGameplayInput();
        aimSourceIsGamepad = false;
        meleeAttackCommitted = false;
    }

    private void OnDestroy()
    {
        if (inputActions != null)
        {
            inputActions.Player.Aim.started -= OnAimStarted;
            inputActions.Player.QuickStep.started -= OnQuickStepStarted;
            inputActions.Player.QuickStep.canceled -= OnQuickStepCanceled;
            inputActions.Dispose();
        }

        gamepadAimAction?.Dispose();
    }

    private void Update()
    {
        if (inputActions == null)
        {
            return;
        }

        LogButtonState(inputActions.Player.Pause, "Pause", true);

        if (!CanReadGameplayInput)
        {
            ClearGameplayInput();
            return;
        }

        UpdateAimInputSource();
        Vector2 nextMoveInput = inputActions.Player.Move.ReadValue<Vector2>();
        if (moveInput == Vector2.zero && nextMoveInput != Vector2.zero)
        {
            LogInput("Move");
        }

        SetMoveInput(nextMoveInput);
        UpdateClimbInput();
        LogEquipmentScroll();

        if (!meleeAttackCommitted && inputActions.Player.Jump.WasPressedThisFrame())
        {
            lastJumpPressedTime = Time.time;
            LogInput("Jump");
        }
        else if (meleeAttackCommitted)
        {
            ConsumeJumpBuffer();
        }

        LogButtonState(inputActions.Player.FireThrow, "Fire / Throw", true);
        LogButtonState(inputActions.Player.FocusAim, "Focus Aim", true);
        LogButtonState(inputActions.Player.Reload, "Reload");
        LogButtonState(inputActions.Player.MeleeAttack, "Melee Attack");
        LogButtonState(inputActions.Player.QuickStep, "Dodge / Quick Step", true);
        LogButtonState(inputActions.Player.Interact, "Interact / Pick Up");
        LogButtonState(inputActions.Player.UseHealingItem, "Use Healing Item");
        LogButtonState(inputActions.Player.SelectQuickSlot1, "Select Quick Slot 1");
        LogButtonState(inputActions.Player.SelectQuickSlot2, "Select Quick Slot 2");
        LogButtonState(inputActions.Player.SelectPreviousEquipment, "Select Previous Equipment");
        LogButtonState(inputActions.Player.SelectNextEquipment, "Select Next Equipment");
        LogButtonState(inputActions.Player.OpenInventory, "Open Inventory");
        LogButtonState(inputActions.Player.OpenMap, "Open Map");
    }

    /// <summary>Returns whether a jump was buffered within the requested duration.</summary>
    public bool HasBufferedJump(float bufferDuration)
    {
        float clampedDuration = Mathf.Max(0f, bufferDuration);

        return CanReadGameplayInput &&
               !meleeAttackCommitted &&
               Time.time - lastJumpPressedTime <= clampedDuration;
    }

    /// <summary>Discards a held or released Quick Step input when the player cannot evade.</summary>
    public void ClearQuickStepInput()
    {
        ClearQuickStepTiming();
    }

    /// <summary>Clears the buffered jump input.</summary>
    public void ConsumeJumpBuffer()
    {
        lastJumpPressedTime = float.NegativeInfinity;
    }

    /// <summary>Enables or clears the selective lock for committed melee attacks.</summary>
    public void SetMeleeAttackCommitted(bool committed)
    {
        if (meleeAttackCommitted == committed)
        {
            return;
        }

        meleeAttackCommitted = committed;
        ConsumeJumpBuffer();
        if (committed)
        {
            ClearQuickStepTiming();
        }

        climbUpPressedThisFrame = false;
        previousClimbInput = inputActions != null
            ? inputActions.Player.Climb.ReadValue<float>()
            : 0f;
    }

    private void OnQuickStepStarted(InputAction.CallbackContext context)
    {
        if (!CanUseCombatInput)
        {
            ClearQuickStepTiming();
            return;
        }

        runHeldSince = quickStepPressStartedAt = Time.unscaledTime;
        quickStepLastHeldDuration = 0f;
        quickStepReleasedMovementIntent = 0f;
        quickStepPressTracked = true;
        quickStepReleasePending = false;
        quickStepReleasedFrame = -1;
    }

    private void OnQuickStepCanceled(InputAction.CallbackContext context)
    {
        if (!quickStepPressTracked)
        {
            return;
        }

        if (!CanUseCombatInput)
        {
            ClearQuickStepTiming();
            return;
        }

        quickStepLastHeldDuration = Mathf.Max(0f, Time.unscaledTime - quickStepPressStartedAt);
        float horizontalIntent = ReadHorizontalMovementIntent();
        quickStepReleasedMovementIntent = HasMeaningfulHorizontalIntent(horizontalIntent)
            ? horizontalIntent
            : 0f;
        quickStepPressTracked = false;
        quickStepReleasedFrame = Time.frameCount;
        quickStepReleasePending = true;
    }

    private float ReadHorizontalMovementIntent()
    {
        return inputActions != null
            ? inputActions.Player.Move.ReadValue<Vector2>().x
            : moveInput.x;
    }

    private bool HasMeaningfulHorizontalIntent(float horizontalIntent)
    {
        return Mathf.Abs(horizontalIntent) > PlayerState.HorizontalInputThreshold;
    }

    private void ClearQuickStepTiming()
    {
        quickStepPressStartedAt = float.NegativeInfinity;
        quickStepLastHeldDuration = 0f;
        quickStepReleasedMovementIntent = 0f;
        quickStepPressTracked = false;
        quickStepReleasedFrame = -1;
        quickStepReleasePending = false;
    }

    /// <summary>Blocks player-local gameplay input without changing the global input lock or pausing.</summary>
    public void SetTemporaryGameplayInputLocked(bool locked)
    {
        if (permanentlyGameplayInputLocked || temporaryGameplayInputLocked == locked)
        {
            return;
        }

        temporaryGameplayInputLocked = locked;
        ClearGameplayInput();
    }

    /// <summary>Permanently blocks this player's gameplay input while leaving Pause input readable.</summary>
    public void SetPermanentGameplayInputLocked()
    {
        permanentlyGameplayInputLocked = true;
        temporaryGameplayInputLocked = false;
        ClearGameplayInput();
    }

    private void UpdateAimInputSource()
    {
        if (gamepadAimAction != null &&
            gamepadAimAction.ReadValue<Vector2>().sqrMagnitude >= GamepadAimThresholdSqr)
        {
            aimSourceIsGamepad = true;
            return;
        }

        if (FocusAimHeld)
        {
            aimSourceIsGamepad = FocusAimUsesGamepad;
            if (aimSourceIsGamepad)
            {
                return;
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.delta.ReadValue().sqrMagnitude >= MouseAimMovementThresholdSqr)
        {
            aimSourceIsGamepad = false;
        }
    }

    private void ClearGameplayInput()
    {
        SetMoveInput(Vector2.zero);
        previousClimbInput = 0f;
        climbUpPressedThisFrame = false;
        ConsumeJumpBuffer();
        ClearQuickStepTiming();
    }

    private void SetMoveInput(Vector2 nextInput)
    {
        if (moveInput == nextInput)
        {
            return;
        }

        moveInput = nextInput;
    }

    private void UpdateClimbInput()
    {
        float climbInput = inputActions.Player.Climb.ReadValue<float>();
        const float climbPressThreshold = 0.1f;
        climbUpPressedThisFrame =
            climbInput > climbPressThreshold &&
            previousClimbInput <= climbPressThreshold;

        if (Mathf.Approximately(previousClimbInput, 0f) && !Mathf.Approximately(climbInput, 0f))
        {
            LogInput("Climb");
        }

        previousClimbInput = climbInput;
    }

    private void LogEquipmentScroll()
    {
        if (!logInputDebug || !inputActions.Player.ScrollEquipment.WasPerformedThisFrame())
        {
            return;
        }

        float scrollDirection = inputActions.Player.ScrollEquipment.ReadValue<Vector2>().y;
        string directionName = scrollDirection >= 0f ? "Next" : "Previous";
        Debug.Log($"[Player Input] Scroll Equipment: {directionName}", this);
    }

    private void LogButtonState(InputAction action, string actionName, bool logRelease = false)
    {
        if (!logInputDebug)
        {
            return;
        }

        if (action.WasPressedThisFrame())
        {
            LogInput($"{actionName} pressed");
        }

        if (logRelease && action.WasReleasedThisFrame())
        {
            LogInput($"{actionName} released");
        }
    }

    private void OnAimStarted(InputAction.CallbackContext context)
    {
        if (!logInputDebug || !CanReadGameplayInput)
        {
            return;
        }

        string deviceName = context.control?.device.displayName ?? "Unknown device";
        LogInput($"Aim input detected from {deviceName}");
    }

    private void LogInput(string message)
    {
        if (logInputDebug)
        {
            Debug.Log($"[Player Input] {message}", this);
        }
    }
}
