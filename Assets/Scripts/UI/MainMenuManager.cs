using System;
using System.Collections;
using System.Collections.Generic;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Controls the Breath of the Wild-style Title Screen in the MainMenu scene.
/// - Dynamically shows/hides Continue based on SaveSystem.HasAnySave().
/// - Clicking Continue opens a sleek, PrimeTween-animated Save Slot Selector panel
///   listing every available save slot with slot name, date/time, progress, Load, and Delete buttons.
/// - Smoothly fades a full-screen black CanvasGroup overlay before loading scenes asynchronously.
/// </summary>
public class MainMenuManager : MonoBehaviour
{
    [Serializable]
    public class SaveSlotCardRefs
    {
        public GameObject cardRoot;
        public TMP_Text slotTitleText;
        public TMP_Text timestampText;
        public TMP_Text progressText;
        public UnityEngine.UI.Image accentStrip;
        public UnityEngine.UI.Button loadButton;
        public UnityEngine.UI.Button deleteButton;
    }

    private static readonly Color CamiCyanAccent = new Color(0.133f, 0.827f, 0.933f, 1f);
    private static readonly Color RavenPinkAccent = new Color(0.910f, 0.271f, 0.784f, 1f);

    [Header("Scene Routing")]
    [SerializeField] private string newGameSceneName = "SampleScene";

    [Header("Title & Menu Groups")]
    [SerializeField] private CanvasGroup logoCanvasGroup;
    [SerializeField] private RectTransform logoRect;
    [SerializeField] private CanvasGroup menuStackCanvasGroup;
    [SerializeField] private CanvasGroup fadeOverlay;

    [Header("Menu Buttons")]
    [SerializeField] private UnityEngine.UI.Button continueButton;
    [SerializeField] private UnityEngine.UI.Button newGameButton;
    [SerializeField] private UnityEngine.UI.Button optionsButton;
    [SerializeField] private UnityEngine.UI.Button quitButton;

    [Header("Save Slot Selector Sub-Panel")]
    [SerializeField] private CanvasGroup saveSelectorPanel;
    [SerializeField] private RectTransform saveSelectorRect;
    [SerializeField] private SaveSlotCardRefs[] saveSlotCards;
    [SerializeField] private TMP_Text saveEmptyMessageText;
    [SerializeField] private UnityEngine.UI.Button saveSelectorBackButton;

    [Header("Options Sub-Panel")]
    [SerializeField] private CanvasGroup optionsPanel;
    [SerializeField] private UnityEngine.UI.Slider masterVolumeSlider;
    [SerializeField] private TMP_Text masterVolumeValueText;
    [SerializeField] private UnityEngine.UI.Toggle fullscreenToggle;
    [SerializeField] private UnityEngine.UI.Button optionsBackButton;

    [Header("Animation Timings")]
    [SerializeField] private float introFadeInDuration = 0.65f;
    [SerializeField] private float logoFadeDelay = 0.15f;
    [SerializeField] private float logoFadeDuration = 0.85f;
    [SerializeField] private float menuFadeDelay = 0.45f;
    [SerializeField] private float menuFadeDuration = 0.55f;
    [SerializeField] private float sceneFadeOutDuration = 0.65f;
    [SerializeField] private float subPanelFadeDuration = 0.24f;
    [SerializeField] private float subPanelSlideOffset = 28f;

    public bool IsSaveSelectorOpen => _isSaveSelectorOpen;

    private bool _isTransitioning;
    private bool _isOptionsOpen;
    private bool _isSaveSelectorOpen;
    private Coroutine _loadRoutine;
    private Vector2 _logoBasePos;
    private bool _logoPosCaptured;
    private Vector2 _saveSelectorBasePos;
    private bool _saveSelectorPosCaptured;

    private readonly List<SaveSystem.SaveData> _displayedSaves = new List<SaveSystem.SaveData>(4);

    private void Awake()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SaveSystem.ApplySavedSettings();

        if (logoRect != null)
        {
            _logoBasePos = logoRect.anchoredPosition;
            _logoPosCaptured = true;
        }

        if (saveSelectorRect != null)
        {
            _saveSelectorBasePos = saveSelectorRect.anchoredPosition;
            _saveSelectorPosCaptured = true;
        }

        HideSubPanelImmediate(optionsPanel);
        HideSubPanelImmediate(saveSelectorPanel);
    }

    private void OnEnable()
    {
        if (continueButton != null) continueButton.onClick.AddListener(OnContinueClicked);
        if (newGameButton != null) newGameButton.onClick.AddListener(OnNewGameClicked);
        if (optionsButton != null) optionsButton.onClick.AddListener(OnOptionsClicked);
        if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);
        if (optionsBackButton != null) optionsBackButton.onClick.AddListener(CloseOptions);
        if (saveSelectorBackButton != null) saveSelectorBackButton.onClick.AddListener(CloseSaveSelector);

        if (masterVolumeSlider != null)
            masterVolumeSlider.onValueChanged.AddListener(HandleVolumeChanged);
        if (fullscreenToggle != null)
            fullscreenToggle.onValueChanged.AddListener(HandleFullscreenChanged);

        ConfigureSaveDependentMenu();
    }

    private void OnDisable()
    {
        if (continueButton != null) continueButton.onClick.RemoveListener(OnContinueClicked);
        if (newGameButton != null) newGameButton.onClick.RemoveListener(OnNewGameClicked);
        if (optionsButton != null) optionsButton.onClick.RemoveListener(OnOptionsClicked);
        if (quitButton != null) quitButton.onClick.RemoveListener(OnQuitClicked);
        if (optionsBackButton != null) optionsBackButton.onClick.RemoveListener(CloseOptions);
        if (saveSelectorBackButton != null) saveSelectorBackButton.onClick.RemoveListener(CloseSaveSelector);

        if (masterVolumeSlider != null)
            masterVolumeSlider.onValueChanged.RemoveListener(HandleVolumeChanged);
        if (fullscreenToggle != null)
            fullscreenToggle.onValueChanged.RemoveListener(HandleFullscreenChanged);

        ClearSlotCardListeners();
    }

    private void Start()
    {
        ConfigureSaveDependentMenu();
        SyncOptionsWidgets();
        PlayStartupIntro();
    }

    private void Update()
    {
        if (_isTransitioning) return;

        bool cancelPressed = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                             || (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);

        if (!cancelPressed) return;

        if (_isSaveSelectorOpen)
            CloseSaveSelector();
        else if (_isOptionsOpen)
            CloseOptions();
    }

    private void OnDestroy()
    {
        if (_loadRoutine != null)
            StopCoroutine(_loadRoutine);

        StopAllManagedTweens();
    }

    public void OnContinueClicked()
    {
        if (_isTransitioning || _isOptionsOpen) return;

        if (!SaveSystem.HasAnySave())
        {
            ConfigureSaveDependentMenu();
            return;
        }

        if (saveSelectorPanel != null)
        {
            OpenSaveSelector();
            return;
        }

        // Safe fallback if Save Selector panel isn't wired yet
        if (SaveSystem.TryLoad(out SaveSystem.SaveData latest))
            LoadSaveSlot(latest.slotId);
    }

    public void OnNewGameClicked()
    {
        if (_isTransitioning) return;

        SaveSystem.CreateNewGameSave(newGameSceneName);
        IntroSequenceManager.RequestNewGameOnSceneLoad();
        BeginSceneTransition(newGameSceneName);
    }

    public void OpenSaveSelector()
    {
        if (_isTransitioning || _isSaveSelectorOpen || saveSelectorPanel == null) return;

        _isSaveSelectorOpen = true;
        RefreshSaveSlotCards();

        saveSelectorPanel.gameObject.SetActive(true);
        saveSelectorPanel.interactable = true;
        saveSelectorPanel.blocksRaycasts = true;

        Tween.StopAll(saveSelectorPanel);
        saveSelectorPanel.alpha = 0f;
        Tween.Alpha(saveSelectorPanel, 1f, subPanelFadeDuration, Ease.OutQuad, useUnscaledTime: true);

        if (saveSelectorRect != null && _saveSelectorPosCaptured)
        {
            Tween.StopAll(saveSelectorRect);
            saveSelectorRect.anchoredPosition = _saveSelectorBasePos + new Vector2(subPanelSlideOffset, 0f);
            Tween.UIAnchoredPositionX(saveSelectorRect, _saveSelectorBasePos.x, subPanelFadeDuration, Ease.OutCubic, useUnscaledTime: true);
        }

        if (menuStackCanvasGroup != null)
        {
            menuStackCanvasGroup.interactable = false;
            Tween.StopAll(menuStackCanvasGroup);
            Tween.Alpha(menuStackCanvasGroup, 0.22f, subPanelFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        GameObject focusTarget = saveSelectorBackButton != null ? saveSelectorBackButton.gameObject : null;
        if (saveSlotCards != null && saveSlotCards.Length > 0 && saveSlotCards[0] != null &&
            saveSlotCards[0].cardRoot != null && saveSlotCards[0].cardRoot.activeSelf && saveSlotCards[0].loadButton != null)
        {
            focusTarget = saveSlotCards[0].loadButton.gameObject;
        }
        SetSelectedUI(focusTarget);
    }

    public void CloseSaveSelector()
    {
        if (!_isSaveSelectorOpen || saveSelectorPanel == null) return;

        _isSaveSelectorOpen = false;
        saveSelectorPanel.interactable = false;
        saveSelectorPanel.blocksRaycasts = false;

        Tween.StopAll(saveSelectorPanel);
        Tween.Alpha(saveSelectorPanel, 0f, subPanelFadeDuration, Ease.OutQuad, useUnscaledTime: true)
            .OnComplete(this, static mgr =>
            {
                if (mgr != null && !mgr._isSaveSelectorOpen && mgr.saveSelectorPanel != null)
                    mgr.saveSelectorPanel.gameObject.SetActive(false);
            });

        if (menuStackCanvasGroup != null)
        {
            menuStackCanvasGroup.interactable = true;
            Tween.StopAll(menuStackCanvasGroup);
            Tween.Alpha(menuStackCanvasGroup, 1f, subPanelFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        ConfigureSaveDependentMenu();
    }

    public void LoadSaveSlot(int slotId)
    {
        if (_isTransitioning) return;

        SaveSystem.SaveData data = SaveSystem.LoadGame(slotId);
        if (data == null)
        {
            RefreshSaveSlotCards();
            return;
        }

        if (data.tutorialCompleted)
            IntroSequenceManager.ClearPendingNewGame();
        else
            IntroSequenceManager.RequestNewGameOnSceneLoad();

        string targetScene = string.IsNullOrWhiteSpace(data.sceneName) ? newGameSceneName : data.sceneName;
        BeginSceneTransition(targetScene);
    }

    public void DeleteSaveSlot(int slotId)
    {
        if (_isTransitioning) return;

        SaveSystem.DeleteSave(slotId);
        RefreshSaveSlotCards();
        ConfigureSaveDependentMenu();

        if (!SaveSystem.HasAnySave() && _isSaveSelectorOpen)
            CloseSaveSelector();
    }

    public void OnOptionsClicked()
    {
        if (_isTransitioning || _isOptionsOpen || _isSaveSelectorOpen || optionsPanel == null) return;

        _isOptionsOpen = true;
        SyncOptionsWidgets();

        optionsPanel.gameObject.SetActive(true);
        optionsPanel.interactable = true;
        optionsPanel.blocksRaycasts = true;

        Tween.StopAll(optionsPanel);
        Tween.Alpha(optionsPanel, 1f, subPanelFadeDuration, Ease.OutQuad, useUnscaledTime: true);

        if (menuStackCanvasGroup != null)
        {
            menuStackCanvasGroup.interactable = false;
            Tween.StopAll(menuStackCanvasGroup);
            Tween.Alpha(menuStackCanvasGroup, 0.25f, subPanelFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        GameObject focusTarget = masterVolumeSlider != null
            ? masterVolumeSlider.gameObject
            : (optionsBackButton != null ? optionsBackButton.gameObject : null);
        SetSelectedUI(focusTarget);
    }

    public void CloseOptions()
    {
        if (!_isOptionsOpen || optionsPanel == null) return;

        _isOptionsOpen = false;
        optionsPanel.interactable = false;
        optionsPanel.blocksRaycasts = false;

        Tween.StopAll(optionsPanel);
        Tween.Alpha(optionsPanel, 0f, subPanelFadeDuration, Ease.OutQuad, useUnscaledTime: true)
            .OnComplete(this, static mgr =>
            {
                if (mgr != null && !mgr._isOptionsOpen && mgr.optionsPanel != null)
                    mgr.optionsPanel.gameObject.SetActive(false);
            });

        if (menuStackCanvasGroup != null)
        {
            menuStackCanvasGroup.interactable = true;
            Tween.StopAll(menuStackCanvasGroup);
            Tween.Alpha(menuStackCanvasGroup, 1f, subPanelFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (optionsButton != null)
            SetSelectedUI(optionsButton.gameObject);
    }

    public void OnQuitClicked()
    {
        if (_isTransitioning) return;
        _isTransitioning = true;

        if (fadeOverlay != null)
        {
            fadeOverlay.gameObject.SetActive(true);
            fadeOverlay.blocksRaycasts = true;
            Tween.StopAll(fadeOverlay);
            Tween.Alpha(fadeOverlay, 1f, 0.35f, Ease.InQuad, useUnscaledTime: true)
                .OnComplete(QuitApplication);
        }
        else
        {
            QuitApplication();
        }
    }

    public void RefreshSaveSlotCards()
    {
        ClearSlotCardListeners();
        _displayedSaves.Clear();
        _displayedSaves.AddRange(SaveSystem.GetAllSaves());

        if (saveEmptyMessageText != null)
            saveEmptyMessageText.gameObject.SetActive(_displayedSaves.Count == 0);

        if (saveSlotCards == null) return;

        for (int i = 0; i < saveSlotCards.Length; i++)
        {
            SaveSlotCardRefs card = saveSlotCards[i];
            if (card == null || card.cardRoot == null) continue;

            if (i < _displayedSaves.Count)
            {
                SaveSystem.SaveData data = _displayedSaves[i];
                int capturedSlotId = data.slotId;

                card.cardRoot.SetActive(true);

                if (card.slotTitleText != null)
                    card.slotTitleText.text = string.IsNullOrWhiteSpace(data.slotName) ? $"SLOT {data.slotId:00}" : data.slotName.ToUpperInvariant();

                if (card.timestampText != null)
                    card.timestampText.text = data.GetFormattedTimestamp();

                if (card.progressText != null)
                {
                    string allyTag = data.ravenUnlocked ? "RAVEN UNLOCKED" : "CAMI SOLO";
                    card.progressText.text = $"{data.progressLabel}   •   HP {Mathf.CeilToInt(data.playerHealth)}   •   {allyTag}";
                }

                if (card.accentStrip != null)
                    card.accentStrip.color = data.ravenUnlocked ? RavenPinkAccent : CamiCyanAccent;

                if (card.loadButton != null)
                    card.loadButton.onClick.AddListener(() => LoadSaveSlot(capturedSlotId));

                if (card.deleteButton != null)
                    card.deleteButton.onClick.AddListener(() => DeleteSaveSlot(capturedSlotId));
            }
            else
            {
                card.cardRoot.SetActive(false);
            }
        }
    }

    private void ClearSlotCardListeners()
    {
        if (saveSlotCards == null) return;
        for (int i = 0; i < saveSlotCards.Length; i++)
        {
            if (saveSlotCards[i] == null) continue;
            if (saveSlotCards[i].loadButton != null) saveSlotCards[i].loadButton.onClick.RemoveAllListeners();
            if (saveSlotCards[i].deleteButton != null) saveSlotCards[i].deleteButton.onClick.RemoveAllListeners();
        }
    }

    private void ConfigureSaveDependentMenu()
    {
        bool hasAnySave = SaveSystem.HasAnySave();

        if (continueButton != null)
        {
            continueButton.gameObject.SetActive(hasAnySave);
            continueButton.interactable = hasAnySave;
        }

        var activeButtons = new List<UnityEngine.UI.Button>(4);
        if (hasAnySave && continueButton != null) activeButtons.Add(continueButton);
        if (newGameButton != null) activeButtons.Add(newGameButton);
        if (optionsButton != null) activeButtons.Add(optionsButton);
        if (quitButton != null) activeButtons.Add(quitButton);

        for (int i = 0; i < activeButtons.Count; i++)
        {
            UnityEngine.UI.Navigation nav = activeButtons[i].navigation;
            nav.mode = UnityEngine.UI.Navigation.Mode.Explicit;
            nav.selectOnUp = activeButtons[(i - 1 + activeButtons.Count) % activeButtons.Count];
            nav.selectOnDown = activeButtons[(i + 1) % activeButtons.Count];
            nav.selectOnLeft = null;
            nav.selectOnRight = null;
            activeButtons[i].navigation = nav;
        }

        if (activeButtons.Count > 0 && !_isSaveSelectorOpen && !_isOptionsOpen)
            SetSelectedUI(activeButtons[0].gameObject);
    }

    private void PlayStartupIntro()
    {
        StopAllManagedTweens();

        if (fadeOverlay != null)
        {
            fadeOverlay.gameObject.SetActive(true);
            fadeOverlay.alpha = 1f;
            fadeOverlay.blocksRaycasts = true;
            Tween.Alpha(fadeOverlay, 0f, introFadeInDuration, Ease.OutQuad, useUnscaledTime: true)
                .OnComplete(this, static mgr =>
                {
                    if (mgr != null && !mgr._isTransitioning && mgr.fadeOverlay != null)
                    {
                        mgr.fadeOverlay.blocksRaycasts = false;
                        mgr.fadeOverlay.gameObject.SetActive(false);
                    }
                });
        }

        if (logoCanvasGroup != null)
        {
            logoCanvasGroup.alpha = 0f;
            Tween.Alpha(logoCanvasGroup, 1f, logoFadeDuration, Ease.OutSine, startDelay: logoFadeDelay, useUnscaledTime: true);
        }

        if (logoRect != null && _logoPosCaptured)
        {
            logoRect.anchoredPosition = _logoBasePos + new Vector2(0f, 14f);
            Tween.UIAnchoredPositionY(logoRect, _logoBasePos.y, logoFadeDuration, Ease.OutCubic, startDelay: logoFadeDelay, useUnscaledTime: true);
        }

        if (menuStackCanvasGroup != null)
        {
            menuStackCanvasGroup.alpha = 0f;
            menuStackCanvasGroup.interactable = true;
            menuStackCanvasGroup.blocksRaycasts = true;
            Tween.Alpha(menuStackCanvasGroup, 1f, menuFadeDuration, Ease.OutQuad, startDelay: menuFadeDelay, useUnscaledTime: true);
        }
    }

    private void BeginSceneTransition(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            sceneName = newGameSceneName;

        _isTransitioning = true;
        if (menuStackCanvasGroup != null)
            menuStackCanvasGroup.interactable = false;
        if (saveSelectorPanel != null)
            saveSelectorPanel.interactable = false;

        if (_loadRoutine != null)
            StopCoroutine(_loadRoutine);

        _loadRoutine = StartCoroutine(FadeAndLoadSceneRoutine(sceneName));
    }

    private IEnumerator FadeAndLoadSceneRoutine(string sceneName)
    {
        Time.timeScale = 1f;

        if (fadeOverlay != null)
        {
            fadeOverlay.gameObject.SetActive(true);
            fadeOverlay.blocksRaycasts = true;
            Tween.StopAll(fadeOverlay);
            Tween fadeTween = Tween.Alpha(fadeOverlay, 1f, sceneFadeOutDuration, Ease.InOutQuad, useUnscaledTime: true);
            while (fadeTween.isAlive)
                yield return null;
        }

        AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName);
        if (loadOp == null)
        {
            Debug.LogError($"[MainMenuManager] Failed to load scene '{sceneName}'. Ensure it is added to Build Settings.");
            _isTransitioning = false;
            if (menuStackCanvasGroup != null) menuStackCanvasGroup.interactable = true;
            yield break;
        }

        while (!loadOp.isDone)
            yield return null;
    }

    private static void HideSubPanelImmediate(CanvasGroup cg)
    {
        if (cg == null) return;
        cg.alpha = 0f;
        cg.interactable = false;
        cg.blocksRaycasts = false;
        cg.gameObject.SetActive(false);
    }

    private void SyncOptionsWidgets()
    {
        float vol = SaveSystem.GetMasterVolume();
        if (masterVolumeSlider != null)
            masterVolumeSlider.SetValueWithoutNotify(vol);
        UpdateVolumeLabel(vol);

        if (fullscreenToggle != null)
            fullscreenToggle.SetIsOnWithoutNotify(SaveSystem.GetFullscreen());
    }

    private void HandleVolumeChanged(float value)
    {
        SaveSystem.SetMasterVolume(value);
        UpdateVolumeLabel(value);
    }

    private void UpdateVolumeLabel(float volume)
    {
        if (masterVolumeValueText != null)
            masterVolumeValueText.text = $"{Mathf.RoundToInt(volume * 100f)}%";
    }

    private void HandleFullscreenChanged(bool isFullscreen)
    {
        SaveSystem.SetFullscreen(isFullscreen);
    }

    private static void SetSelectedUI(GameObject target)
    {
        if (target == null || EventSystem.current == null) return;
        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(target);
    }

    private static void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void StopAllManagedTweens()
    {
        Tween.StopAll(this);
        if (logoCanvasGroup != null) Tween.StopAll(logoCanvasGroup);
        if (logoRect != null) Tween.StopAll(logoRect);
        if (menuStackCanvasGroup != null) Tween.StopAll(menuStackCanvasGroup);
        if (fadeOverlay != null) Tween.StopAll(fadeOverlay);
        if (optionsPanel != null) Tween.StopAll(optionsPanel);
        if (saveSelectorPanel != null) Tween.StopAll(saveSelectorPanel);
        if (saveSelectorRect != null) Tween.StopAll(saveSelectorRect);
    }
}
