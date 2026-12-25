using System.Collections;
using System.Collections.Generic;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Modern Cyber-Tactical Split-Screen Pause Menu for Glitchborn:
/// - Left pane: Live 3D Mid-Action Freeze Showcase of the currently played character (frozen at exact combat pose,
///   isolated with character-signature neon rim lighting, subtle bullet-time parallax & drag-to-orbit 360°).
/// - Right pane: Sleek obsidian glass command deck + in-place System Options panel.
/// - Uses PrimeTween with useUnscaledTime: true so all transitions play while Time.timeScale == 0f.
/// </summary>
public class PauseMenuManager : MonoBehaviour
{
    private static readonly Color RavenAccentColor = new Color(0.910f, 0.271f, 0.784f, 1f); // #E845C8
    private static readonly Color CamiAccentColor = new Color(0.133f, 0.827f, 0.933f, 1f);  // #22D3EE

    [Header("Scene Routing")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    [Header("Optional Input Action Override")]
    [SerializeField] private InputActionReference pauseAction;

    [Header("Pause UI Containers")]
    [SerializeField] private GameObject pauseRoot;
    [SerializeField] private CanvasGroup backdropCanvasGroup;
    [SerializeField] private CanvasGroup menuPanelCanvasGroup;
    [SerializeField] private RectTransform menuPanelRect;
    [SerializeField] private CanvasGroup showcaseCanvasGroup;
    [SerializeField] private RectTransform showcaseRect;
    [SerializeField] private CanvasGroup fadeOverlay;

    [Header("Live Mid-Action 3D Showcase")]
    [SerializeField] private PauseActionShowcaseCamera showcaseCamera;
    [SerializeField] private UnityEngine.UI.RawImage showcaseRawImage;
    [SerializeField] private TMP_Text showcaseOverlineText;
    [SerializeField] private TMP_Text showcaseCharacterNameText;
    [SerializeField] private TMP_Text showcaseActionBadgeText;
    [SerializeField] private UnityEngine.UI.Image showcaseActionBadgeBg;
    [SerializeField] private TMP_Text showcaseFrameLockText;
    [SerializeField] private TMP_Text showcaseLoadoutText;
    [SerializeField] private TMP_Text showcaseHpValueText;
    [SerializeField] private UnityEngine.UI.Image showcaseHpFillImage;
    [SerializeField] private TMP_Text showcaseSyncValueText;
    [SerializeField] private UnityEngine.UI.Image showcaseSyncFillImage;
    [SerializeField] private TMP_Text footerStatusText;

    [Header("Dynamic Theme Accent Graphics")]
    [SerializeField] private UnityEngine.UI.Image[] themeAccentImages;
    [SerializeField] private TMP_Text[] themeAccentTexts;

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
    [SerializeField] private float openFadeDuration = 0.22f;
    [SerializeField] private float closeFadeDuration = 0.16f;
    [SerializeField] private float panelSlideOffset = 28f;
    [SerializeField] private float sceneFadeOutDuration = 0.45f;

    public bool IsPaused => _isPaused;

    private bool _isPaused;
    private bool _isOptionsOpen;
    private bool _isTransitioning;
    private bool _inventoryWasOpenLastFrame;
    private Vector2 _menuPanelBasePos;
    private Vector2 _showcaseBasePos;
    private bool _panelPosCaptured;
    private bool _showcasePosCaptured;
    private Coroutine _transitionRoutine;

    private InventoryUIController _inventoryUi;
    private GlitchbornHUD _gameplayHud;
    private bool _hidGameplayHud;
    private readonly List<Behaviour> _suspendedGameplayBehaviours = new List<Behaviour>(16);

    private void Awake()
    {
        SaveSystem.ApplySavedSettings();

        if (menuPanelRect != null)
        {
            _menuPanelBasePos = menuPanelRect.anchoredPosition;
            _panelPosCaptured = true;
        }

        if (showcaseRect != null)
        {
            _showcaseBasePos = showcaseRect.anchoredPosition;
            _showcasePosCaptured = true;
        }

        if (showcaseCamera == null)
            showcaseCamera = FindAnyObjectByType<PauseActionShowcaseCamera>();

        if (showcaseCamera != null && showcaseRawImage != null)
            showcaseCamera.BindRawImage(showcaseRawImage);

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
        _gameplayHud = FindAnyObjectByType<GlitchbornHUD>();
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

        if (showcaseCamera != null)
            showcaseCamera.EndShowcase();

        RestoreGameplayHudVisibility();

        if (_isPaused)
            Time.timeScale = 1f;
    }

    public void Pause()
    {
        if (_isPaused || _isTransitioning) return;

        // Resolve active character BEFORE suspending PartyManager
        GameObject activeChar = ResolveActiveCharacter(out string activeName, out string allyName, out bool isCami);
        Color accent = isCami ? CamiAccentColor : RavenAccentColor;

        _isPaused = true;
        _isOptionsOpen = false;
        Time.timeScale = 0f;

        SuspendGameplayControls();
        SetGameplayHudVisible(false);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (pauseRoot != null)
            pauseRoot.SetActive(true);

        ApplyCharacterThemeAndFreezeShowcase(activeChar, activeName, allyName, isCami, accent);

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

        if (showcaseCanvasGroup != null)
        {
            showcaseCanvasGroup.alpha = 0f;
            Tween.Alpha(showcaseCanvasGroup, 1f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (showcaseRect != null && _showcasePosCaptured)
        {
            showcaseRect.anchoredPosition = _showcaseBasePos - new Vector2(panelSlideOffset, 0f);
            Tween.UIAnchoredPositionX(showcaseRect, _showcaseBasePos.x, openFadeDuration, Ease.OutCubic, useUnscaledTime: true);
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

        Canvas.ForceUpdateCanvases();

        if (resumeButton != null)
            SetSelectedUI(resumeButton.gameObject);
    }

    public void Resume()
    {
        if (!_isPaused || _isTransitioning) return;

        _isPaused = false;
        _isOptionsOpen = false;
        Time.timeScale = 1f;

        if (showcaseCamera != null)
            showcaseCamera.EndShowcase();

        RestoreGameplayControls();
        RestoreGameplayHudVisibility();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);

        StopAllManagedTweens();

        if (showcaseCanvasGroup != null)
            Tween.Alpha(showcaseCanvasGroup, 0f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true);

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
        optionsPanel.alpha = 0f;
        Tween.Alpha(optionsPanel, 1f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);

        if (menuPanelCanvasGroup != null)
        {
            menuPanelCanvasGroup.interactable = false;
            menuPanelCanvasGroup.blocksRaycasts = false;
            Tween.StopAll(menuPanelCanvasGroup);
            Tween.Alpha(menuPanelCanvasGroup, 0f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true);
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
            menuPanelCanvasGroup.blocksRaycasts = true;
            Tween.StopAll(menuPanelCanvasGroup);
            Tween.Alpha(menuPanelCanvasGroup, 1f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (optionsButton != null)
            SetSelectedUI(optionsButton.gameObject);
    }

    public void ReturnToTitle()
    {
        if (_isTransitioning) return;
        _isTransitioning = true;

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
        if (showcaseCamera != null)
            showcaseCamera.EndShowcase();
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

    private void ApplyCharacterThemeAndFreezeShowcase(GameObject activeChar, string activeName, string allyName, bool isCami, Color accent)
    {
        if (showcaseCamera == null)
            showcaseCamera = FindAnyObjectByType<PauseActionShowcaseCamera>();

        string actionLabel = "MID-ACTION // COMBAT READY";
        float normTime = 0f;
        if (showcaseCamera != null)
        {
            if (showcaseRawImage != null)
                showcaseCamera.BindRawImage(showcaseRawImage);
            actionLabel = showcaseCamera.BeginShowcase(activeChar, accent, out normTime);
        }

        if (showcaseOverlineText != null)
        {
            showcaseOverlineText.text = "STASIS CAPTURE // LIVE 3D FEED";
            showcaseOverlineText.color = accent;
        }

        if (showcaseCharacterNameText != null)
            showcaseCharacterNameText.text = activeName;

        if (showcaseActionBadgeText != null)
        {
            showcaseActionBadgeText.text = actionLabel;
            showcaseActionBadgeText.color = accent;
        }

        if (showcaseActionBadgeBg != null)
        {
            Color bg = accent;
            bg.a = 0.18f;
            showcaseActionBadgeBg.color = bg;
        }

        if (showcaseFrameLockText != null)
            showcaseFrameLockText.text = $"PHASE LOCK {(normTime * 100f):00.0}%   |   T+{Time.time:00.0}s";

        if (showcaseLoadoutText != null)
        {
            showcaseLoadoutText.text = isCami
                ? "ROLE: RANGED SUPPORT   •   ARMAMENT: PULSE BLASTER"
                : "ROLE: MELEE STRIKER   •   ARMAMENT: ENERGY BLADE";
        }

        float curHp = 100f;
        float maxHp = 100f;
        if (activeChar != null && activeChar.TryGetComponent<PlayerHealth>(out var hp))
        {
            curHp = hp.CurrentHealth;
            maxHp = hp.MaxHealth;
        }
        float hpRatio = maxHp > 0f ? Mathf.Clamp01(curHp / maxHp) : 0f;
        if (showcaseHpFillImage != null)
            showcaseHpFillImage.fillAmount = hpRatio;
        if (showcaseHpValueText != null)
            showcaseHpValueText.text = $"HP {Mathf.CeilToInt(curHp)}/{Mathf.CeilToInt(maxHp)}";

        float syncRatio = 1f;
        if (activeChar != null && activeChar.TryGetComponent<CamiStealth>(out var stealth))
            syncRatio = stealth.EnergyNormalized;
        if (showcaseSyncFillImage != null)
            showcaseSyncFillImage.fillAmount = syncRatio;
        if (showcaseSyncValueText != null)
            showcaseSyncValueText.text = $"SYNC {Mathf.RoundToInt(syncRatio * 100f)}%";

        if (footerStatusText != null)
        {
            string rawScene = SceneManager.GetActiveScene().name;
            string sceneTitle = rawScene == "SampleScene" ? "COMBAT ARENA 01" : rawScene.ToUpperInvariant();
            footerStatusText.text = $"SECTOR: {sceneTitle}  •  ALLY: {allyName}  •  AUTO-SAVE READY";
        }

        if (themeAccentImages != null)
        {
            for (int i = 0; i < themeAccentImages.Length; i++)
            {
                if (themeAccentImages[i] == null) continue;
                float preservedAlpha = themeAccentImages[i].color.a;
                Color c = accent;
                c.a = preservedAlpha > 0.01f ? preservedAlpha : 0.85f;
                themeAccentImages[i].color = c;
            }
        }

        if (themeAccentTexts != null)
        {
            for (int i = 0; i < themeAccentTexts.Length; i++)
            {
                if (themeAccentTexts[i] == null) continue;
                themeAccentTexts[i].color = accent;
            }
        }

        BotwMenuButton[] menuBtns = pauseRoot != null
            ? pauseRoot.GetComponentsInChildren<BotwMenuButton>(true)
            : GetComponentsInChildren<BotwMenuButton>(true);
        for (int i = 0; i < menuBtns.Length; i++)
        {
            if (menuBtns[i] != null)
                menuBtns[i].SetAccentTheme(accent);
        }
    }

    private static GameObject ResolveActiveCharacter(out string activeName, out string allyName, out bool isCami)
    {
        PartyManager party = FindAnyObjectByType<PartyManager>();
        GameObject activeGo = party != null ? party.ActiveMember?.characterObject : null;
        if (activeGo == null)
        {
            PlayerHealth fallbackHp = FindAnyObjectByType<PlayerHealth>();
            activeGo = fallbackHp != null ? fallbackHp.gameObject : null;
        }

        isCami = activeGo != null && (activeGo.GetComponent<SupportCombat>() != null || activeGo.name.Contains("Support"));
        activeName = isCami ? "CAMI" : "RAVEN";
        allyName = isCami ? "RAVEN" : "CAMI";
        return activeGo;
    }

    private void SetGameplayHudVisible(bool visible)
    {
        if (_gameplayHud == null)
            _gameplayHud = FindAnyObjectByType<GlitchbornHUD>();

        if (_gameplayHud == null) return;

        if (!visible)
        {
            if (_gameplayHud.gameObject.activeSelf)
            {
                _gameplayHud.gameObject.SetActive(false);
                _hidGameplayHud = true;
            }
        }
        else
        {
            RestoreGameplayHudVisibility();
        }
    }

    private void RestoreGameplayHudVisibility()
    {
        if (_hidGameplayHud && _gameplayHud != null)
            _gameplayHud.gameObject.SetActive(true);
        _hidGameplayHud = false;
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

        if (showcaseCamera != null)
            showcaseCamera.EndShowcase();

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

        if (showcaseCanvasGroup != null)
            showcaseCanvasGroup.alpha = 0f;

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
        if (showcaseCanvasGroup != null) Tween.StopAll(showcaseCanvasGroup);
        if (showcaseRect != null) Tween.StopAll(showcaseRect);
        if (menuPanelCanvasGroup != null) Tween.StopAll(menuPanelCanvasGroup);
        if (menuPanelRect != null) Tween.StopAll(menuPanelRect);
        if (optionsPanel != null) Tween.StopAll(optionsPanel);
        if (fadeOverlay != null) Tween.StopAll(fadeOverlay);
    }
}
