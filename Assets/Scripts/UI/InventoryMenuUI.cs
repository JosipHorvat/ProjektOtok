using System;
using Text = TMPro.TextMeshProUGUI;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Builds and controls the shared inventory, key-items, and Options menu tabs.</summary>
[DisallowMultipleComponent]
public sealed partial class InventoryMenuUI : MonoBehaviour, ICancelHandler
{
    private float gridCellSize = 56f;
    private const float GridCellSpacing = 0f;
    private const float GridPadding = 0f;
    private const float ActionPopupWidth = 224f;
    private const float ActionPopupHeaderHeight = 44f;
    private const float ActionPopupRowHeight = 38f;
    private const string InventoryTabName = "Items";

    private static readonly WeaponUpgradeType[] WeaponUpgradeOrder =
    {
        WeaponUpgradeType.Damage,
        WeaponUpgradeType.MagazineCapacity,
        WeaponUpgradeType.FireRate,
        WeaponUpgradeType.ReloadSpeed,
        WeaponUpgradeType.Accuracy,
        WeaponUpgradeType.Recoil,
        WeaponUpgradeType.Range,
        WeaponUpgradeType.Pierce,
    };

    private static readonly Color PanelColor = new Color(0.075f, 0.085f, 0.105f, 0.98f);
    private static readonly Color CellColor = Color.white;
    private static readonly Color ItemTileColor = new Color(0.025f, 0.03f, 0.04f, 0.5f);
    private static readonly Color SelectedColor = new Color32(246, 190, 92, 255);
    private static readonly Color ValidPlacementColor = new Color(0.16f, 0.72f, 0.4f, 0.88f);
    private static readonly Color InvalidPlacementColor = new Color(0.82f, 0.2f, 0.2f, 0.9f);
    private static readonly Color TextColor = new Color32(255, 237, 199, 255);

    private sealed class MenuActionEntry
    {
        public readonly string Label;
        public readonly Action Execute;
        public readonly bool IsAvailable;

        public MenuActionEntry(string label, Action execute, bool isAvailable = true)
        {
            Label = label;
            Execute = execute;
            IsAvailable = isAvailable;
        }
    }

    private readonly List<Button> tabButtons = new List<Button>();
    private readonly List<GameObject> tabPanels = new List<GameObject>();
    private readonly List<Button> gridCellButtons = new List<Button>();
    private readonly List<Image> gridCellImages = new List<Image>();
    private readonly List<GameObject> itemTiles = new List<GameObject>();
    private readonly Dictionary<GameObject, string> itemTileInstanceIds = new Dictionary<GameObject, string>();
    private readonly List<GameObject> keyItemRows = new List<GameObject>();
    private readonly List<GameObject> stashRows = new List<GameObject>();
    private readonly List<Button> popupActionButtons = new List<Button>();

    private InventoryTheme theme;
    private GameObject menuRoot;
    private Text comparisonText;
    private Text selectedItemNameText;
    private Text selectedItemCategoryText;
    private Text selectedItemDescriptionText;
    private Text selectedItemStatsText;
    private Text inventoryStatusText;
    private Text keyItemsHeadingText;
    private Text keyItemDetailText;
    private RectTransform legend;
    private Text actionPopupHeadingText;
    private Text masterVolumeValueText;
    private Text musicVolumeValueText;
    private Text sfxVolumeValueText;
    private Slider masterVolumeSlider;
    private Slider musicVolumeSlider;
    private Slider sfxVolumeSlider;
    private RectTransform gridContentTransform;
    private RectTransform gridScrollRootTransform;
    private RectTransform comparisonPanel;
    private RectTransform comparisonContentTransform;
    private RectTransform carryGridPanel;
    private RectTransform selectedItemPanel;
    private RectTransform stashPanel;
    private RectTransform stashContentTransform;

    private ScrollRect gridScrollRect;
    private ScrollRect stashScrollRect;
    private ScrollRect comparisonScrollRect;
    private GameObject actionPopupRoot;
    private RectTransform actionPopupRect;
    private RectTransform actionPopupListTransform;

    private ItemInventory activeInventory;
    private PlayerItemInventory activePlayerInventory;
    private string selectedItemInstanceId;
    private string focusedItemInstanceId;
    private string selectedStashItemInstanceId;
    private string selectedKeyItemInstanceId;
    private string statusMessage = "Select an item to inspect it.";
    private int activeTabIndex;
    private bool isMergeTargetSelectionActive;
    private bool isStashMode;
    private bool isActionPopupOpen;
    private bool isMoveMode;
    private Vector2Int movePreviewPosition;
    private int movePreviewQuarterTurns;
    private bool hasPickupExchange;
    private string exchangePlacedItemInstanceId;
    private Vector2Int exchangePlacedItemOriginalPosition;
    private int exchangePlacedItemOriginalRotationQuarterTurns;
    private string exchangePickedUpItemInstanceId;
    private Vector2Int exchangePickedUpItemOriginalPosition;
    private int exchangePickedUpItemOriginalRotationQuarterTurns;
    private string movingItemInstanceId;
    private GameObject movingItemTile;
    private CanvasGroup movingItemCanvasGroup;
    private (int tab, bool moving, bool popup, Gamepad pad) lastLegend;
    private bool isOpen;
    private bool usingGamepadControls;
    private GameObject previouslySelectedObject;

    /// <summary>Gets whether the integrated Options tab is currently selected.</summary>
    public bool IsOptionsTabActive => isOpen && activeTabIndex == 4;

    /// <summary>Gets whether the inventory menu currently owns the modal UI state.</summary>
    public bool IsOpen => isOpen;

    private void OnDestroy()
    {
        UnsubscribeFromInventory();
        if (Application.isPlaying && menuRoot != null)
        {
            Destroy(menuRoot);
        }
    }

    /// <summary>Opens the menu and binds it to the active player's current inventory.</summary>
    public bool Open() => isOpen || OpenFor(FindAnyObjectByType<PlayerItemInventory>());

    public bool OpenFor(PlayerItemInventory playerInventory)
    {
        return isOpen ? activePlayerInventory == playerInventory : ShowInventory(playerInventory, false);
    }

    public bool OpenStash(SafeRoomStash stash)
    {
        Player player = stash != null ? stash.PlayerInRange : null;
        return player && ShowInventory(player.GetComponent<PlayerItemInventory>(), true);
    }

    private bool ShowInventory(PlayerItemInventory playerInventory, bool stashMode)
    {
        ItemInventory inventory = playerInventory != null ? playerInventory.Inventory : null;
        if (inventory == null) return false;
        if (menuRoot == null)
        {
            theme = Resources.Load<InventoryTheme>("InventoryTheme");
            BuildMenu();
        }

        if (isOpen && activePlayerInventory != playerInventory)
        {
            return false;
        }

        if (!isOpen)
        {
            previouslySelectedObject = EventSystem.current != null
                ? EventSystem.current.currentSelectedGameObject
                : null;
            playerInventory.Changed += HandleInventoryChanged;
            isOpen = true;
        }

        activePlayerInventory = playerInventory;
        activeInventory = inventory;
        isStashMode = stashMode;
        isActionPopupOpen = false;
        isMoveMode = false;
        movingItemTile = null;
        movingItemCanvasGroup = null;
        movingItemInstanceId = null;
        ClearPickupExchange();
        focusedItemInstanceId = null;
        actionPopupRoot.SetActive(false);
        isMergeTargetSelectionActive = false;
        selectedStashItemInstanceId = null;
        selectedKeyItemInstanceId = null;
        statusMessage = string.Empty;
        menuRoot.SetActive(true);
        FitWindow();
        playerHealth = activePlayerInventory.GetComponent<PlayerHealth>();
        UpdateVitals();
        SelectTab(1);

        return true;
    }

    /// <summary>Closes the menu and returns focus to the UI selection active before it opened.</summary>
    public void Close()
    {
        if (!isOpen)
        {
            return;
        }

        if (isMoveMode)
        {
            isMoveMode = false;
            RollbackPendingPickupExchange();
            movingItemInstanceId = null;
            RestoreMovingItemVisuals();
            RefreshInventoryView();
        }

        UnsubscribeFromInventory();
        isOpen = false;
        isMergeTargetSelectionActive = false;
        isStashMode = false;
        isActionPopupOpen = false;
        selectedItemInstanceId = null;
        focusedItemInstanceId = null;
        selectedStashItemInstanceId = null;
        selectedKeyItemInstanceId = null;
        if (menuRoot) menuRoot.SetActive(false);
        if (EventSystem.current != null && previouslySelectedObject != null && previouslySelectedObject.activeInHierarchy)
        {
            EventSystem.current.SetSelectedGameObject(previouslySelectedObject);
        }

        previouslySelectedObject = null;
    }

    /// <summary>Hides the inventory panel while another already-paused modal panel is displayed.</summary>
    public void HideForOtherModal()
    {
        if (!isOpen)
        {
            return;
        }

        if (isMoveMode)
        {
            isMoveMode = false;
            RollbackPendingPickupExchange();
            movingItemInstanceId = null;
            RestoreMovingItemVisuals();
            RefreshInventoryView();
        }

        UnsubscribeFromInventory();
        isOpen = false;
        isStashMode = false;
        isActionPopupOpen = false;
        selectedStashItemInstanceId = null;
        if (menuRoot) menuRoot.SetActive(false);
    }

    /// <summary>Changes to an adjacent menu tab, wrapping across the five authored tab choices.</summary>
    public void ChangeTab(int direction)
    {
        if (!isOpen || direction == 0)
        {
            return;
        }

        if (isActionPopupOpen)
        {
            CloseItemActionPopup();
        }

        int tabCount = tabButtons.Count;
        int nextTabIndex = (activeTabIndex + Math.Sign(direction) + tabCount) % tabCount;
        SelectTab(nextTabIndex);
    }

    /// <summary>Selects the integrated Options tab in the shared inventory menu.</summary>
    public void OpenOptionsTab()
    {
        if (!isOpen)
        {
            return;
        }

        SelectTab(4);
    }

    /// <summary>Maintains compatibility with callers that previously opened the separate Options panel.</summary>
    public void OpenExistingOptions()
    {
        OpenOptionsTab();
    }

    /// <summary>Returns from Options to the Items tab without closing the menu.</summary>
    public void ReturnToItemsTab()
    {
        if (!isOpen)
        {
            return;
        }

        SelectTab(1);
        FocusInitialGridItem();
    }

    /// <summary>Closes the menu and resumes gameplay through the existing modal/pause owner.</summary>
    public void CloseAndResume()
    {
        IngameUIManager.Instance?.ResumeGame();
    }

    /// <summary>Returns from the action menu, cancels item placement, or closes the inventory.</summary>
    public void OnCancel(BaseEventData eventData)
    {
        if (!isOpen)
        {
            return;
        }

        if (activeTabIndex == 4)
        {
            ReturnToItemsTab();
            return;
        }

        if (isActionPopupOpen)
        {
            CloseItemActionPopup();
            return;
        }

        if (isMoveMode)
        {
            CancelMoveMode();
            return;
        }

        CloseAndResume();
    }

    /// <summary>Rotates the selected item clockwise and enters move mode when needed.</summary>
    public void RotateSelectedItem()
    {
        RotateSelectedItemRight();
    }

    /// <summary>Rotates the selected item counterclockwise by one quarter turn.</summary>
    public void RotateSelectedItemLeft()
    {
        RotateSelectedItemBy(-1);
    }

    /// <summary>Rotates the selected item clockwise by one quarter turn.</summary>
    public void RotateSelectedItemRight()
    {
        RotateSelectedItemBy(1);
    }

    private void RotateSelectedItemBy(int direction)
    {
        ItemInstance item = isMoveMode
            ? GetMovingCarryItem()
            : isActionPopupOpen ? GetSelectedCarryItem() : GetFocusedCarryItem() ?? GetSelectedCarryItem();
        if (item == null)
        {
            SetStatus("Select a carried item before rotating it.");
            return;
        }

        if (!isMoveMode)
        {
            StartMoveMode();
        }

        if (!isMoveMode)
        {
            return;
        }

        movePreviewQuarterTurns = ((movePreviewQuarterTurns + direction) % 4 + 4) % 4;
        ApplyMovePreview(movePreviewPosition);
        SetStatus($"{item.Definition.DisplayName} rotated {movePreviewQuarterTurns * 90}°. Choose a cell to place it.");
    }

    /// <summary>Equips or unequips the selected weapon through the existing held-weapon rig.</summary>
    public void ToggleSelectedEquipment()
    {
        ItemInstance item = GetSelectedCarryItem();
        if (item == null)
        {
            SetStatus("Select an item in the carry grid first.");
            return;
        }

        if (item.Definition is WeaponDefinition)
        {
            WeaponHoldController weaponHoldController = activePlayerInventory.GetComponentInChildren<WeaponHoldController>(true);
            if (weaponHoldController == null)
            {
                SetStatus("The player has no weapon equipment controller.");
                return;
            }

            if (weaponHoldController.CurrentWeaponItem == item)
            {
                weaponHoldController.Unequip();
                SetStatus($"{item.Definition.DisplayName} unequipped.");
            }
            else if (!weaponHoldController.TryEquipOwnedWeapon(item))
            {
                SetStatus($"Could not equip {item.Definition.DisplayName}; check the held-weapon prefab catalog.");
                return;
            }
            else
            {
                SetStatus($"{item.Definition.DisplayName} equipped.");
            }

            RefreshInventoryView();
            return;
        }

        if (item.Definition is ThrowableWeaponDefinition || item.Definition is DeployableDefinition)
        {
            bool equip = !item.IsEquipped;
            var holder = activePlayerInventory.GetComponentInChildren<WeaponHoldController>(true);
            if (equip && holder && holder.CurrentWeapon) holder.Unequip();
            var change = activeInventory.TrySetEquipped(item.InstanceId, equip);
            SetOperationStatus(change, item.Definition.DisplayName + (equip ? " equipped." : " unequipped."));
            RefreshInventoryView();
            return;
        }

        if (item.Definition is MeleeWeaponDefinition)
        {
            bool equip = !item.IsEquipped;
            var change = activeInventory.TrySetEquipped(item.InstanceId, equip);
            SetOperationStatus(change, equip ? "Melee weapon equipped on Q." : "Q now uses fists.");
            RefreshInventoryView();
            return;
        }

        if (item.Definition.Category == ItemCategory.Weapon)
        {
            SetStatus($"{item.Definition.DisplayName} cannot be equipped because this weapon type is not available in this build.");
            return;
        }

        if (item.Definition.Category != ItemCategory.Equipment)
        {
            SetStatus("This item has no equipment action in this build.");
            return;
        }

        bool wasEquipped = item.IsEquipped;
        InventoryOperationResult result = activeInventory.TrySetEquipped(item.InstanceId, !wasEquipped);
        SetOperationStatus(result, wasEquipped ? "Item unequipped." : "Item equipped.");
        if (result.Succeeded)
        {
            RefreshInventoryView();
        }
    }

    /// <summary>Uses the selected medical item or toggles equipment.</summary>
    public void UseOrToggleSelectedAction()
    {
        ItemInstance item = GetSelectedCarryItem();
        if (item != null && item.Definition is HealingItemDefinition)
        {
            CloseItemActionPopup();
            bool used = activePlayerInventory && activePlayerInventory.TryUseHealingItem(item.InstanceId);
            if (used) RefreshInventoryView();
            SetStatus(used ? "Used " + item.Definition.DisplayName + "." : "Cannot heal right now.");
            return;
        }

        ToggleSelectedEquipment();
    }

    /// <summary>Splits half of the selected stack into the first legal free grid placement.</summary>
    public void SplitSelectedStack()
    {
        ItemInstance item = GetSelectedCarryItem();
        if (item == null || item.Definition.MaximumStackSize <= 1 || item.Quantity < 2)
        {
            SetStatus("Select a stack containing at least two items to split it.");
            return;
        }

        if (!activeInventory.TryFindFirstFit(item.Definition, out Vector2Int position, out bool rotated))
        {
            SetStatus("No free cells are available for the split stack.");
            return;
        }

        int quantityToSplit = item.Quantity / 2;
        InventoryOperationResult result = activeInventory.TrySplitStack(item.InstanceId, quantityToSplit, position, rotated, out ItemInstance splitItem);
        SetOperationStatus(result, $"Split {quantityToSplit} from the stack.");
        if (result.Succeeded && splitItem != null)
        {
            selectedItemInstanceId = splitItem.InstanceId;
            RefreshInventoryView();
        }
    }

    /// <summary>Arms or disarms merge mode; the next compatible stack click merges the selected source into it.</summary>
    public void ToggleMergeTargetSelection()
    {
        ItemInstance item = GetSelectedCarryItem();
        if (item == null || item.Definition.MaximumStackSize <= 1)
        {
            SetStatus("Select a stackable item before choosing a merge target.");
            return;
        }

        isMergeTargetSelectionActive = !isMergeTargetSelectionActive;
        SetStatus(isMergeTargetSelectionActive
            ? "Select another compatible stack to merge into."
            : "Merge selection cancelled.");
        RefreshDetailPanel();
    }

    /// <summary>Sorts only the carried inventory using the model's atomic deterministic operation.</summary>
    public void SortCarryItems()
    {
        if (!isOpen || activeTabIndex != 1 || activeInventory == null)
        {
            SetStatus("Open the Inventory tab to sort carried items.");
            return;
        }

        InventoryOperationResult result = activeInventory.TryAutoSort();
        SetStatus(result.Succeeded
            ? "Carry inventory sorted. Equipped items stayed fixed."
            : $"Could not sort carry inventory: {result.Failure}.");
        RefreshInventoryView();
    }

    private void Update()
    {
        if (!isOpen)
        {
            return;
        }

        FitWindow();
        if (activeTabIndex == 1) UpdateVitals();
        UpdateLastUsedControlScheme();

        if (isMoveMode && EventSystem.current != null)
        {
            UpdateMoveSelection();
        }

        if (activeTabIndex == 1 && !isActionPopupOpen)
        {
            if (Keyboard.current != null)
            {
                if (Keyboard.current.wKey.wasPressedThisFrame || Keyboard.current.upArrowKey.wasPressedThisFrame)
                {
                    MoveGridFocus(Vector2Int.down);
                }
                else if (Keyboard.current.sKey.wasPressedThisFrame || Keyboard.current.downArrowKey.wasPressedThisFrame)
                {
                    MoveGridFocus(Vector2Int.up);
                }
                else if (Keyboard.current.aKey.wasPressedThisFrame || Keyboard.current.leftArrowKey.wasPressedThisFrame)
                {
                    MoveGridFocus(Vector2Int.left);
                }
                else if (Keyboard.current.dKey.wasPressedThisFrame || Keyboard.current.rightArrowKey.wasPressedThisFrame)
                {
                    MoveGridFocus(Vector2Int.right);
                }
            }

            if (Gamepad.current != null)
            {
                if (Gamepad.current.dpad.up.wasPressedThisFrame)
                {
                    MoveGridFocus(Vector2Int.down);
                }
                else if (Gamepad.current.dpad.down.wasPressedThisFrame)
                {
                    MoveGridFocus(Vector2Int.up);
                }
                else if (Gamepad.current.dpad.left.wasPressedThisFrame)
                {
                    MoveGridFocus(Vector2Int.left);
                }
                else if (Gamepad.current.dpad.right.wasPressedThisFrame)
                {
                    MoveGridFocus(Vector2Int.right);
                }
            }
        }

        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            HandleKeyboardSubmit();
        }

        if (activeTabIndex == 1 && Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
        {
            StartMoveMode();
        }

        if (!isActionPopupOpen && Keyboard.current != null)
        {
            if (Keyboard.current.qKey.wasPressedThisFrame)
            {
                RotateSelectedItemLeft();
            }
            else if (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.rKey.wasPressedThisFrame)
            {
                RotateSelectedItemRight();
            }
        }


        if (Gamepad.current != null)
        {
            if (Gamepad.current.leftTrigger.wasPressedThisFrame)
            {
                RotateSelectedItemLeft();
            }
            else if (Gamepad.current.rightTrigger.wasPressedThisFrame)
            {
                RotateSelectedItemRight();
            }
            else if (activeTabIndex == 1 && Gamepad.current.buttonWest.wasPressedThisFrame)
            {
                StartMoveMode();
            }
            else if (Gamepad.current.rightStickButton.wasPressedThisFrame && !isMoveMode && !isActionPopupOpen)
            {
                SortCarryItems();
            }
            else if (Gamepad.current.leftShoulder.wasPressedThisFrame)
            {
                ChangeTab(-1);
            }
            else if (Gamepad.current.rightShoulder.wasPressedThisFrame)
            {
                ChangeTab(1);
            }
        }

        if (activeTabIndex == 1) UpdateSelectionPulse();
        RefreshControlsLegend();
    }

    private void UpdateLastUsedControlScheme()
    {
        if (Keyboard.current != null &&
            (Keyboard.current.wKey.wasPressedThisFrame || Keyboard.current.aKey.wasPressedThisFrame ||
             Keyboard.current.sKey.wasPressedThisFrame || Keyboard.current.dKey.wasPressedThisFrame ||
             Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.downArrowKey.wasPressedThisFrame ||
             Keyboard.current.leftArrowKey.wasPressedThisFrame || Keyboard.current.rightArrowKey.wasPressedThisFrame ||
             Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame ||
             Keyboard.current.mKey.wasPressedThisFrame || Keyboard.current.qKey.wasPressedThisFrame ||
             Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.rKey.wasPressedThisFrame))
        {
            usingGamepadControls = false;
        }

        if (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame))
        {
            usingGamepadControls = false;
        }

        if (Gamepad.current != null &&
            (Gamepad.current.dpad.up.wasPressedThisFrame || Gamepad.current.dpad.down.wasPressedThisFrame ||
             Gamepad.current.dpad.left.wasPressedThisFrame || Gamepad.current.dpad.right.wasPressedThisFrame ||
             Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.buttonEast.wasPressedThisFrame ||
             Gamepad.current.buttonWest.wasPressedThisFrame || Gamepad.current.buttonNorth.wasPressedThisFrame ||
             Gamepad.current.leftShoulder.wasPressedThisFrame || Gamepad.current.rightShoulder.wasPressedThisFrame ||
             Gamepad.current.leftTrigger.wasPressedThisFrame || Gamepad.current.rightTrigger.wasPressedThisFrame ||
             Gamepad.current.rightStickButton.wasPressedThisFrame))
        {
            usingGamepadControls = true;
        }
    }

    private void HandleKeyboardSubmit()
    {
        if (activeTabIndex == 4)
        {
            return;
        }

        GameObject selectedObject = EventSystem.current != null
            ? EventSystem.current.currentSelectedGameObject
            : null;
        Button selectedButton = selectedObject != null ? selectedObject.GetComponent<Button>() : null;
        if (selectedButton != null && selectedButton.isActiveAndEnabled && selectedButton.interactable)
        {
            selectedButton.onClick.Invoke();
            return;
        }

        if (isActionPopupOpen)
        {
            for (int index = 0; index < popupActionButtons.Count; index++)
            {
                Button actionButton = popupActionButtons[index];
                if (actionButton != null && actionButton.interactable)
                {
                    actionButton.onClick.Invoke();
                    return;
                }
            }
        }

        if (isMoveMode)
        {
            TryPlaceSelectedItem(movePreviewPosition);
            return;
        }

        if (activeTabIndex == 1)
        {
            ItemInstance item = GetFocusedCarryItem() ?? GetSelectedCarryItem();
            if (item != null)
            {
                SelectOrMergeItem(item);
            }
        }
        else if (activeTabIndex == 2)
        {
            ItemInstance item = GetSelectedKeyItem();
            if (item != null)
            {
                SelectKeyItem(item);
            }
        }
    }

    private void UpdateSelectionPulse()
    {
        string focusedInstanceId = isActionPopupOpen ? selectedItemInstanceId : focusedItemInstanceId;
        if (string.IsNullOrWhiteSpace(focusedInstanceId))
        {
            focusedInstanceId = selectedItemInstanceId;
        }

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
        for (int index = 0; index < itemTiles.Count; index++)
        {
            GameObject tile = itemTiles[index];
            if (tile == null)
            {
                continue;
            }

            Image frame = tile.GetComponent<Image>();
            bool focused = !isMoveMode && itemTileInstanceIds.TryGetValue(tile, out string instanceId) &&
                instanceId == focusedInstanceId;
            if (tile == movingItemTile) continue;
            frame.sprite = focused ? theme.gridSelected : null;
            frame.color = focused ? new Color(1, 1, 1, .72f + pulse * .28f) : ItemTileColor;
        }
    }

    private void MoveGridFocus(Vector2Int direction)
    {
        if (activeTabIndex != 1 || activeInventory == null || direction == Vector2Int.zero)
        {
            return;
        }

        if (isMoveMode)
        {
            Vector2Int nextCell = new Vector2Int(
                Mathf.Clamp(movePreviewPosition.x + direction.x, 0, activeInventory.GridWidth - 1),
                Mathf.Clamp(movePreviewPosition.y + direction.y, 0, activeInventory.GridHeight - 1));
            if (nextCell != movePreviewPosition)
            {
                ApplyMovePreview(nextCell);
                FocusGridCell(nextCell);
            }

            return;
        }

        ItemInstance currentItem = GetFocusedCarryItem() ?? GetSelectedCarryItem();
        if (currentItem == null)
        {
            FocusInitialGridItem();
            currentItem = GetFocusedCarryItem();
        }

        ItemInstance nextItem = FindDirectionalItem(currentItem, direction);
        if (nextItem == null)
        {
            return;
        }

        focusedItemInstanceId = nextItem.InstanceId;
        GameObject nextItemObject = GetItemTileObject(nextItem.InstanceId);
        if (EventSystem.current != null && nextItemObject != null)
        {
            EventSystem.current.SetSelectedGameObject(nextItemObject);
        }

        FocusInventoryItem(nextItem);
    }

    private ItemInstance FindDirectionalItem(ItemInstance sourceItem, Vector2Int direction)
    {
        if (sourceItem == null || activeInventory == null)
        {
            return null;
        }

        float sourceWidth = sourceItem.IsRotated ? sourceItem.Definition.InventoryHeight : sourceItem.Definition.InventoryWidth;
        float sourceHeight = sourceItem.IsRotated ? sourceItem.Definition.InventoryWidth : sourceItem.Definition.InventoryHeight;
        Vector2 sourceCenter = new Vector2(sourceItem.GridPosition.x + sourceWidth * 0.5f, sourceItem.GridPosition.y + sourceHeight * 0.5f);
        IReadOnlyList<ItemInstance> items = activeInventory.Items;
        ItemInstance bestItem = null;
        float bestScore = float.MaxValue;
        for (int index = 0; index < items.Count; index++)
        {
            ItemInstance candidate = items[index];
            if (candidate == null || candidate.InstanceId == sourceItem.InstanceId)
            {
                continue;
            }

            float candidateWidth = candidate.IsRotated ? candidate.Definition.InventoryHeight : candidate.Definition.InventoryWidth;
            float candidateHeight = candidate.IsRotated ? candidate.Definition.InventoryWidth : candidate.Definition.InventoryHeight;
            Vector2 delta = new Vector2(
                candidate.GridPosition.x + candidateWidth * 0.5f - sourceCenter.x,
                candidate.GridPosition.y + candidateHeight * 0.5f - sourceCenter.y);
            float forwardDistance = delta.x * direction.x + delta.y * direction.y;
            if (forwardDistance <= 0f)
            {
                continue;
            }

            float lateralDistance = Mathf.Abs(delta.x * direction.y - delta.y * direction.x);
            float score = forwardDistance * forwardDistance + lateralDistance * lateralDistance * 4f;
            if (score < bestScore)
            {
                bestScore = score;
                bestItem = candidate;
            }
        }

        return bestItem;
    }

    private void FocusInitialGridItem()
    {
        if (EventSystem.current == null || activeTabIndex != 1)
        {
            return;
        }

        GameObject target = GetItemTileObject(focusedItemInstanceId) ?? GetSelectedItemObject();
        if (target == null && itemTiles.Count > 0)
        {
            target = itemTiles[0];
        }

        if (target == null && gridCellButtons.Count > 0)
        {
            target = gridCellButtons[0].gameObject;
        }

        if (target != null)
        {
            EventSystem.current.SetSelectedGameObject(target);
        }
    }

    private GameObject GetItemTileObject(string instanceId)
    {
        if (string.IsNullOrWhiteSpace(instanceId))
        {
            return null;
        }

        foreach (KeyValuePair<GameObject, string> tile in itemTileInstanceIds)
        {
            if (tile.Value == instanceId)
            {
                return tile.Key;
            }
        }

        return null;
    }

    private void FocusInventoryItem(ItemInstance item)
    {
        if (item == null || isMoveMode)
        {
            return;
        }

        focusedItemInstanceId = item.InstanceId;
        RefreshDetailPanel();
    }

    private void BuildMenu()
    {
        GameObject rootObject = new GameObject("Inventory Menu", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        rootObject.transform.SetParent(transform, false);
        menuRoot = rootObject;
        RectTransform rootRect = rootObject.GetComponent<RectTransform>();
        SetStretch(rootRect, Vector2.zero, Vector2.one, Vector2.zero);
        Image backdrop = rootObject.GetComponent<Image>();
        Paint(backdrop, theme.backgroundDesk);
        backdrop.raycastTarget = true;
        window = CreateRect("Window", rootRect, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(1600, 960));
        RectTransform tabBar = CreatePanel("Tab Bar", window, Color.clear, new Vector2(0, .91f), Vector2.one);
        Paint(tabBar.GetComponent<Image>(), theme.controlsBar);
        previousHint = Shortcut(tabBar, .015f);
        nextHint = Shortcut(tabBar, .93f);
        Sprite[] icons = { theme.iconsMap, theme.iconsItems, theme.iconsKeyItems, theme.iconsFiles, theme.iconsOptions };
        string[] tabNames = { "Map", InventoryTabName, "Key Items", "Files", "Options" };
        for (int index = 0; index < tabNames.Length; index++)
        {
            int capturedIndex = index;
            float tabMin = 0.1f + (float)index / tabNames.Length * 0.8f;
            float tabMax = 0.1f + (float)(index + 1) / tabNames.Length * 0.8f;
            Button button = CreateButton(
                tabNames[index],
                tabBar,
                new Vector2(tabMin, 0.08f),
                new Vector2(tabMax, 0.92f),
                22,
                () => OnTabSelected(capturedIndex));
            tabButtons.Add(button);
            var label = button.GetComponentInChildren<Text>();
            label.text = tabNames[index].ToUpperInvariant();
            SetStretch(label.rectTransform, new Vector2(.23f, .08f), new Vector2(.96f, .92f), Vector2.zero);
            Art("Symbol", button.transform, icons[index], .065f, .24f, .225f, .76f).preserveAspect = true;
        }

        RectTransform contentHost = CreatePanel("Tab Content", window, Color.clear, new Vector2(0.025f, 0.075f), new Vector2(0.975f, 0.90f));
        contentHost.GetComponent<Image>().raycastTarget = false;
        BuildPlaceholderTab(contentHost, "Map Content", "MAP", "No map available.");
        BuildInventoryTab(contentHost);
        BuildKeyItemsTab(contentHost);
        BuildPlaceholderTab(contentHost, "Files Content", "FILES", "No files collected.");
        BuildOptionsTab(contentHost);

        RectTransform footer = CreatePanel("Footer", window, Color.clear, new Vector2(0.025f, 0.005f), new Vector2(0.975f, 0.07f));
        Paint(footer.GetComponent<Image>(), theme.controlsBar);
        inventoryStatusText = CreateLabel("Status", footer, "", 16, TextAnchor.MiddleLeft,
            new Vector2(.022f, .09f), new Vector2(.29f, .91f));
        legend = CreateRect("Controls", footer, new Vector2(.30f, .08f), new Vector2(.985f, .92f), Vector2.zero, Vector2.zero);
        CreateItemActionPopup(window);
    }

    private void CreateItemActionPopup(RectTransform rootRect)
    {
        actionPopupRect = CreatePanel("Item Action Popup", rootRect, PanelColor, new Vector2(0f, 1f), new Vector2(0f, 1f));
        actionPopupRect.pivot = new Vector2(0f, 1f);
        actionPopupRect.sizeDelta = new Vector2(ActionPopupWidth, 180f);
        actionPopupRoot = actionPopupRect.gameObject;
        Image popupImage = actionPopupRoot.GetComponent<Image>();
        Paint(popupImage, theme.controlsActions);
        popupImage.raycastTarget = true;
        actionPopupHeadingText = CreateLabel("Popup Heading", actionPopupRect, "ITEM ACTIONS", 14, TextAnchor.MiddleLeft, new Vector2(.06f, 1), new Vector2(.94f, 1));
        actionPopupHeadingText.rectTransform.sizeDelta = new Vector2(0, 26);
        actionPopupHeadingText.rectTransform.anchoredPosition = new Vector2(0, -24);
        actionPopupListTransform = CreateRect("Popup Actions", actionPopupRect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -ActionPopupHeaderHeight), new Vector2(ActionPopupWidth - 16f, 120f));
        actionPopupListTransform.pivot = new Vector2(0, 1);
        actionPopupRoot.SetActive(false);
    }

    private void OpenItemActionPopup()
    {
        if (GetSelectedCarryItem() == null && GetSelectedStashItem() == null && GetSelectedKeyItem() == null)
        {
            SetStatus("Select an item before opening its actions.");
            return;
        }

        isActionPopupOpen = true;
        actionPopupRoot.SetActive(true);
        RefreshActionPopup();
        PositionItemActionPopup();
        if (EventSystem.current != null)
        {
            for (int index = 0; index < popupActionButtons.Count; index++)
            {
                if (popupActionButtons[index] != null && popupActionButtons[index].interactable)
                {
                    EventSystem.current.SetSelectedGameObject(popupActionButtons[index].gameObject);
                    break;
                }
            }
        }

        RefreshControlsLegend();
    }

    private void CloseItemActionPopup()
    {
        if (!isActionPopupOpen)
        {
            return;
        }

        isActionPopupOpen = false;
        if (actionPopupRoot != null)
        {
            actionPopupRoot.SetActive(false);
        }

        GameObject focusTarget = GetSelectedItemObject();
        if (EventSystem.current != null && focusTarget != null && focusTarget.activeInHierarchy)
        {
            EventSystem.current.SetSelectedGameObject(focusTarget);
        }

        RefreshControlsLegend();
    }

    private void PositionItemActionPopup()
    {
        if (actionPopupRect == null || menuRoot == null)
        {
            return;
        }

        GameObject selectedObject = GetSelectedItemObject();
        RectTransform itemRect = selectedObject != null ? selectedObject.GetComponent<RectTransform>() : null;
        if (!itemRect) return;

        var bounds = activeTabIndex == 2 ? keyItemDetailText.transform.parent as RectTransform : selectedItemPanel;
        float limit = window.InverseTransformPoint(bounds.TransformPoint(bounds.rect.min)).x - window.rect.xMin - 8;
        Vector2 top = (Vector2)window.InverseTransformPoint(itemRect.TransformPoint(itemRect.rect.max)) - new Vector2(window.rect.xMin, window.rect.yMax);
        float width = actionPopupRect.rect.width;
        float right = top.x + 8;
        float left = top.x - itemRect.rect.width - width - 8;
        float x = right + width <= limit ? right : left;
        actionPopupRect.anchoredPosition = new Vector2(Mathf.Clamp(x, 12, limit - width),
            Mathf.Clamp(top.y, actionPopupRect.rect.height - window.rect.height + 80, -94));
    }

    private GameObject GetSelectedItemObject()
    {
        string instanceId = !string.IsNullOrWhiteSpace(selectedStashItemInstanceId)
            ? selectedStashItemInstanceId
            : !string.IsNullOrWhiteSpace(selectedKeyItemInstanceId)
                ? selectedKeyItemInstanceId
                : selectedItemInstanceId;
        if (string.IsNullOrWhiteSpace(instanceId))
        {
            return null;
        }

        foreach (KeyValuePair<GameObject, string> tile in itemTileInstanceIds)
        {
            if (tile.Value == instanceId)
            {
                return tile.Key;
            }
        }

        if (activePlayerInventory != null)
        {
            IReadOnlyList<ItemInstance> stashItems = activePlayerInventory.StashItems;
            for (int index = 0; index < stashRows.Count && index < stashItems.Count; index++)
            {
                if (stashItems[index].InstanceId == instanceId)
                {
                    return stashRows[index];
                }
            }

            IReadOnlyList<ItemInstance> keyItems = activePlayerInventory.KeyItems;
            for (int index = 0; index < keyItemRows.Count && index < keyItems.Count; index++)
            {
                if (keyItems[index].InstanceId == instanceId)
                {
                    return keyItemRows[index];
                }
            }
        }

        return null;
    }

    private void RefreshActionPopup()
    {
        if (!isActionPopupOpen || actionPopupListTransform == null)
        {
            return;
        }

        for (int index = 0; index < popupActionButtons.Count; index++)
        {
            if (popupActionButtons[index] != null)
            {
                Destroy(popupActionButtons[index].gameObject);
            }
        }

        popupActionButtons.Clear();
        ItemInstance selectedItem = GetSelectedStashItem();
        bool selectedFromStash = selectedItem != null;
        bool selectedFromKeyItems = false;
        if (selectedItem == null)
        {
            selectedItem = GetSelectedKeyItem();
            selectedFromKeyItems = selectedItem != null;
        }

        if (selectedItem == null)
        {
            selectedItem = GetSelectedCarryItem();
        }

        if (selectedItem == null)
        {
            CloseItemActionPopup();
            return;
        }

        actionPopupHeadingText.text = selectedItem.Definition.DisplayName;
        List<MenuActionEntry> actions = selectedFromKeyItems
            ? new List<MenuActionEntry>
            {
                new MenuActionEntry("Back / Cancel", CloseItemActionPopup)
            }
            : BuildAvailableItemActions(selectedItem, selectedFromStash);
        actionPopupRect.sizeDelta = new Vector2(ActionPopupWidth, ActionPopupHeaderHeight + actions.Count * ActionPopupRowHeight + 8f);
        actionPopupListTransform.sizeDelta = new Vector2(ActionPopupWidth - 16f, actions.Count * ActionPopupRowHeight);
        for (int index = 0; index < actions.Count; index++)
        {
            MenuActionEntry action = actions[index];
            Button actionButton = CreateButton(action.Label, actionPopupListTransform,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                14, () =>
                {
                    if (!action.IsAvailable)
                    {
                        return;
                    }

                    CloseItemActionPopup();
                    action.Execute?.Invoke();
                });
            RectTransform actionButtonRect = actionButton.GetComponent<RectTransform>();
            actionButtonRect.anchorMin = new Vector2(0f, 1f);
            actionButtonRect.anchorMax = new Vector2(0f, 1f);
            actionButtonRect.pivot = new Vector2(0f, 1f);
            actionButtonRect.sizeDelta = new Vector2(ActionPopupWidth - 16f, ActionPopupRowHeight - 2f);
            actionButtonRect.anchoredPosition = new Vector2(0f, -index * ActionPopupRowHeight);
            actionButton.interactable = action.IsAvailable;
            popupActionButtons.Add(actionButton);
        }

        ConfigureVerticalButtons(popupActionButtons);
        PositionItemActionPopup();
        if (EventSystem.current != null)
        {
            GameObject currentSelection = EventSystem.current.currentSelectedGameObject;
            if (currentSelection == null || !currentSelection.transform.IsChildOf(actionPopupRoot.transform))
            {
                for (int index = 0; index < popupActionButtons.Count; index++)
                {
                    if (popupActionButtons[index] != null && popupActionButtons[index].interactable)
                    {
                        EventSystem.current.SetSelectedGameObject(popupActionButtons[index].gameObject);
                        break;
                    }
                }
            }
        }
    }

    private List<MenuActionEntry> BuildAvailableItemActions(ItemInstance item, bool selectedFromStash)
    {
        List<MenuActionEntry> actions = new List<MenuActionEntry>();
        ItemDefinition definition = item.Definition;
        if (selectedFromStash)
        {
            if (definition.CanBeStored)
            {
                actions.Add(new MenuActionEntry("Withdraw", WithdrawSelectedStashItem));
            }

            actions.Add(new MenuActionEntry("Back / Cancel", CloseItemActionPopup));
            return actions;
        }

        if (definition is WeaponDefinition)
        {
            WeaponHoldController weaponController = activePlayerInventory != null
                ? activePlayerInventory.GetComponentInChildren<WeaponHoldController>(true)
                : null;
            bool canEquip = weaponController != null;
            string equipLabel = item.IsEquipped ? "Unequip" : "Equip";
            actions.Add(new MenuActionEntry(canEquip ? equipLabel : $"{equipLabel} — unavailable", UseOrToggleSelectedAction, canEquip));

            ItemInstance primaryWeapon = activePlayerInventory.GetWeaponInEquipmentSlot(PlayerItemInventory.PrimaryWeaponSlotIndex);
            ItemInstance secondaryWeapon = activePlayerInventory.GetWeaponInEquipmentSlot(PlayerItemInventory.SecondaryWeaponSlotIndex);
            if (primaryWeapon == null || primaryWeapon.InstanceId != item.InstanceId)
            {
                actions.Add(new MenuActionEntry("Assign Primary", () => AssignSelectedWeapon(PlayerItemInventory.PrimaryWeaponSlotIndex)));
            }

            if (secondaryWeapon == null || secondaryWeapon.InstanceId != item.InstanceId)
            {
                actions.Add(new MenuActionEntry("Assign Secondary", () => AssignSelectedWeapon(PlayerItemInventory.SecondaryWeaponSlotIndex)));
            }
        }
        else if (definition is MeleeWeaponDefinition)
        {
            actions.Add(new MenuActionEntry(item.IsEquipped ? "Unequip from Q" : "Equip on Q", ToggleSelectedEquipment));
        }
        else if (definition is ThrowableWeaponDefinition || definition is DeployableDefinition)
        {
            actions.Add(new MenuActionEntry(item.IsEquipped ? "Unequip" : "Equip", ToggleSelectedEquipment));
        }
        else if (definition.Category == ItemCategory.Weapon)
        {
            actions.Add(new MenuActionEntry("Equip — unavailable", UseOrToggleSelectedAction, false));
        }
        else if (definition.Category == ItemCategory.Equipment)
        {
            actions.Add(new MenuActionEntry(item.IsEquipped ? "Unequip" : "Equip", ToggleSelectedEquipment));
        }
        else if (definition is HealingItemDefinition)
        {
            actions.Add(new MenuActionEntry("Use", UseOrToggleSelectedAction));
        }
        else if (definition.Category == ItemCategory.Consumable)
        {
            actions.Add(new MenuActionEntry("Use — unavailable", UseOrToggleSelectedAction, false));
        }
        else if (definition is WeaponAttachmentDefinition)
        {
            actions.Add(new MenuActionEntry("Workbench — unavailable", () => SetStatus("Attachment changes are available only through an authored Workbench handler."), false));
        }

        if (ItemInventory.TryGetNextCaseDimensions(activeInventory.GridWidth, activeInventory.GridHeight, out _, out _) &&
            definition is InventoryCapacityUpgradeDefinition)
        {
            actions.Add(new MenuActionEntry("Apply Upgrade", ApplySelectedCapacityUpgrade));
        }



        if (definition.Category != ItemCategory.Weapon && definition.CanBeDiscarded && !item.IsEquipped)
        {
            actions.Add(new MenuActionEntry("Discard", DiscardSelectedCarryItem));
        }

        if (isStashMode && definition.CanBeStored && !item.IsEquipped)
        {
            actions.Add(new MenuActionEntry("Store", StoreSelectedCarryItem));
        }

        actions.Add(new MenuActionEntry("Back / Cancel", CloseItemActionPopup));
        return actions;
    }

    private void RefreshControlsLegend()
    {
        Gamepad pad = usingGamepadControls ? Gamepad.current : null;
        var state = (activeTabIndex, isMoveMode, isActionPopupOpen, pad);
        if (!legend || state == lastLegend) return;
        lastLegend = state;
        bool usingController = pad != null;
        string controllerName = usingController
            ? $"{Gamepad.current.name} {Gamepad.current.displayName}".ToLowerInvariant()
            : string.Empty;
        bool isPlayStationController = usingController &&
            (controllerName.Contains("playstation") || controllerName.Contains("dualsense") ||
             controllerName.Contains("dualshock") || controllerName.Contains("sony"));

        previousHint.text = usingController ? (isPlayStationController ? "L1" : "LB") : "";
        nextHint.text = usingController ? (isPlayStationController ? "R1" : "RB") : "";
        previousHint.transform.parent.gameObject.SetActive(usingController);
        nextHint.transform.parent.gameObject.SetActive(usingController);
        var hints = new List<(string key, string action)>();
        string back = !usingController ? "Esc" : isPlayStationController ? "O" : "B";
        string confirm = !usingController ? "Space" : isPlayStationController ? "X" : "A";
        if (activeTabIndex == 4)
        {
            hints.Add((usingController ? "D-pad" : "Up/Down", "Setting"));
            hints.Add((usingController ? "L/R" : "Left/Right", "Adjust"));
            hints.Add((back, "Items"));
        }
        else
        {
            if (activeTabIndex == 1 || activeTabIndex == 2)
            {
                hints.Add((usingController ? "D-pad" : isActionPopupOpen || activeTabIndex == 2 ? "Up/Down" : "WASD", "Navigate"));
                hints.Add((confirm, isMoveMode ? "Place" : "Select"));
                if (activeTabIndex == 1 && !isMoveMode)
                    hints.Add((!usingController ? "M" : isPlayStationController ? "Square" : "X", "Move"));
                if (activeTabIndex == 1 && !isActionPopupOpen)
                {
                    hints.Add((!usingController ? "Q/E" : isPlayStationController ? "L2/R2" : "LT/RT", "Rotate"));
                    if (usingController && !isMoveMode) hints.Add(("R3", "Sort"));
                }
            }
            hints.Add((back, isMoveMode ? "Cancel" : isActionPopupOpen ? "Back" : "Close"));
        }
        if (!usingController && !isActionPopupOpen) hints.Add(("Mouse", "Tabs"));
        ShowHints(hints, usingController);
    }

    private void BuildInventoryTab(RectTransform contentHost)
    {
        GameObject panel = CreatePanel("Inventory Content", contentHost, Color.clear, Vector2.zero, Vector2.one).gameObject;
        panel.GetComponent<Image>().raycastTarget = false;
        tabPanels.Add(panel);

        carryGridPanel = CreatePanel("Carry Grid Panel", panel.transform, PanelColor, new Vector2(0.01f, 0.015f), new Vector2(0.54f, 0.985f));

        carryGridPanel.GetComponent<Image>().color = Color.clear;
        caseTop = Art("Case Top", carryGridPanel, theme.caseTop, 0, 0, 1, 1).rectTransform;
        caseBody = Art("Case Rows", carryGridPanel, theme.caseRow, 0, 0, 1, 1);
        caseBody.type = Image.Type.Tiled;
        caseBottom = Art("Case Bottom", carryGridPanel, theme.caseBottom, 0, 0, 1, 1).rectTransform;
        RectTransform scrollRoot = CreatePanel("Grid Scroll", carryGridPanel, new Color(0.035f, 0.04f, 0.05f, 1f), new Vector2(0.035f, 0.02f), new Vector2(0.965f, 0.98f));
        gridScrollRootTransform = scrollRoot;
        RectTransform viewport = CreateRect("Viewport", scrollRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image viewportImage = viewport.gameObject.AddComponent<Image>();
        viewportImage.color = Color.white;
        viewportImage.raycastTarget = true;
        Mask viewportMask = viewport.gameObject.AddComponent<Mask>();
        viewportMask.showMaskGraphic = false;


        gridContentTransform = CreateRect("Content", viewport, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
        gridContentTransform.pivot = new Vector2(0f, 1f);
        gridScrollRect = scrollRoot.gameObject.AddComponent<ScrollRect>();
        gridScrollRect.viewport = viewport;
        gridScrollRect.content = gridContentTransform;
        gridScrollRect.horizontal = true;
        gridScrollRect.vertical = true;
        gridScrollRect.movementType = ScrollRect.MovementType.Clamped;
        gridScrollRect.scrollSensitivity = 35f;

        stashPanel = CreatePanel("Safe Room Stash Panel", panel.transform, PanelColor, new Vector2(0.44f, 0.015f), new Vector2(0.62f, 0.985f));
        stashPanel.gameObject.SetActive(false);
        CreateLabel("Stash Heading", stashPanel, "STASH", 22, TextAnchor.MiddleLeft, new Vector2(0.06f, 0.91f), new Vector2(0.94f, 0.99f));
        CreateLabel("Stash Hint", stashPanel, "Select a stored item to withdraw.", 14, TextAnchor.UpperLeft, new Vector2(0.06f, 0.82f), new Vector2(0.94f, 0.91f));
        RectTransform stashViewport = CreateRect("Stash Viewport", stashPanel, new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.8f), Vector2.zero, Vector2.zero);
        Image stashViewportImage = stashViewport.gameObject.AddComponent<Image>();
        stashViewportImage.color = Color.white;
        stashViewportImage.raycastTarget = true;
        Mask stashMask = stashViewport.gameObject.AddComponent<Mask>();
        stashMask.showMaskGraphic = false;
        stashContentTransform = CreateRect("Stash Items", stashViewport, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        stashContentTransform.pivot = new Vector2(0.5f, 1f);
        stashScrollRect = stashPanel.gameObject.AddComponent<ScrollRect>();
        stashScrollRect.viewport = stashViewport;
        stashScrollRect.content = stashContentTransform;
        stashScrollRect.horizontal = false;
        stashScrollRect.vertical = true;
        stashScrollRect.movementType = ScrollRect.MovementType.Clamped;
        stashScrollRect.scrollSensitivity = 35f;

        selectedItemPanel = CreatePanel("Selected Item Panel", panel.transform, PanelColor, new Vector2(0.54f, 0.0f), new Vector2(0.99f, 0.89f));
        BuildJournal(panel.transform);
        comparisonPanel = CreatePanel("Weapon Comparison", selectedItemPanel, new Color(.09f, .17f, .18f), new Vector2(.145f, .106f), new Vector2(.88f, .26f));
        CreateLabel("Comparison Heading", comparisonPanel, "SELECTED vs ACTIVE WEAPON", 14, TextAnchor.MiddleLeft, new Vector2(.04f, .78f), new Vector2(.96f, .98f));
        RectTransform comparisonViewport = CreateRect("Comparison Viewport", comparisonPanel, new Vector2(0.025f, 0.04f), new Vector2(0.975f, 0.76f), Vector2.zero, Vector2.zero);
        Image comparisonViewportImage = comparisonViewport.gameObject.AddComponent<Image>();
        comparisonViewportImage.color = Color.white;
        comparisonViewportImage.raycastTarget = true;
        Mask comparisonMask = comparisonViewport.gameObject.AddComponent<Mask>();
        comparisonMask.showMaskGraphic = false;
        comparisonContentTransform = CreateRect("Comparison Content", comparisonViewport, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        comparisonContentTransform.pivot = new Vector2(0.5f, 1f);
        RectTransform comparisonTextRect = CreateRect("Comparison Text", comparisonContentTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        comparisonText = comparisonTextRect.gameObject.AddComponent<Text>();
        comparisonText.font = theme.regular;
        comparisonText.fontSize = 13;
        comparisonText.color = TextColor;
        comparisonText.alignment = TMPro.TextAlignmentOptions.TopLeft;
        comparisonText.raycastTarget = false;
        comparisonScrollRect = comparisonPanel.gameObject.AddComponent<ScrollRect>();
        comparisonScrollRect.viewport = comparisonViewport;
        comparisonScrollRect.content = comparisonContentTransform;
        comparisonScrollRect.horizontal = false;
        comparisonScrollRect.vertical = true;
        comparisonScrollRect.movementType = ScrollRect.MovementType.Clamped;
        comparisonScrollRect.scrollSensitivity = 24f;
        comparisonPanel.gameObject.SetActive(false);

        // Item actions are presented in the contextual popup.
    }

    private void BuildKeyItemsTab(RectTransform contentHost)
    {
        RectTransform panel = CreatePanel("Key Items Content", contentHost, PanelColor, Vector2.zero, Vector2.one);
        tabPanels.Add(panel.gameObject);
        keyItemsHeadingText = CreateLabel("Key Items Heading", panel, "KEY ITEMS", 25, TextAnchor.MiddleLeft, new Vector2(0.035f, 0.89f), new Vector2(0.965f, 0.98f));
        CreateLabel("Key Items Hint", panel, "Protected key and quest items are stored separately from the carry grid.", 17, TextAnchor.MiddleLeft, new Vector2(0.035f, 0.82f), new Vector2(0.965f, 0.89f));
        CreatePanel("Key Item List", panel, new Color(0.035f, 0.04f, 0.05f, 1f), new Vector2(0.035f, 0.06f), new Vector2(0.48f, 0.8f));
        RectTransform detail = CreatePanel("Key Item Details", panel, new Color(0.055f, 0.065f, 0.08f, 1f), new Vector2(0.52f, 0.06f), new Vector2(0.965f, 0.8f));
        keyItemDetailText = CreateLabel("Key Item Detail", detail, "Select a key item to inspect it. These items cannot be sold or discarded.", 20, TextAnchor.UpperLeft, new Vector2(0.06f, 0.09f), new Vector2(0.94f, 0.94f));
    }

    private void BuildPlaceholderTab(RectTransform contentHost, string objectName, string title, string message)
    {
        RectTransform panel = CreatePanel(objectName, contentHost, PanelColor, Vector2.zero, Vector2.one);
        tabPanels.Add(panel.gameObject);
        CreateLabel("Placeholder Title", panel, title, 32, TextAnchor.MiddleCenter, new Vector2(0.08f, 0.57f), new Vector2(0.92f, 0.75f));
        Art("Tab Illustration", panel, title == "MAP" ? theme.iconsMap : theme.iconsFiles, .45f, .68f, .55f, .85f).preserveAspect = true;
        CreateLabel("Placeholder Message", panel, message, 20, TextAnchor.MiddleCenter, new Vector2(0.12f, 0.36f), new Vector2(0.88f, 0.58f));
    }

    private void BuildOptionsTab(RectTransform contentHost)
    {
        RectTransform panel = CreatePanel("Options Content", contentHost, PanelColor, Vector2.zero, Vector2.one);
        tabPanels.Add(panel.gameObject);
        CreateLabel("Options Heading", panel, "OPTIONS", 30, TextAnchor.MiddleLeft,
            new Vector2(0.06f, 0.86f), new Vector2(0.94f, 0.98f));
        CreateLabel("Options Hint", panel, "AUDIO SETTINGS", 16, TextAnchor.MiddleLeft,
            new Vector2(0.06f, 0.79f), new Vector2(0.94f, 0.86f));

        masterVolumeSlider = CreateVolumeSlider(panel, "Master Volume", 0.62f, 0.77f, out masterVolumeValueText);
        musicVolumeSlider = CreateVolumeSlider(panel, "Music Volume", 0.40f, 0.55f, out musicVolumeValueText);
        sfxVolumeSlider = CreateVolumeSlider(panel, "SFX Volume", 0.18f, 0.33f, out sfxVolumeValueText);
        masterVolumeSlider.onValueChanged.AddListener(value => AudioManager.Instance?.SetMasterVolume(value));
        musicVolumeSlider.onValueChanged.AddListener(value => AudioManager.Instance?.SetMusicVolume(value));
        sfxVolumeSlider.onValueChanged.AddListener(value => AudioManager.Instance?.SetSFXVolume(value));
        ConfigureOptionsSliderNavigation();
        SyncAudioSettingsToSliders();
    }

    private Slider CreateVolumeSlider(RectTransform panel, string rowName, float minimumY, float maximumY, out Text valueText)
    {
        RectTransform row = CreatePanel(rowName, panel, new Color(0.035f, 0.04f, 0.05f, 1f),
            new Vector2(0.06f, minimumY), new Vector2(0.94f, maximumY));
        Outline rowOutline = row.gameObject.AddComponent<Outline>();
        Paint(row.GetComponent<Image>(), theme.controlsNormal);
        rowOutline.effectColor = SelectedColor;
        rowOutline.effectDistance = new Vector2(3f, -3f);
        rowOutline.useGraphicAlpha = false;
        rowOutline.enabled = false;

        string displayName = rowName.Replace(" Volume", string.Empty).ToUpperInvariant();
        CreateLabel("Setting Name", row, displayName, 19, TextAnchor.MiddleLeft,
            new Vector2(0.035f, 0.12f), new Vector2(0.27f, 0.88f));
        valueText = CreateLabel("Setting Value", row, "100%", 16, TextAnchor.MiddleRight,
            new Vector2(0.89f, 0.12f), new Vector2(0.97f, 0.88f));

        RectTransform sliderRect = CreateRect("Volume Slider", row, new Vector2(0.31f, 0.32f),
            new Vector2(0.87f, 0.68f), Vector2.zero, Vector2.zero);
        Image trackImage = sliderRect.gameObject.AddComponent<Image>();
        trackImage.color = new Color(0.12f, 0.14f, 0.17f, 1f);
        trackImage.raycastTarget = true;

        RectTransform fillRect = CreateRect("Fill", sliderRect, new Vector2(0f, 0.1f),
            new Vector2(1f, 0.9f), Vector2.zero, Vector2.zero);
        Image fillImage = fillRect.gameObject.AddComponent<Image>();
        fillImage.color = SelectedColor;
        fillImage.raycastTarget = false;

        RectTransform handleRect = CreateRect("Handle", sliderRect, new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), Vector2.zero, new Vector2(18f, 26f));
        Image handleImage = handleRect.gameObject.AddComponent<Image>();
        handleImage.color = TextColor;
        handleImage.raycastTarget = true;

        Slider slider = sliderRect.gameObject.AddComponent<Slider>();
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        slider.fillRect = fillRect;
        slider.handleRect = handleRect;
        slider.targetGraphic = handleImage;
        slider.value = 1f;
        Text sliderValueLabel = valueText;
        slider.onValueChanged.AddListener(value => sliderValueLabel.text = $"{Mathf.RoundToInt(value * 100f)}%");

        EventTrigger focusEvents = sliderRect.gameObject.AddComponent<EventTrigger>();
        AddPointerEvent(focusEvents, EventTriggerType.Select, () => rowOutline.enabled = true);
        AddPointerEvent(focusEvents, EventTriggerType.Deselect, () => rowOutline.enabled = false);
        AddPointerEvent(focusEvents, EventTriggerType.Cancel, () => OnCancel(null));
        return slider;
    }

    private void ConfigureOptionsSliderNavigation()
    {
        Slider[] sliders = { masterVolumeSlider, musicVolumeSlider, sfxVolumeSlider };
        for (int index = 0; index < sliders.Length; index++)
        {
            Selectable previous = index > 0 ? sliders[index - 1] : null;
            Selectable next = index + 1 < sliders.Length ? sliders[index + 1] : null;
            sliders[index].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                wrapAround = false,
                selectOnUp = previous,
                selectOnDown = next,
                selectOnLeft = null,
                selectOnRight = null
            };
        }
    }

    private void SyncAudioSettingsToSliders()
    {
        float master = AudioManager.Instance != null ? AudioManager.Instance.MasterVolume : 1f;
        float music = AudioManager.Instance != null ? AudioManager.Instance.MusicVolume : 1f;
        float sfx = AudioManager.Instance != null ? AudioManager.Instance.SFXVolume : 1f;
        masterVolumeSlider.SetValueWithoutNotify(master);
        musicVolumeSlider.SetValueWithoutNotify(music);
        sfxVolumeSlider.SetValueWithoutNotify(sfx);
        UpdateVolumeLabel(masterVolumeValueText, master);
        UpdateVolumeLabel(musicVolumeValueText, music);
        UpdateVolumeLabel(sfxVolumeValueText, sfx);
    }

    private static void UpdateVolumeLabel(Text label, float value)
    {
        if (label != null)
        {
            label.text = $"{Mathf.RoundToInt(value * 100f)}%";
        }
    }

    private void OnTabSelected(int index)
    {
        SelectTab(index);
    }

    private void SelectTab(int index)
    {
        if (index < 0 || index >= tabPanels.Count)
        {
            return;
        }

        if (index != activeTabIndex)
        {
            if (isActionPopupOpen)
            {
                CloseItemActionPopup();
            }

            if (isMoveMode)
            {
                CancelMoveMode();
            }

            if (index != 1 && isActionPopupOpen)
            {
                CloseItemActionPopup();
            }
        }

        activeTabIndex = index;
        inventoryStatusText.gameObject.SetActive(index == 1);
        RefreshControlsLegend();
        SetStashLayout();
        for (int tabIndex = 0; tabIndex < tabPanels.Count; tabIndex++)
        {
            tabPanels[tabIndex].SetActive(tabIndex == activeTabIndex);
        }

        for (int tabIndex = 0; tabIndex < tabButtons.Count; tabIndex++)
        {
            var tab = tabButtons[tabIndex];
            bool current = tabIndex == activeTabIndex;
            tab.transition = current ? Selectable.Transition.None : Selectable.Transition.SpriteSwap;
            tab.image.overrideSprite = null;
            Paint(tab.image, current ? theme.controlsSelected : theme.controlsNormal);
            tab.GetComponentInChildren<Text>().color = current ? Ink : TextColor;
            tab.transform.Find("Symbol").GetComponent<Image>().color = current ? Ink : TextColor;
        }

        if (activeTabIndex == 1)
        {
            RefreshInventoryView();
            FocusInitialGridItem();
        }
        else if (activeTabIndex == 2)
        {
            RefreshKeyItemsView();
            if (EventSystem.current != null && keyItemRows.Count > 0 &&
                keyItemRows[0] != null && keyItemRows[0].GetComponent<Selectable>() != null)
            {
                EventSystem.current.SetSelectedGameObject(keyItemRows[0]);
            }
        }
        else if (activeTabIndex == 4)
        {
            SyncAudioSettingsToSliders();
            if (EventSystem.current != null && masterVolumeSlider != null)
            {
                EventSystem.current.SetSelectedGameObject(masterVolumeSlider.gameObject);
            }
        }
    }

    private void RefreshInventoryView()
    {
        if (!isOpen || activeInventory == null)
        {
            return;
        }

        if (isMoveMode)
        {
            isMoveMode = false;
            RollbackPendingPickupExchange();
            RestoreMovingItemVisuals();
            movingItemInstanceId = null;
        }

        ItemInstance selectedItem = GetSelectedCarryItem();
        if (selectedItem == null)
        {
            selectedItemInstanceId = null;
        }

        if (!string.IsNullOrWhiteSpace(focusedItemInstanceId) && activeInventory.FindItem(focusedItemInstanceId) == null)
        {
            focusedItemInstanceId = null;
        }

        BuildGridCells();
        BuildGridItemTiles();
        RefreshStashView();
        if (isActionPopupOpen)
        {
            RefreshActionPopup();
            PositionItemActionPopup();
        }

        if (!isActionPopupOpen && activeTabIndex == 1 && EventSystem.current != null)
        {
            GameObject selectedObject = GetItemTileObject(focusedItemInstanceId) ?? GetSelectedItemObject();
            if (selectedObject == null && itemTiles.Count > 0)
            {
                selectedObject = itemTiles[0];
            }

            if (selectedObject == null && gridCellButtons.Count > 0)
            {
                selectedObject = gridCellButtons[0].gameObject;
            }

            if (selectedObject != null && selectedObject.activeInHierarchy)
            {
                EventSystem.current.SetSelectedGameObject(selectedObject);
            }
        }

        RefreshDetailPanel();
        UpdateSelectionPulse();
        SetStatus(string.IsNullOrWhiteSpace(statusMessage)
            ? isStashMode
                ? $"Carry: {activeInventory.Count} items   |   Stash: {activePlayerInventory.StashItems.Count} items"
                : $"{activeInventory.Count} items"
            : statusMessage);
    }

    private void BuildGridCells()
    {
        for (int index = 0; index < gridCellButtons.Count; index++)
        {
            if (gridCellButtons[index] != null)
            {
                Destroy(gridCellButtons[index].gameObject);
            }
        }

        gridCellButtons.Clear();
        gridCellImages.Clear();
        int gridWidth = activeInventory.GridWidth;
        int gridHeight = activeInventory.GridHeight;
        LayoutCase(gridWidth, gridHeight);
        gridContentTransform.sizeDelta = gridScrollRootTransform.sizeDelta;
        gridContentTransform.anchoredPosition = Vector2.zero;

        for (int y = 0; y < gridHeight; y++)
        {
            for (int x = 0; x < gridWidth; x++)
            {
                Vector2Int cell = new Vector2Int(x, y);
                GameObject cellObject = new GameObject($"Cell {x},{y}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(EventTrigger));
                cellObject.transform.SetParent(gridContentTransform, false);
                RectTransform cellRect = cellObject.GetComponent<RectTransform>();
                cellRect.anchorMin = new Vector2(0f, 1f);
                cellRect.anchorMax = new Vector2(0f, 1f);
                cellRect.pivot = new Vector2(0f, 1f);
                cellRect.sizeDelta = new Vector2(gridCellSize, gridCellSize);
                cellRect.anchoredPosition = new Vector2(GridPadding + x * (gridCellSize + GridCellSpacing), -GridPadding - y * (gridCellSize + GridCellSpacing));

                Image cellImage = cellObject.GetComponent<Image>();
                Paint(cellImage, theme.gridCell);
                cellImage.type = Image.Type.Sliced;
                cellImage.raycastTarget = true;
                Button cellButton = cellObject.GetComponent<Button>();
                cellButton.targetGraphic = cellImage;
                cellButton.navigation = new Navigation { mode = Navigation.Mode.None };
                cellButton.onClick.AddListener(() => HandleGridCellClicked(cell));
                AddPointerEvent(cellObject.GetComponent<EventTrigger>(), EventTriggerType.PointerEnter, () => PreviewPlacement(cell));
                AddPointerEvent(cellObject.GetComponent<EventTrigger>(), EventTriggerType.PointerExit, ResetCellPreview);
                AddPointerEvent(cellObject.GetComponent<EventTrigger>(), EventTriggerType.Cancel, () => OnCancel(null));
                gridCellButtons.Add(cellButton);
                gridCellImages.Add(cellImage);
            }
        }

        gridScrollRect.horizontalNormalizedPosition = 0f;
        gridScrollRect.verticalNormalizedPosition = 1f;
    }

    private void BuildGridItemTiles()
    {
        for (int index = 0; index < itemTiles.Count; index++)
        {
            if (itemTiles[index] != null)
            {
                Destroy(itemTiles[index]);
            }
        }

        itemTiles.Clear();
        itemTileInstanceIds.Clear();
        IReadOnlyList<ItemInstance> items = activeInventory.Items;
        for (int index = 0; index < items.Count; index++)
        {
            ItemInstance item = items[index];
            ItemDefinition definition = item.Definition;
            int footprintWidth = item.IsRotated ? definition.InventoryHeight : definition.InventoryWidth;
            int footprintHeight = item.IsRotated ? definition.InventoryWidth : definition.InventoryHeight;
            float tileWidth = footprintWidth * gridCellSize + Mathf.Max(0, footprintWidth - 1) * GridCellSpacing - 6f;
            float tileHeight = footprintHeight * gridCellSize + Mathf.Max(0, footprintHeight - 1) * GridCellSpacing - 6f;
            GameObject tile = new GameObject($"Item {definition.DisplayName}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(EventTrigger));
            tile.transform.SetParent(gridContentTransform, false);
            RectTransform tileRect = tile.GetComponent<RectTransform>();
            tileRect.anchorMin = new Vector2(0f, 1f);
            tileRect.anchorMax = new Vector2(0f, 1f);
            tileRect.pivot = new Vector2(0f, 1f);
            tileRect.sizeDelta = new Vector2(tileWidth, tileHeight);
            tileRect.anchoredPosition = new Vector2(
                GridPadding + item.GridPosition.x * (gridCellSize + GridCellSpacing) + 3f,
                -GridPadding - item.GridPosition.y * (gridCellSize + GridCellSpacing) - 3f);

            Image tileBackground = tile.GetComponent<Image>();
            tileBackground.color = ItemTileColor;
            tileBackground.raycastTarget = true;
            tileBackground.type = Image.Type.Sliced;
            Button tileButton = tile.GetComponent<Button>();
            tileButton.targetGraphic = tileBackground;
            tileButton.transition = Selectable.Transition.None;
            tileButton.navigation = new Navigation { mode = Navigation.Mode.None };
            tileButton.onClick.AddListener(() => SelectOrMergeItem(item));
            AddPointerEvent(tile.GetComponent<EventTrigger>(), EventTriggerType.PointerEnter, () => PreviewPlacement(item.GridPosition));
            AddPointerEvent(tile.GetComponent<EventTrigger>(), EventTriggerType.PointerExit, ResetCellPreview);
            AddPointerEvent(tile.GetComponent<EventTrigger>(), EventTriggerType.Select, () => FocusInventoryItem(item));
            AddPointerEvent(tile.GetComponent<EventTrigger>(), EventTriggerType.Cancel, () => OnCancel(null));
            itemTileInstanceIds.Add(tile, item.InstanceId);

            if (definition.InventoryIcon != null)
            {
                RectTransform iconRect = CreateRect("Icon", tile.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                Image icon = iconRect.gameObject.AddComponent<Image>();
                icon.sprite = definition.InventoryIcon;
                icon.color = Color.white;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                SetItemIconRotation(iconRect, tileRect, item.RotationQuarterTurns);
            }

            string quantityBadge = item.Quantity > 1 ? $"×{item.Quantity}" : string.Empty;
            Text quantityText = CreateLabel("Quantity Badge", tile.transform, quantityBadge, 20, TextAnchor.LowerRight, new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.48f));
            quantityText.font = theme.bold;


            if (item.IsEquipped)
            {
                Text equippedText = CreateLabel("Equipped Badge", tile.transform, "E", 15, TextAnchor.MiddleLeft, new Vector2(0.04f, 0.78f), new Vector2(0.22f, 0.98f));
                equippedText.font = theme.bold;
                equippedText.color = SelectedColor;
            }

            if (activePlayerInventory != null)
            {
                ItemInstance primaryItem = activePlayerInventory.GetWeaponInEquipmentSlot(PlayerItemInventory.PrimaryWeaponSlotIndex);
                ItemInstance secondaryItem = activePlayerInventory.GetWeaponInEquipmentSlot(PlayerItemInventory.SecondaryWeaponSlotIndex);
                string slotBadge = primaryItem != null && primaryItem.InstanceId == item.InstanceId
                    ? "PRI"
                    : secondaryItem != null && secondaryItem.InstanceId == item.InstanceId ? "SEC" : string.Empty;
                if (!string.IsNullOrEmpty(slotBadge))
                {
                    Text slotText = CreateLabel("Weapon Slot Badge", tile.transform, slotBadge, 11, TextAnchor.MiddleRight, new Vector2(0.62f, 0.78f), new Vector2(0.97f, 0.98f));
                    slotText.font = theme.bold;
                    slotText.color = new Color(0.7f, 0.83f, 1f, 1f);
                }
            }

            itemTiles.Add(tile);
        }
    }


    private void RefreshDetailPanel()
    {
        ItemInstance item = GetSelectedStashItem();
        bool selectedFromStash = item != null;
        if (item == null)
        {
            item = GetFocusedCarryItem() ?? GetSelectedCarryItem();
        }

        if (item == null)
        {
            journalIcon.enabled = false;
            stamp.enabled = false;
            selectedItemNameText.text = "Select an item";
            selectedItemCategoryText.text = string.Empty;
            selectedItemDescriptionText.text = isStashMode
                ? "Select a carry or stash item to inspect it. Store and withdraw actions move ownership without creating duplicates."
                : "Choose an item to view its description and relevant stats.";
            selectedItemStatsText.text = string.Empty;
            comparisonPanel.gameObject.SetActive(false);
            if (isActionPopupOpen)
            {
                CloseItemActionPopup();
            }

            RefreshControlsLegend();
            return;
        }

        ItemDefinition definition = item.Definition;
        journalIcon.sprite = definition.InventoryIcon;
        journalIcon.enabled = journalIcon.sprite != null;
        stamp.enabled = true;
        selectedItemNameText.text = definition.DisplayName + (selectedFromStash ? "  [STASH]" : string.Empty);
        bool medical = definition is HealingItemDefinition;
        selectedItemCategoryText.text = medical ? "MEDICAL" : definition.Category.ToString().ToUpperInvariant();
        selectedItemCategoryText.color = medical ? new Color32(24, 96, 65, 255) : new Color32(143, 33, 28, 255);
        string description = string.IsNullOrWhiteSpace(definition.Description)
            ? "No additional item description."
            : definition.Description;
        if (isStashMode && !definition.CanBeStored)
        {
            description += "\n\nThis item is protected from stash transfers and cannot be stored or withdrawn.";
        }
        else if (isStashMode && !selectedFromStash && item.IsEquipped)
        {
            description += "\n\nUnequip this item before storing it.";
        }

        if (!definition.CanBeDiscarded)
        {
            description += "\n\nProtected item — it cannot be discarded.";
        }

        if (definition is HealingItemDefinition)
        {
            description += "\n\nSelect Use to apply this item.";
        }
        else if (definition is WeaponAttachmentDefinition)
        {
            description += "\n\nInstall or remove this attachment at a Workbench.";
        }
        else if (definition.Category == ItemCategory.CraftingMaterial || definition.Category == ItemCategory.CraftingTool)
        {
            description += "\n\nUse at a workbench with a matching recipe.";
        }
        else if (definition.Category == ItemCategory.UtilityTool ||
                 definition.Category == ItemCategory.Valuable || definition.Category == ItemCategory.Consumable)
        {
            description += "\n\nThis item action is not available in this build.";
        }
        else if (definition is MeleeWeaponDefinition)
        {
            description += "\n\nEquip on Q to strike with this weapon using Q or the right shoulder button. Unarmed fire uses your fists.";
        }
        else if (definition is ThrowableWeaponDefinition)
        {
            description += "\n\nFire to throw forward. Hold Focus Aim to preview the arc and aim your throw.";
        }
        else if (definition.Category == ItemCategory.Weapon && !(definition is WeaponDefinition))
        {
            description += "\n\nThis weapon type is not available in this build.";
        }

        selectedItemDescriptionText.text = description;
        selectedItemStatsText.text = BuildItemStats(item);
        RefreshWeaponComparison(item, selectedFromStash);
        if (isActionPopupOpen)
        {
            RefreshActionPopup();
        }

        RefreshControlsLegend();
    }

    private void RefreshStashView()
    {
        if (stashPanel == null || !isStashMode || activePlayerInventory == null)
        {
            return;
        }

        for (int index = 0; index < stashRows.Count; index++)
        {
            if (stashRows[index] != null)
            {
                Destroy(stashRows[index]);
            }
        }

        stashRows.Clear();
        IReadOnlyList<ItemInstance> items = activePlayerInventory.StashItems;
        Text heading = stashPanel.Find("Stash Heading")?.GetComponent<Text>();
        if (heading != null)
        {
            heading.text = $"STASH   {items.Count}";
        }

        float rowHeight = 48f;
        stashContentTransform.sizeDelta = new Vector2(0f, Mathf.Max(1f, items.Count * rowHeight));
        if (items.Count == 0)
        {
            Text emptyText = CreateLabel("Empty Stash", stashContentTransform, "Stash is empty.", 16, TextAnchor.MiddleCenter, new Vector2(0.05f, 0f), new Vector2(0.95f, 1f));
            stashRows.Add(emptyText.gameObject);
            return;
        }

        for (int index = 0; index < items.Count; index++)
        {
            ItemInstance item = items[index];
            float top = 1f - index * rowHeight / Mathf.Max(rowHeight, items.Count * rowHeight);
            float bottom = 1f - (index + 1) * rowHeight / Mathf.Max(rowHeight, items.Count * rowHeight);
            GameObject row = CreateButtonObject(
                $"Stash Item {index + 1}",
                stashContentTransform,
                new Vector2(0.02f, bottom),
                new Vector2(0.98f, top),
                15,
                $"{item.Definition.DisplayName}  ×{item.Quantity}",
                () => SelectStashItem(item));
            stashRows.Add(row);
        }

        ConfigureVerticalRows(stashRows);

        if (GetSelectedStashItem() == null)
        {
            selectedStashItemInstanceId = null;
        }


    }

    private void SetStashLayout()
    {
        if (carryGridPanel == null || selectedItemPanel == null || stashPanel == null)
        {
            return;
        }

        SetStretch(vitals, new Vector2(isStashMode ? .65f : .56f, .897f), new Vector2(.975f, .99f), Vector2.zero);
        if (isStashMode)
        {
            SetStretch(carryGridPanel, new Vector2(0.01f, 0.015f), new Vector2(0.43f, 0.985f), Vector2.zero);
            SetStretch(stashPanel, new Vector2(0.44f, 0.015f), new Vector2(0.62f, 0.985f), Vector2.zero);
            SetStretch(selectedItemPanel, new Vector2(0.63f, 0.0f), new Vector2(0.99f, 0.89f), Vector2.zero);
            stashPanel.gameObject.SetActive(activeTabIndex == 1);
        }
        else
        {
            SetStretch(carryGridPanel, new Vector2(0.01f, 0.015f), new Vector2(0.54f, 0.985f), Vector2.zero);
            SetStretch(stashPanel, new Vector2(0.43f, 0.015f), new Vector2(0.62f, 0.985f), Vector2.zero);
            SetStretch(selectedItemPanel, new Vector2(0.54f, 0.0f), new Vector2(0.99f, 0.89f), Vector2.zero);
            stashPanel.gameObject.SetActive(false);
        }
    }

    private void AssignSelectedWeapon(int slotIndex)
    {
        ItemInstance item = GetSelectedCarryItem();
        if (item == null || !(item.Definition is WeaponDefinition))
        {
            SetStatus("Select a carried ranged weapon to assign an equipment slot.");
            return;
        }

        InventoryOperationResult result = activePlayerInventory.AssignWeaponEquipmentSlot(item.InstanceId, slotIndex);
        SetOperationStatus(result, $"{item.Definition.DisplayName} assigned to {activePlayerInventory.GetEquipmentSlotLabel(item.InstanceId)}.");
        if (result.Succeeded)
        {
            RefreshInventoryView();
        }
    }

    private void ApplySelectedCapacityUpgrade()
    {
        ItemInstance item = GetSelectedCarryItem();
        if (item == null || !(item.Definition is InventoryCapacityUpgradeDefinition))
        {
            SetStatus("Select a carried capacity upgrade to apply it.");
            return;
        }

        InventoryOperationResult result = activePlayerInventory.TryApplyCapacityUpgrade(item.InstanceId);
        if (result.Failure == InventoryOperationFailure.MaximumCapacity)
        {
            SetStatus("The carry case is already at maximum capacity.");
            return;
        }

        SetOperationStatus(result, $"Applied {item.Definition.DisplayName}; carry capacity increased.");
        if (result.Succeeded)
        {
            selectedItemInstanceId = null;
            RefreshInventoryView();
        }
    }

    private void DiscardSelectedCarryItem()
    {
        ItemInstance item = GetSelectedCarryItem();
        if (item == null)
        {
            SetStatus("Select a carried item before discarding.");
            return;
        }

        if (item.Definition.Category == ItemCategory.Weapon)
        {
            SetStatus("Weapons cannot be discarded.");
            return;
        }

        if (!item.Definition.CanBeDiscarded)
        {
            SetStatus($"{item.Definition.DisplayName} is protected and cannot be discarded.");
            return;
        }

        InventoryOperationResult result = activePlayerInventory.TryDiscardCarryItem(item.InstanceId);
        SetOperationStatus(result, $"Discarded {item.Definition.DisplayName}.");
        if (result.Succeeded)
        {
            selectedItemInstanceId = null;
            RefreshInventoryView();
        }
        else if (result.Failure == InventoryOperationFailure.ItemEquipped)
        {
            SetStatus($"Unequip {item.Definition.DisplayName} before discarding it.");
        }
    }

    private void StoreSelectedCarryItem()
    {
        ItemInstance item = GetSelectedCarryItem();
        if (item == null)
        {
            SetStatus("Select a carry item before storing it.");
            return;
        }

        InventoryOperationResult result = activePlayerInventory.TryStoreCarryItem(item.InstanceId);
        SetOperationStatus(result, $"Stored {item.Definition.DisplayName}.");
        if (result.Succeeded)
        {
            selectedItemInstanceId = null;
            RefreshInventoryView();
        }
        else if (result.Failure == InventoryOperationFailure.NotStorable)
        {
            SetStatus($"{item.Definition.DisplayName} is protected from stash transfers and cannot be stored.");
        }
        else if (result.Failure == InventoryOperationFailure.ItemEquipped)
        {
            SetStatus($"Unequip {item.Definition.DisplayName} before storing it.");
        }
    }

    private void WithdrawSelectedStashItem()
    {
        ItemInstance item = GetSelectedStashItem();
        if (item == null)
        {
            SetStatus("Select a stashed item before withdrawing it.");
            return;
        }

        InventoryOperationResult result = activePlayerInventory.TryWithdrawStashItem(item.InstanceId);
        SetOperationStatus(result, $"Withdrew {item.Definition.DisplayName} to the carry grid.");
        if (result.Succeeded)
        {
            selectedStashItemInstanceId = null;
            selectedItemInstanceId = item.InstanceId;
            RefreshInventoryView();
        }
        else if (result.Failure == InventoryOperationFailure.NotStorable)
        {
            SetStatus($"{item.Definition.DisplayName} is protected from stash transfers and cannot be withdrawn.");
        }
        else if (result.Failure == InventoryOperationFailure.NoSpace)
        {
            SetStatus("There is not enough free carry-grid space to withdraw this item.");
        }
    }

    private void SelectStashItem(ItemInstance item)
    {
        if (item == null)
        {
            return;
        }

        if (selectedStashItemInstanceId == item.InstanceId)
        {
            OpenItemActionPopup();
            return;
        }

        selectedStashItemInstanceId = item.InstanceId;
        selectedItemInstanceId = null;
        isMergeTargetSelectionActive = false;
        RefreshStashRowColors();
        RefreshDetailPanel();
    }

    private void RefreshStashRowColors()
    {
        if (activePlayerInventory == null)
        {
            return;
        }

        IReadOnlyList<ItemInstance> items = activePlayerInventory.StashItems;
        for (int index = 0; index < stashRows.Count && index < items.Count; index++)
        {
            Button rowButton = stashRows[index] != null ? stashRows[index].GetComponent<Button>() : null;
            if (rowButton != null && items[index] != null)
            {
                rowButton.image.sprite = items[index].InstanceId == selectedStashItemInstanceId ? theme.controlsFocus : theme.controlsNormal;
            }
        }
    }

    private ItemInstance GetSelectedStashItem()
    {
        return activePlayerInventory != null && !string.IsNullOrWhiteSpace(selectedStashItemInstanceId)
            ? activePlayerInventory.FindStashItem(selectedStashItemInstanceId)
            : null;
    }

    private void RefreshKeyItemsView()
    {
        for (int index = 0; index < keyItemRows.Count; index++)
        {
            if (keyItemRows[index] != null)
            {
                Destroy(keyItemRows[index]);
            }
        }

        keyItemRows.Clear();
        if (activePlayerInventory == null)
        {
            keyItemDetailText.text = "No player inventory is available.";
            return;
        }

        IReadOnlyList<ItemInstance> keyItems = activePlayerInventory.KeyItems;
        keyItemsHeadingText.text = $"KEY ITEMS   {keyItems.Count}";
        RectTransform listRoot = transform.Find("Inventory Menu/Window/Tab Content/Key Items Content/Key Item List") as RectTransform;
        if (listRoot == null)
        {
            return;
        }

        if (keyItems.Count == 0)
        {
            Text emptyText = CreateLabel("Empty Key Items", listRoot, "No key items collected.", 20, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.4f), new Vector2(0.95f, 0.6f));
            keyItemRows.Add(emptyText.gameObject);
            keyItemDetailText.text = "Select a key item to inspect it. These items cannot be sold or discarded.";
            return;
        }

        for (int index = 0; index < keyItems.Count; index++)
        {
            ItemInstance item = keyItems[index];
            float top = 0.94f - index * 0.12f;
            GameObject row = CreateButtonObject(
                $"Key Item {index + 1}",
                listRoot,
                new Vector2(0.04f, top - 0.105f),
                new Vector2(0.96f, top),
                18,
                $"{item.Definition.DisplayName}   ×{item.Quantity}",
                () => SelectKeyItem(item));
            keyItemRows.Add(row);
        }

        ConfigureVerticalRows(keyItemRows);

        ItemInstance selectedKeyItem = GetSelectedKeyItem();
        if (selectedKeyItem == null && keyItems.Count > 0)
        {
            selectedKeyItemInstanceId = keyItems[0].InstanceId;
            selectedKeyItem = keyItems[0];
        }

        keyItemDetailText.text = selectedKeyItem != null
            ? $"{selectedKeyItem.Definition.DisplayName}\n\n{selectedKeyItem.Definition.Category}\nQuantity: {selectedKeyItem.Quantity}\n\n{selectedKeyItem.Definition.Description}\n\nProtected item — it does not occupy carry-grid cells and cannot be sold or discarded."
            : "Select a key item to inspect it. These items cannot be sold or discarded.";
    }

    private void UpdateMoveSelection()
    {
        GameObject selectedObject = EventSystem.current.currentSelectedGameObject;
        if (selectedObject == null || activeInventory == null)
        {
            return;
        }

        for (int index = 0; index < gridCellButtons.Count; index++)
        {
            Button cellButton = gridCellButtons[index];
            if (cellButton == null || cellButton.gameObject != selectedObject)
            {
                continue;
            }

            Vector2Int cell = new Vector2Int(index % activeInventory.GridWidth, index / activeInventory.GridWidth);
            if (cell != movePreviewPosition)
            {
                ApplyMovePreview(cell);
            }

            return;
        }
    }

    private void FocusGridCell(Vector2Int cell)
    {
        if (EventSystem.current == null || activeInventory == null)
        {
            return;
        }

        int index = cell.y * activeInventory.GridWidth + cell.x;
        if (index >= 0 && index < gridCellButtons.Count && gridCellButtons[index] != null)
        {
            EventSystem.current.SetSelectedGameObject(gridCellButtons[index].gameObject);
        }
    }



    private void HandleGridCellClicked(Vector2Int cell)
    {
        if (isMoveMode)
        {
            TryPlaceSelectedItem(cell);
            return;
        }

        ItemInstance occupant = activeInventory.GetItemAt(cell);
        if (occupant != null)
        {
            SelectOrMergeItem(occupant);
            return;
        }

        SetStatus(GetSelectedCarryItem() == null
            ? "Select an item first, then click it again to pick it up."
            : "Click the selected item again to pick it up before choosing a destination.");
    }

    private void StartMoveMode()
    {
        ItemInstance item = isActionPopupOpen
            ? GetSelectedCarryItem()
            : GetFocusedCarryItem() ?? GetSelectedCarryItem();
        if (item == null)
        {
            SetStatus("Select a carried item before moving it.");
            return;
        }

        selectedItemInstanceId = item.InstanceId;
        selectedStashItemInstanceId = null;
        selectedKeyItemInstanceId = null;
        focusedItemInstanceId = item.InstanceId;

        if (isActionPopupOpen)
        {
            CloseItemActionPopup();
        }

        isMoveMode = true;
        ClearPickupExchange();
        movingItemInstanceId = item.InstanceId;
        movePreviewPosition = item.GridPosition;
        movePreviewQuarterTurns = item.RotationQuarterTurns;
        movingItemTile = GetSelectedItemObject();
        ApplyMovingItemVisuals();
        ApplyMovePreview(movePreviewPosition);
        FocusGridCell(movePreviewPosition);
        SetStatus($"{item.Definition.DisplayName} picked up. Choose a cell to place it.");
        RefreshControlsLegend();
    }

    private void CancelMoveMode()
    {
        if (!isMoveMode)
        {
            return;
        }

        isMoveMode = false;
        if (!RollbackPendingPickupExchange())
        {
            isMoveMode = true;
            return;
        }

        RestoreMovingItemVisuals();
        movingItemInstanceId = null;
        RefreshInventoryView();
        SetStatus("Move cancelled. The item remains in its original cell.");
        RefreshControlsLegend();
        OpenItemActionPopup();
    }

    private bool RollbackPendingPickupExchange()
    {
        if (!hasPickupExchange)
        {
            return true;
        }

        InventoryOperationResult result = activeInventory.TryRollbackPickupExchange(
            exchangePlacedItemInstanceId,
            exchangePlacedItemOriginalPosition,
            exchangePlacedItemOriginalRotationQuarterTurns,
            exchangePickedUpItemInstanceId,
            exchangePickedUpItemOriginalPosition,
            exchangePickedUpItemOriginalRotationQuarterTurns);
        if (!result.Succeeded)
        {
            SetOperationStatus(result, "Pickup exchange cancelled.");
            return false;
        }

        selectedItemInstanceId = exchangePlacedItemInstanceId;
        ClearPickupExchange();
        return true;
    }

    private void ClearPickupExchange()
    {
        hasPickupExchange = false;
        exchangePlacedItemInstanceId = null;
        exchangePlacedItemOriginalPosition = Vector2Int.zero;
        exchangePlacedItemOriginalRotationQuarterTurns = 0;
        exchangePickedUpItemInstanceId = null;
        exchangePickedUpItemOriginalPosition = Vector2Int.zero;
        exchangePickedUpItemOriginalRotationQuarterTurns = 0;
    }

    private void ApplyMovingItemVisuals()
    {
        if (movingItemTile == null)
        {
            return;
        }

        movingItemCanvasGroup = movingItemTile.GetComponent<CanvasGroup>();
        if (movingItemCanvasGroup == null)
        {
            movingItemCanvasGroup = movingItemTile.AddComponent<CanvasGroup>();
        }

        movingItemCanvasGroup.alpha = 1f;
        movingItemCanvasGroup.blocksRaycasts = false;
        movingItemCanvasGroup.interactable = false;
        movingItemTile.transform.localScale = Vector3.one;
        movingItemTile.transform.SetAsLastSibling();
        movingItemTile.SetActive(true);

        Image movingItemImage = movingItemTile.GetComponent<Image>();
        if (movingItemImage != null)
        {
            movingItemImage.color = new Color(1f, 1f, 1f, 0f);
            movingItemImage.raycastTarget = false;
        }

        foreach (KeyValuePair<GameObject, string> tileEntry in itemTileInstanceIds)
        {
            if (tileEntry.Key != null)
            {
                Image tileImage = tileEntry.Key.GetComponent<Image>();
                if (tileImage != null)
                {
                    tileImage.raycastTarget = false;
                }
            }
        }
    }

    private void RestoreMovingItemVisuals()
    {
        if (movingItemTile != null)
        {
            movingItemTile.SetActive(true);
        }

        if (movingItemCanvasGroup != null)
        {
            movingItemCanvasGroup.alpha = 1f;
            movingItemCanvasGroup.blocksRaycasts = true;
            movingItemCanvasGroup.interactable = true;
        }

        foreach (KeyValuePair<GameObject, string> tileEntry in itemTileInstanceIds)
        {
            if (tileEntry.Key != null)
            {
                tileEntry.Key.transform.localScale = Vector3.one;
                Image tileImage = tileEntry.Key.GetComponent<Image>();
                if (tileImage != null)
                {
                    tileImage.raycastTarget = true;
                    ItemInstance item = activeInventory != null ? activeInventory.FindItem(tileEntry.Value) : null;
                    if (item != null)
                    {
                        tileImage.color = ItemTileColor;
                    }
                }
            }
        }

        movingItemTile = null;
        movingItemCanvasGroup = null;
    }

    private void ApplyMovePreview(Vector2Int cell)
    {
        if (!isMoveMode || activeInventory == null)
        {
            return;
        }

        ItemInstance item = GetMovingCarryItem();
        if (item == null)
        {
            CancelMoveMode();
            return;
        }

        movePreviewPosition = cell;
        if (movingItemTile != null)
        {
            movingItemTile.transform.SetAsLastSibling();
        }

        int footprintWidth = movePreviewQuarterTurns % 2 != 0 ? item.Definition.InventoryHeight : item.Definition.InventoryWidth;
        int footprintHeight = movePreviewQuarterTurns % 2 != 0 ? item.Definition.InventoryWidth : item.Definition.InventoryHeight;
        if (movingItemTile != null)
        {
            RectTransform tileRect = movingItemTile.GetComponent<RectTransform>();
            if (tileRect != null)
            {
                tileRect.sizeDelta = new Vector2(
                    footprintWidth * gridCellSize + Mathf.Max(0, footprintWidth - 1) * GridCellSpacing - 6f,
                    footprintHeight * gridCellSize + Mathf.Max(0, footprintHeight - 1) * GridCellSpacing - 6f);
                tileRect.anchoredPosition = new Vector2(
                    GridPadding + cell.x * (gridCellSize + GridCellSpacing) + 3f,
                    -GridPadding - cell.y * (gridCellSize + GridCellSpacing) - 3f);
            }

            Transform iconTransform = movingItemTile.transform.Find("Icon");
            if (iconTransform is RectTransform iconRect && tileRect != null)
            {
                SetItemIconRotation(iconRect, tileRect, movePreviewQuarterTurns);
            }
        }

        ResetCellPreview();
    }

    private void TryPlaceSelectedItem(Vector2Int cell)
    {
        ItemInstance item = GetMovingCarryItem();
        if (item == null)
        {
            CancelMoveMode();
            return;
        }

        ApplyMovePreview(cell);
        string blockingItemInstanceId = null;
        InventoryOperationFailure failure = hasPickupExchange
            ? activeInventory.GetMoveItemFailure(item.InstanceId, cell, movePreviewQuarterTurns)
            : activeInventory.GetMoveItemFailureWithSingleBlockerPickup(
                item.InstanceId,
                cell,
                movePreviewQuarterTurns,
                out blockingItemInstanceId);
        if (failure != InventoryOperationFailure.None)
        {
            SetStatus($"Cannot place item here: {failure}. Move to a valid cell or cancel.");
            return;
        }

        if (!string.IsNullOrWhiteSpace(blockingItemInstanceId))
        {
            ItemInstance blockingItem = activeInventory.FindItem(blockingItemInstanceId);
            if (blockingItem == null)
            {
                SetStatus("The blocking item is no longer available. Choose another cell.");
                return;
            }

            Vector2Int placedItemOriginalPosition = item.GridPosition;
            int placedItemOriginalRotation = item.RotationQuarterTurns;
            Vector2Int pickedItemOriginalPosition = blockingItem.GridPosition;
            int pickedItemOriginalRotation = blockingItem.RotationQuarterTurns;

            isMoveMode = false;
            RestoreMovingItemVisuals();
            selectedItemInstanceId = blockingItem.InstanceId;
            selectedStashItemInstanceId = null;
            InventoryOperationResult exchangeResult = activeInventory.TryMoveItemAndPickUpSingleBlocker(
                item.InstanceId,
                cell,
                movePreviewQuarterTurns,
                out string pickedUpItemInstanceId);
            if (!exchangeResult.Succeeded || string.IsNullOrWhiteSpace(pickedUpItemInstanceId))
            {
                selectedItemInstanceId = item.InstanceId;
                movingItemInstanceId = item.InstanceId;
                isMoveMode = true;
                movingItemTile = GetSelectedItemObject();
                ApplyMovingItemVisuals();
                ApplyMovePreview(movePreviewPosition);
                SetOperationStatus(exchangeResult, "Item placed and blocking item picked up.");
                return;
            }

            hasPickupExchange = true;
            exchangePlacedItemInstanceId = item.InstanceId;
            exchangePlacedItemOriginalPosition = placedItemOriginalPosition;
            exchangePlacedItemOriginalRotationQuarterTurns = placedItemOriginalRotation;
            exchangePickedUpItemInstanceId = pickedUpItemInstanceId;
            exchangePickedUpItemOriginalPosition = pickedItemOriginalPosition;
            exchangePickedUpItemOriginalRotationQuarterTurns = pickedItemOriginalRotation;
            selectedItemInstanceId = pickedUpItemInstanceId;
            movingItemInstanceId = null;
            RefreshInventoryView();

            ItemInstance pickedUpItem = activeInventory.FindItem(pickedUpItemInstanceId);
            if (pickedUpItem == null)
            {
                SetStatus("The blocking item could not be picked up.");
                return;
            }

            movePreviewPosition = placedItemOriginalPosition;
            movePreviewQuarterTurns = pickedItemOriginalRotation;
            movingItemInstanceId = pickedUpItemInstanceId;
            isMoveMode = true;
            movingItemTile = GetSelectedItemObject();
            ApplyMovingItemVisuals();
            ApplyMovePreview(movePreviewPosition);
            FocusGridCell(movePreviewPosition);
            SetStatus($"Placed {item.Definition.DisplayName}; picked up {pickedUpItem.Definition.DisplayName}. Choose a cell.");
            RefreshControlsLegend();
            return;
        }

        isMoveMode = false;
        RestoreMovingItemVisuals();
        InventoryOperationResult result = activeInventory.TryMoveItem(item.InstanceId, cell, movePreviewQuarterTurns);
        SetOperationStatus(result, "Item placed.");
        if (result.Succeeded)
        {
            ClearPickupExchange();
            movingItemInstanceId = null;
            RefreshInventoryView();
            OpenItemActionPopup();
            return;
        }

        isMoveMode = true;
        movingItemTile = GetSelectedItemObject();
        ApplyMovingItemVisuals();
        ApplyMovePreview(movePreviewPosition);
    }

    private void RefreshWeaponComparison(ItemInstance selectedItem, bool selectedFromStash)
    {
        ItemInstance activeWeaponItem = selectedItem?.Definition is WeaponDefinition ? GetActiveWeaponItem() : null;
        comparisonPanel.gameObject.SetActive(false);
        selectedItemStatsText.rectTransform.anchorMin = new Vector2(.145f, .115f);
        if (selectedFromStash || !(selectedItem?.Definition is WeaponDefinition selectedWeapon) ||
            !(activeWeaponItem?.Definition is WeaponDefinition activeWeapon) ||
            activeWeaponItem.InstanceId == selectedItem.InstanceId)
            return;

        comparisonPanel.gameObject.SetActive(true);
        selectedItemStatsText.rectTransform.anchorMin = new Vector2(.145f, .27f);
        int selectedReserve = activePlayerInventory.GetReserveRounds(selectedWeapon.AmmoType);
        int activeReserve = activePlayerInventory.GetReserveRounds(activeWeapon.AmmoType);
        IReadOnlyList<ItemInstance> selectedAttachments = activePlayerInventory.GetInstalledAttachmentsForWeapon(selectedItem.InstanceId);
        IReadOnlyList<ItemInstance> activeAttachments = activePlayerInventory.GetInstalledAttachmentsForWeapon(activeWeaponItem.InstanceId);
        WeaponRuntimeStats selectedRuntimeStats = WeaponRuntimeStats.Resolve(selectedWeapon, selectedItem, selectedAttachments);
        WeaponRuntimeStats activeRuntimeStats = WeaponRuntimeStats.Resolve(activeWeapon, activeWeaponItem, activeAttachments);
        comparisonText.text =
            $"SELECTED: {selectedItem.Definition.Category} — {selectedItem.Definition.DisplayName}\n" +
            $"ACTIVE: {activeWeaponItem.Definition.Category} — {activeWeaponItem.Definition.DisplayName}\n" +
            $"Loaded / clip: {selectedItem.LoadedRounds} / {selectedWeapon.MagazineCapacity}  |  {activeWeaponItem.LoadedRounds} / {activeWeapon.MagazineCapacity}\n" +
            $"Quantity: {selectedItem.Quantity}  |  {activeWeaponItem.Quantity}\n" +
            $"Ammo / reserve: {selectedWeapon.AmmoType} / {selectedReserve}  |  {activeWeapon.AmmoType} / {activeReserve}\n" +
            $"Damage: {selectedWeapon.Damage:0.##}  |  {activeWeapon.Damage:0.##}\n" +
            $"Fire rate (base → current): {selectedWeapon.ShotsPerSecond:0.##} → {selectedRuntimeStats.ShotsPerSecond:0.##}/s  |  {activeWeapon.ShotsPerSecond:0.##} → {activeRuntimeStats.ShotsPerSecond:0.##}/s\n" +
            $"Hip spread (base → current): {selectedWeapon.HipFireSpread:0.##}° → {selectedRuntimeStats.HipFireSpread:0.##}°  |  {activeWeapon.HipFireSpread:0.##}° → {activeRuntimeStats.HipFireSpread:0.##}°\n" +
            $"Aimed spread (base → current): {selectedWeapon.AimedSpread:0.##}° → {selectedRuntimeStats.AimedSpread:0.##}°  |  {activeWeapon.AimedSpread:0.##}° → {activeRuntimeStats.AimedSpread:0.##}°\n" +
            $"Pierce: {selectedWeapon.Pierce}  |  {activeWeapon.Pierce}\n" +
            $"Shot power: {selectedWeapon.ShotPower:0.##}  |  {activeWeapon.ShotPower:0.##}\n" +
            $"Footprint / cell: {GetFootprintLabel(selectedItem)} at ({selectedItem.GridPosition.x}, {selectedItem.GridPosition.y})  |  " +
            $"{GetFootprintLabel(activeWeaponItem)} at ({activeWeaponItem.GridPosition.x}, {activeWeaponItem.GridPosition.y}); grid {activeInventory.GridWidth} × {activeInventory.GridHeight}\n" +
            "Upgrade levels (selected | active):";

        for (int index = 0; index < WeaponUpgradeOrder.Length; index++)
        {
            WeaponUpgradeType upgradeType = WeaponUpgradeOrder[index];
            bool selectedSupports = SupportsUpgrade(selectedWeapon, upgradeType);
            bool activeSupports = SupportsUpgrade(activeWeapon, upgradeType);
            if (!selectedSupports && !activeSupports)
            {
                continue;
            }

            int selectedLevel = selectedItem.GetUpgradeLevel(upgradeType);
            int activeLevel = activeWeaponItem.GetUpgradeLevel(upgradeType);
            string selectedLevelText = selectedSupports ? selectedLevel.ToString() : "—";
            string activeLevelText = activeSupports ? activeLevel.ToString() : "—";
            string difference = selectedLevel != activeLevel || selectedSupports != activeSupports ? "  (different)" : string.Empty;
            comparisonText.text += $"\n{upgradeType}: {selectedLevelText} | {activeLevelText}{difference}";
        }

        UpdateComparisonContentHeight();
    }

    private ItemInstance GetActiveWeaponItem()
    {
        if (activePlayerInventory == null)
        {
            return null;
        }

        WeaponHoldController weaponHoldController = activePlayerInventory.GetComponentInChildren<WeaponHoldController>(true);
        ItemInstance activeWeapon = weaponHoldController != null ? weaponHoldController.CurrentWeaponItem : null;
        if (activeWeapon != null)
        {
            return activeWeapon;
        }

        string equippedWeaponId = activePlayerInventory.EquippedWeaponInstanceId;
        if (!string.IsNullOrWhiteSpace(equippedWeaponId) && activeInventory != null)
        {
            activeWeapon = activeInventory.FindItem(equippedWeaponId);
            if (activeWeapon != null)
            {
                return activeWeapon;
            }
        }

        ItemInstance primaryWeapon = activePlayerInventory.GetWeaponInEquipmentSlot(PlayerItemInventory.PrimaryWeaponSlotIndex);
        if (primaryWeapon != null && primaryWeapon.IsEquipped)
        {
            return primaryWeapon;
        }

        ItemInstance secondaryWeapon = activePlayerInventory.GetWeaponInEquipmentSlot(PlayerItemInventory.SecondaryWeaponSlotIndex);
        return secondaryWeapon != null && secondaryWeapon.IsEquipped ? secondaryWeapon : null;
    }

    private static bool SupportsUpgrade(WeaponDefinition weaponDefinition, WeaponUpgradeType upgradeType)
    {
        if (weaponDefinition.upgradeOptions == null)
        {
            return false;
        }

        for (int index = 0; index < weaponDefinition.upgradeOptions.Length; index++)
        {
            if (weaponDefinition.upgradeOptions[index].upgradeType == upgradeType)
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateComparisonContentHeight()
    {
        if (comparisonText == null || comparisonScrollRect == null)
        {
            return;
        }

        float minimumHeight = comparisonScrollRect.viewport.rect.height;
        comparisonContentTransform.sizeDelta = new Vector2(0f, Mathf.Max(minimumHeight, comparisonText.preferredHeight + 8f));
        comparisonScrollRect.verticalNormalizedPosition = 1f;
    }


    private void SelectOrMergeItem(ItemInstance item)
    {
        if (item == null || isMoveMode)
        {
            return;
        }

        focusedItemInstanceId = item.InstanceId;

        if (!isMergeTargetSelectionActive && item.InstanceId == selectedItemInstanceId)
        {
            if (isActionPopupOpen)
            {
                CloseItemActionPopup();
            }

            StartMoveMode();
            return;
        }

        ItemInstance selectedItem = GetSelectedCarryItem();
        if (isMergeTargetSelectionActive && selectedItem != null && selectedItem.InstanceId != item.InstanceId)
        {
            InventoryOperationResult mergeResult = activeInventory.TryMergeStacks(item.InstanceId, selectedItem.InstanceId);
            SetOperationStatus(mergeResult, "Compatible stacks merged.");
            if (mergeResult.Succeeded)
            {
                selectedItemInstanceId = activeInventory.FindItem(item.InstanceId) != null
                    ? item.InstanceId
                    : null;
                isMergeTargetSelectionActive = false;
                RefreshInventoryView();
            }

            return;
        }

        if (isActionPopupOpen)
        {
            CloseItemActionPopup();
        }

        selectedItemInstanceId = item.InstanceId;
        selectedStashItemInstanceId = null;
        selectedKeyItemInstanceId = null;
        isMergeTargetSelectionActive = false;
        RefreshDetailPanel();
        if (isStashMode)
        {
            RefreshStashRowColors();
        }

        RefreshItemTileColors();
        OpenItemActionPopup();
    }

    private void SelectKeyItem(ItemInstance item)
    {
        if (item == null)
        {
            return;
        }

        selectedKeyItemInstanceId = item.InstanceId;
        keyItemDetailText.text = $"{item.Definition.DisplayName}\n\n{item.Definition.Category}\nQuantity: {item.Quantity}\n\n{item.Definition.Description}\n\nProtected item — it does not occupy carry-grid cells and cannot be sold or discarded.";
        RefreshControlsLegend();
    }

    private void PreviewPlacement(Vector2Int cell)
    {
        if (isMoveMode)
        {
            ApplyMovePreview(cell);
            FocusGridCell(cell);
            return;
        }

        ResetCellPreview();
    }

    private void ResetCellPreview()
    {
        if (activeInventory == null)
        {
            return;
        }

        for (int index = 0; index < gridCellImages.Count; index++)
        {
            Vector2Int cell = new Vector2Int(index % activeInventory.GridWidth, index / activeInventory.GridWidth);
            ItemInstance occupant = activeInventory.GetItemAt(cell);
            bool isCarriedItem = occupant != null && isMoveMode && occupant.InstanceId == movingItemInstanceId;
            gridCellImages[index].sprite = theme.gridCell;
            gridCellImages[index].color = occupant != null && !isCarriedItem
                ? new Color(.85f, .95f, .96f)
                : CellColor;
        }

        if (!isMoveMode)
        {
            return;
        }

        ItemInstance item = GetMovingCarryItem();
        if (item == null)
        {
            return;
        }

        int footprintWidth = movePreviewQuarterTurns % 2 != 0 ? item.Definition.InventoryHeight : item.Definition.InventoryWidth;
        int footprintHeight = movePreviewQuarterTurns % 2 != 0 ? item.Definition.InventoryWidth : item.Definition.InventoryHeight;
        InventoryOperationFailure failure;
        if (hasPickupExchange)
        {
            failure = activeInventory.GetMoveItemFailure(item.InstanceId, movePreviewPosition, movePreviewQuarterTurns);
        }
        else
        {
            failure = activeInventory.GetMoveItemFailureWithSingleBlockerPickup(
                item.InstanceId,
                movePreviewPosition,
                movePreviewQuarterTurns,
                out _);
        }

        Color previewColor = failure == InventoryOperationFailure.None ? ValidPlacementColor : InvalidPlacementColor;
        for (int y = 0; y < footprintHeight; y++)
        {
            for (int x = 0; x < footprintWidth; x++)
            {
                Vector2Int cell = new Vector2Int(movePreviewPosition.x + x, movePreviewPosition.y + y);
                if (cell.x < 0 || cell.x >= activeInventory.GridWidth || cell.y < 0 || cell.y >= activeInventory.GridHeight)
                {
                    continue;
                }

                int cellIndex = cell.y * activeInventory.GridWidth + cell.x;
                if (cellIndex >= 0 && cellIndex < gridCellImages.Count)
                {
                    gridCellImages[cellIndex].sprite = failure == InventoryOperationFailure.None ? theme.gridValid : theme.gridInvalid;
                    gridCellImages[cellIndex].color = previewColor;
                }
            }
        }
    }

    private void RefreshItemTileColors()
    {
        UpdateSelectionPulse();
        ResetCellPreview();
    }

    private string BuildItemStats(ItemInstance item)
    {
        if (item.Definition is HealingItemDefinition kit)
        {
            string restore = kit.RestoreAll ? "All missing HP" : $"+{kit.HealthRestored} HP";
            string bonus = kit.MaximumHealthBonus > 0 ? $"\nMaximum health   +{kit.MaximumHealthBonus} HP" : "";
            return $"Recovery   {restore}{bonus}\nQuantity   {item.Quantity}\nSpace   {GetFootprintLabel(item)}";
        }

        if (item.Definition is DeployableDefinition deployable)
            return $"Deployable ({(item.IsEquipped ? "Equipped" : "Carried")})\nRange: {deployable.PlacementRange:0.#} m\nHold Focus Aim to preview. Fire to place. Release Focus Aim to cancel.";

        if (item.Definition is ThrowableWeaponDefinition grenade)
            return $"Throwable ({(item.IsEquipped ? "Equipped" : "Carried")})\nDamage: {grenade.Damage:0.#}\nRadius: {grenade.EffectRadius:0.##} m\nFuse: {grenade.FuseDuration:0.##} s";

        if (item.Definition is MeleeWeaponDefinition meleeWeaponDefinition)
        {
            string storageStatus = meleeWeaponDefinition.CanBeStored ? "Available" : "Protected";
            string saleStatus = meleeWeaponDefinition.CanBeSold ? "Available" : "Protected";
            string discardStatus = meleeWeaponDefinition.CanBeDiscarded ? "Available" : "Protected";
            return $"Melee (Q): {(item.IsEquipped ? "Equipped" : "Carried")}\nDamage: {meleeWeaponDefinition.Damage:0.##}\nRange: {meleeWeaponDefinition.AttackRange:0.##} m\nAttack cooldown: {meleeWeaponDefinition.AttackCooldown:0.##} s\nStorage: {storageStatus}   Sale: {saleStatus}   Discard: {discardStatus}\nFootprint: {GetFootprintLabel(item)}";
        }

        if (item.Definition is WeaponDefinition weaponDefinition)
        {
            int reserveRounds = activePlayerInventory.GetReserveRounds(weaponDefinition.AmmoType);
            string equipmentSlot = activePlayerInventory.GetEquipmentSlotLabel(item.InstanceId);
            string slotLabel = string.IsNullOrWhiteSpace(equipmentSlot) ? "Unassigned" : equipmentSlot;
            return $"Equipment slot: {slotLabel}\nMagazine: {item.LoadedRounds} / {weaponDefinition.MagazineCapacity}\nReserve: {reserveRounds} rounds ({weaponDefinition.AmmoType})\nDamage: {weaponDefinition.Damage:0.##}   Fire rate: {weaponDefinition.ShotsPerSecond:0.##}/s";
        }

        if (item.Definition is AmmoDefinition ammoDefinition)
        {
            return $"Ammo type: {ammoDefinition.AmmunitionType}\nStack compatibility: {ammoDefinition.StackCompatibilityKey}\nMaximum per stack: {item.Definition.MaximumStackSize}\nFootprint: {GetFootprintLabel(item)}";
        }

        return $"Footprint: {GetFootprintLabel(item)}\nMaximum stack: {item.Definition.MaximumStackSize}\nState: {(item.IsEquipped ? "Equipped" : "Carried")}";
    }

    private string GetFootprintLabel(ItemInstance item)
    {
        int width = item.RotationQuarterTurns % 2 != 0 ? item.Definition.InventoryHeight : item.Definition.InventoryWidth;
        int height = item.RotationQuarterTurns % 2 != 0 ? item.Definition.InventoryWidth : item.Definition.InventoryHeight;
        return $"{width} × {height}";
    }

    private ItemInstance GetFocusedCarryItem()
    {
        return activeInventory != null && !string.IsNullOrWhiteSpace(focusedItemInstanceId)
            ? activeInventory.FindItem(focusedItemInstanceId)
            : null;
    }

    private ItemInstance GetSelectedCarryItem()
    {
        return activeInventory != null && !string.IsNullOrWhiteSpace(selectedItemInstanceId)
            ? activeInventory.FindItem(selectedItemInstanceId)
            : null;
    }

    private ItemInstance GetSelectedKeyItem()
    {
        return activePlayerInventory != null && !string.IsNullOrWhiteSpace(selectedKeyItemInstanceId)
            ? activePlayerInventory.FindKeyItem(selectedKeyItemInstanceId)
            : null;
    }

    private void HandleInventoryChanged(PlayerItemInventory changedInventory)
    {
        if (isOpen)
        {
            RefreshInventoryView();
            RefreshKeyItemsView();
        }
    }

    private void UnsubscribeFromInventory()
    {
        if (activePlayerInventory != null)
        {
            activePlayerInventory.Changed -= HandleInventoryChanged;
        }

        activePlayerInventory = null;
        activeInventory = null;
    }

    private void SetOperationStatus(InventoryOperationResult result, string successMessage)
    {
        SetStatus(result.Succeeded ? successMessage : $"Could not complete action: {result.Failure}.");
    }

    private void SetStatus(string message)
    {
        statusMessage = message;
        if (inventoryStatusText != null)
        {
            inventoryStatusText.text = message;
        }
    }
    private ItemInstance GetMovingCarryItem()
    {
        return activeInventory != null && !string.IsNullOrWhiteSpace(movingItemInstanceId)
            ? activeInventory.FindItem(movingItemInstanceId)
            : null;
    }



    private RectTransform CreatePanel(string objectName, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject panelObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panelObject.transform.SetParent(parent, false);
        RectTransform panelRect = panelObject.GetComponent<RectTransform>();
        SetStretch(panelRect, anchorMin, anchorMax, Vector2.zero);
        Image image = panelObject.GetComponent<Image>();
        image.color = color;
        if (color == PanelColor) Paint(image, theme.controlsActions);
        image.raycastTarget = color.a > 0f;
        return panelRect;
    }

    private RectTransform CreateRect(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        GameObject rectObject = new GameObject(objectName, typeof(RectTransform));
        rectObject.transform.SetParent(parent, false);
        RectTransform rect = rectObject.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = anchorMin == anchorMax ? anchorMin : new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;
        return rect;
    }

    private Text CreateLabel(string objectName, Transform parent, string value, int fontSize, TextAnchor alignment, Vector2 anchorMin, Vector2 anchorMax)
    {
        RectTransform rect = CreateRect(objectName, parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
        GameObject labelObject = rect.gameObject;
        labelObject.AddComponent<CanvasRenderer>();
        Text label = labelObject.AddComponent<Text>();
        label.font = fontSize >= 20 ? theme.bold : theme.regular;
        label.text = value;
        label.fontSize = fontSize;
        label.color = TextColor;
        label.enableAutoSizing = true;
        label.fontSizeMax = fontSize;
        label.fontSizeMin = Mathf.Min(12, fontSize);
        label.overflowMode = TMPro.TextOverflowModes.Ellipsis;
        label.alignment = alignment switch
        {
            TextAnchor.UpperLeft => TMPro.TextAlignmentOptions.TopLeft,
            TextAnchor.MiddleLeft => TMPro.TextAlignmentOptions.MidlineLeft,
            TextAnchor.MiddleRight => TMPro.TextAlignmentOptions.MidlineRight,
            TextAnchor.LowerRight => TMPro.TextAlignmentOptions.BottomRight,
            _ => TMPro.TextAlignmentOptions.Center
        };
        label.raycastTarget = false;
        return label;
    }

    private static void ConfigureVerticalButtons(IList<Button> buttons)
    {
        List<Selectable> controls = new List<Selectable>();
        for (int index = 0; index < buttons.Count; index++)
        {
            if (buttons[index] != null && buttons[index].interactable)
            {
                controls.Add(buttons[index]);
            }
        }

        ConfigureVerticalSelectables(controls);
    }

    private static void ConfigureVerticalRows(IList<GameObject> rows)
    {
        List<Selectable> controls = new List<Selectable>();
        for (int index = 0; index < rows.Count; index++)
        {
            Selectable selectable = rows[index] != null ? rows[index].GetComponent<Selectable>() : null;
            if (selectable != null && selectable.interactable)
            {
                controls.Add(selectable);
            }
        }

        ConfigureVerticalSelectables(controls);
    }

    private static void ConfigureVerticalSelectables(IList<Selectable> controls)
    {
        for (int index = 0; index < controls.Count; index++)
        {
            controls[index].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                wrapAround = false,
                selectOnUp = index > 0 ? controls[index - 1] : null,
                selectOnDown = index + 1 < controls.Count ? controls[index + 1] : null,
                selectOnLeft = null,
                selectOnRight = null
            };
        }
    }

    private Button CreateButton(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, int fontSize, UnityEngine.Events.UnityAction onClick)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        SetStretch(buttonObject.GetComponent<RectTransform>(), anchorMin, anchorMax, Vector2.zero);
        Image image = buttonObject.GetComponent<Image>();
        Paint(image, theme.controlsNormal);
        image.raycastTarget = true;
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.SpriteSwap;
        button.spriteState = new SpriteState
        {
            highlightedSprite = theme.controlsFocus, selectedSprite = theme.controlsFocus,
            pressedSprite = theme.controlsPressed, disabledSprite = theme.controlsDisabled
        };
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(onClick);
        EventTrigger buttonEvents = buttonObject.AddComponent<EventTrigger>();
        AddPointerEvent(buttonEvents, EventTriggerType.Cancel, () => OnCancel(null));
        CreateLabel("Label", buttonObject.transform, objectName, fontSize, TextAnchor.MiddleCenter, new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f));
        return button;
    }

    private GameObject CreateButtonObject(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, int fontSize, string labelText, UnityEngine.Events.UnityAction onClick)
    {
        Button button = CreateButton(objectName, parent, anchorMin, anchorMax, fontSize, onClick);
        button.GetComponentInChildren<Text>().text = labelText;
        return button.gameObject;
    }

    private static void SetStretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offset)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = offset;
        rect.sizeDelta = Vector2.zero;
    }

    private static void SetItemIconRotation(RectTransform iconRect, RectTransform tileRect, int quarterTurns)
    {
        if (iconRect == null || tileRect == null)
        {
            return;
        }

        int normalizedTurns = ((quarterTurns % 4) + 4) % 4;
        Vector2 tileSize = tileRect.sizeDelta;
        Vector2 iconSize = normalizedTurns % 2 == 0
            ? tileSize * 0.92f
            : new Vector2(tileSize.y, tileSize.x) * 0.92f;
        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
        iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.sizeDelta = iconSize;
        iconRect.anchoredPosition = Vector2.zero;
        iconRect.localRotation = Quaternion.Euler(0f, 0f, -90f * normalizedTurns);
    }


    private static void AddPointerEvent(EventTrigger eventTrigger, EventTriggerType eventType, Action callback)
    {
        EventTrigger.Entry entry = new EventTrigger.Entry { eventID = eventType };
        entry.callback.AddListener(_ => callback());
        eventTrigger.triggers.Add(entry);
    }
}
