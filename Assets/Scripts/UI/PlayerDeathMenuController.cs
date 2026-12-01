using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Shows the restart-only death menu after a short delay and handles scene restart.</summary>
[DisallowMultipleComponent]
public sealed class PlayerDeathMenuController : MonoBehaviour
{
    private const float DefaultDeathMenuDelay = 1.5f;
    private const float MinimumDeathMenuDelay = 0f;

    [Header("Death menu")]
    [Tooltip("Compact death panel shown after the ragdoll has time to settle.")]
    [SerializeField] private GameObject deathMenuPanel;
    [Tooltip("The only action available after death.")]
    [SerializeField] private Button restartButton;
    [Tooltip("Unscaled seconds between lethal damage and showing the menu.")]
    [SerializeField, Min(MinimumDeathMenuDelay)] private float deathMenuDelay = DefaultDeathMenuDelay;

    /// <summary>Whether death handling owns UI input until the player restarts the scene.</summary>
    public bool IsDeathSequenceActive => deathPending || menuShown || isRestarting;

    /// <summary>Raised when player death begins or the scene restarts.</summary>
    public event Action<bool> DeathSequenceStateChanged;

    private PlayerHealth playerHealth;
    private float delayRemaining;
    private CursorLockMode previousCursorLockState;
    private bool previousCursorVisible;
    private bool deathPending;
    private bool menuShown;
    private bool isRestarting;

    private void Awake()
    {
        if (deathMenuPanel != null)
        {
            deathMenuPanel.SetActive(false);
        }
    }

    private void OnEnable()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += HandleSceneLoaded;
        restartButton?.onClick.RemoveListener(RestartCurrentScene);
        restartButton?.onClick.AddListener(RestartCurrentScene);
        BindToCurrentPlayer();
    }

    private void Start()
    {
        BindToCurrentPlayer();
    }

    private void OnDisable()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= HandleSceneLoaded;
        restartButton?.onClick.RemoveListener(RestartCurrentScene);
        UnsubscribeFromPlayerHealth();
    }

    private void Update()
    {
        if (!deathPending || menuShown)
        {
            return;
        }

        delayRemaining -= Time.unscaledDeltaTime;
        if (delayRemaining <= 0f)
        {
            ShowDeathMenu();
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ResetForScene();
        BindToCurrentPlayer();
    }

    private void BindToCurrentPlayer()
    {
        UnsubscribeFromPlayerHealth();
        if (deathMenuPanel != null)
        {
            deathMenuPanel.SetActive(false);
        }

        playerHealth = FindFirstObjectByType<PlayerHealth>();
        if (playerHealth == null)
        {
            return;
        }

        playerHealth.Died += HandlePlayerDied;
        if (playerHealth.IsDead)
        {
            HandlePlayerDied();
        }
    }

    private void UnsubscribeFromPlayerHealth()
    {
        if (playerHealth != null)
        {
            playerHealth.Died -= HandlePlayerDied;
            playerHealth = null;
        }
    }

    private void HandlePlayerDied()
    {
        if (deathPending || menuShown || isRestarting)
        {
            return;
        }

        deathPending = true;
        delayRemaining = Mathf.Max(MinimumDeathMenuDelay, deathMenuDelay);
        DeathSequenceStateChanged?.Invoke(true);
    }

    private void ShowDeathMenu()
    {
        deathPending = false;
        if (deathMenuPanel == null || restartButton == null)
        {
            Debug.LogError($"{nameof(PlayerDeathMenuController)} on '{name}' needs a death panel and restart button.", this);
            return;
        }

        menuShown = true;
        IngameUIManager.Instance?.ResumeGame();
        GameManager.Instance?.PauseGame();
        AudioManager.Instance?.PauseMusic();

        previousCursorLockState = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        deathMenuPanel.SetActive(true);
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(restartButton.gameObject);
        }

        Debug.Log("[UI] Opened: Player Death Menu", this);
    }

    private void RestartCurrentScene()
    {
        if (!menuShown || isRestarting)
        {
            return;
        }

        isRestarting = true;
        Debug.Log("[UI] Clicked: Restart", this);
        deathMenuPanel?.SetActive(false);
        GameManager.Instance?.ResumeGame();
        AudioManager.Instance?.ResumeMusic();
        Cursor.lockState = previousCursorLockState;
        Cursor.visible = previousCursorVisible;

        string activeSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (SceneManagement.Instance != null)
        {
            SceneManagement.Instance.LoadScene(activeSceneName);
        }
        else
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene(activeSceneName);
        }
    }

    private void ResetForScene()
    {
        isRestarting = false;
        deathPending = false;
        menuShown = false;
        delayRemaining = 0f;
        DeathSequenceStateChanged?.Invoke(false);
        if (deathMenuPanel != null)
        {
            deathMenuPanel.SetActive(false);
        }
    }
}
