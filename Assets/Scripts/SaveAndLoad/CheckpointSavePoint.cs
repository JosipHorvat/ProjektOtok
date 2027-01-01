using System;
using UnityEngine;

/// <summary>Interactable save point that stores the player's current position.</summary>
[RequireComponent(typeof(Collider2D))]
public sealed class CheckpointSavePoint : MonoBehaviour, IInteractable
{
    [SerializeField] private InteractionHint interactionHint = new InteractionHint(1.77f);
    [SerializeField] private string checkpointId;
    [SerializeField] private bool requireInteraction = true;

    private Collider2D checkpointCollider;
    private Player playerInRange;
    private TMPro.TextMeshPro screen;
    private const string Standby = "A> DIR\nARCHIVE\nSYS OK\nA> _";

    /// <summary>Stable unique identifier used to restore this checkpoint after loading.</summary>
    public string CheckpointId => checkpointId;

    private void Awake()
    {
        checkpointCollider = GetComponent<Collider2D>();
        checkpointCollider.isTrigger = true;
        EnsureCheckpointId();
        if (TryGetComponent(out SpriteRenderer desk) && desk.sprite && desk.sprite.name == "ArchiveTerminal")
        {
            var display = new GameObject("Terminal display", typeof(RectTransform));
            display.transform.SetParent(transform, false);
            screen = display.AddComponent<TMPro.TextMeshPro>();
            var bounds = desk.sprite.bounds;
            screen.transform.localPosition = bounds.min + Vector3.Scale(bounds.size, new Vector3(.473f,.82f,.5f));
            screen.rectTransform.sizeDelta = new Vector2(bounds.size.x * .22f, bounds.size.y * .15f);
            screen.fontSize = bounds.size.y * .255f;
            screen.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
            screen.color = new Color(.38f,1f,.45f);
            screen.fontStyle = TMPro.FontStyles.Bold;
            screen.sortingLayerID = desk.sortingLayerID;
            screen.sortingOrder = desk.sortingOrder + 1;
            screen.text = Standby;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        EnsureCheckpointId();
    }
#endif

    private void Update()
    {
        if (screen)
        {
            float t = Time.unscaledTime % 6f;
            screen.maxVisibleCharacters = t < 2f ? (int)(t * Standby.Length / 2f)
                : Standby.Length - (int)(t * 2f) % 2;
        }
        if (!requireInteraction || playerInRange == null || playerInRange.InputReader == null)
        {
            return;
        }

        DeviceInteractionPromptUI.Offer(this, playerInRange, interactionHint);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        Player detectedPlayer = other.GetComponentInParent<Player>();
        if (detectedPlayer != null)
        {
            playerInRange = detectedPlayer;
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.GetComponentInParent<Player>() == playerInRange)
        {
            playerInRange = null;
        }
    }

    /// <summary>Offers a manual save without changing the slot until confirmed.</summary>
    public void Interact()
    {
        if (SaveManager.Instance == null)
        {
            Debug.LogWarning($"CheckpointSavePoint '{name}': SaveManager is not available. Start through Bootstrap.unity.");
            return;
        }

        Player player = playerInRange ?? UnityEngine.Object.FindAnyObjectByType<Player>();
        if (player == null)
        {
            Debug.LogWarning($"CheckpointSavePoint '{name}': no Player found.");
            return;
        }

        SaveSlotMenu.Open(this, player);
    }

    /// <summary>Sets the ID used by a checkpoint created by the save system.</summary>
    public void ConfigureRuntime(string id)
    {
        checkpointId = string.IsNullOrWhiteSpace(id) ? CreateCheckpointId() : id;
    }

    /// <summary>Moves the player to this checkpoint.</summary>
    public void PlacePlayer(Player player)
    {
        if (player != null)
        {
            player.PlaceAtSpawn(transform.position, transform.rotation);
        }
    }

    private void EnsureCheckpointId()
    {
        if (string.IsNullOrWhiteSpace(checkpointId))
        {
            checkpointId = CreateCheckpointId();
        }
    }

    private string CreateCheckpointId()
    {
        return Guid.NewGuid().ToString("N");
    }
}
