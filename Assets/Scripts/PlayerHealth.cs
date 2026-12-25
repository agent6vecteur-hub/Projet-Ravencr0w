using System;
using UnityEngine;

/// <summary>
/// Manages player health, dash invulnerability frames (i-frames), hit-flash feedback,
/// knockback forwarding, and death/respawn state. Implements IDamageable so enemies can damage the player.
/// </summary>
public class PlayerHealth : MonoBehaviour, IDamageable
{
    [Header("Health")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float postHitInvulnerability = 0.35f;

    [Header("Tutorial Immortality Floor")]
    [SerializeField] private bool isInvincibleFloorEnabled = false;
    [SerializeField] private float minHealthFloor = 6f;

    [Header("Visual Feedback")]
    [SerializeField] private Color hitFlashColor = new Color(1f, 0.25f, 0.25f, 1f);
    [SerializeField] private Color dodgeFlashColor = new Color(0.2f, 0.95f, 1f, 1f);
    [SerializeField] private float flashDuration = 0.14f;

    public float MaxHealth => maxHealth;
    public float CurrentHealth
    {
        get
        {
            EnsureInitialized();
            return _currentHealth;
        }
    }
    public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(CurrentHealth / maxHealth) : 0f;
    public bool IsDead => _isDead;
    public bool IsInvulnerable => Time.time < _invulnerableUntil;
    public bool IsInvincibleFloorEnabled => isInvincibleFloorEnabled;
    public float MinHealthFloor => minHealthFloor;

    public event Action<float, float> OnHealthChanged;
    public event Action<float> OnDamaged;
    public event Action OnDodged;
    public event Action OnDied;
    public event Action OnPlayerDied;
    public event Action OnRespawned;

    private float _currentHealth;
    private bool _initialized;
    private bool _isDead;

    private PlayerMovement _movement;
    private PlayerCombat _combat;
    private TargetLockOn _lockOn;
    private Renderer[] _renderers;
    private MaterialPropertyBlock _propBlock;

    private float _invulnerableUntil = -10f;
    private float _flashEndTime = -10f;
    private Color _activeFlashColor;
    private bool _isFlashing;
    private Vector3 _spawnPosition;
    private Quaternion _spawnRotation;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;
        _currentHealth = maxHealth;
        _isDead = false;
    }

    private void Awake()
    {
        EnsureInitialized();
        _movement = GetComponent<PlayerMovement>();
        _combat = GetComponent<PlayerCombat>();
        _lockOn = GetComponent<TargetLockOn>();
        _renderers = GetComponentsInChildren<Renderer>(true);
        _propBlock = new MaterialPropertyBlock();

        _spawnPosition = transform.position;
        _spawnRotation = transform.rotation;
    }

    private void Start()
    {
        OnHealthChanged?.Invoke(_currentHealth, maxHealth);
    }

    private void Update()
    {
        if (_isFlashing && Time.time >= _flashEndTime)
        {
            ClearFlash();
        }
    }

    public void SetInvincibleFloor(bool enabled, float floor = 6f)
    {
        EnsureInitialized();
        isInvincibleFloorEnabled = enabled;
        minHealthFloor = Mathf.Clamp(floor, 1f, maxHealth);
        if (isInvincibleFloorEnabled && !_isDead && _currentHealth < minHealthFloor)
        {
            _currentHealth = minHealthFloor;
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        }
    }

    public void GrantInvulnerability(float duration)
    {
        float targetTime = Time.time + Mathf.Max(0f, duration);
        if (targetTime > _invulnerableUntil)
            _invulnerableUntil = targetTime;
    }

    public bool Heal(float amount)
    {
        EnsureInitialized();
        if (IsDead || amount <= 0f || _currentHealth >= maxHealth) return false;

        _currentHealth = Mathf.Min(maxHealth, _currentHealth + amount);
        TriggerFlash(new Color(0.2f, 0.95f, 0.55f, 1f), 0.16f);
        OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        return true;
    }

    public void TakeDamage(float amount, Vector3 knockback)
    {
        if (IsDead || amount <= 0f) return;

        if (IsInvulnerable)
        {
            TriggerFlash(dodgeFlashColor, 0.12f);
            OnDodged?.Invoke();
            Debug.Log("Player DODGED the attack! (Dash i-frames)");
            return;
        }

        float effectiveFloor = isInvincibleFloorEnabled ? Mathf.Clamp(minHealthFloor, 1f, maxHealth) : 0f;
        _currentHealth = Mathf.Max(effectiveFloor, _currentHealth - amount);
        GrantInvulnerability(postHitInvulnerability);
        TriggerFlash(hitFlashColor, flashDuration);

        if (_movement != null)
            _movement.ApplyKnockback(knockback);

        var cam = FindAnyObjectByType<ThirdPersonCamera>();
        if (cam != null)
            cam.AddShake(0.28f);

        OnDamaged?.Invoke(amount);
        OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        Debug.Log($"Player hit for {amount:0} damage! HP: {_currentHealth:0}/{maxHealth:0}");

        if (!isInvincibleFloorEnabled && _currentHealth <= 0f)
        {
            HandleDeath();
        }
    }

    public void Respawn()
    {
        _currentHealth = maxHealth;
        _isDead = false;
        _invulnerableUntil = Time.time + 0.5f;
        ClearFlash();

        if (TryGetComponent<CharacterController>(out var cc))
        {
            cc.enabled = false;
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            cc.enabled = true;
        }
        else
        {
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
        }

        if (_movement != null) _movement.enabled = true;
        if (_combat != null) _combat.enabled = true;

        OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        OnRespawned?.Invoke();
    }

    private void HandleDeath()
    {
        _isDead = true;
        if (_movement != null) _movement.enabled = false;
        if (_combat != null) _combat.enabled = false;
        if (_lockOn != null) _lockOn.ClearLock();

        Debug.Log("Player defeated!");
        OnDied?.Invoke();
        OnPlayerDied?.Invoke();
    }

    private void TriggerFlash(Color color, float duration)
    {
        _activeFlashColor = color;
        _flashEndTime = Time.time + duration;
        _isFlashing = true;

        if (_renderers == null) return;
        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer r = _renderers[i];
            if (r == null) continue;
            r.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorId, _activeFlashColor);
            _propBlock.SetColor(EmissionColorId, _activeFlashColor * 1.4f);
            r.SetPropertyBlock(_propBlock);
        }
    }

    private void ClearFlash()
    {
        _isFlashing = false;
        if (_renderers == null) return;
        for (int i = 0; i < _renderers.Length; i++)
        {
            if (_renderers[i] != null)
                _renderers[i].SetPropertyBlock(null);
        }
    }
}
