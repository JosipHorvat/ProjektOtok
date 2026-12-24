using TMPro;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class InventoryMenuUI
{
    private static readonly Color Ink = new Color32(55, 33, 25, 255);
    private RectTransform window, caseTop, caseBottom, vitals, heart, trace;
    private Image caseBody, journalIcon, stamp, healthFill;
    private TextMeshProUGUI previousHint, nextHint, healthValue;
    private PlayerHealth playerHealth;
    private float beat;
    private int shownHealth = -1, shownMaximum = -1;
    private readonly List<(Image badge, TextMeshProUGUI key, TextMeshProUGUI action)> hintViews = new();

    private void ShowHints(List<(string key, string action)> hints, bool gamepad)
    {
        while (hintViews.Count < hints.Count)
        {
            var group = CreateRect("Hint", legend, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var badge = Art("Input", group, theme.inputKey, .02f, .14f, .42f, .86f);
            var key = CreateLabel("Key", badge.transform, "", 16, TextAnchor.MiddleCenter,
                new Vector2(.07f, .04f), new Vector2(.93f, .96f));
            var action = CreateLabel("Action", group, "", 18, TextAnchor.MiddleLeft,
                new Vector2(.46f, .06f), new Vector2(.99f, .94f));
            action.font = theme.bold;
            hintViews.Add((badge, key, action));
        }

        float width = Mathf.Min(.21f, 1f / hints.Count);
        for (int i = 0; i < hintViews.Count; i++)
        {
            var (badge, key, action) = hintViews[i];
            var group = (RectTransform)badge.transform.parent;
            group.gameObject.SetActive(i < hints.Count);
            if (i >= hints.Count) continue;
            float start = 1 - width * (hints.Count - i);
            SetStretch(group, new Vector2(start, 0), new Vector2(start + width, 1), Vector2.zero);
            var hint = hints[i];
            bool round = gamepad && hint.key.Length == 1;
            bool symbol = hint.key == "Mouse" || hint.key == "D-pad";
            Paint(badge, hint.key == "Mouse" ? theme.inputMouseLeft :
                hint.key == "D-pad" ? theme.inputDpad : round ? theme.inputPad : theme.inputKey);
            badge.preserveAspect = symbol || round;
            key.text = symbol ? "" : hint.key;
            key.color = round ? TextColor : Ink;
            action.text = hint.action;
        }
    }

    private static void Paint(Image image, Sprite sprite)
    {
        image.sprite = sprite;
        image.color = Color.white;
        image.type = sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
    }

    private Image Art(string title, Transform parent, Sprite sprite, float left, float bottom, float right, float top)
    {
        var rect = CreateRect(title, parent, new Vector2(left, bottom), new Vector2(right, top), Vector2.zero, Vector2.zero);
        var image = rect.gameObject.AddComponent<Image>();
        if (sprite) Paint(image, sprite);
        image.raycastTarget = false;
        return image;
    }

    private TextMeshProUGUI Shortcut(Transform parent, float start)
    {
        var key = Art("Shoulder", parent, theme.inputKey, start, .21f, start + .055f, .79f);
        var label = CreateLabel("Key", key.transform, "", 20, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
        label.color = Ink;
        return label;
    }

    private void FitWindow()
    {
        Vector2 size = ((RectTransform)menuRoot.transform).rect.size;
        float scale = Mathf.Min(size.x / window.sizeDelta.x, size.y / window.sizeDelta.y);
        if (scale > 0 && !Mathf.Approximately(window.localScale.x, scale))
            window.localScale = Vector3.one * scale;
    }

    private void LayoutCase(int columns, int rows)
    {
        // Reserve room for the largest case so upgrades never shrink the items.
        gridCellSize = Mathf.Floor(Mathf.Min(carryGridPanel.rect.width / (columns + .8f),
            carryGridPanel.rect.height / (Mathf.Max(rows, ItemInventory.MaximumCaseHeight) + 2.5f)));
        gridCellSize = Mathf.Max(1f, gridCellSize);
        float width = columns * gridCellSize;
        float height = rows * gridCellSize;
        float outer = width + .8f * gridCellSize;
        void Place(RectTransform part, float y, float w, float h)
        {
            part.anchorMin = part.anchorMax = part.pivot = new Vector2(.5f, 1);
            part.sizeDelta = new Vector2(w, h);
            part.anchoredPosition = new Vector2(0, -y);
        }

        Place(caseTop, 0, outer, gridCellSize);
        Place(caseBody.rectTransform, gridCellSize, outer, height);
        caseBody.pixelsPerUnitMultiplier = theme.caseRow.rect.height / gridCellSize;
        Place(caseBottom, gridCellSize + height, outer, gridCellSize * 1.5f);
        Place(gridScrollRootTransform, gridCellSize, width, height);
    }

    private void BuildJournal(Transform parent)
    {
        Paint(selectedItemPanel.GetComponent<Image>(), theme.notebookJournal);
        var clip = Art("Clip", selectedItemPanel, theme.notebookClip, .80f, .87f, .90f, 1.025f);
        clip.preserveAspect = true;
        TextMeshProUGUI Field(string name, int size, float left, float bottom, float right, float top)
        {
            var text = CreateLabel(name, selectedItemPanel, "", size, TextAnchor.UpperLeft,
                new Vector2(left, bottom), new Vector2(right, top));
            text.color = Ink;
            return text;
        }

        selectedItemNameText = Field("Item", 31, .144f, .795f, .63f, .904f);
        selectedItemNameText.alignment = TextAlignmentOptions.MidlineLeft;
        stamp = Art("Category stamp", selectedItemPanel, theme.notebookStamp, .636f, .793f, .883f, .863f);
        stamp.rectTransform.localRotation = Quaternion.Euler(0, 0, 5);
        selectedItemCategoryText = CreateLabel("Category", stamp.transform, "", 18, TextAnchor.MiddleCenter,
            new Vector2(.07f, .1f), new Vector2(.93f, .9f));
        selectedItemCategoryText.font = theme.bold;
        Art("Title rule", selectedItemPanel, theme.notebookRule, .14f, .783f, .62f, .789f);
        journalIcon = Art("Evidence", selectedItemPanel, null, .22f, .565f, .78f, .766f);
        journalIcon.preserveAspect = true;
        selectedItemDescriptionText = Field("Description", 19, .145f, .423f, .88f, .55f);
        selectedItemDescriptionText.font = theme.regular;
        Art("Notes rule", selectedItemPanel, theme.notebookRule, .143f, .411f, .88f, .416f);
        selectedItemStatsText = Field("Notes", 17, .145f, .115f, .88f, .399f);
        selectedItemStatsText.font = theme.regular;

        vitals = Art("Health", parent, theme.healthFrame, .56f, .897f, .975f, .99f).rectTransform;
        var icon = Art("Heart", vitals, theme.healthHeart, .02f, .17f, .131f, .83f);
        icon.preserveAspect = true;
        heart = icon.rectTransform;
        healthFill = Art("Current health", vitals, theme.healthFill, .15f, .29f, .76f, .71f);
        healthFill.type = Image.Type.Filled;
        healthFill.fillMethod = Image.FillMethod.Horizontal;
        var mask = CreateRect("ECG viewport", vitals, new Vector2(.15f,.14f), new Vector2(.76f,.86f), Vector2.zero, Vector2.zero);
        mask.gameObject.AddComponent<RectMask2D>();
        trace = CreateRect("ECG", mask, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Art("Pulse", trace, theme.healthPulse, 0, 0, 1, 1);
        Art("Repeat", trace, theme.healthPulse, 1, 0, 2, 1);
        healthValue = CreateLabel("Health value", vitals, "", 21, TextAnchor.MiddleCenter,
            new Vector2(.77f, .13f), new Vector2(.967f, .87f));
    }

    private void UpdateVitals()
    {
        vitals.gameObject.SetActive(playerHealth != null);
        if (!playerHealth) return;
        float current = playerHealth.CurrentHealth;
        float maximum = playerHealth.MaximumHealth;
        float fraction = Mathf.Clamp01(current / Mathf.Max(1, maximum));
        healthFill.fillAmount = fraction;
        if (shownHealth != Mathf.CeilToInt(current) || shownMaximum != Mathf.CeilToInt(maximum))
        {
            shownHealth = Mathf.CeilToInt(current);
            shownMaximum = Mathf.CeilToInt(maximum);
            healthValue.text = $"{shownHealth} / {shownMaximum}";
        }

        if (current > 0)
            beat = Mathf.Repeat(beat + Time.unscaledDeltaTime * Mathf.Lerp(1.95f, 1.05f, fraction), 2f);
        float phase = Mathf.Repeat(beat, 1f);
        float thump = Mathf.Max(0, 1 - Mathf.Abs(phase - .10f) * 10)
                    + Mathf.Max(0, .55f - Mathf.Abs(phase - .30f) * 6);
        heart.localScale = Vector3.one * (current > 0 ? 1 + .15f * thump : 1);
        trace.anchoredPosition = new Vector2(-.5f * beat * trace.rect.width, 0);
        trace.localScale = new Vector3(1, current > 0 ? 1 : .05f, 1);
    }
}
