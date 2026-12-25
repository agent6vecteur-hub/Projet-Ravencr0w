using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Manages the 2-character Glitchborn party (Raven Striker + Cami Support).
/// Press Q (or Gamepad Left Shoulder) to seamlessly switch control between characters.
/// Whichever character is inactive immediately becomes an active AI companion that follows and fights alongside you.
/// </summary>
public class PartyManager : MonoBehaviour
{
    [Serializable]
    public class PartyMember
    {
        public string displayName;
        public GameObject characterObject;
        public CompanionRole companionRole;
    }

    [Header("Party Roster")]
    [SerializeField] private PartyMember[] members = new PartyMember[2];
    [SerializeField] private int startingActiveIndex = 0;

    [Header("Scene Systems")]
    [SerializeField] private ThirdPersonCamera thirdPersonCamera;
    [SerializeField] private GlitchbornHUD glitchbornHud;
    [SerializeField] private CombatHUDController combatHud;
    [SerializeField] private InventoryUIController inventoryUi;

    public int ActiveIndex { get; private set; }
    public PartyMember ActiveMember => (members != null && ActiveIndex >= 0 && ActiveIndex < members.Length) ? members[ActiveIndex] : null;
    public PartyMember[] Members => members;

    private float _lastSwitchTime = -10f;
    private const float SwitchCooldown = 0.25f;

    private void Awake()
    {
        if (thirdPersonCamera == null) thirdPersonCamera = FindAnyObjectByType<ThirdPersonCamera>();
        if (glitchbornHud == null) glitchbornHud = FindAnyObjectByType<GlitchbornHUD>();
        if (combatHud == null) combatHud = FindAnyObjectByType<CombatHUDController>();
        if (inventoryUi == null) inventoryUi = FindAnyObjectByType<InventoryUIController>();
    }

    private void Start()
    {
        SubscribeDeathEvents();
        ActivateMember(Mathf.Clamp(startingActiveIndex, 0, Mathf.Max(0, members.Length - 1)), force: true);
    }

    private void OnDestroy()
    {
        UnsubscribeDeathEvents();
    }

    private void Update()
    {
        if (inventoryUi != null && inventoryUi.IsOpen) return;
        if (Time.timeScale <= 0f) return;
        if (Time.time < _lastSwitchTime + SwitchCooldown) return;

        bool switchPressed = Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;
        if (!switchPressed && Gamepad.current != null && Gamepad.current.leftShoulder.wasPressedThisFrame)
            switchPressed = true;

        if (switchPressed)
        {
            SwitchToNextLivingMember();
        }
    }

    public bool HasAnyLivingMember()
    {
        if (members == null) return false;
        for (int i = 0; i < members.Length; i++)
        {
            if (IsMemberAlive(i))
                return true;
        }
        return false;
    }

    public void RespawnAllMembers()
    {
        if (CheckpointManager.Instance != null)
            CheckpointManager.Instance.RespawnPlayer();

        if (members != null)
        {
            for (int i = 0; i < members.Length; i++)
            {
                GameObject go = members[i]?.characterObject;
                if (go == null) continue;

                if (go.TryGetComponent<PlayerHealth>(out var hp) && (hp.IsDead || hp.CurrentHealth < hp.MaxHealth))
                    hp.Respawn();

                if (go.TryGetComponent<CamiStealth>(out var stealth))
                    stealth.ResetEnergy();
            }
        }

        ActivateMember(Mathf.Clamp(ActiveIndex, 0, Mathf.Max(0, (members?.Length ?? 1) - 1)), force: true);
    }

    public void SwitchToNextLivingMember()
    {
        if (members == null || members.Length < 2) return;

        for (int offset = 1; offset < members.Length; offset++)
        {
            int candidate = (ActiveIndex + offset) % members.Length;
            if (IsMemberAlive(candidate))
            {
                ActivateMember(candidate, force: false);
                return;
            }
        }
    }

    public void ActivateMember(int newIndex, bool force)
    {
        if (members == null || newIndex < 0 || newIndex >= members.Length) return;
        if (!force && newIndex == ActiveIndex) return;
        if (members[newIndex]?.characterObject == null) return;

        ActiveIndex = newIndex;
        _lastSwitchTime = Time.time;

        GameObject activeGo = members[ActiveIndex].characterObject;

        // PASS 1: Deactivate ALL inactive members first so PlayerInput releases Keyboard & Mouse cleanly
        for (int i = 0; i < members.Length; i++)
        {
            if (i == ActiveIndex) continue;
            PartyMember m = members[i];
            if (m == null || m.characterObject == null) continue;
            ConfigureMemberControl(m, false, activeGo.transform);
        }

        // PASS 2: Activate the newly controlled member after all devices are released
        ConfigureMemberControl(members[ActiveIndex], true, activeGo.transform);

        // Update Camera
        if (thirdPersonCamera != null)
        {
            thirdPersonCamera.SetTarget(
                activeGo.transform,
                activeGo.GetComponent<TargetLockOn>(),
                activeGo.GetComponent<PlayerInput>());
        }

        // Update Inventory UI target
        if (inventoryUi != null)
        {
            inventoryUi.SetActiveCharacter(activeGo);
        }

        int allyIdx = members.Length > 1 ? (ActiveIndex + 1) % members.Length : -1;
        PartyMember ally = (allyIdx >= 0 && allyIdx != ActiveIndex) ? members[allyIdx] : null;

        // Update primary uGUI GlitchbornHUD (Live Face Portrait + Vitals + Standby Ally)
        if (glitchbornHud == null)
            glitchbornHud = FindAnyObjectByType<GlitchbornHUD>();

        if (glitchbornHud != null)
        {
            glitchbornHud.SetPartyContext(
                activeGo,
                members[ActiveIndex].displayName,
                members[ActiveIndex].companionRole,
                ally?.characterObject,
                ally != null ? ally.displayName : string.Empty);
        }

        // Update legacy UI Toolkit Combat HUD if active
        if (combatHud != null && combatHud.isActiveAndEnabled)
        {
            combatHud.SetPartyContext(
                activeGo,
                members[ActiveIndex].displayName,
                ally?.characterObject,
                ally != null ? ally.displayName : string.Empty);
        }

        // Ensure AdaptiveEnemyAI instances know the active player transform if idle
        AdaptiveEnemyAI[] enemies = FindObjectsByType<AdaptiveEnemyAI>();
        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] != null)
                enemies[i].SetTargetTransform(activeGo.transform);
        }
    }

    private void ConfigureMemberControl(PartyMember member, bool isPlayerControlled, Transform leaderTransform)
    {
        GameObject go = member.characterObject;
        bool isAlive = !go.TryGetComponent<PlayerHealth>(out var hp) || !hp.IsDead;

        if (go.TryGetComponent<TargetLockOn>(out var lockOn))
        {
            if (!isPlayerControlled) lockOn.ClearLock();
            lockOn.enabled = isPlayerControlled && isAlive;
        }

        if (go.TryGetComponent<PlayerInput>(out var pInput))
        {
            if (isPlayerControlled)
            {
                pInput.enabled = true;
                pInput.ActivateInput();
                if (pInput.actions != null)
                {
                    pInput.actions.Enable();
                    if (pInput.currentActionMap == null || pInput.currentActionMap.name != "Player")
                        pInput.SwitchCurrentActionMap("Player");
                }
            }
            else
            {
                if (pInput.enabled)
                    pInput.DeactivateInput();
                pInput.enabled = false;
            }
        }

        if (go.TryGetComponent<PlayerMovement>(out var movement))
            movement.enabled = isPlayerControlled && isAlive;

        if (go.TryGetComponent<PlayerCombat>(out var melee))
            melee.enabled = isPlayerControlled && isAlive;

        if (go.TryGetComponent<SupportCombat>(out var support))
            support.enabled = isPlayerControlled && isAlive;

        if (go.TryGetComponent<CharacterController>(out var cc))
            cc.enabled = isPlayerControlled;

        if (go.TryGetComponent<NavMeshAgent>(out var agent))
            agent.enabled = !isPlayerControlled;

        if (go.TryGetComponent<CompanionAI>(out var companion))
        {
            companion.ConfigureRole(member.companionRole);
            companion.SetLeader(leaderTransform);
            companion.enabled = !isPlayerControlled && isAlive;
        }
    }

    private bool IsMemberAlive(int index)
    {
        if (members == null || index < 0 || index >= members.Length) return false;
        GameObject go = members[index]?.characterObject;
        if (go == null || !go.activeInHierarchy) return false;
        return !go.TryGetComponent<PlayerHealth>(out var hp) || !hp.IsDead;
    }

    private void SubscribeDeathEvents()
    {
        if (members == null) return;
        for (int i = 0; i < members.Length; i++)
        {
            GameObject go = members[i]?.characterObject;
            if (go != null && go.TryGetComponent<PlayerHealth>(out var hp))
                hp.OnDied += HandleAnyMemberDied;
        }
    }

    private void UnsubscribeDeathEvents()
    {
        if (members == null) return;
        for (int i = 0; i < members.Length; i++)
        {
            GameObject go = members[i]?.characterObject;
            if (go != null && go.TryGetComponent<PlayerHealth>(out var hp))
                hp.OnDied -= HandleAnyMemberDied;
        }
    }

    private void HandleAnyMemberDied()
    {
        if (!IsMemberAlive(ActiveIndex))
        {
            SwitchToNextLivingMember();
        }
    }
}
