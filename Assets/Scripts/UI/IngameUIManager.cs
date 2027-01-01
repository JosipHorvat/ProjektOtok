using System;
using TMPro;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>Owns the persistent authored UI used only while a gameplay scene is active.</summary>
public sealed class IngameUIManager : MonoBehaviour
{
    public static IngameUIManager Instance { get; private set; }

    #region Pause Menu

    [Header("Pause Menu")]
    [SerializeField] private GameObject pauseMenuPanel;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button optionsButton;
    [SerializeField] private Button mainMenuButton;
    [SerializeField] private Button quitButton;
    [SerializeField] private Button firstSelectedButton;

    /// <summary>Opens or closes the authored pause menu.</summary>
    public void TogglePauseMenu()
    {
        if ((shopMenuUI != null && shopMenuUI.IsOpen) ||
            (workbenchMenuUI != null && workbenchMenuUI.IsOpen))
        {
            ResumeGame();
            return;
        }

        if (stationPrototypePanel != null && stationPrototypePanel.activeSelf)
        {
            ResumeGame();
            return;
        }

        if (inventoryMenuUI != null && inventoryMenuUI.IsOpen)
        {
            ResumeGame();
            return;
        }

        if (!gameplaySceneActive || pauseMenuPanel == null || GameManager.Instance == null)
        {
            return;
        }

        if (pauseMenuPanel.activeSelf)
        {
            ResumeGame();
            return;
        }

        GameManager.Instance.PauseGame();
        AudioManager.Instance?.PauseMusic();
        SaveAndShowCursor();
        if (!pauseCard) BuildPauseMenu();
        pauseMenuPanel.transform.SetAsLastSibling();
        pauseMenuPanel.SetActive(true);
        pauseCard.SetActive(true);
        exitDialog.SetActive(false);
        pauseLocation.text = SceneManager.GetActiveScene().name.ToUpperInvariant();
        optionsMenuPanel?.SetActive(false);
        SelectSelectable(firstSelectedButton != null ? firstSelectedButton : resumeButton);
    }

    /// <summary>Resumes gameplay and closes the authored menus.</summary>
    public void ResumeGame()
    {
        GameManager.Instance?.ResumeGame();
        AudioManager.Instance?.ResumeMusic();
        CloseMenus();
        RestoreCursorState();
    }

    private GameObject pauseCard, exitDialog;
    private Button cancelExit, confirmExit;
    private TextMeshProUGUI pauseLocation, exitTitle, exitAction;
    private bool exitApplication;

    public void LoadMainMenu() => AskToLeave(false);
    public void QuitGame() => AskToLeave(true);

    private void AskToLeave(bool quit)
    {
        if (!gameplaySceneActive || !pauseCard || !pauseCard.activeInHierarchy) return;
        exitApplication = quit;
        exitTitle.text = quit ? "Quit the game?" : "Return to the main menu?";
        exitAction.text = quit ? "Quit Game" : "Main Menu";
        pauseCard.SetActive(false);
        exitDialog.SetActive(true);
        SelectSelectable(cancelExit);
    }

    private void CancelExit()
    {
        exitDialog.SetActive(false);
        pauseCard.SetActive(true);
        SelectSelectable(exitApplication ? quitButton : mainMenuButton);
    }

    private void ConfirmExit()
    {
        if (!exitDialog.activeInHierarchy || !SceneManagement.Instance || SceneManagement.Instance.IsLoading) return;
        ResumeGame();
        if (exitApplication) SceneManagement.Instance.QuitGame();
        else SceneManagement.Instance.LoadMainMenu();
    }

    private void BuildPauseMenu()
    {
        var theme = Resources.Load<InventoryTheme>("InventoryTheme");
        var root = (RectTransform)pauseMenuPanel.transform;
        root.GetComponent<VerticalLayoutGroup>().enabled = false;
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        var shade = root.GetComponent<Image>();
        shade.sprite = null;
        shade.color = new Color(.014f,.02f,.03f,.78f);
        var gold = new Color(.98f,.73f,.34f);
        var paper = new Color(1f,.91f,.74f);
        var warning = new Color(1f,.52f,.42f);

        RectTransform Box(Transform parent, string label, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(label, typeof(RectTransform)).transform;
            rect.SetParent(parent,false);
            rect.anchoredPosition = new Vector2(x,y);
            rect.sizeDelta = new Vector2(w,h);
            return rect;
        }

        TextMeshProUGUI Caption(Transform parent, string value, float y, float width, int size, Color color)
        {
            var text = Box(parent,value,0,y,width,size*1.5f).gameObject.AddComponent<TextMeshProUGUI>();
            if (theme) text.font = theme.bold;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        GameObject Card(string label, float w, float h, Color edge)
        {
            var card = Box(root,label,0,0,w,h);
            card.gameObject.AddComponent<Image>().color = edge;
            Box(card,"Ink",0,0,w-5,h-5).gameObject.AddComponent<Image>().color = new Color(.035f,.09f,.105f);
            return card.gameObject;
        }

        TextMeshProUGUI Style(Button button, Transform parent, string label, float x, float y, float width, Color color)
        {
            var rect = (RectTransform)button.transform;
            rect.SetParent(parent,false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(width,76);
            rect.anchoredPosition = new Vector2(x,y);
            var old = button.GetComponentInChildren<Text>(true);
            if (old) old.enabled = false;
            if (theme)
            {
                button.image.sprite = theme.controlsNormal;
                button.image.type = Image.Type.Simple;
                button.image.color = Color.white;
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState { selectedSprite = theme.controlsFocus,
                    highlightedSprite = theme.controlsFocus, pressedSprite = theme.controlsPressed };
            }
            return Caption(rect,label,0,width-32,29,color);
        }

        pauseCard = Card("Pause",600,642,gold);
        var menu = pauseCard.transform;
        pauseLocation = Caption(menu,"Area",262,520,24,gold);
        Caption(menu,"GAME PAUSED",196,540,48,paper);
        Box(menu,"Rule",0,139,450,2).gameObject.AddComponent<Image>().color = gold;
        Style(resumeButton,menu,"Resume",0,69,450,paper);
        Style(optionsButton,menu,"Options",0,-21,450,paper);
        Style(mainMenuButton,menu,"Main Menu",0,-111,450,paper);
        Style(quitButton,menu,"Quit Game",0,-201,450,warning);

        exitDialog = Card("Confirm exit",830,370,warning);
        var dialog = exitDialog.transform;
        Caption(dialog,"UNSAVED PROGRESS",127,740,23,warning);
        exitTitle = Caption(dialog,"Exit",64,780,42,paper);
        Caption(dialog,"All progress since your last save will be lost.",-2,780,27,paper);
        var cancelImage = Box(dialog,"Cancel",0,0,0,0).gameObject.AddComponent<Image>();
        cancelExit = cancelImage.gameObject.AddComponent<Button>();
        cancelExit.targetGraphic = cancelImage;
        confirmExit = Instantiate(cancelExit,dialog);
        confirmExit.name = "Confirm";
        Style(cancelExit,dialog,"Cancel",-178,-99,332,paper);
        exitAction = Style(confirmExit,dialog,"Leave",178,-99,332,warning);
        cancelExit.navigation = new Navigation {mode=Navigation.Mode.Explicit, selectOnRight=confirmExit};
        confirmExit.navigation = new Navigation {mode=Navigation.Mode.Explicit, selectOnLeft=cancelExit};
        cancelExit.onClick.AddListener(CancelExit);
        confirmExit.onClick.AddListener(ConfirmExit);
        exitDialog.SetActive(false);
    }

    #endregion

    #region Options Menu

    [Header("Options Menu")]
    [SerializeField] private GameObject optionsMenuPanel;
    [SerializeField] private Button optionsBackButton;
    [SerializeField] private Button optionsFirstSelectedButton;
    [SerializeField] private Selectable optionsFirstSelectedControl;
    [SerializeField] private Selectable[] optionsControls;
    [SerializeField] private Slider masterVolumeSlider;
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private Slider sfxVolumeSlider;

    /// <summary>Opens the integrated Options tab in the shared inventory menu while gameplay remains paused.</summary>
    public void OpenOptions()
    {
        if (!gameplaySceneActive || inventoryMenuUI == null)
        {
            return;
        }

        if (!inventoryMenuUI.IsOpen)
        {
            OpenInventoryMenu(null);
        }

        if (inventoryMenuUI.IsOpen)
        {
            inventoryMenuUI.OpenOptionsTab();
        }
    }

    /// <summary>Returns from the integrated Options tab to Items, or closes the legacy panel if active.</summary>
    public void CloseOptions()
    {
        if (!gameplaySceneActive)
        {
            return;
        }

        if (inventoryMenuUI != null && inventoryMenuUI.IsOpen)
        {
            inventoryMenuUI.ReturnToItemsTab();
            return;
        }

        optionsMenuPanel?.SetActive(false);
        pauseMenuPanel?.SetActive(true);
        SelectSelectable(firstSelectedButton != null ? firstSelectedButton : resumeButton);
    }

    #region Inventory Menu

    private InventoryMenuUI inventoryMenuUI;
    private ShopMenuUI shopMenuUI;
    private WorkbenchMenuUI workbenchMenuUI;
    private GameObject stationPrototypePanel;
    private GameObject stationPrototypePreviouslySelectedObject;
    private bool hasSavedCursorState;
    private CursorLockMode previousCursorLockState;
    private bool previousCursorVisible;

    /// <summary>Opens the inventory modal, pauses gameplay, and routes input into UI navigation.</summary>
    public void OpenInventoryMenu()
    {
        OpenInventoryMenu(null);
    }

    /// <summary>Opens the safe-room stash modal while preserving the existing pause and cursor flow.</summary>
    public void OpenStashMenu(SafeRoomStash stash)
    {
        if (stash == null)
        {
            return;
        }

        OpenInventoryMenu(stash);
    }

    /// <summary>Opens the configured Credits shop and pauses gameplay through the existing modal owner.</summary>
    public void OpenShopMenu(ShopStation shopStation)
    {
        if (!gameplaySceneActive || shopStation == null || shopMenuUI == null || GameManager.Instance == null ||
            GameManager.Instance.IsPaused)
        {
            return;
        }

        stationPrototypePreviouslySelectedObject = EventSystem.current != null
            ? EventSystem.current.currentSelectedGameObject
            : null;
        pauseMenuPanel?.SetActive(false);
        optionsMenuPanel?.SetActive(false);
        inventoryMenuUI?.HideForOtherModal();
        GameManager.Instance.PauseGame();
        AudioManager.Instance?.PauseMusic();
        SaveAndShowCursor();
        if (!shopMenuUI.Open(shopStation))
        {
            ResumeGame();
        }
    }

    /// <summary>Opens the workbench modal for the player in range and pauses gameplay.</summary>
    public void OpenWorkbenchMenu(WorkbenchStation workbenchStation)
    {
        if (!gameplaySceneActive || workbenchStation == null || workbenchMenuUI == null || GameManager.Instance == null ||
            GameManager.Instance.IsPaused)
        {
            return;
        }

        stationPrototypePreviouslySelectedObject = EventSystem.current != null
            ? EventSystem.current.currentSelectedGameObject
            : null;
        pauseMenuPanel?.SetActive(false);
        optionsMenuPanel?.SetActive(false);
        inventoryMenuUI?.HideForOtherModal();
        GameManager.Instance.PauseGame();
        AudioManager.Instance?.PauseMusic();
        SaveAndShowCursor();
        if (!workbenchMenuUI.Open(workbenchStation))
        {
            ResumeGame();
        }
    }

    private void OpenInventoryMenu(SafeRoomStash stash)
    {
        if ((shopMenuUI != null && shopMenuUI.IsOpen) ||
            (workbenchMenuUI != null && workbenchMenuUI.IsOpen) ||
            (stationPrototypePanel != null && stationPrototypePanel.activeSelf))
        {
            ResumeGame();
        }

        if (!gameplaySceneActive || inventoryMenuUI == null || GameManager.Instance == null)
        {
            return;
        }

        bool alreadyPausedByMenu =
            (pauseMenuPanel != null && pauseMenuPanel.activeSelf) ||
            (optionsMenuPanel != null && optionsMenuPanel.activeSelf);
        if (!alreadyPausedByMenu)
        {
            GameManager.Instance.PauseGame();
            AudioManager.Instance?.PauseMusic();
        }

        pauseMenuPanel?.SetActive(false);
        optionsMenuPanel?.SetActive(false);
        SaveAndShowCursor();
        bool opened = stash != null ? inventoryMenuUI.OpenStash(stash) : inventoryMenuUI.Open();
        if (!opened)
        {
            if (alreadyPausedByMenu)
            {
                pauseMenuPanel?.SetActive(true);
            }
            else
            {
                ResumeGame();
            }
        }
    }

    /// <summary>Opens a paused, non-transactional prototype menu for a shop or workbench station.</summary>
    public void OpenStationPrototype(string stationTitle, string prototypeMessage)
    {
        if (!gameplaySceneActive || GameManager.Instance == null || GameManager.Instance.IsPaused ||
            (stationPrototypePanel != null && stationPrototypePanel.activeSelf))
        {
            return;
        }

        stationPrototypePreviouslySelectedObject = EventSystem.current != null
            ? EventSystem.current.currentSelectedGameObject
            : null;
        inventoryMenuUI?.HideForOtherModal();
        pauseMenuPanel?.SetActive(false);
        optionsMenuPanel?.SetActive(false);
        GameManager.Instance.PauseGame();
        AudioManager.Instance?.PauseMusic();
        SaveAndShowCursor();
        BuildStationPrototypePanel();

        Transform card = stationPrototypePanel.transform.Find("Card");
        Text titleText = card != null ? card.Find("Title")?.GetComponent<Text>() : null;
        Text messageText = card != null ? card.Find("Message")?.GetComponent<Text>() : null;
        Text statusText = card != null ? card.Find("Prototype Status")?.GetComponent<Text>() : null;
        if (titleText != null)
        {
            titleText.text = string.IsNullOrWhiteSpace(stationTitle) ? "Station" : stationTitle;
        }

        if (messageText != null)
        {
            messageText.text = string.IsNullOrWhiteSpace(prototypeMessage)
                ? "This station is a prototype. No items or currency will be changed."
                : prototypeMessage;
        }

        if (statusText != null)
        {
            statusText.text = CreateStationPrototypeOptions(stationTitle);
        }

        stationPrototypePanel.SetActive(true);
        Button closeButton = card != null ? card.Find("Close Station Menu")?.GetComponent<Button>() : null;
        SelectSelectable(closeButton);
    }

    private static string CreateStationPrototypeOptions(string stationTitle)
    {
        if (!string.IsNullOrWhiteSpace(stationTitle) && stationTitle.IndexOf("shop", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "PROTOTYPE CATALOG\nPistol ammunition  —  Not available yet\nRifle ammunition  —  Not available yet\nWeapon supplies  —  Not available yet\n\nCurrency and buy/sell transactions are not enabled.";
        }

        return "PROTOTYPE SERVICES\nWeapon tuning  —  Not available yet\nMagazine work  —  Not available yet\nAttachment installation  —  Not available yet\n\nNo item will be consumed or modified.";
    }

    private void BuildStationPrototypePanel()
    {
        if (stationPrototypePanel != null)
        {
            return;
        }

        stationPrototypePanel = new GameObject("Station Prototype Menu", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        stationPrototypePanel.transform.SetParent(transform, false);
        RectTransform rootRect = stationPrototypePanel.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        Image backdrop = stationPrototypePanel.GetComponent<Image>();
        backdrop.color = new Color(0.01f, 0.014f, 0.02f, 0.86f);
        backdrop.raycastTarget = true;

        GameObject cardObject = new GameObject("Card", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cardObject.transform.SetParent(stationPrototypePanel.transform, false);
        RectTransform cardRect = cardObject.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.2f, 0.12f);
        cardRect.anchorMax = new Vector2(0.8f, 0.88f);
        cardRect.offsetMin = Vector2.zero;
        cardRect.offsetMax = Vector2.zero;
        cardObject.GetComponent<Image>().color = new Color(0.055f, 0.065f, 0.08f, 1f);

        Font stationFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        CreateStationLabel("Title", cardRect, stationFont, string.Empty, 34, TextAnchor.MiddleCenter,
            new Vector2(0.06f, 0.82f), new Vector2(0.94f, 0.97f));
        Text message = CreateStationLabel("Message", cardRect, stationFont, string.Empty, 19, TextAnchor.MiddleCenter,
            new Vector2(0.08f, 0.66f), new Vector2(0.92f, 0.82f));
        message.horizontalOverflow = HorizontalWrapMode.Wrap;
        Text status = CreateStationLabel("Prototype Status", cardRect, stationFont, string.Empty, 21, TextAnchor.UpperLeft,
            new Vector2(0.12f, 0.22f), new Vector2(0.88f, 0.62f));
        status.horizontalOverflow = HorizontalWrapMode.Wrap;
        CreateStationButton("Close Station Menu", cardRect, stationFont, "Close  /  Back",
            new Vector2(0.34f, 0.06f), new Vector2(0.66f, 0.17f), ResumeGame);
        stationPrototypePanel.SetActive(false);
    }

    private static Text CreateStationLabel(
        string objectName,
        Transform parent,
        Font font,
        string text,
        int fontSize,
        TextAnchor alignment,
        Vector2 anchorMin,
        Vector2 anchorMax)
    {
        GameObject labelObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelObject.transform.SetParent(parent, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = anchorMin;
        labelRect.anchorMax = anchorMax;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        Text label = labelObject.GetComponent<Text>();
        label.font = font;
        label.text = text;
        label.fontSize = fontSize;
        label.color = Color.white;
        label.alignment = alignment;
        label.raycastTarget = false;
        return label;
    }

    private Button CreateStationButton(
        string objectName,
        Transform parent,
        Font font,
        string label,
        Vector2 anchorMin,
        Vector2 anchorMax,
        UnityEngine.Events.UnityAction onClick)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = anchorMin;
        buttonRect.anchorMax = anchorMax;
        buttonRect.offsetMin = Vector2.zero;
        buttonRect.offsetMax = Vector2.zero;
        Image background = buttonObject.GetComponent<Image>();
        background.color = new Color(0.17f, 0.21f, 0.27f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = background;
        button.onClick.AddListener(onClick);
        Text buttonLabel = CreateStationLabel("Label", buttonRect, font, label, 20, TextAnchor.MiddleCenter,
            Vector2.zero, Vector2.one);
        buttonLabel.raycastTarget = false;
        return button;
    }

    private void SaveAndShowCursor()
    {
        if (!hasSavedCursorState)
        {
            previousCursorLockState = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            hasSavedCursorState = true;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void RestoreCursorState()
    {
        if (!hasSavedCursorState)
        {
            return;
        }

        Cursor.lockState = previousCursorLockState;
        Cursor.visible = previousCursorVisible;
        hasSavedCursorState = false;
    }

    #endregion


    #endregion

    #region Scene Availability and Input

    private bool gameplaySceneActive;
    private PlayerDeathMenuController playerDeathMenuController;
    private bool deathSequenceActive;

    private InputSystem_Actions inputActions;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        inputActions = new InputSystem_Actions();
        inputActions.Player.Enable();
        inventoryMenuUI = GetComponent<InventoryMenuUI>();
        playerDeathMenuController = GetComponent<PlayerDeathMenuController>();
        deathSequenceActive = playerDeathMenuController != null && playerDeathMenuController.IsDeathSequenceActive;
        shopMenuUI = GetComponent<ShopMenuUI>();
        workbenchMenuUI = GetComponent<WorkbenchMenuUI>();
        if (shopMenuUI == null)
        {
            shopMenuUI = gameObject.AddComponent<ShopMenuUI>();
        }

        if (workbenchMenuUI == null)
        {
            workbenchMenuUI = gameObject.AddComponent<WorkbenchMenuUI>();
        }

        ConfigureNavigation();
        UpdateSceneAvailability(SceneManager.GetActiveScene().name);
        CloseMenus();
    }

    private void OnEnable()
    {
        inputActions?.Player.Enable();
        SceneManager.sceneLoaded += HandleSceneLoaded;
        ItemPickupFeedbackUI.OpenInventoryRequested += OpenInventoryMenu;
        if (playerDeathMenuController != null)
        {
            playerDeathMenuController.DeathSequenceStateChanged += HandleDeathSequenceStateChanged;
            deathSequenceActive = playerDeathMenuController.IsDeathSequenceActive;
        }

        RegisterButtonListeners();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        ItemPickupFeedbackUI.OpenInventoryRequested -= OpenInventoryMenu;
        if (playerDeathMenuController != null)
        {
            playerDeathMenuController.DeathSequenceStateChanged -= HandleDeathSequenceStateChanged;
        }

        deathSequenceActive = false;
        UnregisterButtonListeners();
        inputActions?.Player.Disable();
        if (Instance == this)
        {
            ResumeGame();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        inputActions?.Dispose();
    }

    private void HandleDeathSequenceStateChanged(bool isActive)
    {
        deathSequenceActive = isActive;
    }

    private void Update()
    {
        if (SaveSlotMenu.BlocksInput) return;
        if (!gameplaySceneActive || inputActions == null || deathSequenceActive)
        {
            return;
        }

        if (pauseMenuPanel && pauseMenuPanel.activeSelf)
        {
            if (inputActions.Player.Pause.WasPressedThisFrame() ||
                Gamepad.current?.buttonEast.wasPressedThisFrame == true ||
                Mouse.current?.rightButton.wasPressedThisFrame == true)
            {
                if (exitDialog && exitDialog.activeSelf) CancelExit();
                else ResumeGame();
                return;
            }
            if (exitDialog && exitDialog.activeSelf) return;
        }

        if ((shopMenuUI != null && shopMenuUI.IsOpen) ||
            (workbenchMenuUI != null && workbenchMenuUI.IsOpen))
        {
            if (inputActions.Player.Pause.WasPressedThisFrame())
            {
                ResumeGame();
                return;
            }

            if (inputActions.Player.OpenInventory.WasPressedThisFrame())
            {
                ResumeGame();
                OpenInventoryMenu();
            }

            return;
        }

        if (stationPrototypePanel != null && stationPrototypePanel.activeSelf)
        {
            if (inputActions.Player.Pause.WasPressedThisFrame())
            {
                ResumeGame();
                return;
            }

            if (inputActions.Player.OpenInventory.WasPressedThisFrame())
            {
                ResumeGame();
                OpenInventoryMenu();
            }

            return;
        }

        if (inputActions.Player.Pause.WasPressedThisFrame())
        {
            if (inventoryMenuUI != null && inventoryMenuUI.IsOptionsTabActive)
            {
                inventoryMenuUI.ReturnToItemsTab();
            }
            else
            {
                TogglePauseMenu();
            }

            return;
        }

        if (inputActions.Player.OpenInventory.WasPressedThisFrame())
        {
            if (inventoryMenuUI != null && inventoryMenuUI.IsOpen)
            {
                ResumeGame();
            }
            else
            {
                OpenInventoryMenu();
            }
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        UpdateSceneAvailability(scene.name);
        CloseMenus();
        ConfigureNavigation();
    }

    private void UpdateSceneAvailability(string sceneName)
    {
        gameplaySceneActive = SceneManagement.Instance == null
            ? !string.Equals(sceneName, "Bootstrap", StringComparison.OrdinalIgnoreCase)
            : SceneManagement.Instance.IsGameplayScene(sceneName);
        if (!gameplaySceneActive)
        {
            GameManager.Instance?.ResumeGame();
            AudioManager.Instance?.ResumeMusic();
        }
    }

    private void RegisterButtonListeners()
    {
        resumeButton?.onClick.RemoveListener(ResumeGame);
        resumeButton?.onClick.AddListener(ResumeGame);
        optionsButton?.onClick.RemoveListener(OpenOptions);
        optionsButton?.onClick.AddListener(OpenOptions);
        mainMenuButton?.onClick.RemoveListener(LoadMainMenu);
        mainMenuButton?.onClick.AddListener(LoadMainMenu);
        quitButton?.onClick.RemoveListener(QuitGame);
        quitButton?.onClick.AddListener(QuitGame);
        optionsBackButton?.onClick.RemoveListener(CloseOptions);
        optionsBackButton?.onClick.AddListener(CloseOptions);
        RegisterAudioSliderListeners();
    }

    private void UnregisterButtonListeners()
    {
        resumeButton?.onClick.RemoveListener(ResumeGame);
        optionsButton?.onClick.RemoveListener(OpenOptions);
        mainMenuButton?.onClick.RemoveListener(LoadMainMenu);
        quitButton?.onClick.RemoveListener(QuitGame);
        optionsBackButton?.onClick.RemoveListener(CloseOptions);
        UnregisterAudioSliderListeners();
    }

    private void CloseMenus()
    {
        inventoryMenuUI?.Close();
        shopMenuUI?.CloseFromOwner();
        workbenchMenuUI?.CloseFromOwner();
        if (stationPrototypePanel != null)
        {
            stationPrototypePanel.SetActive(false);
        }

        pauseMenuPanel?.SetActive(false);
        optionsMenuPanel?.SetActive(false);
        if (stationPrototypePreviouslySelectedObject != null && stationPrototypePreviouslySelectedObject.activeInHierarchy)
        {
            EventSystem.current?.SetSelectedGameObject(stationPrototypePreviouslySelectedObject);
        }
        else
        {
            EventSystem.current?.SetSelectedGameObject(null);
        }

        stationPrototypePreviouslySelectedObject = null;
        RestoreCursorState();
    }

    private static void SelectSelectable(Selectable selectable)
    {
        if (EventSystem.current != null && selectable != null && selectable.IsActive() && selectable.IsInteractable())
        {
            EventSystem.current.SetSelectedGameObject(selectable.gameObject);
        }
    }

    private void ConfigureNavigation()
    {
        ConfigureVerticalNavigation(resumeButton, optionsButton, null);
        ConfigureVerticalNavigation(optionsButton, mainMenuButton, resumeButton);
        ConfigureVerticalNavigation(mainMenuButton, quitButton, optionsButton);
        ConfigureVerticalNavigation(quitButton, null, mainMenuButton);

        if (optionsControls == null || optionsControls.Length == 0)
        {
            optionsControls = optionsMenuPanel != null
                ? optionsMenuPanel.GetComponentsInChildren<Selectable>(true)
                : Array.Empty<Selectable>();
        }

        List<Selectable> navigableOptions = new List<Selectable>();
        foreach (Selectable control in optionsControls)
        {
            if (control != null && control != optionsBackButton)
            {
                navigableOptions.Add(control);
            }
        }

        for (int index = 0; index < navigableOptions.Count; index++)
        {
            Selectable up = index > 0 ? navigableOptions[index - 1] : null;
            Selectable down = index + 1 < navigableOptions.Count ? navigableOptions[index + 1] : optionsBackButton;
            ConfigureVerticalNavigation(navigableOptions[index], down, up);
        }

        Selectable lastOption = navigableOptions.Count > 0
            ? navigableOptions[navigableOptions.Count - 1]
            : optionsFirstSelectedControl != null ? optionsFirstSelectedControl : optionsFirstSelectedButton;
        ConfigureVerticalNavigation(optionsBackButton, null, lastOption);
    }

    private static void ConfigureVerticalNavigation(Selectable selectable, Selectable down, Selectable up)
    {
        if (selectable == null)
        {
            return;
        }

        selectable.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            wrapAround = false,
            selectOnUp = up,
            selectOnDown = down,
            selectOnLeft = null,
            selectOnRight = null
        };
    }

    private void RegisterAudioSliderListeners()
    {
        masterVolumeSlider?.onValueChanged.RemoveListener(SetMasterVolume);
        musicVolumeSlider?.onValueChanged.RemoveListener(SetMusicVolume);
        sfxVolumeSlider?.onValueChanged.RemoveListener(SetSFXVolume);

        masterVolumeSlider?.onValueChanged.AddListener(SetMasterVolume);
        musicVolumeSlider?.onValueChanged.AddListener(SetMusicVolume);
        sfxVolumeSlider?.onValueChanged.AddListener(SetSFXVolume);
    }

    private void UnregisterAudioSliderListeners()
    {
        masterVolumeSlider?.onValueChanged.RemoveListener(SetMasterVolume);
        musicVolumeSlider?.onValueChanged.RemoveListener(SetMusicVolume);
        sfxVolumeSlider?.onValueChanged.RemoveListener(SetSFXVolume);
    }

    private void SyncAudioSliders()
    {
        if (AudioManager.Instance == null)
        {
            return;
        }

        masterVolumeSlider?.SetValueWithoutNotify(AudioManager.Instance.MasterVolume);
        musicVolumeSlider?.SetValueWithoutNotify(AudioManager.Instance.MusicVolume);
        sfxVolumeSlider?.SetValueWithoutNotify(AudioManager.Instance.SFXVolume);
    }

    private static void SetMasterVolume(float value)
    {
        AudioManager.Instance?.SetMasterVolume(value);
    }

    private static void SetMusicVolume(float value)
    {
        AudioManager.Instance?.SetMusicVolume(value);
    }

    private static void SetSFXVolume(float value)
    {
        AudioManager.Instance?.SetSFXVolume(value);
    }

    #endregion
}
