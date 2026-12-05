using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Lightweight JSON save & settings persistence for Project Glitchborn.
/// Stores save data in Application.persistentDataPath and validates integrity
/// before enabling the Title Screen's Continue button.
/// </summary>
public static class SaveSystem
{
    public const int CurrentSaveVersion = 1;
    private const string SaveFileName = "glitchborn_save.json";
    private const string VolumePrefKey = "Glitchborn.Options.MasterVolume";
    private const string FullscreenPrefKey = "Glitchborn.Options.Fullscreen";

    [Serializable]
    public class SaveData
    {
        public int saveVersion = CurrentSaveVersion;
        public string sceneName = "SampleScene";
        public Vector3 playerPosition;
        public float playerHealth = 100f;
        public string savedAtUtc;
    }

    public static string SaveFilePath => Path.Combine(Application.persistentDataPath, SaveFileName);

    public static bool HasValidSave()
    {
        return TryLoad(out _);
    }

    public static bool TryLoad(out SaveData data)
    {
        data = null;
        string path = SaveFilePath;
        if (!File.Exists(path))
            return false;

        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
                return false;

            SaveData parsed = JsonUtility.FromJson<SaveData>(json);
            if (parsed == null || parsed.saveVersion < 1 || string.IsNullOrWhiteSpace(parsed.sceneName))
                return false;

            data = parsed;
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SaveSystem] Failed to read save file at '{path}': {ex.Message}");
            return false;
        }
    }

    public static bool Save(SaveData data)
    {
        if (data == null || string.IsNullOrWhiteSpace(data.sceneName))
            return false;

        data.saveVersion = CurrentSaveVersion;
        data.savedAtUtc = DateTime.UtcNow.ToString("o");

        try
        {
            string dir = Path.GetDirectoryName(SaveFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = JsonUtility.ToJson(data, prettyPrint: true);
            File.WriteAllText(SaveFilePath, json);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveSystem] Failed to write save file: {ex.Message}");
            return false;
        }
    }

    public static SaveData CreateNewGameSave(string firstSceneName = "SampleScene")
    {
        var data = new SaveData
        {
            saveVersion = CurrentSaveVersion,
            sceneName = string.IsNullOrWhiteSpace(firstSceneName) ? "SampleScene" : firstSceneName,
            playerPosition = Vector3.zero,
            playerHealth = 100f,
            savedAtUtc = DateTime.UtcNow.ToString("o")
        };
        Save(data);
        return data;
    }

    public static void DeleteSave()
    {
        string path = SaveFilePath;
        if (File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Failed to delete save file: {ex.Message}");
            }
        }
    }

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
