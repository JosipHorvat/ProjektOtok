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
            float start = .5f + width * (i - hints.Count * .5f);
            SetStretch(group, new Vector2(start, 0), new Vector2(start + width, 1), Vector2.zero);
            var hint = hints[i];
            bool round = gamepad && hint.key.Length == 1;
            bool symbol = hint.key == "Mouse" || hint.key == "D-pad";
            Paint(badge, hint.key == "Mouse" ? theme.inputMouseLeft :
                hint.key == "D-pad" ? theme.inputDpad : round ? theme.inputPad : theme.inputKey);
            badge.preserveAspect = symbol || round;
            bool cluster = !gamepad && (hint.key == "WASD" || hint.key.Contains("/"));
            badge.enabled = !cluster;
            key.gameObject.SetActive(!cluster);
            for (int j = 1; j < badge.transform.childCount; j++)
                badge.transform.GetChild(j).gameObject.SetActive(false);
            if (cluster)
            {
                string[] buttons = hint.key switch
                {
                    "WASD" => new[] { "W", "A", "S", "D" },
                    "Up/Down" => new[] { "↑", "↓" },
                    "Left/Right" => new[] { "←", "→" },
                    _ => new[] { "Q", "E" }
                };
                for (int j = 0; j < buttons.Length; j++)
                {
                    float x = (float)j / buttons.Length;
                    float end = (float)(j+1) / buttons.Length;
                    if (badge.transform.childCount <= j+1)
                    {
                        var cap = Art("Keycap", badge.transform, theme.inputKey, x, 0, end, 1);
                        cap.pixelsPerUnitMultiplier = 2;
                        var glyph = CreateLabel("Glyph", cap.transform, "", 15, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
                        glyph.color = Ink;
                        glyph.font = theme.bold;
                    }
                    var part = (RectTransform)badge.transform.GetChild(j+1);
                    part.gameObject.SetActive(true);
                    SetStretch(part, new Vector2(x, .05f), new Vector2(end, .95f), Vector2.zero);
                    var glyphLabel = part.GetComponentInChildren<TextMeshProUGUI>();
                    bool vertical = hint.key == "Up/Down";
                    bool arrow = vertical || hint.key == "Left/Right";
                    glyphLabel.text = arrow ? ">" : buttons[j];
                    glyphLabel.rectTransform.localRotation = Quaternion.Euler(0, 0,
                        arrow ? (vertical ? 90 : 180) + j * 180 : 0);
                }
            }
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

    [Header("Inventory motion")]
    [SerializeField, Range(.05f, .5f)] private float openingDuration = .32f;
    [SerializeField, Range(.05f, .5f)] private float closingDuration = .17f;
    [SerializeField, Range(0, 120)] private float liftDistance = 48f;

    private CanvasGroup menuGroup;
    private RectTransform contentHost, highlightedTile;
    private Image selectionFrame;
    private Vector2 restingPosition;
    private float focusTime, progress;
    private bool transitionActive;
    private float itemBeat = -1, popupBeat = -1;

    // Cross zero once, then settle exactly at rest.
    private static float SpringOffset(float phase)
    {
        float t = Mathf.Clamp01(phase);
        return (1 - t) * (1 - t) * (1 - 4.5f * t);
    }

    private static void PosePanel(RectTransform panel, float offset, float angle)
    {
        panel.localScale = Vector3.one * (1 - .13f * offset);
        panel.localRotation = Quaternion.Euler(0, 0, angle * offset);
    }

    private Transform transferIcon;
    private float transferTime;

    private void PulseTransfer(GameObject target)
    {
        if (transferIcon) transferIcon.localScale = Vector3.one;
        transferIcon = target ? target.transform.Find("Icon") : null;
        transferTime = Time.unscaledTime;
    }

    private void AnimateItemFeedback()
    {
        float now = Time.unscaledTime;
        if (transferIcon)
        {
            float phase = (now - transferTime) / .25f;
            transferIcon.localScale = Vector3.one * (1f - .32f * SpringOffset(phase));
            if (phase >= 1) transferIcon = null;
        }
        if (itemBeat >= 0)
        {
            float age = now - itemBeat;
            journalIcon.rectTransform.localScale = Vector3.one * (1 - .25f * SpringOffset(age / .23f));
            stamp.rectTransform.localScale = Vector3.one * (1 + .21f * SpringOffset((age - .055f) / .16f));
            if (age >= .23f) itemBeat = -1;
        }
        if (popupBeat >= 0)
        {
            float age = now - popupBeat;
            actionPopupRect.localScale = Vector3.one * (1 - .18f * SpringOffset(age / .17f));
            if (age >= .17f) popupBeat = -1;
        }
    }

    private void BeginReveal()
    {
        menuRoot.SetActive(true);
        menuGroup.interactable = menuGroup.blocksRaycasts = true;
        transitionActive = true;
        AdvanceTransition(0);
    }

    private void BeginDismissal()
    {
        menuGroup.interactable = menuGroup.blocksRaycasts = false;
        transitionActive = true;
        if (!isActiveAndEnabled || progress <= 0) HideImmediately();
    }

    private void HideImmediately()
    {
        transitionActive = false;
        progress = 0;
        menuGroup.alpha = 0;
        contentHost.anchoredPosition = restingPosition;
        menuRoot.SetActive(false);
    }

    private void OnDisable()
    {
        if (!isOpen && transitionActive && menuRoot) HideImmediately();
    }

    private void AdvanceTransition(float delta)
    {
        // A single reversible track keeps rapid Tab presses continuous while paused.
        float duration = isOpen ? openingDuration : closingDuration;
        progress = Mathf.MoveTowards(progress, isOpen ? 1 : 0, delta / Mathf.Max(.01f, duration));
        menuGroup.alpha = Mathf.SmoothStep(0, 1, progress * 1.35f);
        float remaining = 1 - progress;
        float lift = remaining * remaining * (1.25f - 2.25f * remaining);
        contentHost.anchoredPosition = restingPosition + Vector2.up * (liftDistance * lift);
        PosePanel(carryGridPanel, SpringOffset(progress / .85f), -3f);
        if (stashLayout && stashDetails)
        {
            PosePanel(stashPanel, SpringOffset(progress / .82f), 1.5f);
            PosePanel(stashDetails.rectTransform, SpringOffset((progress - .18f) / .82f), 1f);
            stashHint.alpha = Mathf.SmoothStep(0, 1, (progress - .18f) / .62f);
        }
        else PosePanel(selectedItemPanel, SpringOffset((progress - .15f) / .85f), 4f);
        if (isActionPopupOpen) PositionItemActionPopup();
        if (!isOpen && progress <= 0) HideImmediately();
        else if (isOpen && progress >= 1) transitionActive = false;
    }

    private void FitWindow()
    {
        Vector2 size = ((RectTransform)menuRoot.transform).rect.size;
        float scale = Mathf.Min(size.x / window.sizeDelta.x, size.y / window.sizeDelta.y);
        if (scale <= 0) return;
        window.localScale = Vector3.one * scale;
        float bleed = Mathf.Max(0, size.x / scale - window.sizeDelta.x);
        float edge = Mathf.Max(0, size.y / scale - window.sizeDelta.y) * .5f;
        for (int i = 0; i < 2; i++)
        {
            var bar = (RectTransform)(i == 0 ? legend.parent : tabButtons[0].transform.parent);
            bar.sizeDelta = new Vector2(bleed + 2, 0);
            bar.anchoredPosition = new Vector2(0, bar == legend.parent ? -edge : edge);
        }
    }

    private void LayoutCase(int columns, int rows)
    {
        // The case has two 0.4-cell side rails, a one-cell lid and a 1.5-cell base.
        float cap = Mathf.Min(carryGridPanel.rect.width / (columns + .8f),
            carryGridPanel.rect.height / (rows + 2.5f));
        float outer = (columns + .8f) * cap;
        cellWidth = cellHeight = cap;
        float width = columns * cellWidth;
        float height = rows * cellHeight;
        void Place(RectTransform part, float y, float w, float h)
        {
            part.anchorMin = part.anchorMax = part.pivot = new Vector2(.5f, 1);
            part.sizeDelta = new Vector2(w, h);
            part.anchoredPosition = new Vector2(0, -y);
        }

        Place(caseTop, 0, outer, cap);
        Place(caseBody.rectTransform, cap, outer, height);
        caseBody.pixelsPerUnitMultiplier = theme.caseRow.rect.width / outer;
        Place(caseBottom, cap + height, outer, cap * 1.5f);
        Place(gridScrollRootTransform, cap, width, height);
    }

    private void UpdateVitals()
    {
        vitals.gameObject.SetActive(!isStashMode && playerHealth != null);
        if (isStashMode || !playerHealth) return;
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

        PlayerHealthPulse.Advance(heart, trace, ref beat, fraction, Time.unscaledDeltaTime);
    }
}
