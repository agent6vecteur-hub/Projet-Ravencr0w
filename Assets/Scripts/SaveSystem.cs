using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Lightweight multi-slot JSON save & settings persistence for Project Glitchborn.
/// Stores saves under Application.persistentDataPath/saves/slot_{id}.json.
/// </summary>
public static class SaveSystem
{
    public const int CurrentSaveVersion = 2;
    public const int DefaultSlotCount = 3;

    private const string SavesFolderName = "saves";
    private const string LegacySaveFileName = "glitchborn_save.json";
    private const string VolumePrefKey = "Glitchborn.Options.MasterVolume";
    private const string FullscreenPrefKey = "Glitchborn.Options.Fullscreen";

    [Serializable]
    public class SaveData
    {
        public int saveVersion = CurrentSaveVersion;
        public int slotId = 1;
        public string slotName = "SLOT 01";
        public string savedAtUtc;
        public string sceneName = "SampleScene";
        public string progressLabel = "SKY-BOX LID // INTRO";
        public Vector3 playerPosition;
        public float playerHealth = 100f;
        public bool tutorialCompleted;
        public bool ravenUnlocked;

        public string GetFormattedTimestamp()
        {
            if (DateTime.TryParse(savedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime utc))
                return utc.ToLocalTime().ToString("yyyy-MM-dd  HH:mm");
            return "UNKNOWN DATE";
        }
    }

    public static int ActiveSlotId { get; set; } = 1;

    public static string SavesDirectory => Path.Combine(Application.persistentDataPath, SavesFolderName);

    public static string GetSlotFilePath(int slotId)
    {
        int clamped = Mathf.Max(1, slotId);
        return Path.Combine(SavesDirectory, $"slot_{clamped}.json");
    }

    // =========================================================================
    // MULTI-SLOT SAVE API
    // =========================================================================

    public static bool HasAnySave()
    {
        return GetAllSaves().Count > 0;
    }

    public static List<SaveData> GetAllSaves()
    {
        var results = new List<SaveData>(DefaultSlotCount);
        string dir = SavesDirectory;

        if (Directory.Exists(dir))
        {
            string[] files = Directory.GetFiles(dir, "slot_*.json");
            for (int i = 0; i < files.Length; i++)
            {
                if (TryReadSaveFile(files[i], out SaveData parsed))
                    results.Add(parsed);
            }
        }

        // Migrate legacy single-file save if present and no multi-slot save exists yet
        string legacyPath = Path.Combine(Application.persistentDataPath, LegacySaveFileName);
        if (results.Count == 0 && File.Exists(legacyPath) && TryReadSaveFile(legacyPath, out SaveData legacy))
        {
            legacy.slotId = 1;
            if (string.IsNullOrWhiteSpace(legacy.slotName)) legacy.slotName = "SLOT 01";
            if (string.IsNullOrWhiteSpace(legacy.progressLabel)) legacy.progressLabel = "COMBAT ARENA 01";
            SaveGame(1, legacy);
            results.Add(legacy);
            try { File.Delete(legacyPath); } catch { /* ignore */ }
        }

        results.Sort((a, b) => a.slotId.CompareTo(b.slotId));
        return results;
    }

    public static bool SaveGame(int slotId, SaveData data)
    {
        if (data == null || string.IsNullOrWhiteSpace(data.sceneName))
            return false;

        int id = Mathf.Max(1, slotId);
        data.saveVersion = CurrentSaveVersion;
        data.slotId = id;
        if (string.IsNullOrWhiteSpace(data.slotName))
            data.slotName = $"SLOT {id:00}";
        if (string.IsNullOrWhiteSpace(data.progressLabel))
            data.progressLabel = data.sceneName == "SampleScene" ? "COMBAT ARENA 01" : data.sceneName.ToUpperInvariant();
        data.savedAtUtc = DateTime.UtcNow.ToString("o");

        ActiveSlotId = id;

        try
        {
            string dir = SavesDirectory;
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = JsonUtility.ToJson(data, prettyPrint: true);
            File.WriteAllText(GetSlotFilePath(id), json);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveSystem] Failed to write save slot {id}: {ex.Message}");
            return false;
        }
    }

    public static bool SaveGame(
        int slotId,
        string sceneName,
        Vector3 playerPosition,
        float camiHealth,
        string progressLabel,
        bool tutorialCompleted,
        bool ravenUnlocked)
    {
        var data = new SaveData
        {
            slotId = Mathf.Max(1, slotId),
            slotName = $"SLOT {Mathf.Max(1, slotId):00}",
            sceneName = string.IsNullOrWhiteSpace(sceneName) ? "SampleScene" : sceneName,
            playerPosition = playerPosition,
            playerHealth = camiHealth,
            progressLabel = progressLabel,
            tutorialCompleted = tutorialCompleted,
            ravenUnlocked = ravenUnlocked
        };
        return SaveGame(slotId, data);
    }

    public static SaveData LoadGame(int slotId)
    {
        string path = GetSlotFilePath(slotId);
        if (!TryReadSaveFile(path, out SaveData data))
            return null;

        ActiveSlotId = Mathf.Max(1, slotId);
        return data;
    }

    public static void DeleteSave(int slotId)
    {
        string path = GetSlotFilePath(slotId);
        if (File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Failed to delete save slot {slotId}: {ex.Message}");
            }
        }
    }

    public static int GetNextAvailableSlotId()
    {
        for (int i = 1; i <= DefaultSlotCount; i++)
        {
            if (!File.Exists(GetSlotFilePath(i)))
                return i;
        }
        return 1;
    }

    // =========================================================================
    // BACKWARD-COMPATIBLE HELPERS (Used by PauseMenuManager & Legacy Callers)
    // =========================================================================

    public static bool HasValidSave() => HasAnySave();

    public static bool TryLoad(out SaveData data)
    {
        data = LoadGame(ActiveSlotId);
        if (data != null) return true;

        List<SaveData> all = GetAllSaves();
        if (all.Count > 0)
        {
            data = all[0];
            ActiveSlotId = data.slotId;
            return true;
        }
        return false;
    }

    public static bool Save(SaveData data)
    {
        int slot = data != null && data.slotId >= 1 ? data.slotId : ActiveSlotId;
        return SaveGame(slot, data);
    }

    public static SaveData CreateNewGameSave(string firstSceneName = "SampleScene", int forcedSlotId = -1)
    {
        int slot = forcedSlotId >= 1 ? forcedSlotId : GetNextAvailableSlotId();
        var data = new SaveData
        {
            saveVersion = CurrentSaveVersion,
            slotId = slot,
            slotName = $"SLOT {slot:00}",
            sceneName = string.IsNullOrWhiteSpace(firstSceneName) ? "SampleScene" : firstSceneName,
            progressLabel = "SKY-BOX LID // INTRO",
            playerPosition = new Vector3(0f, 100.6f, 0f),
            playerHealth = 100f,
            tutorialCompleted = false,
            ravenUnlocked = false
        };
        SaveGame(slot, data);
        return data;
    }

    public static void DeleteSave()
    {
        DeleteSave(ActiveSlotId);
    }

    private static bool TryReadSaveFile(string path, out SaveData data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;

        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
                return false;

            SaveData parsed = JsonUtility.FromJson<SaveData>(json);
            if (parsed == null || parsed.saveVersion < 1 || string.IsNullOrWhiteSpace(parsed.sceneName))
                return false;

            if (parsed.slotId < 1) parsed.slotId = 1;
            if (string.IsNullOrWhiteSpace(parsed.slotName)) parsed.slotName = $"SLOT {parsed.slotId:00}";
            if (string.IsNullOrWhiteSpace(parsed.progressLabel))
                parsed.progressLabel = parsed.ravenUnlocked ? "COMBAT ARENA // RAVEN UNLOCKED" : "SKY-BOX LID // INTRO";

            data = parsed;
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SaveSystem] Failed to read save file '{path}': {ex.Message}");
            return false;
        }
    }

    // =========================================================================
    // AUDIO & DISPLAY SETTINGS
    // =========================================================================

    public static float GetMasterVolume()
    {
        return Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePrefKey, 1f));
    }

    public static void SetMasterVolume(float volume)
    {
        float clamped = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(VolumePrefKey, clamped);
        AudioListener.volume = clamped;
        PlayerPrefs.Save();
    }

    public static bool GetFullscreen()
    {
        return PlayerPrefs.GetInt(FullscreenPrefKey, Screen.fullScreen ? 1 : 0) == 1;
    }

    public static void SetFullscreen(bool fullscreen)
    {
        PlayerPrefs.SetInt(FullscreenPrefKey, fullscreen ? 1 : 0);
        Screen.fullScreen = fullscreen;
        PlayerPrefs.Save();
    }

    public static void ApplySavedSettings()
    {
        AudioListener.volume = GetMasterVolume();
        if (PlayerPrefs.HasKey(FullscreenPrefKey))
            Screen.fullScreen = GetFullscreen();
    }
}
