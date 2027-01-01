using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Controls the title screen and opens the shared save browser.
/// </summary>
public class MainMenuManager : MonoBehaviour
{

    [Header("Menu Buttons")]
    [SerializeField] private Button firstSelectedButton;
    [SerializeField] private Button newGameButton;
    [SerializeField] private Button loadGameButton;
    [SerializeField] private Button optionsButton;
    [SerializeField] private Button creditsButton;
    [SerializeField] private Button quitButton;

    [Header("Authored Save Slots UI")]
    [SerializeField] private GameObject saveSlotsCanvas;
    private void Start()
    {
        if (saveSlotsCanvas) saveSlotsCanvas.SetActive(false);
        StyleTitleScreen();
        SelectFirstButton();

        newGameButton?.onClick.AddListener(StartNewGame);
        loadGameButton?.onClick.AddListener(LoadGame);
        optionsButton?.onClick.AddListener(OpenOptionsMenu);
        creditsButton?.onClick.AddListener(OpenCredits);
        quitButton?.onClick.AddListener(QuitGame);
    }

    private void OnDestroy()
    {
        newGameButton?.onClick.RemoveListener(StartNewGame);
        loadGameButton?.onClick.RemoveListener(LoadGame);
        optionsButton?.onClick.RemoveListener(OpenOptionsMenu);
        creditsButton?.onClick.RemoveListener(OpenCredits);
        quitButton?.onClick.RemoveListener(QuitGame);

    }

    /// <summary>Starts a fresh session without writing a slot.</summary>
    public void StartNewGame()
    {
        if (SceneManagement.Instance == null)
        {
            Debug.LogError("MainMenuManager: SceneManagement is not available.", this);
            return;
        }

        SaveSlotMenu.Open(null, null, startNewGame: true);
    }

    public void LoadGame() => SaveSlotMenu.Open(null, null);

    public void OpenOptionsMenu()
    {
        Debug.Log("MainMenuManager: Options menu is not implemented yet.", this);
    }

    /// <summary>Loads the dedicated non-gameplay Credits scene.</summary>
    public void OpenCredits()
    {
        if (SceneManagement.Instance == null)
        {
            Debug.LogError("MainMenuManager: SceneManagement is not available.", this);
            return;
        }

        SceneManagement.Instance.LoadScene("Credits");
    }

    /// <summary>Quits the running application or exits Play Mode in the Unity Editor.</summary>
    public void QuitGame()
    {
        SceneManagement.Instance?.QuitGame();
    }

    private void SelectFirstButton()
    {
        EventSystem.current?.SetSelectedGameObject(firstSelectedButton != null ? firstSelectedButton.gameObject : null);
    }


    private void StyleTitleScreen()
    {
        var theme = Resources.Load<InventoryTheme>("InventoryTheme");
        if (!theme || !newGameButton) return;
        var panel = (RectTransform)newGameButton.transform.parent;
        var scaler = panel.GetComponentInParent<CanvasScaler>();
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        Image Art(Transform parent, Sprite sprite, string label, float x, float y, float w, float h)
        {
            var image = new GameObject(label, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.rectTransform.sizeDelta = new Vector2(w, h);
            image.rectTransform.anchoredPosition = new Vector2(x, y);
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        void Label(Transform parent, string value, float y, float width, int size, Color color)
        {
            var label = new GameObject(value, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            label.rectTransform.sizeDelta = new Vector2(width, size * 1.4f);
            label.rectTransform.anchoredPosition = new Vector2(0, y);
            label.font = theme.bold;
            label.fontSize = size;
            label.text = value;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
        }

        var desk = Art(panel.parent, theme.backgroundDesk, "Desk", 0, 0, 0, 0);
        desk.transform.SetAsFirstSibling();
        desk.rectTransform.anchorMin = Vector2.zero;
        desk.rectTransform.anchorMax = Vector2.one;
        desk.color = new Color(.62f,.62f,.66f);
        var page = Art(desk.transform, theme.notebookJournal, "Case file", -264, 0, 468, 554);
        page.transform.localRotation = Quaternion.Euler(0, 0, 5);
        var ink = new Color(.16f,.10f,.085f);
        Label(page.transform, "INVESTIGATION FILE", 173, 370, 21, ink);
        Art(page.transform, theme.notebookRule, "Rule", 0, 141, 344, 4);
        Label(page.transform, "OTOK", 54, 405, 106, ink);
        Label(page.transform, "Missing persons", -30, 365, 28, ink);
        var stamp = Art(page.transform, theme.notebookStamp, "Status", 22, -146, 242, 70);
        stamp.transform.localRotation = Quaternion.Euler(0, 0, -13);
        Label(stamp.transform, "UNSOLVED", 0, 220, 29, new Color(.55f,.08f,.055f));
        Art(page.transform, theme.notebookClip, "Clip", 165, 232, 44, 104);

        panel.anchoredPosition = new Vector2(276, 0);
        panel.sizeDelta = new Vector2(390, 410);
        panel.GetComponent<Image>().enabled = false;
        panel.GetComponent<VerticalLayoutGroup>().spacing = 12;
        var paper = new Color(1f,.91f,.74f);
        foreach (var button in new[] {newGameButton, loadGameButton, optionsButton, creditsButton, quitButton})
        {
            if (!button) continue;
            var old = button.GetComponentInChildren<Text>();
            old.enabled = false;
            button.image.rectTransform.sizeDelta = new Vector2(370, 68);
            button.image.sprite = theme.controlsNormal;
            button.image.type = Image.Type.Simple;
            button.image.color = Color.white;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                selectedSprite = theme.controlsFocus, highlightedSprite = theme.controlsFocus,
                pressedSprite = theme.controlsPressed, disabledSprite = theme.controlsDisabled
            };
            Label(button.transform, old.text, 0, 330, 25, paper);
        }
    }
}
