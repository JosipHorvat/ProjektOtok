using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

[System.Serializable]
public struct InteractionHint
{
    public bool showIcon;
    public Vector2 offset;

    public InteractionHint(float height)
    {
        showIcon = true;
        offset = Vector2.up * height;
    }
}

/// <summary>One view per active scene. Candidates register in Update, then one action wins in LateUpdate.</summary>
[DisallowMultipleComponent]
public sealed class DeviceInteractionPromptUI : MonoBehaviour
{
    private static DeviceInteractionPromptUI shared;
    private MonoBehaviour candidate;
    private Player player;
    private float distance;
    private int frame = -1;
    private InteractionHint hint;
    private Vector3 anchor;

    public static void Offer(MonoBehaviour source, Player actor, InteractionHint settings, Transform origin = null)
    {
        if (!actor || !actor.isActiveAndEnabled || !actor.InputReader || actor.IsOnLadder ||
            Time.timeScale <= 0 || (GameManager.Instance && GameManager.Instance.IsGameplayInputLocked)) return;

        if (!shared)
        {
            var prefab = Resources.Load<GameObject>("InteractionIcon");
            if (!prefab || !prefab.TryGetComponent<DeviceInteractionPromptUI>(out var view))
            {
                Debug.LogError("Missing Resources/InteractionIcon prefab or prompt component.");
                return;
            }
            shared = Instantiate(view);
        }

        Vector3 position = origin ? origin.position : source.transform.position;
        float d = ((Vector2)(actor.transform.position - position)).sqrMagnitude;
        if (shared.frame == Time.frameCount && d >= shared.distance) return;
        shared.frame = Time.frameCount;
        shared.candidate = source;
        shared.player = actor;
        shared.distance = d;
        shared.hint = settings;
        shared.anchor = position;
    }

    private void LateUpdate()
    {
        if (shared != this) return;
        if (frame != Time.frameCount || !candidate || !candidate.isActiveAndEnabled || !player ||
            Time.timeScale <= 0 || (GameManager.Instance && GameManager.Instance.IsGameplayInputLocked))
        {
            if (isVisible) Hide();
            return;
        }

        transform.position = anchor + (Vector3)hint.offset;
        if (hint.showIcon && !isVisible) Show();
        else if (!hint.showIcon && isVisible) Hide();

        if (player.InputReader.InteractPressedThisFrame && candidate is IInteractable target)
        {
            target.Interact();
            if (isVisible && (!candidate || !candidate.isActiveAndEnabled || Time.timeScale <= 0))
                HideImmediately();
        }
    }

    [Header("Device Icons")]
    [SerializeField] private Sprite keyboardIcon;
    [SerializeField] private Sprite gamepadIcon;
    [SerializeField] private SpriteRenderer promptRenderer;

    [Header("Animation")]
    [SerializeField, Min(0f)] private float showDuration = 0.22f;
    [SerializeField, Min(0f)] private float hideDuration = 0.16f;
    [SerializeField, Range(1f, 1.3f)] private float showOvershoot = 1.08f;
    [SerializeField, Range(0.01f, 1f)] private float hiddenScale = 0.78f;

    private const float FadePortion = 0.8f;
    private const float IconWorldSize = .32f;

    private Sequence promptTween;
    private float iconScale = 1f;
    private Color visibleColor;
    private Sprite selectedIcon;
    private bool isVisible;
    private bool showingGamepadIcon;

    /// <summary>Gets whether this prompt is currently visible or animating.</summary>
    public bool IsVisible => isVisible;

    private void Awake()
    {
        promptRenderer.drawMode = SpriteDrawMode.Sliced;
        visibleColor = promptRenderer.color;
        HideImmediately();
    }

    private void Update()
    {
        if (isVisible)
        {
            RefreshDeviceIcon();
        }
    }

    private void SetIconScale(float value)
    {
        iconScale = value;
        promptRenderer.size = Vector2.one * (IconWorldSize * value);
    }

    private Tween AnimateSize(float target, float duration) =>
        DOTween.To(() => iconScale, SetIconScale, target, duration);

    private void OnDestroy()
    {
        if (shared == this) shared = null;
        promptTween?.Kill();
    }

    /// <summary>Shows the selected device icon with a small pop and fade-in.</summary>
    public void Show()
    {
        ResolveRenderer();
        if (promptRenderer == null)
        {
            return;
        }

        isVisible = true;
        RefreshDeviceIcon();
        if (selectedIcon == null)
        {
            promptRenderer.enabled = false;
            return;
        }

        promptTween?.Kill();
        promptRenderer.enabled = true;
        SetIconScale(hiddenScale);
        promptRenderer.color = WithAlpha(0f);

        float duration = Mathf.Max(0f, showDuration);
        float fadeDuration = duration * FadePortion;
        promptTween = DOTween.Sequence().SetUpdate(true);
        promptTween.Join(AnimateSize(showOvershoot, duration).SetEase(Ease.OutQuad));
        promptTween.Join(promptRenderer
            .DOFade(visibleColor.a, fadeDuration)
            .SetEase(Ease.OutQuad));
        promptTween.Append(AnimateSize(1f, duration * (1f - FadePortion))
            .SetEase(Ease.OutQuad));
    }

    /// <summary>Hides the icon with a quick scale and fade-out.</summary>
    public void Hide()
    {
        isVisible = false;
        if (promptRenderer == null || !promptRenderer.enabled)
        {
            return;
        }

        promptTween?.Kill();
        float duration = Mathf.Max(0f, hideDuration);
        promptTween = DOTween.Sequence()
            .SetUpdate(true)
            .Join(AnimateSize(hiddenScale, duration)
                .SetEase(Ease.InBack))
            .Join(promptRenderer
                .DOFade(0f, duration)
                .SetEase(Ease.InQuad))
            .OnComplete(() => promptRenderer.enabled = false);
    }

    /// <summary>Assigns the keyboard and gamepad sprites at runtime if needed.</summary>
    public void SetDeviceIcons(Sprite keyboard, Sprite gamepad)
    {
        keyboardIcon = keyboard;
        gamepadIcon = gamepad;
        if (isVisible)
        {
            RefreshDeviceIcon();
        }
    }

    private void ResolveRenderer()
    {
        if (promptRenderer == null)
        {
            promptRenderer = GetComponentInChildren<SpriteRenderer>(true);
        }

        if (promptRenderer == null)
        {
            promptRenderer = gameObject.AddComponent<SpriteRenderer>();
        }
    }

    private void RefreshDeviceIcon()
    {
        ResolveRenderer();
        if (promptRenderer == null)
        {
            return;
        }

        var pad = Gamepad.current;
        bool gamepadConnected = pad != null &&
            pad.lastUpdateTime > (Keyboard.current?.lastUpdateTime ?? -1) &&
            pad.lastUpdateTime > (Mouse.current?.lastUpdateTime ?? -1);
        Sprite nextIcon = gamepadConnected ? gamepadIcon : keyboardIcon;
        if (showingGamepadIcon == gamepadConnected && selectedIcon == nextIcon)
        {
            return;
        }

        showingGamepadIcon = gamepadConnected;
        selectedIcon = nextIcon;
        promptRenderer.sprite = nextIcon;
        SetIconScale(iconScale);
        promptRenderer.enabled = nextIcon != null;
    }

    private void HideImmediately()
    {
        promptTween?.Kill();
        isVisible = false;
        SetIconScale(hiddenScale);
        promptRenderer.color = WithAlpha(0f);
        promptRenderer.enabled = false;
    }

    private Color WithAlpha(float alpha)
    {
        Color color = visibleColor;
        color.a = alpha;
        return color;
    }
}
