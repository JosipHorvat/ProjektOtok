using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Authoritative configurable-slot save service for player progress and world state.</summary>
public sealed class SaveManager : MonoBehaviour
{
    public const int DefaultSlotCount = 6;
    public static SaveManager Instance { get; private set; }
    [SerializeField] private SaveSystemSettings settings;
    [SerializeField] private string fileName = "GameData.json";
    [SerializeField] private GameObject saveIndicatorPrefab;
    [SerializeField] private Transform saveIndicatorParent;
    [SerializeField] private bool encrypData;
    private GameData gameData;
    private List<ISaveManager> saveManagers = new List<ISaveManager>();
    private float sessionStartTime;

    public int ActiveSlot { get; private set; }
    public GameData ActiveGameData => gameData;
    public SaveSystemSettings Settings => settings;
    public int ConfiguredSlotCount => Mathf.Max(1, settings != null ? settings.maxSaveSlots : DefaultSlotCount);
    public static int SlotCount => Instance != null ? Instance.ConfiguredSlotCount : DefaultSlotCount;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        settings = settings != null ? settings : Resources.Load<SaveSystemSettings>("SaveSystemSettings");
        if (settings == null) settings = ScriptableObject.CreateInstance<SaveSystemSettings>();
        if (!string.IsNullOrWhiteSpace(settings.saveFileName)) fileName = settings.saveFileName;
        encrypData = settings.encryptData;
        sessionStartTime = Time.time;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            Instance = null;
        }
    }



    /// <summary>Suggests a slot without writing to disk.</summary>
    public int StartNewGameAutomatically()
    {
        int slotIndex = settings != null && settings.automaticallySelectFirstEmptySlot
            ? FindFirstEmptySlot()
            : Mathf.Clamp(settings != null ? settings.fallbackNewGameSlot : 0, 0, ConfiguredSlotCount - 1);
        NewGame(slotIndex);
        return slotIndex;
    }

    /// <summary>Starts a fresh session in memory.</summary>
    public void NewGame(int slotIndex)
    {
        if (!IsValidSlot(slotIndex)) return;
        ActiveSlot = slotIndex;
        gameData = new GameData
        {
            slotNumber = ActiveSlot + 1,
            lastPlayedSceneName = settings.defaultGameplayScene
        };
        sessionStartTime = Time.time;
        ApplyDataToRuntime();
    }

    /// <summary>Loads one complete save slot.</summary>
    public bool LoadGame(int slotIndex)
    {
        if (!IsValidSlot(slotIndex)) return false;
        var loaded = CreateHandler(slotIndex).Load();
        if (loaded == null) return false;
        ActiveSlot = slotIndex;
        gameData = loaded;
        gameData.slotNumber = ActiveSlot + 1;
        sessionStartTime = Time.time;
        ApplyDataToRuntime();
        return true;
    }

    /// <summary>Loads the active slot.</summary>
    public void LoadGame() => LoadGame(ActiveSlot);

    // Room transitions carry the session forward without changing a manual save.
    public void CaptureSession()
    {
        if (gameData == null) InitializeSaveSnapshot();
        foreach (var manager in FindAllSaveManagers()) manager.SaveData(ref gameData);
        gameData.totalPlayTime += Mathf.Max(0f, Time.time - sessionStartTime);
        sessionStartTime = Time.time;
    }

    private void ShowSaveIndicator()
    {
        if (saveIndicatorPrefab == null)
        {
            return;
        }

        Instantiate(saveIndicatorPrefab, saveIndicatorParent, false);
    }


    public bool DeleteSlot(int slotIndex)
    {
        if (!IsValidSlot(slotIndex)) return false;
        try
        {
            var handler = CreateHandler(slotIndex);
            handler.Delete();
            return !handler.Exists;
        }
        catch (Exception e)
        {
            Debug.LogError($"Could not delete slot {slotIndex + 1}. {e.Message}");
            return false;
        }
    }

    public bool SlotExists(int slotIndex) => IsValidSlot(slotIndex) && CreateHandler(slotIndex).Exists;

    /// <summary>Returns whether a slot has valid save data.</summary>
    public bool HasSavedData(int slotIndex) => IsValidSlot(slotIndex) && CreateHandler(slotIndex).Load() != null;

    /// <summary>Reads display metadata without changing the active slot.</summary>
    public SaveSlotInfo GetSlotInfo(int slotIndex)
    {
        if (!IsValidSlot(slotIndex)) return new SaveSlotInfo(slotIndex, false, string.Empty, string.Empty, 0f);
        GameData slotData = CreateHandler(slotIndex).Load();
        if (slotData == null) return new SaveSlotInfo(slotIndex, false, string.Empty, string.Empty, 0f);
        return new SaveSlotInfo(slotIndex, true, slotData.hasCheckpoint && !string.IsNullOrEmpty(slotData.checkpointSceneName) ? slotData.checkpointSceneName : slotData.lastPlayedSceneName, slotData.lastSavedAtUtc, slotData.totalPlayTime);
    }

    private const string DiskId = "archive.floppy";
    public static ItemInstance FindDisk(ItemInventory bag) =>
        bag?.Items.FirstOrDefault(x => x.Definition && x.Definition.StableItemId == DiskId && x.Quantity > 0);

    public bool SaveCheckpoint(int slotIndex, string checkpointId, Vector3 position, bool overwrite, ItemInventory bag)
    {
        if (!IsValidSlot(slotIndex) || string.IsNullOrEmpty(checkpointId)) return false;
        string scene = SceneManager.GetActiveScene().name;
        if (!IsGameplayScene(scene)) return false;
        var handler = CreateHandler(slotIndex);
        if (!overwrite && handler.Exists) return false;
        var disk = FindDisk(bag);
        if (disk == null) return false;
        CaptureSession();
        var snapshot = JsonUtility.FromJson<GameData>(JsonUtility.ToJson(gameData));
        // Charge the copy first. Failed writes leave the live inventory untouched.
        var items = snapshot.inventoryState?.carryItems;
        var record = items?.Find(x => x.instanceId == disk.InstanceId && x.stableItemId == DiskId);
        if (record == null || record.quantity != disk.Quantity) return false;
        if (--record.quantity == 0) items.Remove(record);
        snapshot.slotNumber = slotIndex + 1;
        snapshot.hasCheckpoint = true;
        snapshot.checkpointId = checkpointId;
        snapshot.checkpointSceneName = snapshot.lastPlayedSceneName = scene;
        snapshot.checkpointPosition = position;
        snapshot.lastSavedAtUtc = DateTime.UtcNow.ToString("O");
        if (!handler.Save(snapshot)) return false;
        ActiveSlot = slotIndex;
        gameData = snapshot;
        if (disk.Quantity == 1) bag.TryTakeItem(disk.InstanceId, out _);
        else disk.SetQuantity(disk.Quantity - 1);
        return true;
    }

    /// <summary>Restores the player at the last activated checkpoint.</summary>
    public bool RestorePlayerAtCheckpoint()
    {
        if (gameData == null || !gameData.hasCheckpoint) return false;
        Player player = UnityEngine.Object.FindAnyObjectByType<Player>();
        if (player == null) return false;
        CheckpointSavePoint checkpoint = UnityEngine.Object.FindObjectsByType<CheckpointSavePoint>(FindObjectsInactive.Exclude).FirstOrDefault(candidate => candidate.CheckpointId == gameData.checkpointId);
        if (checkpoint != null) checkpoint.PlacePlayer(player);
        else player.PlaceAtSpawn(gameData.checkpointPosition, player.transform.rotation);
        return true;
    }

    /// <summary>Returns whether the active save has a checkpoint in the requested scene.</summary>
    public bool ShouldRestoreCheckpoint(string sceneName)
    {
        return gameData != null
            && gameData.hasCheckpoint
            && string.Equals(gameData.checkpointSceneName, sceneName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Returns the active slot's saved gameplay scene.</summary>
    public string GetSavedSceneName()
    {
        if (gameData == null) return string.Empty;

        string checkpointScene = gameData.hasCheckpoint ? gameData.checkpointSceneName : string.Empty;
        if (IsGameplayScene(checkpointScene)) return checkpointScene;
        if (IsGameplayScene(gameData.lastPlayedSceneName)) return gameData.lastPlayedSceneName;
        return settings != null ? settings.defaultGameplayScene : string.Empty;
    }

    private bool IsGameplayScene(string sceneName)
    {
        return !string.IsNullOrWhiteSpace(sceneName)
            && (SceneManagement.Instance == null || SceneManagement.Instance.IsGameplayScene(sceneName));
    }


    /// <summary>Returns whether at least one configured slot is empty.</summary>
    public bool HasEmptySlot()
    {
        for (int slotIndex = 0; slotIndex < ConfiguredSlotCount; slotIndex++)
        {
            if (!SlotExists(slotIndex)) return true;
        }

        return false;
    }

    /// <summary>Returns the first empty configured slot.</summary>
    public int FindFirstEmptySlot()
    {
        for (int slotIndex = 0; slotIndex < ConfiguredSlotCount; slotIndex++) if (!SlotExists(slotIndex)) return slotIndex;
        return Mathf.Clamp(settings != null ? settings.fallbackNewGameSlot : 0, 0, ConfiguredSlotCount - 1);
    }

    /// <summary>Validates that Sandbox scenes contain an authored checkpoint.</summary>
    public void ValidateSceneCheckpoint()
    {
        if (SceneManagement.Instance == null
            || !SceneManagement.Instance.IsGameplayScene(SceneManager.GetActiveScene().name))
        {
            return;
        }

        if (UnityEngine.Object.FindAnyObjectByType<CheckpointSavePoint>() == null)
        {
            Debug.LogWarning("SaveManager: No authored CheckpointSavePoint exists in the active gameplay scene.");
        }
    }

    private void InitializeSaveSnapshot()
    {
        // Direct scene starts have no snapshot yet. Capture live state without loading defaults.
        gameData = new GameData { slotNumber = ActiveSlot + 1 };
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode loadMode)
    {
        if (gameData != null)
        {
            ApplyDataToRuntime();
        }
    }

    private void ApplyDataToRuntime()
    {
        saveManagers = FindAllSaveManagers();
        foreach (ISaveManager saveManager in saveManagers) saveManager.LoadData(gameData);
    }

    private FileDataHandler CreateHandler(int slotIndex)
    {
        string slotFileName = Path.GetFileNameWithoutExtension(fileName) + "_Slot" + (slotIndex + 1) + Path.GetExtension(fileName);
        return new FileDataHandler(Application.persistentDataPath, slotFileName, encrypData);
    }

    private bool IsValidSlot(int slotIndex) => slotIndex >= 0 && slotIndex < ConfiguredSlotCount;
    private List<ISaveManager> FindAllSaveManagers() => UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include).OfType<ISaveManager>().ToList();


}

/// <summary>Metadata displayed by a configured save slot.</summary>
public readonly struct SaveSlotInfo
{
    public readonly int SlotIndex;
    public readonly bool IsOccupied;
    public readonly string SceneName;
    public readonly string LastSavedAtUtc;
    public readonly float PlaytimeSeconds;

    public SaveSlotInfo(int slotIndex, bool isOccupied, string sceneName, string lastSavedAtUtc, float playtimeSeconds)
    {
        SlotIndex = slotIndex;
        IsOccupied = isOccupied;
        SceneName = sceneName;
        LastSavedAtUtc = lastSavedAtUtc;
        PlaytimeSeconds = playtimeSeconds;
    }
}
