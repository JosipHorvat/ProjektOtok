using System.Collections.Generic;
using UnityEngine;

/// <summary>Interactable safe-room access point for the player's persistent, unlimited stash.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CircleCollider2D))]
public sealed class SafeRoomStash : MonoBehaviour, IInteractable
{
    [Tooltip("Optional device-aware prompt displayed while the player is in range.")]
    [SerializeField] private DeviceInteractionPromptUI interactionPrompt;

    private readonly HashSet<Collider2D> playerCollidersInRange = new HashSet<Collider2D>();
    private Player playerInRange;
    [UnityEngine.Serialization.FormerlySerializedAs("chestPrefab")]
    [SerializeField] private GameObject chestVisual;
    [SerializeField] private Vector2 chestOffset = new Vector2(.48f, -.3f);
    [SerializeField, Min(.1f)] private float openingTime = .32f;
    private Transform lid;
    private float openness;
    private bool opening, browsing;
    private InventoryMenuUI menu;

    /// <summary>Gets the player currently in interaction range, if any.</summary>
    public Player PlayerInRange => playerInRange;

    private void Awake()
    {
        var accessCollider = GetComponent<CircleCollider2D>();
        accessCollider.isTrigger = true;
        if (interactionPrompt == null)
        {
            interactionPrompt = GetComponentInChildren<DeviceInteractionPromptUI>(true);
        }

        if (!chestVisual || !chestVisual.scene.IsValid())
        {
            var prefab = chestVisual ? chestVisual : Resources.Load<GameObject>("StashChest");
            if (!prefab) return;
            chestVisual = Instantiate(prefab, transform);
            chestVisual.transform.localPosition = chestOffset;
        }
        lid = chestVisual.transform.Find("Lid");
        accessCollider.offset = (Vector2)transform.InverseTransformPoint(chestVisual.transform.position) + Vector2.up * .35f;
        accessCollider.radius = .9f;
        if (interactionPrompt)
        {
            if (interactionPrompt.TryGetComponent<Collider2D>(out var trigger)) trigger.enabled = false;
            var icon = interactionPrompt.GetComponentInChildren<SpriteRenderer>(true);
            if (icon)
            {
                icon.transform.position = chestVisual.transform.position + Vector3.up * 1.45f;
                icon.sortingLayerName = "ForeGround";
                icon.sortingOrder = 100;
            }
        }
    }

    private void Update()
    {
        if (browsing && (!menu || !menu.IsOpen)) browsing = false;
        if (opening && (!playerInRange || !IngameUIManager.Instance || Time.timeScale <= 0 ||
            (GameManager.Instance && GameManager.Instance.IsGameplayInputLocked))) opening = false;
        bool raised = opening || browsing;
        openness = Mathf.MoveTowards(openness, raised ? 1f : 0f, Time.unscaledDeltaTime / Mathf.Max(.1f, openingTime));
        if (lid) lid.localRotation = Quaternion.Euler(Mathf.SmoothStep(78f, -6f, openness),0,0);
        if (opening && openness >= 1f)
        {
            opening = false;
            menu = IngameUIManager.Instance.GetComponent<InventoryMenuUI>();
            IngameUIManager.Instance.OpenStashMenu(this);
            browsing = menu && menu.IsOpen;
        }
        if (raised || !playerInRange || openness > 0) return;
        if (interactionPrompt && !interactionPrompt.IsVisible) interactionPrompt.Show();
        if (playerInRange.InputReader != null && playerInRange.InputReader.InteractPressedThisFrame)
            Interact();
    }

    private void OnDisable()
    {
        playerCollidersInRange.Clear();
        playerInRange = null;
        opening = browsing = false;
        openness = 0;
        if (lid) lid.localRotation = Quaternion.Euler(78,0,0);
        if (interactionPrompt) interactionPrompt.Hide();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        RegisterPlayerCollider(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        RegisterPlayerCollider(other);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        Player detectedPlayer = other.GetComponentInParent<Player>();
        if (detectedPlayer == null || detectedPlayer != playerInRange)
        {
            return;
        }

        playerCollidersInRange.Remove(other);
        if (playerCollidersInRange.Count == 0)
        {
            playerInRange = null;
            interactionPrompt?.Hide();
        }
    }

    /// <summary>Opens the stash menu while a player is inside the safe-room access trigger.</summary>
    public void Interact()
    {
        if (!isActiveAndEnabled || opening || browsing || Time.timeScale <= 0 || playerInRange == null ||
            playerInRange.GetComponent<PlayerItemInventory>() == null)
        {
            return;
        }

        if (IngameUIManager.Instance == null)
        {
            Debug.LogWarning($"Safe-room stash '{name}' could not open because the persistent in-game UI is unavailable.", this);
            return;
        }

        opening = true;
        interactionPrompt?.Hide();
    }

    private void RegisterPlayerCollider(Collider2D other)
    {
        if (other == null)
        {
            return;
        }

        Player detectedPlayer = other.GetComponentInParent<Player>();
        if (detectedPlayer == null)
        {
            return;
        }

        playerCollidersInRange.Add(other);
        if (playerInRange == detectedPlayer)
        {
            return;
        }

        playerInRange = detectedPlayer;
        interactionPrompt?.Show();
    }
}
