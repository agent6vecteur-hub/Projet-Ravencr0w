using System;
using UnityEngine;

/// <summary>
/// Manages stealth/cloak energy for GlitchbornHUD.
/// Exposes CurrentEnergy, MaxEnergy, and OnStealthChanged for UI binding.
/// </summary>
public class CamiStealth : MonoBehaviour
{
    [Header("Stealth Energy")]
    [SerializeField] private float maxEnergy = 100f;
    [SerializeField] private float drainRate = 22f;
    [SerializeField] private float regenRate = 16f;
    [SerializeField] private float regenDelay = 1.0f;

    public float MaxEnergy => maxEnergy;
    public float CurrentEnergy
    {
        get
        {
            EnsureInitialized();
            return _currentEnergy;
        }
    }
    public float EnergyNormalized => maxEnergy > 0f ? Mathf.Clamp01(CurrentEnergy / maxEnergy) : 0f;
    public bool IsStealthed => _isStealthed;

    public event Action<float, float> OnStealthChanged;

    private float _currentEnergy;
    private bool _initialized;
    private bool _isStealthed;
    private float _lastDrainTime = -10f;

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;
        _currentEnergy = maxEnergy;
    }

    private void Awake()
    {
        EnsureInitialized();
    }

    private void Start()
    {
        OnStealthChanged?.Invoke(_currentEnergy, maxEnergy);
    }

    private void Update()
    {
        if (_isStealthed)
        {
            float prev = _currentEnergy;
            _currentEnergy = Mathf.Max(0f, _currentEnergy - drainRate * Time.deltaTime);
            _lastDrainTime = Time.time;

            if (!Mathf.Approximately(prev, _currentEnergy))
                OnStealthChanged?.Invoke(_currentEnergy, maxEnergy);

            if (_currentEnergy <= 0f)
                _isStealthed = false;
        }
        else if (_currentEnergy < maxEnergy && Time.time >= _lastDrainTime + regenDelay)
        {
            float prev = _currentEnergy;
            _currentEnergy = Mathf.Min(maxEnergy, _currentEnergy + regenRate * Time.deltaTime);

            if (!Mathf.Approximately(prev, _currentEnergy))
                OnStealthChanged?.Invoke(_currentEnergy, maxEnergy);
        }
    }

    public void SetStealthActive(bool active)
    {
        EnsureInitialized();
        if (active && _currentEnergy <= 0f)
        {
            _isStealthed = false;
            return;
        }
        _isStealthed = active;
    }

    public void ConsumeEnergy(float amount)
    {
        EnsureInitialized();
        if (amount <= 0f) return;
        _currentEnergy = Mathf.Max(0f, _currentEnergy - amount);
        _lastDrainTime = Time.time;
        OnStealthChanged?.Invoke(_currentEnergy, maxEnergy);
    }

    public void RestoreEnergy(float amount)
    {
        EnsureInitialized();
        if (amount <= 0f) return;
        _currentEnergy = Mathf.Min(maxEnergy, _currentEnergy + amount);
        OnStealthChanged?.Invoke(_currentEnergy, maxEnergy);
    }

    public void ResetEnergy()
    {
        EnsureInitialized();
        _isStealthed = false;
        _currentEnergy = maxEnergy;
        OnStealthChanged?.Invoke(_currentEnergy, maxEnergy);
    }
}
