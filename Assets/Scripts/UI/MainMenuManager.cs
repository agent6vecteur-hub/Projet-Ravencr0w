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
/// - Fades in the top-right logo and bottom-right minimalist menu stack via PrimeTween.
/// - Checks SaveSystem on start to show/hide Continue and focus the first available button.
/// - Smoothly fades a full-screen black CanvasGroup overlay before loading scenes asynchronously.
/// </summary>
public class MainMenuManager : MonoBehaviour
{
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
    [SerializeField] private float optionsFadeDuration = 0.22f;

    private bool _isTransitioning;
    private bool _isOptionsOpen;
    private Coroutine _loadRoutine;
    private Vector2 _logoBasePos;
    private bool _logoPosCaptured;

    private void Awake()
    {
        // Guarantee normal time scale and unlocked cursor on title screen
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SaveSystem.ApplySavedSettings();

        if (logoRect != null)
        {
            _logoBasePos = logoRect.anchoredPosition;
            _logoPosCaptured = true;
        }

        if (optionsPanel != null)
        {
            optionsPanel.alpha = 0f;
            optionsPanel.interactable = false;
            optionsPanel.blocksRaycasts = false;
            optionsPanel.gameObject.SetActive(false);
        }
    }

    private void OnEnable()
    {
        if (continueButton != null) continueButton.onClick.AddListener(OnContinueClicked);
        if (newGameButton != null) newGameButton.onClick.AddListener(OnNewGameClicked);
        if (optionsButton != null) optionsButton.onClick.AddListener(OnOptionsClicked);
        if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);
        if (optionsBackButton != null) optionsBackButton.onClick.AddListener(CloseOptions);

        if (masterVolumeSlider != null)
            masterVolumeSlider.onValueChanged.AddListener(HandleVolumeChanged);
        if (fullscreenToggle != null)
            fullscreenToggle.onValueChanged.AddListener(HandleFullscreenChanged);
    }

    private void OnDisable()
    {
        if (continueButton != null) continueButton.onClick.RemoveListener(OnContinueClicked);
        if (newGameButton != null) newGameButton.onClick.RemoveListener(OnNewGameClicked);
        if (optionsButton != null) optionsButton.onClick.RemoveListener(OnOptionsClicked);
        if (quitButton != null) quitButton.onClick.RemoveListener(OnQuitClicked);
        if (optionsBackButton != null) optionsBackButton.onClick.RemoveListener(CloseOptions);

        if (masterVolumeSlider != null)
            masterVolumeSlider.onValueChanged.RemoveListener(HandleVolumeChanged);
        if (fullscreenToggle != null)
            fullscreenToggle.onValueChanged.RemoveListener(HandleFullscreenChanged);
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

        if (_isOptionsOpen)
        {
            bool cancelPressed = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                                 || (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
            if (cancelPressed)
                CloseOptions();
        }
    }

    private void OnDestroy()
    {
        if (_loadRoutine != null)
            StopCoroutine(_loadRoutine);

        StopAllManagedTweens();
    }

    public void OnContinueClicked()
    {
        if (_isTransitioning) return;

        string sceneToLoad = newGameSceneName;
        if (SaveSystem.TryLoad(out SaveSystem.SaveData saveData) && !string.IsNullOrWhiteSpace(saveData.sceneName))
            sceneToLoad = saveData.sceneName;

        BeginSceneTransition(sceneToLoad);
    }

    public void OnNewGameClicked()
    {
        if (_isTransitioning) return;

        SaveSystem.CreateNewGameSave(newGameSceneName);
        BeginSceneTransition(newGameSceneName);
    }

    public void OnOptionsClicked()
    {
        if (_isTransitioning || _isOptionsOpen || optionsPanel == null) return;

        _isOptionsOpen = true;
        SyncOptionsWidgets();

        optionsPanel.gameObject.SetActive(true);
        optionsPanel.interactable = true;
        optionsPanel.blocksRaycasts = true;

        Tween.StopAll(optionsPanel);
        Tween.Alpha(optionsPanel, 1f, optionsFadeDuration, Ease.OutQuad, useUnscaledTime: true);

        if (menuStackCanvasGroup != null)
        {
            menuStackCanvasGroup.interactable = false;
            Tween.StopAll(menuStackCanvasGroup);
            Tween.Alpha(menuStackCanvasGroup, 0.25f, optionsFadeDuration, Ease.OutQuad, useUnscaledTime: true);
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
        Tween.Alpha(optionsPanel, 0f, optionsFadeDuration, Ease.OutQuad, useUnscaledTime: true)
            .OnComplete(this, static mgr =>
            {
                if (mgr != null && !mgr._isOptionsOpen && mgr.optionsPanel != null)
                    mgr.optionsPanel.gameObject.SetActive(false);
            });

        if (menuStackCanvasGroup != null)
        {
            menuStackCanvasGroup.interactable = true;
            Tween.StopAll(menuStackCanvasGroup);
            Tween.Alpha(menuStackCanvasGroup, 1f, optionsFadeDuration, Ease.OutQuad, useUnscaledTime: true);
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

    private void ConfigureSaveDependentMenu()
    {
        bool hasValidSave = SaveSystem.HasValidSave();

        if (continueButton != null)
        {
            continueButton.gameObject.SetActive(hasValidSave);
            continueButton.interactable = hasValidSave;
        }

        // Build clean explicit vertical navigation across visible buttons
        var activeButtons = new List<UnityEngine.UI.Button>(4);
        if (hasValidSave && continueButton != null) activeButtons.Add(continueButton);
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

        if (activeButtons.Count > 0)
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
    }
}
