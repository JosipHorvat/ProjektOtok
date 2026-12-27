using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Displays the current player's health in a persistent UGUI HUD.</summary>
[DisallowMultipleComponent]
public sealed class PlayerHealthBarController : MonoBehaviour
{
    [Header("HUD references")]
    [SerializeField] private Image healthFillImage;
    [SerializeField] private Image damageTrail;
    [SerializeField] private TMPro.TextMeshProUGUI healthValueText;
    [SerializeField] private RectTransform heart;
    [SerializeField] private RectTransform trace;
    [SerializeField] private CanvasGroup canvasGroup;

    private float fraction, beat, hold, flash;
    private static readonly Color Gold = new Color32(255, 222, 164, 255);
    private static readonly Color Warning = new Color32(255, 124, 99, 255);
    private static readonly Color Recovery = new Color32(130, 255, 184, 255);
    private PlayerHealth playerHealth;

    private void OnEnable()
    {
        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }

        SceneManager.sceneLoaded += HandleSceneLoaded;
        BindToCurrentPlayer();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        UnsubscribeFromPlayerHealth();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BindToCurrentPlayer();
    }

    private void BindToCurrentPlayer() => Bind(FindAnyObjectByType<PlayerHealth>());

    public void Bind(PlayerHealth source)
    {
        UnsubscribeFromPlayerHealth();
        playerHealth = source;
        fraction = -1;
        hold = flash = beat = 0;
        if (playerHealth == null)
        {
            if (!Application.isPlaying)
            {
                SetVisible(true);
                RenderHealth(100f, 100f);
            }
            else
            {
                SetVisible(false);
            }

            return;
        }

        SetVisible(true);
        playerHealth.HealthChanged += RenderHealth;
        RenderHealth(playerHealth.CurrentHealth, playerHealth.MaximumHealth);
    }

    private void SetVisible(bool visible)
    {
        if (canvasGroup != null)
        {
            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }
    }

    private void UnsubscribeFromPlayerHealth()
    {
        if (playerHealth == null)
        {
            return;
        }

        playerHealth.HealthChanged -= RenderHealth;
        playerHealth = null;
    }

    private void RenderHealth(float currentHealth, float maximumHealth)
    {
        float previous = fraction;
        fraction = maximumHealth > 0 ? Mathf.Clamp01(currentHealth / maximumHealth) : 0;
        if (previous >= 0 && fraction < previous)
        {
            damageTrail.fillAmount = Mathf.Max(previous, damageTrail.fillAmount);
            hold = .22f;
            flash = .16f;
        }
        else if (previous < 0 || fraction > previous)
        {
            damageTrail.fillAmount = fraction;
            hold = 0;
            flash = previous < 0 ? 0 : .42f;
        }

        healthFillImage.fillAmount = fraction;
        healthValueText.text = $"{Mathf.CeilToInt(currentHealth)} / {Mathf.CeilToInt(maximumHealth)}";
        AnimateVitals(0);
    }

    private void Update()
    {
        if (playerHealth && Time.deltaTime > 0) AnimateVitals(Time.deltaTime);
    }

    private void AnimateVitals(float delta)
    {
        hold -= delta;
        flash = Mathf.Max(0, flash - delta);
        if (hold <= 0)
            damageTrail.fillAmount = Mathf.MoveTowards(damageTrail.fillAmount, fraction, delta * 1.15f);

        bool critical = fraction <= .25f;
        bool healing = hold <= 0 && flash > 0;
        float intensity = flash / (healing ? .42f : .16f);
        healthValueText.color = Color.Lerp(critical ? Warning : Gold, healing ? Recovery : Color.white, intensity);
        healthFillImage.color = Color.Lerp(new Color32(245, 207, 192, 255), Color.white, intensity);
        PlayerHealthPulse.Advance(heart, trace, ref beat, fraction, delta);
    }
}

internal static class PlayerHealthPulse
{
    internal static void Advance(RectTransform heart, RectTransform trace, ref float beat, float fraction, float delta)
    {
        bool alive = fraction > 0;
        if (alive)
            beat = Mathf.Repeat(beat + delta * Mathf.Lerp(1.05f, .68f, fraction), 2f);
        float phase = Mathf.Repeat(beat, 1f);
        float thump = Mathf.Max(0, 1 - Mathf.Abs(phase - .16f) * 5);
        heart.localScale = Vector3.one * (alive ? 1 + .085f * thump : 1);
        trace.anchoredPosition = new Vector2(-.5f * beat * trace.rect.width, 0);
        trace.localScale = new Vector3(1, alive ? 1 : .05f, 1);
    }
}
