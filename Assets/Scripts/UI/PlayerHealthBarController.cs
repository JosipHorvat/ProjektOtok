using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Displays the current player's health in a persistent UGUI HUD.</summary>
[DisallowMultipleComponent]
public sealed class PlayerHealthBarController : MonoBehaviour
{
    private const float MediumHealthThreshold = 0.5f;
    private const float LowHealthThreshold = 0.25f;
    private static readonly Color HighHealthColor = new Color(0.24f, 0.78f, 0.43f, 1f);
    private static readonly Color MediumHealthColor = new Color(0.96f, 0.67f, 0.2f, 1f);
    private static readonly Color LowHealthColor = new Color(0.88f, 0.24f, 0.22f, 1f);

    [Header("HUD references")]
    [Tooltip("Filled image whose amount represents normalized current health.")]
    [SerializeField] private Image healthFillImage;
    [Tooltip("Optional text showing current and maximum health.")]
    [SerializeField] private Text healthValueText;
    [Tooltip("Group used to hide the HUD cleanly when no player exists in the active scene.")]
    [SerializeField] private CanvasGroup canvasGroup;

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

    private void BindToCurrentPlayer()
    {
        UnsubscribeFromPlayerHealth();
        playerHealth = FindFirstObjectByType<PlayerHealth>();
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
        playerHealth.HealthChanged += HandleHealthChanged;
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

        playerHealth.HealthChanged -= HandleHealthChanged;
        playerHealth = null;
    }

    private void HandleHealthChanged(float currentHealth, float maximumHealth)
    {
        RenderHealth(currentHealth, maximumHealth);
    }

    private void RenderHealth(float currentHealth, float maximumHealth)
    {
        float normalizedHealth = maximumHealth > 0f
            ? Mathf.Clamp01(currentHealth / maximumHealth)
            : 0f;

        if (healthFillImage != null)
        {
            healthFillImage.fillAmount = normalizedHealth;
            healthFillImage.color = normalizedHealth <= LowHealthThreshold
                ? LowHealthColor
                : normalizedHealth <= MediumHealthThreshold
                    ? MediumHealthColor
                    : HighHealthColor;
        }

        if (healthValueText != null)
        {
            healthValueText.text = $"{Mathf.CeilToInt(currentHealth)} / {Mathf.CeilToInt(maximumHealth)}";
        }
    }
}
