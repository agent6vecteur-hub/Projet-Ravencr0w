using System.Collections;
using System.Collections.Generic;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

/// <summary>
/// Guided 3-phase combat tutorial & Raven entrance sequence for Project Glitchborn:
/// - Phase 1 (Humanoids): Activates existing humanoid enemies + movement/attack hint.
/// - Phase 2 (Drones): Spawns aerial drone wave + ranged/dash/lock-on hint.
/// - Phase 3 (Overwhelming Wave & Raven's Entrance): Spawns large wave, then dramatically
///   introduces Raven with pink/purple glitch VFX + PrimeTween pop-in and executes PlayRavenWipeSequence().
/// Fully null-safe on all references and supports SkipCurrentTutorialPhase() for rapid testing.
/// </summary>
public class TutorialSequenceManager : MonoBehaviour
{
    public enum TutorialPhase
    {
        NotStarted,
        Phase1_Humanoids,
        Phase2_Drones,
        Phase3_OverwhelmingWave,
        RavenEntrance,
        Completed
    }

    private static readonly Color RavenGlitchColor = new Color(0.92f, 0.24f, 0.86f, 1f);

    [Header("Phase 1: Existing Humanoid Enemies")]
    [SerializeField] private GameObject[] existingHumanoidEnemies;

    [Header("Phase 2: Drone Wave")]
    [SerializeField] private GameObject droneEnemyPrefab;
    [SerializeField] private Transform[] droneSpawnPoints;

    [Header("Phase 3: Overwhelming Wave & Raven Entrance")]
    [SerializeField] private GameObject largeWaveEnemyPrefab;
    [SerializeField] private Transform[] largeWaveSpawnPoints;
    [SerializeField] private GameObject ravenObject;
    [SerializeField] private GameObject ravenPrefab;
    [SerializeField] private Transform ravenSpawnPoint;

    [Header("Player & UI References")]
    [SerializeField] private Transform camiTarget;
    [SerializeField] private PartyManager partyManager;
    [SerializeField] private TMP_Text tutorialHintText;
    [SerializeField] private CanvasGroup tutorialHintCanvasGroup;

    [Header("Tutorial Immortality Floor")]
    [SerializeField] private float camiMinHealthFloor = 6f;

    [Header("Timings")]
    [SerializeField] private float phaseTransitionDelay = 1.1f;
    [SerializeField] private float ravenEntranceDelay = 1.6f;
    [SerializeField] private float ravenWipeDelay = 1.0f;

    [Header("Events")]
    [SerializeField] private UnityEvent onRavenIntroduced;
    [SerializeField] private UnityEvent onTutorialCompleted;

    public TutorialPhase CurrentPhase => _currentPhase;
    public int RemainingEnemiesInWave => _remainingEnemies;

    private TutorialPhase _currentPhase = TutorialPhase.NotStarted;
    private readonly List<GameObject> _trackedWaveEnemies = new List<GameObject>(16);
    private readonly HashSet<GameObject> _countedDeadEnemies = new HashSet<GameObject>();
    private int _remainingEnemies;
    private bool _phaseTransitionPending;

    private Coroutine _sequenceRoutine;
    private Vector3 _ravenOriginalScale = Vector3.one;
    private bool _ravenScaleCaptured;
    private GlitchbornHUD _hud;
    private PlayerHealth _camiHealth;

    private void Awake()
    {
        if (ravenObject != null)
        {
            _ravenOriginalScale = ravenObject.transform.localScale;
            _ravenScaleCaptured = true;
        }

        HideHintImmediate();
    }

    private void OnDestroy()
    {
        if (_sequenceRoutine != null)
            StopCoroutine(_sequenceRoutine);

        if (ravenObject != null)
            Tween.StopAll(ravenObject.transform);
        if (tutorialHintCanvasGroup != null)
            Tween.StopAll(tutorialHintCanvasGroup);
        SetCamiTutorialImmortality(false);
    }

    private void Update()
    {
        if (_phaseTransitionPending) return;
        if (_currentPhase != TutorialPhase.Phase1_Humanoids && _currentPhase != TutorialPhase.Phase2_Drones)
            return;

        // Automatically detect defeated/destroyed enemies in the active wave
        for (int i = _trackedWaveEnemies.Count - 1; i >= 0; i--)
        {
            GameObject enemy = _trackedWaveEnemies[i];
            if (enemy == null)
            {
                _trackedWaveEnemies.RemoveAt(i);
                NotifyEnemyDefeated();
                continue;
            }

            if (_countedDeadEnemies.Contains(enemy))
                continue;

            bool isDead = !enemy.activeInHierarchy;
            if (!isDead && enemy.TryGetComponent<AdaptiveEnemyAI>(out var ai) && ai.CurrentHealth <= 0f)
                isDead = true;

            if (isDead)
            {
                _countedDeadEnemies.Add(enemy);
                NotifyEnemyDefeated();
            }
        }
    }

    /// <summary>
    /// Called when the New Game intro begins: hides Raven and holds Phase 1 enemies until the sky lid lands.
    /// </summary>
    public void PrepareForIntro()
    {
        StopActiveSequence();
        _currentPhase = TutorialPhase.NotStarted;
        _trackedWaveEnemies.Clear();
        _countedDeadEnemies.Clear();
        _remainingEnemies = 0;
        _phaseTransitionPending = false;

        if (ravenObject != null)
        {
            if (!_ravenScaleCaptured)
            {
                _ravenOriginalScale = ravenObject.transform.localScale;
                _ravenScaleCaptured = true;
            }
            ravenObject.SetActive(false);
        }

        // Keep Raven's HUD health bar hidden and enable Cami's 6 HP immortality floor during intro & tutorial
        ResolveHudAndCamiHealth();
        if (_hud != null)
            _hud.SetAllyHudVisible(false, animateReveal: false);
        SetCamiTutorialImmortality(true);

        if (existingHumanoidEnemies != null)
        {
            for (int i = 0; i < existingHumanoidEnemies.Length; i++)
            {
                if (existingHumanoidEnemies[i] != null)
                    existingHumanoidEnemies[i].SetActive(false);
            }
        }

        ShowHint("HOLD ON // COLLAPSING INTO THE GLITCH WORLD...");
    }

    /// <summary>
    /// Starts the guided 3-phase combat tutorial (typically invoked by FallingSkyLid.onLidLanded or IntroSequenceManager).
    /// </summary>
    public void StartTutorial()
    {
        if (_currentPhase != TutorialPhase.NotStarted && _currentPhase != TutorialPhase.Completed)
            return;

        ResolveCamiTarget();
        ResolveHudAndCamiHealth();
        SetCamiTutorialImmortality(true);

        if (ravenObject != null && ravenObject.activeSelf)
            ravenObject.SetActive(false);
        if (_hud != null)
            _hud.SetAllyHudVisible(false, animateReveal: false);

        BeginPhase1Humanoids();
    }

    /// <summary>
    /// Tracks a defeated enemy in the active wave and automatically advances once 0 remain.
    /// Safe to call manually from external enemy death callbacks as well.
    /// </summary>
    public void NotifyEnemyDefeated()
    {
        if (_phaseTransitionPending) return;
        if (_currentPhase != TutorialPhase.Phase1_Humanoids && _currentPhase != TutorialPhase.Phase2_Drones)
            return;

        _remainingEnemies = Mathf.Max(0, _remainingEnemies - 1);
        if (_remainingEnemies <= 0)
        {
            _phaseTransitionPending = true;
            if (_currentPhase == TutorialPhase.Phase1_Humanoids)
                _sequenceRoutine = StartCoroutine(TransitionAfterDelay(phaseTransitionDelay, BeginPhase2Drones));
            else if (_currentPhase == TutorialPhase.Phase2_Drones)
                _sequenceRoutine = StartCoroutine(TransitionAfterDelay(phaseTransitionDelay, BeginPhase3OverwhelmingWave));
        }
    }

    /// <summary>
    /// Debug / fast-test helper: clears the current wave and immediately advances to the next tutorial phase
    /// (allowing rapid testing straight to Raven's entrance).
    /// </summary>
    public void SkipCurrentTutorialPhase()
    {
        StopActiveSequence();
        _phaseTransitionPending = false;

        switch (_currentPhase)
        {
            case TutorialPhase.NotStarted:
                StartTutorial();
                break;

            case TutorialPhase.Phase1_Humanoids:
                ClearTrackedWave(destroySpawned: false);
                BeginPhase2Drones();
                break;

            case TutorialPhase.Phase2_Drones:
                ClearTrackedWave(destroySpawned: true);
                BeginPhase3OverwhelmingWave();
                break;

            case TutorialPhase.Phase3_OverwhelmingWave:
                _sequenceRoutine = StartCoroutine(TriggerRavenEntranceAndWipeRoutine(immediate: true));
                break;

            case TutorialPhase.RavenEntrance:
                PlayRavenWipeSequence();
                break;
        }
    }

    /// <summary>
    /// Placeholder dramatic wipe sequence: Raven obliterates the overwhelming wave with pink/purple glitch
    /// slashes & shockwaves, then fires onRavenIntroduced and onTutorialCompleted.
    /// </summary>
    public void PlayRavenWipeSequence()
    {
        ShowHint("RAVEN // GLITCH OVERDRIVE — HOSTILE WAVE ELIMINATED");

        Vector3 ravenPos = ravenObject != null
            ? ravenObject.transform.position
            : (ravenSpawnPoint != null ? ravenSpawnPoint.position : transform.position);

        CombatSlashVfx.SpawnFinisherShockwave(ravenPos, RavenGlitchColor, 6.5f, 0.55f);

        for (int i = 0; i < _trackedWaveEnemies.Count; i++)
        {
            GameObject enemy = _trackedWaveEnemies[i];
            if (enemy == null) continue;

            Vector3 ePos = enemy.transform.position + Vector3.up * 1.0f;
            CombatSlashVfx.SpawnSlash(ePos, Quaternion.Euler(0f, Random.Range(0f, 360f), Random.Range(-22f, 22f)), RavenGlitchColor, 1.35f, 0.28f, 480f);
            CombatSlashVfx.SpawnHitBurst(ePos, RavenGlitchColor, 0.95f, 0.28f);

            if (enemy.TryGetComponent<IDamageable>(out var dmg))
                dmg.TakeDamage(99999f, (enemy.transform.position - ravenPos).normalized * 10f);

            Destroy(enemy, 0.05f);
        }

        _trackedWaveEnemies.Clear();
        _countedDeadEnemies.Clear();
        _remainingEnemies = 0;
        _currentPhase = TutorialPhase.Completed;

        // Disable Cami's 6 HP tutorial immortality floor now that Raven has arrived & tutorial is complete
        SetCamiTutorialImmortality(false);

        // Auto-save progress to active save slot with Raven unlocked
        SaveTutorialCompletionProgress();

        onRavenIntroduced?.Invoke();
        onTutorialCompleted?.Invoke();

        _sequenceRoutine = StartCoroutine(HideHintAfterDelay(3.5f));
    }

    // =========================================================================
    // PHASE IMPLEMENTATIONS
    // =========================================================================

    private void BeginPhase1Humanoids()
    {
        _currentPhase = TutorialPhase.Phase1_Humanoids;
        _phaseTransitionPending = false;
        _trackedWaveEnemies.Clear();
        _countedDeadEnemies.Clear();

        ShowHint("TUTORIAL 1/2 // DEFEAT THE HUMANOIDS — [WASD] MOVE  •  [SPACE] JUMP  •  [LMB] ATTACK");

        int activated = 0;
        if (existingHumanoidEnemies != null)
        {
            for (int i = 0; i < existingHumanoidEnemies.Length; i++)
            {
                GameObject enemy = existingHumanoidEnemies[i];
                if (enemy == null) continue;

                enemy.SetActive(true);
                AssignEnemyTarget(enemy);
                _trackedWaveEnemies.Add(enemy);
                activated++;
            }
        }

        _remainingEnemies = activated;
        if (_remainingEnemies == 0)
        {
            Debug.LogWarning("[TutorialSequenceManager] No existingHumanoidEnemies assigned; advancing to Phase 2.");
            _phaseTransitionPending = true;
            _sequenceRoutine = StartCoroutine(TransitionAfterDelay(0.6f, BeginPhase2Drones));
        }
    }

    private void BeginPhase2Drones()
    {
        _currentPhase = TutorialPhase.Phase2_Drones;
        _phaseTransitionPending = false;
        _trackedWaveEnemies.Clear();
        _countedDeadEnemies.Clear();

        ShowHint("TUTORIAL 2/2 // NEUTRALIZE THE DRONES — [TAB] LOCK-ON  •  [SHIFT] DASH  •  [LMB] RANGED FIRE");

        int spawned = SpawnWave(droneEnemyPrefab, droneSpawnPoints, "TutorialDrone");
        _remainingEnemies = spawned;

        if (_remainingEnemies == 0)
        {
            Debug.LogWarning("[TutorialSequenceManager] No droneEnemyPrefab or droneSpawnPoints assigned; advancing to Phase 3.");
            _phaseTransitionPending = true;
            _sequenceRoutine = StartCoroutine(TransitionAfterDelay(0.6f, BeginPhase3OverwhelmingWave));
        }
    }

    private void BeginPhase3OverwhelmingWave()
    {
        _currentPhase = TutorialPhase.Phase3_OverwhelmingWave;
        _phaseTransitionPending = false;
        _trackedWaveEnemies.Clear();
        _countedDeadEnemies.Clear();

        ShowHint("WARNING // OVERWHELMING HOSTILE SURGE — HOLD YOUR GROUND!");

        int spawned = SpawnWave(largeWaveEnemyPrefab, largeWaveSpawnPoints, "OverwhelmingWaveEnemy");
        _remainingEnemies = spawned;

        _sequenceRoutine = StartCoroutine(TriggerRavenEntranceAndWipeRoutine(immediate: false));
    }

    private IEnumerator TriggerRavenEntranceAndWipeRoutine(bool immediate)
    {
        if (!immediate && ravenEntranceDelay > 0f)
            yield return new WaitForSeconds(ravenEntranceDelay);

        _currentPhase = TutorialPhase.RavenEntrance;
        ActivateOrSpawnRavenDramatically();

        if (!immediate && ravenWipeDelay > 0f)
            yield return new WaitForSeconds(ravenWipeDelay);

        PlayRavenWipeSequence();
    }

    private void ActivateOrSpawnRavenDramatically()
    {
        Vector3 spawnPos = ravenSpawnPoint != null
            ? ravenSpawnPoint.position
            : (camiTarget != null ? camiTarget.position + camiTarget.right * 2.2f : Vector3.zero);
        Quaternion spawnRot = ravenSpawnPoint != null
            ? ravenSpawnPoint.rotation
            : (camiTarget != null ? camiTarget.rotation : Quaternion.identity);

        if (ravenObject == null && ravenPrefab != null)
        {
            ravenObject = Instantiate(ravenPrefab, spawnPos, spawnRot);
            _ravenOriginalScale = ravenObject.transform.localScale;
            _ravenScaleCaptured = true;
        }

        if (ravenObject != null)
        {
            CharacterController cc = ravenObject.GetComponent<CharacterController>();
            bool ccWasEnabled = cc != null && cc.enabled;
            if (ccWasEnabled) cc.enabled = false;

            NavMeshAgent nav = ravenObject.GetComponent<NavMeshAgent>();
            bool navWasEnabled = nav != null && nav.enabled;
            if (navWasEnabled) nav.enabled = false;

            ravenObject.transform.SetPositionAndRotation(spawnPos, spawnRot);
            Physics.SyncTransforms();

            Transform popTarget = ravenObject.transform.Find("ModelVisual") ?? ravenObject.transform;
            Vector3 targetScale = popTarget.localScale;
            if (targetScale.sqrMagnitude < 0.0001f)
                targetScale = _ravenScaleCaptured ? _ravenOriginalScale : Vector3.one;

            ravenObject.transform.localScale = _ravenScaleCaptured ? _ravenOriginalScale : Vector3.one;
            popTarget.localScale = targetScale * 0.05f;
            ravenObject.SetActive(true);

            if (ccWasEnabled) cc.enabled = true;
            if (navWasEnabled && nav != null)
            {
                nav.enabled = true;
                if (nav.isOnNavMesh) nav.Warp(spawnPos);
            }

            // Re-sync PartyManager so Raven cleanly joins as Cami's AI ally without conflicting controls
            if (partyManager == null) partyManager = FindAnyObjectByType<PartyManager>();
            if (partyManager != null)
                partyManager.ActivateMember(partyManager.ActiveIndex, force: true);

            // Smoothly reveal Raven's HUD health bar with PrimeTween now that she has entered!
            ResolveHudAndCamiHealth();
            if (_hud != null)
                _hud.SetAllyHudVisible(true, animateReveal: true);

            // Dramatic PrimeTween scale pop-in on ModelVisual (avoids CharacterController stepOffset warning)
            Tween.StopAll(popTarget);
            Tween.Scale(popTarget, targetScale, 0.36f, Ease.OutBack);

            if (ravenObject.TryGetComponent<IdleGlitchController>(out var glitch))
                glitch.TriggerGlitchBurst();
        }

        CombatSlashVfx.SpawnGlitchPulse(spawnPos + Vector3.up * 1.0f, RavenGlitchColor, 0.45f);
        CombatSlashVfx.SpawnFinisherShockwave(spawnPos, RavenGlitchColor, 3.8f, 0.42f);
        ShowHint("INCOMING ALLY // RAVEN DETECTED!");
    }

    // =========================================================================
    // HELPERS
    // =========================================================================

    private int SpawnWave(GameObject prefab, Transform[] spawnPoints, string prefix)
    {
        if (prefab == null || spawnPoints == null || spawnPoints.Length == 0)
            return 0;

        int count = 0;
        for (int i = 0; i < spawnPoints.Length; i++)
        {
            Transform sp = spawnPoints[i];
            if (sp == null) continue;

            GameObject instance = Instantiate(prefab, sp.position, sp.rotation);
            instance.name = $"{prefix}_{i + 1:00}";
            AssignEnemyTarget(instance);
            CombatSlashVfx.SpawnGlitchPulse(sp.position + Vector3.up * 0.9f, new Color(1f, 0.30f, 0.25f, 1f), 0.30f);

            _trackedWaveEnemies.Add(instance);
            count++;
        }
        return count;
    }

    private void AssignEnemyTarget(GameObject enemy)
    {
        if (enemy == null || camiTarget == null) return;
        if (enemy.TryGetComponent<AdaptiveEnemyAI>(out var ai))
            ai.SetTargetTransform(camiTarget);
    }

    private void ClearTrackedWave(bool destroySpawned)
    {
        for (int i = 0; i < _trackedWaveEnemies.Count; i++)
        {
            GameObject e = _trackedWaveEnemies[i];
            if (e == null) continue;
            if (destroySpawned) Destroy(e);
            else e.SetActive(false);
        }
        _trackedWaveEnemies.Clear();
        _countedDeadEnemies.Clear();
        _remainingEnemies = 0;
    }

    private void ResolveCamiTarget()
    {
        if (camiTarget != null) return;
        if (partyManager == null) partyManager = FindAnyObjectByType<PartyManager>();
        if (partyManager != null && partyManager.ActiveMember?.characterObject != null)
            camiTarget = partyManager.ActiveMember.characterObject.transform;
        else
        {
            GameObject cami = GameObject.Find("SupportAlly") ?? GameObject.Find("Player");
            if (cami != null) camiTarget = cami.transform;
        }
    }

    private IEnumerator TransitionAfterDelay(float delay, System.Action nextStep)
    {
        if (delay > 0f)
            yield return new WaitForSeconds(delay);
        nextStep?.Invoke();
    }

    private IEnumerator HideHintAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (tutorialHintCanvasGroup != null)
        {
            Tween.StopAll(tutorialHintCanvasGroup);
            Tween.Alpha(tutorialHintCanvasGroup, 0f, 0.35f, Ease.OutQuad)
                .OnComplete(this, static mgr =>
                {
                    if (mgr != null && mgr.tutorialHintCanvasGroup != null)
                        mgr.tutorialHintCanvasGroup.gameObject.SetActive(false);
                });
        }
        else if (tutorialHintText != null)
        {
            tutorialHintText.text = string.Empty;
        }
    }

    private void ShowHint(string message)
    {
        if (tutorialHintText != null)
            tutorialHintText.text = message;

        if (tutorialHintCanvasGroup != null)
        {
            tutorialHintCanvasGroup.gameObject.SetActive(true);
            Tween.StopAll(tutorialHintCanvasGroup);
            Tween.Alpha(tutorialHintCanvasGroup, 1f, 0.25f, Ease.OutQuad);
        }
    }

    private void HideHintImmediate()
    {
        if (tutorialHintCanvasGroup != null)
        {
            tutorialHintCanvasGroup.alpha = 0f;
            tutorialHintCanvasGroup.gameObject.SetActive(false);
        }
        else if (tutorialHintText != null)
        {
            tutorialHintText.text = string.Empty;
        }
    }

    private void ResolveHudAndCamiHealth()
    {
        if (_hud == null)
            _hud = FindAnyObjectByType<GlitchbornHUD>();

        if (_camiHealth == null)
        {
            ResolveCamiTarget();
            if (camiTarget != null)
                _camiHealth = camiTarget.GetComponent<PlayerHealth>();
        }
    }

    private void SetCamiTutorialImmortality(bool enabled)
    {
        ResolveHudAndCamiHealth();
        if (_camiHealth != null)
            _camiHealth.SetInvincibleFloor(enabled, camiMinHealthFloor);
    }

    private void SaveTutorialCompletionProgress()
    {
        Vector3 pos = camiTarget != null ? camiTarget.position : Vector3.zero;
        float hp = _camiHealth != null ? _camiHealth.CurrentHealth : 100f;
        SaveSystem.SaveGame(
            SaveSystem.ActiveSlotId,
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
            pos,
            hp,
            progressLabel: "COMBAT ARENA // RAVEN UNLOCKED",
            tutorialCompleted: true,
            ravenUnlocked: true);
    }

    private void StopActiveSequence()
    {
        if (_sequenceRoutine != null)
        {
            StopCoroutine(_sequenceRoutine);
            _sequenceRoutine = null;
        }
    }
}
