using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Drives the Glitchborn UI Toolkit Combat HUD: Player HP, Locked Target HP/State,
/// Adaptive AI Telemetry (Global IQ, Combo/Dash adaptation), and combat toasts.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class CombatHUDController : MonoBehaviour
{
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private PlayerCombat playerCombat;
    [SerializeField] private SupportCombat supportCombat;
    [SerializeField] private TargetLockOn targetLockOn;

    private PlayerHealth _allyHealth;
    private CompanionAI _allyCompanion;
    private string _activeCharName = "STRIKER";
    private string _allyCharName = "SUPPORT";

    private UIDocument _document;
    private Label _activeCharLabel;
    private VisualElement _playerHpFill;
    private Label _playerHpText;
    private Label _combatToast;

    private VisualElement _allyPanel;
    private Label _allyNameLabel;
    private Label _allyHpText;
    private VisualElement _allyHpFill;

    private VisualElement _targetPanel;
    private Label _targetName;
    private Label _targetState;
    private VisualElement _targetHpFill;
    private Label _targetHpText;

    private Label _aiPanelTitle;
    private Label _aiIqValue;
    private VisualElement _aiIqFill;
    private Label _comboSpamValue;
    private VisualElement _comboSpamFill;
    private Label _dashSpamValue;
    private VisualElement _dashSpamFill;

    private VisualElement _centerBanner;
    private Label _bannerTitle;
    private Label _bannerSub;

    private float _toastHideTime;

    private void Awake()
    {
        _document = GetComponent<UIDocument>();

        if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
        if (playerCombat == null) playerCombat = FindAnyObjectByType<PlayerCombat>();
        if (targetLockOn == null) targetLockOn = FindAnyObjectByType<TargetLockOn>();
    }

    private void OnEnable()
    {
        BindUI();
        SubscribeActiveEvents();
    }

    private void OnDisable()
    {
        UnsubscribeAllEvents();
    }

    public void SetPartyContext(GameObject activeGo, string activeName, GameObject allyGo, string allyName)
    {
        UnsubscribeAllEvents();

        _activeCharName = string.IsNullOrWhiteSpace(activeName) ? "PLAYER" : activeName.ToUpperInvariant();
        _allyCharName = string.IsNullOrWhiteSpace(allyName) ? "ALLY" : allyName.ToUpperInvariant();

        playerHealth = activeGo != null ? activeGo.GetComponent<PlayerHealth>() : null;
        playerCombat = activeGo != null ? activeGo.GetComponent<PlayerCombat>() : null;
        supportCombat = activeGo != null ? activeGo.GetComponent<SupportCombat>() : null;
        targetLockOn = activeGo != null ? activeGo.GetComponent<TargetLockOn>() : null;

        _allyHealth = allyGo != null ? allyGo.GetComponent<PlayerHealth>() : null;
        _allyCompanion = allyGo != null ? allyGo.GetComponent<CompanionAI>() : null;

        SubscribeActiveEvents();

        if (_activeCharLabel != null)
            _activeCharLabel.text = $"{_activeCharName} HP";

        if (playerHealth != null)
            HandlePlayerHealthChanged(playerHealth.CurrentHealth, playerHealth.MaxHealth);

        if (_allyPanel != null)
        {
            bool hasAlly = _allyHealth != null;
            _allyPanel.EnableInClassList("hud-hidden", !hasAlly);
            if (hasAlly)
            {
                if (_allyNameLabel != null)
                    _allyNameLabel.text = $"[Q] {_allyCharName}";
                HandleAllyHealthChanged(_allyHealth.CurrentHealth, _allyHealth.MaxHealth);
            }
        }

        ShowToast($"SWITCHED TO {_activeCharName}");
    }

    private void SubscribeActiveEvents()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged += HandlePlayerHealthChanged;
            playerHealth.OnDodged += HandlePlayerDodged;
            playerHealth.OnDied += HandlePlayerDied;
        }

        if (playerCombat != null)
            playerCombat.OnAttackHit += HandlePlayerAttackHit;

        if (supportCombat != null)
            supportCombat.OnAttackHit += HandlePlayerAttackHit;

        if (_allyHealth != null)
            _allyHealth.OnHealthChanged += HandleAllyHealthChanged;

        if (_allyCompanion != null)
            _allyCompanion.OnSupportHeal += HandleSupportHeal;
    }

    private void UnsubscribeAllEvents()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged -= HandlePlayerHealthChanged;
            playerHealth.OnDodged -= HandlePlayerDodged;
            playerHealth.OnDied -= HandlePlayerDied;
        }

        if (playerCombat != null)
            playerCombat.OnAttackHit -= HandlePlayerAttackHit;

        if (supportCombat != null)
            supportCombat.OnAttackHit -= HandlePlayerAttackHit;

        if (_allyHealth != null)
            _allyHealth.OnHealthChanged -= HandleAllyHealthChanged;

        if (_allyCompanion != null)
            _allyCompanion.OnSupportHeal -= HandleSupportHeal;
    }

    private void BindUI()
    {
        if (_document == null || _document.rootVisualElement == null) return;
        VisualElement root = _document.rootVisualElement;

        _activeCharLabel = root.Q<Label>("ActiveCharLabel");
        _playerHpFill = root.Q<VisualElement>("PlayerHpFill");
        _playerHpText = root.Q<Label>("PlayerHpText");
        _combatToast = root.Q<Label>("CombatToast");

        _allyPanel = root.Q<VisualElement>("AllyPanel");
        _allyNameLabel = root.Q<Label>("AllyNameLabel");
        _allyHpText = root.Q<Label>("AllyHpText");
        _allyHpFill = root.Q<VisualElement>("AllyHpFill");

        _targetPanel = root.Q<VisualElement>("TargetPanel");
        _targetName = root.Q<Label>("TargetName");
        _targetState = root.Q<Label>("TargetState");
        _targetHpFill = root.Q<VisualElement>("TargetHpFill");
        _targetHpText = root.Q<Label>("TargetHpText");

        _aiPanelTitle = root.Q<Label>("AiPanelTitle");
        _aiIqValue = root.Q<Label>("AiIqValue");
        _aiIqFill = root.Q<VisualElement>("AiIqFill");
        _comboSpamValue = root.Q<Label>("ComboSpamValue");
        _comboSpamFill = root.Q<VisualElement>("ComboSpamFill");
        _dashSpamValue = root.Q<Label>("DashSpamValue");
        _dashSpamFill = root.Q<VisualElement>("DashSpamFill");

        _centerBanner = root.Q<VisualElement>("CenterBanner");
        _bannerTitle = root.Q<Label>("BannerTitle");
        _bannerSub = root.Q<Label>("BannerSub");

        if (playerHealth != null)
            HandlePlayerHealthChanged(playerHealth.CurrentHealth, playerHealth.MaxHealth);
    }

    private void Update()
    {
        UpdateTargetPanel();
        UpdateAiTelemetry();
        UpdateToast();
    }

    private void HandlePlayerHealthChanged(float current, float max)
    {
        if (_playerHpFill != null)
            _playerHpFill.style.width = Length.Percent(max > 0f ? (current / max) * 100f : 0f);
        if (_playerHpText != null)
            _playerHpText.text = $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
    }

    private void HandleAllyHealthChanged(float current, float max)
    {
        if (_allyHpFill != null)
            _allyHpFill.style.width = Length.Percent(max > 0f ? (current / max) * 100f : 0f);
        if (_allyHpText != null)
            _allyHpText.text = current <= 0f ? "DOWN" : $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
    }

    private void HandleSupportHeal(float amount)
    {
        ShowToast($"SUPPORT NANO-REPAIR +{amount:0} HP");
    }

    private void HandlePlayerDodged()
    {
        ShowToast("PERFECT DASH DODGE!");
    }

    private void HandlePlayerAttackHit(int comboStep, float damage, int hits)
    {
        string label = comboStep >= 3 ? $"COMBO FINISHER x3! ({damage:0} DMG)" : $"COMBO HIT #{comboStep} ({damage:0} DMG)";
        ShowToast(label);
    }

    private void HandlePlayerDied()
    {
        // Only show full defeat banner if all party members are down
        if (_allyHealth == null || _allyHealth.IsDead)
        {
            ShowBanner("SIGNAL LOST", "Neural link severed");
        }
        else
        {
            ShowToast($"{_activeCharName} DOWN — SWITCHING TO {_allyCharName}!");
        }
    }

    private void ShowToast(string message)
    {
        if (_combatToast == null) return;
        _combatToast.text = message;
        _combatToast.RemoveFromClassList("hud-hidden");
        _toastHideTime = Time.time + 1.35f;
    }

    private void UpdateToast()
    {
        if (_combatToast != null && Time.time >= _toastHideTime && !_combatToast.ClassListContains("hud-hidden"))
        {
            _combatToast.AddToClassList("hud-hidden");
        }
    }

    private void UpdateTargetPanel()
    {
        if (_targetPanel == null) return;

        bool locked = targetLockOn != null && targetLockOn.IsLockedOn;
        _targetPanel.EnableInClassList("hud-hidden", !locked);
        if (!locked) return;

        Transform target = targetLockOn.CurrentTarget;
        if (_targetName != null)
            _targetName.text = target.name.ToUpperInvariant();

        if (target.TryGetComponent<AdaptiveEnemyAI>(out var ai))
        {
            if (_targetState != null) _targetState.text = ai.CurrentStateLabel;
            if (_targetHpFill != null) _targetHpFill.style.width = Length.Percent(ai.HealthNormalized * 100f);
            if (_targetHpText != null) _targetHpText.text = $"{Mathf.CeilToInt(ai.CurrentHealth)} / {Mathf.CeilToInt(ai.MaxHealth)}";
        }
    }

    private void UpdateAiTelemetry()
    {
        PlayerHabitTracker tracker = PlayerHabitTracker.Instance;
        if (tracker == null) return;

        if (_aiPanelTitle != null)
            _aiPanelTitle.text = tracker.IsInCombat ? "ADAPTIVE AI (LEARNING)" : "ADAPTIVE AI (STANDBY)";

        float iqPct = tracker.GlobalIntelligence * 100f;
        if (_aiIqValue != null) _aiIqValue.text = $"{Mathf.RoundToInt(iqPct)}%";
        if (_aiIqFill != null) _aiIqFill.style.width = Length.Percent(iqPct);

        if (_comboSpamValue != null) _comboSpamValue.text = $"{Mathf.RoundToInt(tracker.ComboSpamScore)}%";
        if (_comboSpamFill != null) _comboSpamFill.style.width = Length.Percent(tracker.ComboSpamScore);

        if (_dashSpamValue != null) _dashSpamValue.text = $"{Mathf.RoundToInt(tracker.DashSpamScore)}%";
        if (_dashSpamFill != null) _dashSpamFill.style.width = Length.Percent(tracker.DashSpamScore);
    }

    private void ShowBanner(string title, string subtitle)
    {
        if (_centerBanner == null) return;
        if (_bannerTitle != null) _bannerTitle.text = title;
        if (_bannerSub != null) _bannerSub.text = subtitle;
        _centerBanner.RemoveFromClassList("hud-hidden");
    }
}

