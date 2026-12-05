using System.Collections;
using System.Collections.Generic;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Reusable Breath of the Wild-style minimalist Pause Menu for Glitchborn gameplay scenes.
/// - Triggered via New Input System (Escape / Gamepad Start, or optional InputActionReference).
/// - Coordinates cleanly with InventoryUIController and Game Over state.
/// - Uses PrimeTween with useUnscaledTime: true so all transitions play while Time.timeScale == 0f.
/// - Always restores Time.timeScale = 1f before loading MainMenu or on destroy.
/// </summary>
public class PauseMenuManager : MonoBehaviour
{
    [Header("Scene Routing")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    [Header("Optional Input Action Override")]
    [SerializeField] private InputActionReference pauseAction;

    [Header("Pause UI Containers")]
    [SerializeField] private GameObject pauseRoot;
    [SerializeField] private CanvasGroup backdropCanvasGroup;
    [SerializeField] private CanvasGroup menuPanelCanvasGroup;
    [SerializeField] private RectTransform menuPanelRect;
    [SerializeField] private CanvasGroup fadeOverlay;

    [Header("Pause Buttons")]
    [SerializeField] private UnityEngine.UI.Button resumeButton;
    [SerializeField] private UnityEngine.UI.Button optionsButton;
    [SerializeField] private UnityEngine.UI.Button returnToTitleButton;
    [SerializeField] private UnityEngine.UI.Button quitButton;

    [Header("Options Sub-Panel")]
    [SerializeField] private CanvasGroup optionsPanel;
    [SerializeField] private UnityEngine.UI.Slider masterVolumeSlider;
    [SerializeField] private TMP_Text masterVolumeValueText;
    [SerializeField] private UnityEngine.UI.Toggle fullscreenToggle;
    [SerializeField] private UnityEngine.UI.Button optionsBackButton;

    [Header("Animation Timings (Unscaled Time)")]
    [SerializeField] private float openFadeDuration = 0.20f;
    [SerializeField] private float closeFadeDuration = 0.16f;
    [SerializeField] private float panelSlideOffset = 28f;
    [SerializeField] private float sceneFadeOutDuration = 0.45f;

    public bool IsPaused => _isPaused;

    private bool _isPaused;
    private bool _isOptionsOpen;
    private bool _isTransitioning;
    private bool _inventoryWasOpenLastFrame;
    private Vector2 _menuPanelBasePos;
    private bool _panelPosCaptured;
    private Coroutine _transitionRoutine;

    private InventoryUIController _inventoryUi;
    private readonly List<Behaviour> _suspendedGameplayBehaviours = new List<Behaviour>(12);

    private void Awake()
    {
        SaveSystem.ApplySavedSettings();

        if (menuPanelRect != null)
        {
            _menuPanelBasePos = menuPanelRect.anchoredPosition;
            _panelPosCaptured = true;
        }

        HideImmediate();
    }

    private void OnEnable()
    {
        if (pauseAction != null && pauseAction.action != null)
            pauseAction.action.Enable();

        if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
        if (optionsButton != null) optionsButton.onClick.AddListener(OpenOptions);
        if (returnToTitleButton != null) returnToTitleButton.onClick.AddListener(ReturnToTitle);
        if (quitButton != null) quitButton.onClick.AddListener(QuitGame);
        if (optionsBackButton != null) optionsBackButton.onClick.AddListener(CloseOptions);

        if (masterVolumeSlider != null)
            masterVolumeSlider.onValueChanged.AddListener(HandleVolumeChanged);
        if (fullscreenToggle != null)
            fullscreenToggle.onValueChanged.AddListener(HandleFullscreenChanged);
    }

    private void OnDisable()
    {
        if (resumeButton != null) resumeButton.onClick.RemoveListener(Resume);
        if (optionsButton != null) optionsButton.onClick.RemoveListener(OpenOptions);
        if (returnToTitleButton != null) returnToTitleButton.onClick.RemoveListener(ReturnToTitle);
        if (quitButton != null) quitButton.onClick.RemoveListener(QuitGame);
        if (optionsBackButton != null) optionsBackButton.onClick.RemoveListener(CloseOptions);

        if (masterVolumeSlider != null)
            masterVolumeSlider.onValueChanged.RemoveListener(HandleVolumeChanged);
        if (fullscreenToggle != null)
            fullscreenToggle.onValueChanged.RemoveListener(HandleFullscreenChanged);
    }

    private void Start()
    {
        _inventoryUi = FindAnyObjectByType<InventoryUIController>();
        ConfigureExplicitNavigation();
    }

    private void Update()
    {
        if (_isTransitioning) return;

        bool inventoryOpenNow = _inventoryUi != null && _inventoryUi.IsOpen;
        bool pausePressed = WasPausePressedThisFrame();

        if (pausePressed)
        {
            if (_isPaused)
            {
                if (_isOptionsOpen)
                    CloseOptions();
                else
                    Resume();
            }
            else if (!inventoryOpenNow && !_inventoryWasOpenLastFrame && Time.timeScale > 0.001f)
            {
                // Avoid colliding with Inventory closing on Escape or Game Over (Time.timeScale == 0)
                Pause();
            }
        }
        else if (_isPaused && _isOptionsOpen &&
                 Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame)
        {
            CloseOptions();
        }

        _inventoryWasOpenLastFrame = inventoryOpenNow;
    }

    private void OnDestroy()
    {
        if (_transitionRoutine != null)
            StopCoroutine(_transitionRoutine);

        StopAllManagedTweens();

        // Always restore Time.timeScale if destroyed while paused
        if (_isPaused)
            Time.timeScale = 1f;
    }

    public void Pause()
    {
        if (_isPaused || _isTransitioning) return;

        _isPaused = true;
        _isOptionsOpen = false;
        Time.timeScale = 0f;

        SuspendGameplayControls();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (pauseRoot != null)
            pauseRoot.SetActive(true);

        if (optionsPanel != null)
        {
            optionsPanel.alpha = 0f;
            optionsPanel.interactable = false;
            optionsPanel.blocksRaycasts = false;
            optionsPanel.gameObject.SetActive(false);
        }

        StopAllManagedTweens();

        if (backdropCanvasGroup != null)
        {
            backdropCanvasGroup.alpha = 0f;
            backdropCanvasGroup.interactable = true;
            backdropCanvasGroup.blocksRaycasts = true;
            Tween.Alpha(backdropCanvasGroup, 1f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (menuPanelCanvasGroup != null)
        {
            menuPanelCanvasGroup.alpha = 0f;
            menuPanelCanvasGroup.interactable = true;
            menuPanelCanvasGroup.blocksRaycasts = true;
            Tween.Alpha(menuPanelCanvasGroup, 1f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (menuPanelRect != null && _panelPosCaptured)
        {
            menuPanelRect.anchoredPosition = _menuPanelBasePos + new Vector2(panelSlideOffset, 0f);
            Tween.UIAnchoredPositionX(menuPanelRect, _menuPanelBasePos.x, openFadeDuration, Ease.OutCubic, useUnscaledTime: true);
        }

        if (resumeButton != null)
            SetSelectedUI(resumeButton.gameObject);
    }

    public void Resume()
    {
        if (!_isPaused || _isTransitioning) return;

        _isPaused = false;
        _isOptionsOpen = false;
        Time.timeScale = 1f;

        RestoreGameplayControls();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);

        StopAllManagedTweens();

        if (menuPanelCanvasGroup != null)
        {
            menuPanelCanvasGroup.interactable = false;
            menuPanelCanvasGroup.blocksRaycasts = false;
            Tween.Alpha(menuPanelCanvasGroup, 0f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (menuPanelRect != null && _panelPosCaptured)
        {
            Tween.UIAnchoredPositionX(menuPanelRect, _menuPanelBasePos.x + panelSlideOffset, closeFadeDuration, Ease.InQuad, useUnscaledTime: true);
        }

        if (optionsPanel != null && optionsPanel.gameObject.activeSelf)
        {
            optionsPanel.interactable = false;
            optionsPanel.blocksRaycasts = false;
            Tween.Alpha(optionsPanel, 0f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (backdropCanvasGroup != null)
        {
            backdropCanvasGroup.interactable = false;
            backdropCanvasGroup.blocksRaycasts = false;
            Tween.Alpha(backdropCanvasGroup, 0f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true)
                .OnComplete(this, static mgr =>
                {
                    if (mgr != null && !mgr._isPaused)
                        mgr.HideImmediate();
                });
        }
        else
        {
            HideImmediate();
        }
    }

    public void OpenOptions()
    {
        if (!_isPaused || _isOptionsOpen || _isTransitioning || optionsPanel == null) return;

        _isOptionsOpen = true;
        SyncOptionsWidgets();

        optionsPanel.gameObject.SetActive(true);
        optionsPanel.interactable = true;
        optionsPanel.blocksRaycasts = true;

        Tween.StopAll(optionsPanel);
        Tween.Alpha(optionsPanel, 1f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);

        if (menuPanelCanvasGroup != null)
        {
            menuPanelCanvasGroup.interactable = false;
            Tween.StopAll(menuPanelCanvasGroup);
            Tween.Alpha(menuPanelCanvasGroup, 0.25f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);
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
        Tween.Alpha(optionsPanel, 0f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true)
            .OnComplete(this, static mgr =>
            {
                if (mgr != null && !mgr._isOptionsOpen && mgr.optionsPanel != null)
                    mgr.optionsPanel.gameObject.SetActive(false);
            });

        if (menuPanelCanvasGroup != null)
        {
            menuPanelCanvasGroup.interactable = true;
            Tween.StopAll(menuPanelCanvasGroup);
            Tween.Alpha(menuPanelCanvasGroup, 1f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (optionsButton != null)
            SetSelectedUI(optionsButton.gameObject);
    }

    public void ReturnToTitle()
    {
        if (_isTransitioning) return;
        _isTransitioning = true;

        // Auto-save current scene progress before returning to Title
        SaveCurrentSceneProgress();

        if (_transitionRoutine != null)
            StopCoroutine(_transitionRoutine);

        _transitionRoutine = StartCoroutine(FadeAndReturnToTitleRoutine());
    }

    public void QuitGame()
    {
        if (_isTransitioning) return;
        _isTransitioning = true;

        SaveCurrentSceneProgress();
        Time.timeScale = 1f;

        if (fadeOverlay != null)
        {
            fadeOverlay.gameObject.SetActive(true);
            fadeOverlay.blocksRaycasts = true;
            Tween.StopAll(fadeOverlay);
            Tween.Alpha(fadeOverlay, 1f, 0.30f, Ease.InQuad, useUnscaledTime: true)
                .OnComplete(QuitApplication);
        }
        else
        {
            QuitApplication();
        }
    }

    private IEnumerator FadeAndReturnToTitleRoutine()
    {
        if (menuPanelCanvasGroup != null)
            menuPanelCanvasGroup.interactable = false;

        if (fadeOverlay != null)
        {
            fadeOverlay.gameObject.SetActive(true);
            fadeOverlay.blocksRaycasts = true;
            Tween.StopAll(fadeOverlay);
            Tween fadeTween = Tween.Alpha(fadeOverlay, 1f, sceneFadeOutDuration, Ease.InOutQuad, useUnscaledTime: true);
            while (fadeTween.isAlive)
                yield return null;
        }

        // CRITICAL: Always restore Time.timeScale = 1f before loading MainMenu
        Time.timeScale = 1f;
        _isPaused = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        AsyncOperation loadOp = SceneManager.LoadSceneAsync(mainMenuSceneName);
        if (loadOp == null)
        {
            Debug.LogError($"[PauseMenuManager] Failed to load '{mainMenuSceneName}'. Ensure it is added to Build Settings.");
            _isTransitioning = false;
            yield break;
        }

        while (!loadOp.isDone)
            yield return null;
    }

    private bool WasPausePressedThisFrame()
    {
        if (pauseAction != null && pauseAction.action != null && pauseAction.action.WasPressedThisFrame())
            return true;

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            return true;

        if (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame)
            return true;

        return false;
    }

    private void SuspendGameplayControls()
    {
        _suspendedGameplayBehaviours.Clear();

        SuspendEnabledInstances<ThirdPersonCamera>();
        SuspendEnabledInstances<PartyManager>();
        SuspendEnabledInstances<PlayerMovement>();
        SuspendEnabledInstances<PlayerCombat>();
        SuspendEnabledInstances<SupportCombat>();
        SuspendEnabledInstances<InventoryUIController>();
    }

    private void SuspendEnabledInstances<T>() where T : Behaviour
    {
        T[] instances = FindObjectsByType<T>();
        for (int i = 0; i < instances.Length; i++)
        {
            if (instances[i] != null && instances[i].enabled)
            {
                instances[i].enabled = false;
                _suspendedGameplayBehaviours.Add(instances[i]);
            }
        }
    }

    private void RestoreGameplayControls()
    {
        for (int i = 0; i < _suspendedGameplayBehaviours.Count; i++)
        {
            Behaviour b = _suspendedGameplayBehaviours[i];
            if (b != null)
                b.enabled = true;
        }
        _suspendedGameplayBehaviours.Clear();
    }

    private void SaveCurrentSceneProgress()
    {
        string activeScene = SceneManager.GetActiveScene().name;
        if (string.IsNullOrWhiteSpace(activeScene) || activeScene == mainMenuSceneName)
            return;

        Vector3 pos = Vector3.zero;
        float hp = 100f;

        PartyManager party = FindAnyObjectByType<PartyManager>();
        GameObject activeChar = party != null ? party.ActiveMember?.characterObject : null;
        if (activeChar != null)
        {
            pos = activeChar.transform.position;
            if (activeChar.TryGetComponent<PlayerHealth>(out var health))
                hp = health.CurrentHealth;
        }
        else
        {
            PlayerHealth fallbackHp = FindAnyObjectByType<PlayerHealth>();
            if (fallbackHp != null)
            {
                pos = fallbackHp.transform.position;
                hp = fallbackHp.CurrentHealth;
            }
        }

        SaveSystem.Save(new SaveSystem.SaveData
        {
            sceneName = activeScene,
            playerPosition = pos,
            playerHealth = hp
        });
    }

    private void ConfigureExplicitNavigation()
    {
        var buttons = new List<UnityEngine.UI.Button>(4);
        if (resumeButton != null) buttons.Add(resumeButton);
        if (optionsButton != null) buttons.Add(optionsButton);
        if (returnToTitleButton != null) buttons.Add(returnToTitleButton);
        if (quitButton != null) buttons.Add(quitButton);

        for (int i = 0; i < buttons.Count; i++)
        {
            UnityEngine.UI.Navigation nav = buttons[i].navigation;
            nav.mode = UnityEngine.UI.Navigation.Mode.Explicit;
            nav.selectOnUp = buttons[(i - 1 + buttons.Count) % buttons.Count];
            nav.selectOnDown = buttons[(i + 1) % buttons.Count];
            nav.selectOnLeft = null;
            nav.selectOnRight = null;
            buttons[i].navigation = nav;
        }
    }

    private void HideImmediate()
    {
        if (backdropCanvasGroup != null)
        {
            backdropCanvasGroup.alpha = 0f;
            backdropCanvasGroup.interactable = false;
            backdropCanvasGroup.blocksRaycasts = false;
        }

        if (menuPanelCanvasGroup != null)
        {
            menuPanelCanvasGroup.alpha = 0f;
            menuPanelCanvasGroup.interactable = false;
            menuPanelCanvasGroup.blocksRaycasts = false;
        }

        if (optionsPanel != null)
        {
            optionsPanel.alpha = 0f;
            optionsPanel.interactable = false;
            optionsPanel.blocksRaycasts = false;
            optionsPanel.gameObject.SetActive(false);
        }

        if (fadeOverlay != null)
        {
            fadeOverlay.alpha = 0f;
            fadeOverlay.blocksRaycasts = false;
            fadeOverlay.gameObject.SetActive(false);
        }

        if (pauseRoot != null)
            pauseRoot.SetActive(false);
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
        if (backdropCanvasGroup != null) Tween.StopAll(backdropCanvasGroup);
        if (menuPanelCanvasGroup != null) Tween.StopAll(menuPanelCanvasGroup);
        if (menuPanelRect != null) Tween.StopAll(menuPanelRect);
        if (optionsPanel != null) Tween.StopAll(optionsPanel);
        if (fadeOverlay != null) Tween.StopAll(fadeOverlay);
    }
}
