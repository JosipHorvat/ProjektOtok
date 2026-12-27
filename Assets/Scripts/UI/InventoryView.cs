using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

public sealed class InventoryView : MonoBehaviour
{
    public Button[] tabs;
    public GameObject[] panels;
    public GameObject preview;
    public GameObject menuRoot;
    public Text comparisonText;
    public Text selectedItemNameText;
    public Text selectedItemCategoryText;
    public Text selectedItemDescriptionText;
    public RectTransform table;
    public Text[] values;
    public Text[] labels;
    public Image placement;
    public Text inventoryStatusText;
    public Text keyItemsHeadingText;
    public Text keyItemDetailText;
    public RectTransform legend;
    public Text actionPopupHeadingText;
    public Text masterVolumeValueText;
    public Text musicVolumeValueText;
    public Text sfxVolumeValueText;
    public Slider masterVolumeSlider;
    public Slider musicVolumeSlider;
    public Slider sfxVolumeSlider;
    public RectTransform gridContentTransform;
    public RectTransform gridScrollRootTransform;
    public RectTransform comparisonPanel;
    public RectTransform comparisonContentTransform;
    public RectTransform carryGridPanel;
    public RectTransform selectedItemPanel;
    public RectTransform stashPanel;
    public RectTransform stashContentTransform;
    public ScrollRect gridScrollRect;
    public ScrollRect stashScrollRect;
    public ScrollRect comparisonScrollRect;
    public GameObject actionPopupRoot;
    public RectTransform actionPopupRect;
    public RectTransform actionPopupListTransform;
    public RectTransform window;
    public RectTransform caseTop;
    public RectTransform caseBottom;
    public RectTransform vitals;
    public RectTransform heart;
    public RectTransform trace;
    public Image caseBody;
    public Image journalIcon;
    public Image stamp;
    public Image healthFill;
    public Text previousHint;
    public Text nextHint;
    public Text healthValue;

    [ContextMenu("Preview next tab")]
    private void NextTab()
    {
        if (Application.isPlaying) return;
        int next = (System.Array.FindIndex(panels, panel => panel.activeSelf) + 1) % panels.Length;
        for (int i = 0; i < panels.Length; i++)
            panels[i].SetActive(i == next);
    }
}
