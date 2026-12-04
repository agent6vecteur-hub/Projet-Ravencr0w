using System;
using UnityEngine;
using UnityEngine.AI;

public enum CompanionRole
{
    MeleeStriker,
    RangedSupport
}

/// <summary>
/// Active AI companion controller used by whichever party member is NOT currently player-controlled.
/// - Follows the active leader cleanly across the open world.
/// - Engages enemies autonomously: RangedSupport kites at mid/long range with Pulse Gun & close-range Fists
///   plus periodic Nano-Heal pulses; MeleeStriker closes in with 3-hit Energy Blade combos.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class CompanionAI : MonoBehaviour
{
    [Header("Role & Formation")]
    [SerializeField] private CompanionRole role = CompanionRole.RangedSupport;
    [SerializeField] private Transform leaderTransform;
    [SerializeField] private Vector3 followLocalOffset = new Vector3(1.8f, 0f, -2.3f);
    [SerializeField] private float walkSpeed = 5.4f;
    [SerializeField] private float catchUpSpeed = 8.8f;
    [SerializeField] private float catchUpDistance = 5.5f;
    [SerializeField] private float teleportDistance = 24f;

    [Header("Combat Behavior")]
    [SerializeField] private float enemyScanRange = 17f;
    [SerializeField] private float rangedMinDistance = 5.0f;
    [SerializeField] private float rangedIdealDistance = 8.0f;
    [SerializeField] private float rangedMaxDistance = 13.5f;
    [SerializeField] private float fistRange = 2.35f;
    [SerializeField] private float meleeEngageRange = 2.0f;
    [SerializeField] private float aiShotInterval = 0.85f;
    [SerializeField] private float aiMeleeInterval = 0.65f;

    [Header("Support Heal Pulse")]
    [SerializeField] private float healCooldown = 6.5f;
    [SerializeField] private float healAmount = 8f;
    [SerializeField] private float healTriggerHealthRatio = 0.85f;

    public event Action<float> OnSupportHeal;

    private NavMeshAgent _agent;
    private PlayerHealth _ownHealth;
    private PlayerCombat _meleeCombat;
    private SupportCombat _supportCombat;

    private float _nextActionTime;
    private float _nextHealTime;

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        _ownHealth = GetComponent<PlayerHealth>();
        _meleeCombat = GetComponent<PlayerCombat>();
        _supportCombat = GetComponent<SupportCombat>();
    }

    public void SetLeader(Transform newLeader)
    {
        leaderTransform = newLeader;
    }

    public void ConfigureRole(CompanionRole newRole)
    {
        role = newRole;
    }

    private void Update()
    {
        if (_ownHealth != null && _ownHealth.IsDead)
        {
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                _agent.isStopped = true;
            return;
        }

        if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || leaderTransform == null)
            return;

        // Warp near leader if separated too far in the open world
        float distToLeader = Vector3.Distance(transform.position, leaderTransform.position);
        if (distToLeader > teleportDistance)
        {
            Vector3 warpTarget = ComputeFollowPosition();
            if (NavMesh.SamplePosition(warpTarget, out NavMeshHit warpHit, 4f, NavMesh.AllAreas))
                _agent.Warp(warpHit.position);
            return;
        }

        // Support Nano-Heal pulse for injured leader
        if (role == CompanionRole.RangedSupport && Time.time >= _nextHealTime && distToLeader <= 14f)
        {
            TryHealLeader();
        }

        // Only fight when enemies are nearby and combat is engaged (or an enemy is aggressively close)
        AdaptiveEnemyAI targetEnemy = FindBestEnemyTarget();
        if (targetEnemy != null)
        {
            if (role == CompanionRole.RangedSupport)
                HandleRangedSupportCombat(targetEnemy);
            else
                HandleMeleeStrikerCombat(targetEnemy);
        }
        else
        {
            HandleFollowLeader(distToLeader);
        }
    }

    private void HandleFollowLeader(float distToLeader)
    {
        Vector3 desiredPos = ComputeFollowPosition();
        float distToSlot = Vector3.Distance(transform.position, desiredPos);

        if (distToSlot <= 0.85f)
        {
            _agent.isStopped = true;
            return;
        }

        _agent.isStopped = false;
        _agent.speed = distToLeader > catchUpDistance ? catchUpSpeed : walkSpeed;
        if (NavMesh.SamplePosition(desiredPos, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            _agent.SetDestination(hit.position);
        else
            _agent.SetDestination(leaderTransform.position);
    }

    private void HandleRangedSupportCombat(AdaptiveEnemyAI enemy)
    {
        float dist = Vector3.Distance(transform.position, enemy.transform.position);
        FaceTarget(enemy.transform.position);

        // Close range -> punch with Fists!
        if (dist <= fistRange)
        {
            _agent.isStopped = true;
            if (Time.time >= _nextActionTime && _supportCombat != null && _supportCombat.ExecuteAIFistAttack(enemy.transform))
            {
                _nextActionTime = Time.time + aiMeleeInterval;
            }
            return;
        }

        // Mid/long range positioning: back off slightly if crowded, close in if too far
        if (dist < rangedMinDistance)
        {
            Vector3 away = (transform.position - enemy.transform.position).normalized;
            Vector3 retreatPoint = transform.position + away * 3.0f;
            _agent.isStopped = false;
            _agent.speed = walkSpeed;
            if (NavMesh.SamplePosition(retreatPoint, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                _agent.SetDestination(hit.position);
        }
        else if (dist > rangedMaxDistance)
        {
            Vector3 toEnemy = (enemy.transform.position - transform.position).normalized;
            Vector3 approachPoint = enemy.transform.position - toEnemy * rangedIdealDistance;
            _agent.isStopped = false;
            _agent.speed = catchUpSpeed;
            if (NavMesh.SamplePosition(approachPoint, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                _agent.SetDestination(hit.position);
        }
        else
        {
            _agent.isStopped = true;
        }

        // Fire Pulse Blaster at mid/long range
        if (dist <= rangedMaxDistance + 2f && Time.time >= _nextActionTime)
        {
            if (_supportCombat != null && _supportCombat.ExecuteAIRangedShot(enemy.transform))
            {
                _nextActionTime = Time.time + aiShotInterval;
            }
        }
    }

    private void HandleMeleeStrikerCombat(AdaptiveEnemyAI enemy)
    {
        float dist = Vector3.Distance(transform.position, enemy.transform.position);

        if (dist <= meleeEngageRange)
        {
            _agent.isStopped = true;
            FaceTarget(enemy.transform.position);
            if (Time.time >= _nextActionTime && _meleeCombat != null && _meleeCombat.ExecuteAIAttack(enemy.transform))
            {
                _nextActionTime = Time.time + aiMeleeInterval;
            }
        }
        else
        {
            _agent.isStopped = false;
            _agent.speed = catchUpSpeed;
            _agent.SetDestination(enemy.transform.position);
        }
    }

    private void TryHealLeader()
    {
        if (leaderTransform.TryGetComponent<PlayerHealth>(out var leaderHp) &&
            !leaderHp.IsDead &&
            leaderHp.HealthNormalized < healTriggerHealthRatio)
        {
            if (leaderHp.Heal(healAmount))
            {
                _nextHealTime = Time.time + healCooldown;
                CombatSlashVfx.SpawnHitBurst(leaderTransform.position + Vector3.up * 1.1f, new Color(0.18f, 0.96f, 0.64f, 1f), 0.95f, 0.25f);
                OnSupportHeal?.Invoke(healAmount);
                Debug.Log($"Support Nano-Repair healed active player for +{healAmount:0} HP!");
            }
        }
    }

    private AdaptiveEnemyAI FindBestEnemyTarget()
    {
        // Respect open-world standby: only fight when combat is engaged or an enemy is right next to us
        bool combatActive = PlayerHabitTracker.Instance != null && PlayerHabitTracker.Instance.IsInCombat;

        if (leaderTransform.TryGetComponent<TargetLockOn>(out var leaderLock) &&
            leaderLock.IsLockedOn &&
            leaderLock.CurrentTarget.TryGetComponent<AdaptiveEnemyAI>(out var lockedEnemy) &&
            Vector3.Distance(transform.position, lockedEnemy.transform.position) <= enemyScanRange)
        {
            return lockedEnemy;
        }

        if (!combatActive) return null;

        AdaptiveEnemyAI[] enemies = FindObjectsByType<AdaptiveEnemyAI>();
        AdaptiveEnemyAI closest = null;
        float bestDist = enemyScanRange;

        for (int i = 0; i < enemies.Length; i++)
        {
            AdaptiveEnemyAI candidate = enemies[i];
            if (candidate == null || !candidate.gameObject.activeInHierarchy) continue;

            float d = Vector3.Distance(transform.position, candidate.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                closest = candidate;
            }
        }

        return closest;
    }

    private Vector3 ComputeFollowPosition()
    {
        return leaderTransform.position + leaderTransform.TransformDirection(followLocalOffset);
    }

    private void FaceTarget(Vector3 worldPos)
    {
        Vector3 dir = worldPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * Time.deltaTime);
    }
}
