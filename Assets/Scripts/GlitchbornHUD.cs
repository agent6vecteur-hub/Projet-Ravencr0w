using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using TMPro;
using PrimeTween;

/// <summary>
/// Modern Cyber-Tactical uGUI HUD controller for Glitchborn:
/// - Live 3D miniature face-lock feed beside the active character's health & sync/stealth bars
/// - Seamless PartyManager integration (Raven <-> Cami switching, active role badge, standby ally mini-card)
/// - Top-center Locked Enemy threat bar + dynamic screen-space Lock-On reticle
/// - Transient combat toast notifications and party-aware Game Over / Respawn overlay.
/// </summary>
public class GlitchbornHUD : MonoBehaviour
{
    // Visual design palette tokens (Cyber-Tactical Obsidian + Character Neon Accents)
    private static readonly Color RavenAccentColor = new Color(0.910f, 0.271f, 0.784f, 1f);       // #E845C8 Magenta-Violet
    private static readonly Color CamiAccentColor = new Color(0.133f, 0.827f, 0.933f, 1f);        // #22D3EE Electric Cyan
    private static readonly Color HealthNormalColor = new Color(0.165f, 0.863f, 0.620f, 1f);      // #2ADC9E Mint Emerald
    private static readonly Color HealthWarningColor = new Color(0.961f, 0.620f, 0.043f, 1f);     // #F59E0B Amber
    private static readonly Color HealthCriticalColor = new Color(0.957f, 0.247f, 0.369f, 1f);    // #F43F5E Crimson
    private static readonly Color StealthNormalColor = new Color(0.220f, 0.741f, 0.973f, 1f);     // #38BDF8 Sky Cyan
    private static readonly Color StealthLowColor = new Color(0.506f, 0.549f, 0.973f, 1f);        // #818CF8 Indigo
    private static readonly Color CardBorderNormalColor = new Color(0.220f, 0.310f, 0.445f, 0.72f);
    private static readonly Color CardBorderCriticalColor = new Color(0.957f, 0.247f, 0.369f, 0.92f);
    private static readonly Color TextPrimaryColor = new Color(0.973f, 0.980f, 0.988f, 1f);       // #F8FAFC
    private static readonly Color LiveDotOnlineColor = new Color(0.204f, 0.925f, 0.635f, 1f);     // #34ECA2

    [Header("Références Joueur")]
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private CamiStealth camiStealth;
    [SerializeField] private PlayerLockOn playerLockOn;
    [SerializeField] private TargetLockOn targetLockOn;
    [SerializeField] private PartyManager partyManager;

    [Header("Live Face-Lock Portrait")]
    [SerializeField] private CharacterPortraitCamera portraitCamera;
    [SerializeField] private UnityEngine.UI.RawImage portraitRawImage;
    [SerializeField] private UnityEngine.UI.Image portraitFrameBorder;
    [SerializeField] private UnityEngine.UI.Image portraitCornerAccentTop;
    [SerializeField] private UnityEngine.UI.Image portraitCornerAccentBottom;
    [SerializeField] private UnityEngine.UI.Image portraitLiveDot;
    [SerializeField] private TMP_Text portraitLiveLabel;
    [SerializeField] private RectTransform portraitContainer;

    [Header("Active Character Identity")]
    [SerializeField] private TMP_Text activeCharacterNameText;
    [SerializeField] private TMP_Text activeRoleBadgeText;
    [SerializeField] private UnityEngine.UI.Image activeRoleBadgeBg;

    [Header("Barres & Indicateurs")]
    [SerializeField] private UnityEngine.UI.Image healthFillImage;
    [SerializeField] private UnityEngine.UI.Image healthDamageTrailImage;
    [SerializeField] private UnityEngine.UI.Image healthIconImage;
    [SerializeField] private UnityEngine.UI.Image stealthFillImage;
    [SerializeField] private UnityEngine.UI.Image stealthIconImage;
    [SerializeField] private UnityEngine.UI.Image vitalsCardBorder;
    [SerializeField] private UnityEngine.UI.Image vitalsAccentStrip;
    [SerializeField] private GameObject lockOnIndicator;
    [SerializeField] private TMP_Text healthText;
    [SerializeField] private TMP_Text stealthText;

    [Header("Standby Ally Mini-Card ([Q] Switch)")]
    [SerializeField] private GameObject allyCardRoot;
    [SerializeField] private TMP_Text allyNameText;
    [SerializeField] private TMP_Text allyHealthText;
    [SerializeField] private UnityEngine.UI.Image allyHealthFillImage;
    [SerializeField] private UnityEngine.UI.Image allyAccentPip;

    [Header("Locked Target Threat Bar")]
    [SerializeField] private GameObject lockedTargetCard;
    [SerializeField] private CanvasGroup lockedTargetCanvasGroup;
    [SerializeField] private TMP_Text lockedTargetNameText;
    [SerializeField] private TMP_Text lockedTargetStateText;
    [SerializeField] private TMP_Text lockedTargetHpText;
    [SerializeField] private UnityEngine.UI.Image lockedTargetFillImage;
    [SerializeField] private UnityEngine.UI.Image lockedTargetTrailImage;

    [Header("Combat Toast")]
    [SerializeField] private GameObject combatToastRoot;
    [SerializeField] private CanvasGroup combatToastCanvasGroup;
    [SerializeField] private TMP_Text combatToastText;
    [SerializeField] private UnityEngine.UI.Image combatToastAccent;

    [Header("Game Over & Respawn")]
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private CanvasGroup gameOverCanvasGroup;
    [SerializeField] private UnityEngine.UI.Button respawnButton;

    [Header("Animation & Audio Hooks")]
    [SerializeField] private float trailLerpSpeed = 3.2f;
    [SerializeField] private float reticleSpinSpeed = 75f;
    [SerializeField] private float gameOverFadeDuration = 0.22f;
    [SerializeField] private UnityEvent onRespawnButtonClickedSfx;
    [SerializeField] private UnityEvent onLowHealthPulseSfx;
    [SerializeField] private UnityEvent onCharacterSwitchedSfx;

    private PlayerCombat _activeMeleeCombat;
    private SupportCombat _activeSupportCombat;
    private PlayerHealth _allyHealth;
    private CompanionAI _allyCompanion;

    private Camera _cachedCamera;
    private RectTransform _lockOnRect;
    private RectTransform _healthBarContainer;
    private Color _currentAccentColor = RavenAccentColor;
    private string _activeDisplayName = "RAVEN";
    private string _allyDisplayName = "CAMI";

    private float _targetHealthFill = 1f;
    private float _currentTrailFill = 1f;
    private float _targetEnemyFill = 1f;
    private float _currentEnemyTrailFill = 1f;
    private float _damagePunchTimer;
    private float _toastHideTime = -1f;
    private bool _wasLowHealth;
    private bool _isGameOverVisible;
    private float _gameOverFadeElapsed;
    private bool _hasInitializedPartyOnce;
    private bool _allyHudLockedHidden;

    private void Awake()
    {
        if (partyManager == null)
            partyManager = FindAnyObjectByType<PartyManager>();

        if (playerHealth == null)
            playerHealth = FindAnyObjectByType<PlayerHealth>();

        if (camiStealth == null && playerHealth != null)
            camiStealth = playerHealth.GetComponent<CamiStealth>();

        if (targetLockOn == null && playerHealth != null)
            targetLockOn = playerHealth.GetComponent<TargetLockOn>();

        if (playerLockOn == null && playerHealth != null)
            playerLockOn = playerHealth.GetComponent<PlayerLockOn>();

        if (portraitCamera == null)
            portraitCamera = FindAnyObjectByType<CharacterPortraitCamera>();

        if (portraitCamera != null && portraitRawImage != null)
            portraitCamera.BindRawImage(portraitRawImage);

        if (lockOnIndicator != null)
            _lockOnRect = lockOnIndicator.GetComponent<RectTransform>();

        if (healthFillImage != null && healthFillImage.transform.parent != null)
            _healthBarContainer = healthFillImage.transform.parent.GetComponent<RectTransform>();

        if (gameOverPanel != null && gameOverCanvasGroup == null)
            gameOverCanvasGroup = gameOverPanel.GetComponent<CanvasGroup>();
    }

    private void OnEnable()
    {
        SubscribeActiveCharacterEvents();

        if (respawnButton != null)
            respawnButton.onClick.AddListener(HandleRespawnClicked);
    }

    private void OnDisable()
    {
        UnsubscribeActiveCharacterEvents();

        if (respawnButton != null)
            respawnButton.onClick.RemoveListener(HandleRespawnClicked);
    }

    private void OnDestroy()
    {
        if (portraitContainer != null)
            Tween.StopAll(portraitContainer);
        if (combatToastCanvasGroup != null)
            Tween.StopAll(combatToastCanvasGroup);
        if (allyCardRoot != null)
        {
            Tween.StopAll(allyCardRoot.transform);
            if (allyCardRoot.TryGetComponent<CanvasGroup>(out var allyCg))
                Tween.StopAll(allyCg);
        }
    }

    private void Start()
    {
        HideGameOver(immediate: true);

        if (lockOnIndicator != null)
            lockOnIndicator.SetActive(false);

        if (lockedTargetCard != null)
            lockedTargetCard.SetActive(false);

        if (combatToastRoot != null)
            combatToastRoot.SetActive(false);

        if (!_hasInitializedPartyOnce && playerHealth != null)
        {
            ApplyCharacterIdentity(playerHealth.gameObject, _activeDisplayName);
            SetHealthDisplay(playerHealth.CurrentHealth, playerHealth.MaxHealth, snapTrail: true);

            if (camiStealth != null)
                SetStealthDisplay(camiStealth.CurrentEnergy, camiStealth.MaxEnergy);
            else
                SetStealthDisplay(100f, 100f);
        }

        Canvas.ForceUpdateCanvases();
    }

    private void Update()
    {
        UpdateHealthFeedback();
        UpdatePortraitLivePulse();
        UpdateLockOnAndTargetBar();
        UpdateToastTimer();
        UpdateGameOverFade();
    }

    /// <summary>
    /// Switches the HUD's live face-lock camera, vitals, accent theme, and standby ally card
    /// whenever PartyManager activates a character.
    /// </summary>
    public void SetPartyContext(GameObject activeGo, string activeName, CompanionRole activeRole, GameObject allyGo, string allyName)
    {
        bool isSwitchAfterInit = _hasInitializedPartyOnce;
        _hasInitializedPartyOnce = true;

        UnsubscribeActiveCharacterEvents();

        _activeDisplayName = ResolveCharacterDisplayName(activeGo, activeName);
        _allyDisplayName = ResolveCharacterDisplayName(allyGo, allyName);

        playerHealth = activeGo != null ? activeGo.GetComponent<PlayerHealth>() : null;
        camiStealth = activeGo != null ? activeGo.GetComponent<CamiStealth>() : null;
        targetLockOn = activeGo != null ? activeGo.GetComponent<TargetLockOn>() : null;
        playerLockOn = activeGo != null ? activeGo.GetComponent<PlayerLockOn>() : null;
        _activeMeleeCombat = activeGo != null ? activeGo.GetComponent<PlayerCombat>() : null;
        _activeSupportCombat = activeGo != null ? activeGo.GetComponent<SupportCombat>() : null;

        _allyHealth = allyGo != null ? allyGo.GetComponent<PlayerHealth>() : null;
        _allyCompanion = allyGo != null ? allyGo.GetComponent<CompanionAI>() : null;

        SubscribeActiveCharacterEvents();
        ApplyCharacterIdentity(activeGo, _activeDisplayName, activeRole);

        if (playerHealth != null)
            SetHealthDisplay(playerHealth.CurrentHealth, playerHealth.MaxHealth, snapTrail: true);

        if (camiStealth != null)
            SetStealthDisplay(camiStealth.CurrentEnergy, camiStealth.MaxEnergy);
        else
            SetStealthDisplay(100f, 100f);

        UpdateAllyCardDisplay();

        if (isSwitchAfterInit)
        {
            onCharacterSwitchedSfx?.Invoke();
            AnimatePortraitSwitch();
            ShowCombatToast($"NEURAL LINK // {_activeDisplayName}");
        }
    }

    public void SetHealthDisplay(float current, float max, bool snapTrail = false)
    {
        float ratio = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        bool tookDamage = !snapTrail && ratio < _targetHealthFill - 0.001f;
        _targetHealthFill = ratio;

        Color stateColor = ratio <= 0.30f
            ? HealthCriticalColor
            : (ratio <= 0.55f ? HealthWarningColor : HealthNormalColor);

        if (healthFillImage != null)
        {
            healthFillImage.fillAmount = ratio;
            healthFillImage.color = stateColor;
        }

        if (healthIconImage != null)
            healthIconImage.color = stateColor;

        Color frameAccent = ratio <= 0.30f ? HealthCriticalColor : _currentAccentColor;
        if (vitalsAccentStrip != null)
            vitalsAccentStrip.color = frameAccent;

        if (portraitFrameBorder != null)
            portraitFrameBorder.color = frameAccent;

        if (vitalsCardBorder != null)
            vitalsCardBorder.color = ratio <= 0.30f ? CardBorderCriticalColor : CardBorderNormalColor;

        if (snapTrail || ratio > _currentTrailFill)
        {
            _currentTrailFill = ratio;
            if (healthDamageTrailImage != null)
                healthDamageTrailImage.fillAmount = _currentTrailFill;
        }

        if (tookDamage)
            _damagePunchTimer = 0.18f;

        bool isLow = ratio > 0f && ratio <= 0.30f;
        if (isLow && !_wasLowHealth)
            onLowHealthPulseSfx?.Invoke();
        _wasLowHealth = isLow;

        if (healthText != null)
        {
            int curInt = Mathf.CeilToInt(current);
            int maxInt = Mathf.CeilToInt(max);
            healthText.text = $"{curInt} <size=68%><color=#7C8BA1>/ {maxInt}</color></size>";
            healthText.color = ratio <= 0.30f ? HealthCriticalColor : TextPrimaryColor;
        }
    }

    public void SetStealthDisplay(float current, float max)
    {
        float ratio = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        Color stateColor = ratio <= 0.25f ? StealthLowColor : StealthNormalColor;

        if (stealthFillImage != null)
        {
            stealthFillImage.fillAmount = ratio;
            stealthFillImage.color = stateColor;
        }

        if (stealthIconImage != null)
            stealthIconImage.color = stateColor;

        if (stealthText != null)
        {
            stealthText.text = $"SYNC {Mathf.RoundToInt(ratio * 100f)}%";
            stealthText.color = stateColor;
        }
    }

    public void SetAllyHudVisible(bool visible, bool animateReveal = false)
    {
        _allyHudLockedHidden = !visible;
        if (allyCardRoot == null) return;

        if (!visible)
        {
            Tween.StopAll(allyCardRoot.transform);
            if (allyCardRoot.TryGetComponent<CanvasGroup>(out var cgHide))
                Tween.StopAll(cgHide);
            allyCardRoot.SetActive(false);
            return;
        }

        UpdateAllyCardDisplay();
        if (!allyCardRoot.activeSelf)
            allyCardRoot.SetActive(true);

        if (animateReveal)
        {
            CanvasGroup cg = allyCardRoot.GetComponent<CanvasGroup>();
            if (cg == null) cg = allyCardRoot.AddComponent<CanvasGroup>();

            Tween.StopAll(cg);
            Tween.StopAll(allyCardRoot.transform);

            cg.alpha = 0f;
            allyCardRoot.transform.localScale = new Vector3(0.84f, 0.84f, 1f);
            Tween.Alpha(cg, 1f, 0.36f, Ease.OutQuad, useUnscaledTime: true);
            Tween.Scale(allyCardRoot.transform, Vector3.one, 0.40f, Ease.OutBack, useUnscaledTime: true);
        }
    }

    public void SetAllyHealthDisplay(float current, float max)
    {
        bool allyActive = _allyHealth != null && _allyHealth.gameObject.activeInHierarchy;
        if (allyCardRoot != null)
            allyCardRoot.SetActive(!_allyHudLockedHidden && allyActive);

        float ratio = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        bool isDown = current <= 0f;

        if (allyNameText != null)
            allyNameText.text = _allyDisplayName;

        if (allyHealthFillImage != null)
        {
            allyHealthFillImage.fillAmount = ratio;
            allyHealthFillImage.color = isDown
                ? HealthCriticalColor
                : (ratio <= 0.35f ? HealthWarningColor : HealthNormalColor);
        }

        if (allyHealthText != null)
        {
            allyHealthText.text = isDown ? "DOWN" : $"{Mathf.CeilToInt(current)} HP";
            allyHealthText.color = isDown ? HealthCriticalColor : new Color(0.74f, 0.81f, 0.90f, 1f);
        }

        if (allyAccentPip != null)
        {
            Color allyAccent = _allyDisplayName.Contains("CAMI") ? CamiAccentColor : RavenAccentColor;
            allyAccentPip.color = isDown ? HealthCriticalColor : allyAccent;
        }
    }

    public void SetLockedTargetDisplay(bool locked, string targetName, string stateLabel, float currentHp, float maxHp, bool snapTrail = false)
    {
        if (lockedTargetCard == null) return;

        if (lockedTargetCard.activeSelf != locked)
            lockedTargetCard.SetActive(locked);

        if (!locked) return;

        if (lockedTargetCanvasGroup != null)
            lockedTargetCanvasGroup.alpha = 1f;

        if (lockedTargetNameText != null)
            lockedTargetNameText.text = string.IsNullOrWhiteSpace(targetName) ? "HOSTILE TARGET" : targetName.ToUpperInvariant();

        if (lockedTargetStateText != null)
            lockedTargetStateText.text = string.IsNullOrWhiteSpace(stateLabel) ? "ENGAGED" : stateLabel.ToUpperInvariant();

        float ratio = maxHp > 0f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
        _targetEnemyFill = ratio;

        if (lockedTargetFillImage != null)
            lockedTargetFillImage.fillAmount = ratio;

        if (snapTrail || ratio > _currentEnemyTrailFill)
        {
            _currentEnemyTrailFill = ratio;
            if (lockedTargetTrailImage != null)
                lockedTargetTrailImage.fillAmount = _currentEnemyTrailFill;
        }

        if (lockedTargetHpText != null)
            lockedTargetHpText.text = $"{Mathf.CeilToInt(currentHp)} / {Mathf.CeilToInt(maxHp)}";
    }

    public void ShowCombatToast(string message, float duration = 1.45f)
    {
        if (combatToastRoot == null || combatToastText == null) return;

        combatToastRoot.SetActive(true);
        combatToastText.text = message;
        if (combatToastAccent != null)
            combatToastAccent.color = _currentAccentColor;

        _toastHideTime = Time.unscaledTime + Mathf.Max(0.4f, duration);

        if (combatToastCanvasGroup != null)
        {
            Tween.StopAll(combatToastCanvasGroup);
            combatToastCanvasGroup.alpha = 0f;
            Tween.Alpha(combatToastCanvasGroup, 1f, 0.14f, Ease.OutCubic, useUnscaledTime: true);
        }
    }

    public void ShowGameOver()
    {
        _isGameOverVisible = true;
        _gameOverFadeElapsed = 0f;

        if (gameOverPanel != null)
            gameOverPanel.SetActive(true);

        if (gameOverCanvasGroup != null)
        {
            gameOverCanvasGroup.alpha = 0f;
            gameOverCanvasGroup.interactable = true;
            gameOverCanvasGroup.blocksRaycasts = true;
        }

        if (respawnButton != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(respawnButton.gameObject);
    }

    public void HideGameOver(bool immediate = false)
    {
        _isGameOverVisible = false;

        if (gameOverCanvasGroup != null)
        {
            gameOverCanvasGroup.alpha = 0f;
            gameOverCanvasGroup.interactable = false;
            gameOverCanvasGroup.blocksRaycasts = false;
        }

        if (gameOverPanel != null)
            gameOverPanel.SetActive(false);
    }

    public void SetLockOnVisual(bool visible, Vector3 screenPos)
    {
        if (lockOnIndicator == null) return;

        if (lockOnIndicator.activeSelf != visible)
            lockOnIndicator.SetActive(visible);

        if (visible)
        {
            lockOnIndicator.transform.position = screenPos;
            if (_lockOnRect != null)
            {
                float pulse = 1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.06f;
                _lockOnRect.localScale = Vector3.one * pulse;
                _lockOnRect.Rotate(0f, 0f, -reticleSpinSpeed * Time.unscaledDeltaTime);
            }
        }
    }

    private void ApplyCharacterIdentity(GameObject activeGo, string displayName, CompanionRole role = CompanionRole.MeleeStriker)
    {
        bool isCami = (activeGo != null && activeGo.GetComponent<SupportCombat>() != null)
                      || displayName.Contains("CAMI")
                      || role == CompanionRole.RangedSupport;

        _currentAccentColor = isCami ? CamiAccentColor : RavenAccentColor;
        string roleLabel = isCami ? "SUPPORT // PULSE" : "STRIKER // BLADE";

        if (activeCharacterNameText != null)
            activeCharacterNameText.text = displayName;

        if (activeRoleBadgeText != null)
        {
            activeRoleBadgeText.text = roleLabel;
            activeRoleBadgeText.color = _currentAccentColor;
        }

        if (activeRoleBadgeBg != null)
        {
            Color badgeBg = _currentAccentColor;
            badgeBg.a = 0.16f;
            activeRoleBadgeBg.color = badgeBg;
        }

        if (portraitFrameBorder != null)
            portraitFrameBorder.color = _currentAccentColor;

        if (portraitCornerAccentTop != null)
            portraitCornerAccentTop.color = _currentAccentColor;

        if (portraitCornerAccentBottom != null)
            portraitCornerAccentBottom.color = _currentAccentColor;

        if (vitalsAccentStrip != null)
            vitalsAccentStrip.color = _currentAccentColor;

        if (portraitCamera == null)
            portraitCamera = FindAnyObjectByType<CharacterPortraitCamera>();

        if (portraitCamera != null)
        {
            if (portraitRawImage != null)
                portraitCamera.BindRawImage(portraitRawImage);
            portraitCamera.SetTarget(activeGo, _currentAccentColor);
        }
    }

    private static string ResolveCharacterDisplayName(GameObject go, string rawName)
    {
        if (go != null)
        {
            if (go.GetComponent<SupportCombat>() != null || go.name.Contains("Support"))
                return "CAMI";
            if (go.GetComponent<PlayerCombat>() != null || go.name == "Player")
                return "RAVEN";
        }

        if (string.IsNullOrWhiteSpace(rawName))
            return "OPERATOR";

        string upper = rawName.Trim().ToUpperInvariant();
        if (upper == "STRIKER") return "RAVEN";
        if (upper == "SUPPORT") return "CAMI";
        return upper;
    }

    private static string FormatTargetDisplayName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "HOSTILE TARGET";
        var sb = new System.Text.StringBuilder(raw.Length + 6);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '_')
            {
                if (sb.Length > 0 && sb[sb.Length - 1] != ' ')
                    sb.Append(' ');
                continue;
            }
            if (i > 0 && char.IsUpper(c) && char.IsLower(raw[i - 1]) && sb[sb.Length - 1] != ' ')
                sb.Append(' ');
            sb.Append(char.ToUpperInvariant(c));
        }
        return sb.ToString();
    }

    private void AnimatePortraitSwitch()
    {
        if (portraitContainer == null) return;
        Tween.StopAll(portraitContainer);
        portraitContainer.localScale = new Vector3(0.92f, 0.92f, 1f);
        Tween.Scale(portraitContainer, Vector3.one, 0.20f, Ease.OutBack, useUnscaledTime: true);
    }

    private void SubscribeActiveCharacterEvents()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged += HandleHealthChanged;
            playerHealth.OnPlayerDied += HandlePlayerDied;
            playerHealth.OnDodged += HandlePlayerDodged;
        }

        if (camiStealth != null)
            camiStealth.OnStealthChanged += HandleStealthChanged;

        if (_activeMeleeCombat != null)
            _activeMeleeCombat.OnAttackHit += HandleCombatHit;

        if (_activeSupportCombat != null)
            _activeSupportCombat.OnAttackHit += HandleCombatHit;

        if (_allyHealth != null)
            _allyHealth.OnHealthChanged += HandleAllyHealthChanged;

        if (_allyCompanion != null)
            _allyCompanion.OnSupportHeal += HandleSupportHeal;
    }

    private void UnsubscribeActiveCharacterEvents()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged -= HandleHealthChanged;
            playerHealth.OnPlayerDied -= HandlePlayerDied;
            playerHealth.OnDodged -= HandlePlayerDodged;
        }

        if (camiStealth != null)
            camiStealth.OnStealthChanged -= HandleStealthChanged;

        if (_activeMeleeCombat != null)
            _activeMeleeCombat.OnAttackHit -= HandleCombatHit;

        if (_activeSupportCombat != null)
            _activeSupportCombat.OnAttackHit -= HandleCombatHit;

        if (_allyHealth != null)
            _allyHealth.OnHealthChanged -= HandleAllyHealthChanged;

        if (_allyCompanion != null)
            _allyCompanion.OnSupportHeal -= HandleSupportHeal;
    }

    private void UpdateAllyCardDisplay()
    {
        if (_allyHealth == null)
        {
            if (allyCardRoot != null)
                allyCardRoot.SetActive(false);
            return;
        }

        SetAllyHealthDisplay(_allyHealth.CurrentHealth, _allyHealth.MaxHealth);
    }

    private void UpdateHealthFeedback()
    {
        if (healthDamageTrailImage != null && _currentTrailFill > _targetHealthFill)
        {
            _currentTrailFill = Mathf.MoveTowards(_currentTrailFill, _targetHealthFill, trailLerpSpeed * Time.unscaledDeltaTime);
            healthDamageTrailImage.fillAmount = _currentTrailFill;
        }

        if (lockedTargetTrailImage != null && _currentEnemyTrailFill > _targetEnemyFill)
        {
            _currentEnemyTrailFill = Mathf.MoveTowards(_currentEnemyTrailFill, _targetEnemyFill, trailLerpSpeed * Time.unscaledDeltaTime);
            lockedTargetTrailImage.fillAmount = _currentEnemyTrailFill;
        }

        if (_healthBarContainer != null && _damagePunchTimer > 0f)
        {
            _damagePunchTimer = Mathf.Max(0f, _damagePunchTimer - Time.unscaledDeltaTime);
            float t = _damagePunchTimer / 0.18f;
            float scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.025f;
            _healthBarContainer.localScale = new Vector3(scale, scale, 1f);
            if (_damagePunchTimer <= 0f)
                _healthBarContainer.localScale = Vector3.one;
        }

        if (_wasLowHealth)
        {
            float pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f));
            if (vitalsCardBorder != null)
            {
                Color c = CardBorderCriticalColor;
                c.a = pulse;
                vitalsCardBorder.color = c;
            }
            if (portraitFrameBorder != null)
            {
                Color p = HealthCriticalColor;
                p.a = 0.65f + 0.35f * pulse;
                portraitFrameBorder.color = p;
            }
        }
    }

    private void UpdatePortraitLivePulse()
    {
        if (portraitLiveDot == null) return;
        float pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f));
        Color dotColor = _wasLowHealth ? HealthCriticalColor : LiveDotOnlineColor;
        dotColor.a = pulse;
        portraitLiveDot.color = dotColor;

        if (portraitLiveLabel != null)
            portraitLiveLabel.text = _wasLowHealth ? "CRIT" : "LIVE";
    }

    private void UpdateLockOnAndTargetBar()
    {
        Transform lockedTarget = null;
        if (targetLockOn != null && targetLockOn.IsLockedOn)
            lockedTarget = targetLockOn.CurrentTarget;
        else if (playerLockOn != null && playerLockOn.IsLocked)
            lockedTarget = playerLockOn.CurrentTarget;

        if (lockedTarget == null)
        {
            if (lockOnIndicator != null && lockOnIndicator.activeSelf)
                lockOnIndicator.SetActive(false);

            if (lockedTargetCard != null && lockedTargetCard.activeSelf)
                lockedTargetCard.SetActive(false);

            _currentEnemyTrailFill = 1f;
            return;
        }

        if (_cachedCamera == null)
            _cachedCamera = Camera.main;

        if (_cachedCamera != null)
        {
            Vector3 worldPoint = lockedTarget.position + Vector3.up * 1.2f;
            Vector3 screenPos = _cachedCamera.WorldToScreenPoint(worldPoint);
            bool inFront = screenPos.z > 0f;
            SetLockOnVisual(inFront, screenPos);
        }

        string cleanName = FormatTargetDisplayName(lockedTarget.name);
        if (lockedTarget.TryGetComponent<AdaptiveEnemyAI>(out var enemyAi))
        {
            SetLockedTargetDisplay(true, cleanName, enemyAi.CurrentStateLabel, enemyAi.CurrentHealth, enemyAi.MaxHealth);
        }
        else
        {
            SetLockedTargetDisplay(true, cleanName, "LOCKED", 100f, 100f);
        }
    }

    private void UpdateToastTimer()
    {
        if (combatToastRoot == null || !combatToastRoot.activeSelf || _toastHideTime < 0f) return;

        if (Time.unscaledTime >= _toastHideTime)
        {
            _toastHideTime = -1f;
            if (combatToastCanvasGroup != null)
            {
                Tween.StopAll(combatToastCanvasGroup);
                Tween.Alpha(combatToastCanvasGroup, 0f, 0.18f, Ease.InQuad, useUnscaledTime: true)
                    .OnComplete(this, static hud =>
                    {
                        if (hud.combatToastRoot != null)
                            hud.combatToastRoot.SetActive(false);
                    });
            }
            else
            {
                combatToastRoot.SetActive(false);
            }
        }
    }

    private void UpdateGameOverFade()
    {
        if (!_isGameOverVisible || gameOverCanvasGroup == null) return;

        if (_gameOverFadeElapsed < gameOverFadeDuration)
        {
            _gameOverFadeElapsed += Time.unscaledDeltaTime;
            float t = gameOverFadeDuration > 0f ? Mathf.Clamp01(_gameOverFadeElapsed / gameOverFadeDuration) : 1f;
            gameOverCanvasGroup.alpha = t;
        }
        else if (gameOverCanvasGroup.alpha < 1f)
        {
            gameOverCanvasGroup.alpha = 1f;
        }
    }

    private void HandleHealthChanged(float current, float max)
    {
        SetHealthDisplay(current, max);
    }

    private void HandleStealthChanged(float current, float max)
    {
        SetStealthDisplay(current, max);
    }

    private void HandleAllyHealthChanged(float current, float max)
    {
        SetAllyHealthDisplay(current, max);
    }

    private void HandlePlayerDodged()
    {
        ShowCombatToast("PERFECT EVADE // I-FRAME");
    }

    private void HandleSupportHeal(float amount)
    {
        ShowCombatToast($"NANO-REPAIR +{amount:0} HP");
    }

    private void HandleCombatHit(int comboStep, float damage, int hits)
    {
        if (comboStep >= 3)
            ShowCombatToast($"FINISHER x3 // {damage:0} DMG", 1.15f);
    }

    private void HandlePlayerDied()
    {
        // Only trigger full Game Over when no surviving party member can take over
        if (partyManager != null && partyManager.HasAnyLivingMember())
        {
            ShowCombatToast($"{_activeDisplayName} DOWN // AUTO-SWITCHING");
            return;
        }

        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        ShowGameOver();
    }

    private void HandleRespawnClicked()
    {
        onRespawnButtonClickedSfx?.Invoke();
        HideGameOver(immediate: true);

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (partyManager != null)
            partyManager.RespawnAllMembers();
        else if (CheckpointManager.Instance != null)
            CheckpointManager.Instance.RespawnPlayer();

        if (playerHealth != null)
            SetHealthDisplay(playerHealth.CurrentHealth, playerHealth.MaxHealth, snapTrail: true);

        if (camiStealth != null)
            SetStealthDisplay(camiStealth.CurrentEnergy, camiStealth.MaxEnergy);

        UpdateAllyCardDisplay();
    }
}
