using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using TMPro;

/// <summary>
/// uGUI Canvas HUD controller for Glitchborn:
/// Health bar + numeric readout, Stealth energy bar, dynamic screen-space Lock-On reticle,
/// and Game Over overlay with Respawn button.
/// </summary>
public class GlitchbornHUD : MonoBehaviour
{
    // Shared visual design palette tokens (Cyber-Glitch Tactical HUD)
    private static readonly Color HealthNormalColor = new Color(0.204f, 0.827f, 0.600f, 1f);   // #34D399
    private static readonly Color HealthWarningColor = new Color(0.984f, 0.749f, 0.141f, 1f);  // #FBBF24
    private static readonly Color HealthCriticalColor = new Color(0.957f, 0.247f, 0.369f, 1f); // #F43F5E
    private static readonly Color StealthNormalColor = new Color(0.133f, 0.827f, 0.933f, 1f);  // #22D3EE
    private static readonly Color StealthLowColor = new Color(0.506f, 0.549f, 0.973f, 1f);     // #818CF8
    private static readonly Color CardBorderNormalColor = new Color(0.231f, 0.325f, 0.455f, 0.78f);
    private static readonly Color CardBorderCriticalColor = new Color(0.957f, 0.247f, 0.369f, 0.88f);
    private static readonly Color TextPrimaryColor = new Color(0.933f, 0.949f, 1.000f, 1f);    // #EEF2FF

    [Header("Références Joueur")]
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private CamiStealth camiStealth;
    [SerializeField] private PlayerLockOn playerLockOn;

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

    [Header("Game Over & Respawn")]
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private CanvasGroup gameOverCanvasGroup;
    [SerializeField] private UnityEngine.UI.Button respawnButton;

    [Header("Animation & Audio Hooks")]
    [SerializeField] private float trailLerpSpeed = 3.5f;
    [SerializeField] private float reticleSpinSpeed = 75f;
    [SerializeField] private float gameOverFadeDuration = 0.22f;
    [SerializeField] private UnityEvent onRespawnButtonClickedSfx;
    [SerializeField] private UnityEvent onLowHealthPulseSfx;

    private Camera _cachedCamera;
    private RectTransform _lockOnRect;
    private RectTransform _healthBarContainer;
    private float _targetHealthFill = 1f;
    private float _currentTrailFill = 1f;
    private float _damagePunchTimer;
    private bool _wasLowHealth;
    private bool _isGameOverVisible;
    private float _gameOverFadeElapsed;

    private void Awake()
    {
        if (playerHealth == null)
            playerHealth = FindAnyObjectByType<PlayerHealth>();

        if (camiStealth == null)
            camiStealth = playerHealth != null
                ? playerHealth.GetComponent<CamiStealth>()
                : FindAnyObjectByType<CamiStealth>();

        if (playerLockOn == null)
            playerLockOn = playerHealth != null
                ? playerHealth.GetComponent<PlayerLockOn>()
                : FindAnyObjectByType<PlayerLockOn>();

        if (lockOnIndicator != null)
            _lockOnRect = lockOnIndicator.GetComponent<RectTransform>();

        if (healthFillImage != null && healthFillImage.transform.parent != null)
            _healthBarContainer = healthFillImage.transform.parent.GetComponent<RectTransform>();

        if (gameOverPanel != null && gameOverCanvasGroup == null)
            gameOverCanvasGroup = gameOverPanel.GetComponent<CanvasGroup>();
    }

    private void OnEnable()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged += HandleHealthChanged;
            playerHealth.OnPlayerDied += HandlePlayerDied;
        }

        if (camiStealth != null)
        {
            camiStealth.OnStealthChanged += HandleStealthChanged;
        }

        if (respawnButton != null)
        {
            respawnButton.onClick.AddListener(HandleRespawnClicked);
        }
    }

    private void OnDisable()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged -= HandleHealthChanged;
            playerHealth.OnPlayerDied -= HandlePlayerDied;
        }

        if (camiStealth != null)
        {
            camiStealth.OnStealthChanged -= HandleStealthChanged;
        }

        if (respawnButton != null)
        {
            respawnButton.onClick.RemoveListener(HandleRespawnClicked);
        }
    }

    private void Start()
    {
        HideGameOver(immediate: true);

        if (lockOnIndicator != null)
            lockOnIndicator.SetActive(false);

        if (playerHealth != null)
            SetHealthDisplay(playerHealth.CurrentHealth, playerHealth.MaxHealth, snapTrail: true);

        if (camiStealth != null)
            SetStealthDisplay(camiStealth.CurrentEnergy, camiStealth.MaxEnergy);
    }

    private void Update()
    {
        UpdateHealthFeedback();
        UpdateLockOnIndicator();
        UpdateGameOverFade();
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

        if (vitalsAccentStrip != null)
            vitalsAccentStrip.color = ratio <= 0.30f ? HealthCriticalColor : StealthNormalColor;

        if (vitalsCardBorder != null)
            vitalsCardBorder.color = ratio <= 0.30f ? CardBorderCriticalColor : CardBorderNormalColor;

        if (snapTrail || ratio > _currentTrailFill)
        {
            _currentTrailFill = ratio;
            if (healthDamageTrailImage != null)
                healthDamageTrailImage.fillAmount = _currentTrailFill;
        }

        if (tookDamage)
            _damagePunchTimer = 0.16f;

        bool isLow = ratio > 0f && ratio <= 0.30f;
        if (isLow && !_wasLowHealth)
            onLowHealthPulseSfx?.Invoke();
        _wasLowHealth = isLow;

        if (healthText != null)
        {
            healthText.text = $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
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
            stealthText.text = $"{Mathf.RoundToInt(ratio * 100f)}%";
            stealthText.color = stateColor;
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

    private void UpdateHealthFeedback()
    {
        if (healthDamageTrailImage != null && _currentTrailFill > _targetHealthFill)
        {
            _currentTrailFill = Mathf.MoveTowards(_currentTrailFill, _targetHealthFill, trailLerpSpeed * Time.unscaledDeltaTime);
            healthDamageTrailImage.fillAmount = _currentTrailFill;
        }

        if (_healthBarContainer != null && _damagePunchTimer > 0f)
        {
            _damagePunchTimer = Mathf.Max(0f, _damagePunchTimer - Time.unscaledDeltaTime);
            float t = _damagePunchTimer / 0.16f;
            float scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.03f;
            _healthBarContainer.localScale = new Vector3(scale, scale, 1f);
            if (_damagePunchTimer <= 0f)
                _healthBarContainer.localScale = Vector3.one;
        }

        // Subtle breathing border pulse while in critical HP
        if (_wasLowHealth && vitalsCardBorder != null)
        {
            float pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f));
            Color c = CardBorderCriticalColor;
            c.a = pulse;
            vitalsCardBorder.color = c;
        }
    }

    private void UpdateLockOnIndicator()
    {
        if (lockOnIndicator == null || playerLockOn == null) return;

        bool locked = playerLockOn.IsLocked;
        if (!locked || playerLockOn.CurrentTarget == null)
        {
            if (lockOnIndicator.activeSelf)
                lockOnIndicator.SetActive(false);
            return;
        }

        if (_cachedCamera == null)
            _cachedCamera = Camera.main;

        if (_cachedCamera == null) return;

        Vector3 worldPoint = playerLockOn.CurrentTarget.position + Vector3.up * 1.2f;
        Vector3 screenPos = _cachedCamera.WorldToScreenPoint(worldPoint);
        bool inFront = screenPos.z > 0f;
        SetLockOnVisual(inFront, screenPos);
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

    private void HandlePlayerDied()
    {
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

        if (CheckpointManager.Instance != null)
            CheckpointManager.Instance.RespawnPlayer();

        if (playerHealth != null)
            SetHealthDisplay(playerHealth.CurrentHealth, playerHealth.MaxHealth, snapTrail: true);

        if (camiStealth != null)
            SetStealthDisplay(camiStealth.CurrentEnergy, camiStealth.MaxEnergy);
    }
}
