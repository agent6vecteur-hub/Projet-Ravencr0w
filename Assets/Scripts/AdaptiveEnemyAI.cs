using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class AdaptiveEnemyAI : MonoBehaviour, IDamageable
{
    private enum AIState { Idle, Chase, Flank, Attack, Windup, Guard, Evade }

    [Header("Références")]
    [SerializeField] private Transform playerTransform;

    [Header("Stats de base")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float detectionRange = 16f;
    [SerializeField] private float disengageRange = 22f;
    [SerializeField] private float attackRange = 2.2f;
    [SerializeField] private float baseSpeed = 3.8f;
    [SerializeField] private float maxAdaptedSpeed = 6.2f;

    [Header("Combat & Adaptation")]
    [SerializeField] private float attackDamage = 12f;
    [SerializeField] private float baseAttackCooldown = 1.6f;
    [SerializeField] private float minAttackCooldown = 0.85f;
    [SerializeField] private float baseAttackWindup = 0.48f;
    [SerializeField] private float minAttackWindup = 0.34f;
    [SerializeField] private float guardDuration = 1.1f;
    [SerializeField] private float evadeDistance = 3.5f;
    [SerializeField] private float knockbackDamping = 10f;

    [Header("Feedback visuel")]
    [SerializeField] private Color telegraphColor = new Color(1f, 0.38f, 0.1f, 1f);
    [SerializeField] private Color enemySlashColor = new Color(1f, 0.16f, 0.42f, 1f);
    [SerializeField] private Color guardColor = new Color(1f, 0.82f, 0.22f, 1f);
    [SerializeField] private Color hitFlashColor = new Color(1f, 1f, 1f, 1f);

    public float MaxHealth => maxHealth;
    public float CurrentHealth => _currentHealth;
    public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(_currentHealth / maxHealth) : 0f;
    public bool IsGuarding => _state == AIState.Guard;
    public bool IsTelegraphing => _state == AIState.Windup;
    public string CurrentStateLabel => _state switch
    {
        AIState.Windup => "ATTACKING!",
        AIState.Guard => "GUARDING",
        AIState.Flank => "FLANKING",
        AIState.Evade => "EVADING",
        AIState.Chase => "ENGAGING",
        AIState.Attack => "IN RANGE",
        _ => "IDLE"
    };

    private NavMeshAgent _agent;
    private AIState _state = AIState.Idle;
    private float _currentHealth;
    private float _lastAttackTime = -10f;
    private float _stateTimer;
    private Vector3 _knockbackVelocity;
    private int _flankSign = 1;

    private Renderer[] _bodyRenderers;
    private MaterialPropertyBlock _propBlock;
    private float _flashEndTime = -10f;
    private bool _isFlashing;

    private GameObject _guardShield;
    private Material _guardShieldMat;
    private Transform _hpBarRoot;
    private Transform _hpBarFill;
    private Material _hpBgMat;
    private Material _hpFillMat;

    private Transform _visualRoot;
    private EnemyHumanoidRig _humanoidRig;
    private float _strikeAnimEndTime = -10f;
    private int _strikeVariant;
    private float _hitFlinch;
    private bool _isRegisteredInCombat;
    private bool _isDead;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        _currentHealth = maxHealth;
        _flankSign = Random.value > 0.5f ? 1 : -1;
        _bodyRenderers = GetComponentsInChildren<Renderer>(true);
        _propBlock = new MaterialPropertyBlock();

        if (playerTransform == null)
        {
            var player = FindAnyObjectByType<PlayerMovement>();
            if (player != null) playerTransform = player.transform;
        }

        _humanoidRig = GetComponent<EnemyHumanoidRig>();
        if (_humanoidRig == null)
            WrapBodyVisualsForAnimation();
        CreateGuardShieldVisual();
        CreateWorldHealthBar();
    }

    private void OnDisable()
    {
        SetCombatEngaged(false);
    }

    private void OnDestroy()
    {
        SetCombatEngaged(false);
        if (_guardShieldMat != null) Destroy(_guardShieldMat);
        if (_hpBgMat != null) Destroy(_hpBgMat);
        if (_hpFillMat != null) Destroy(_hpFillMat);
    }

    private void SetCombatEngaged(bool engaged)
    {
        if (_isRegisteredInCombat == engaged) return;
        _isRegisteredInCombat = engaged;
        PlayerHabitTracker.Instance?.SetEnemyEngaged(this, engaged);
    }

    private void Update()
    {
        if (_isDead) return;

        if (_isFlashing && Time.time >= _flashEndTime && _state != AIState.Windup)
            ClearFlash();

        UpdateGuardShieldVisual();
        UpdateWorldHealthBar();
        if (_humanoidRig != null)
            SyncHumanoidRigState();
        else
            UpdateEnemyProceduralAnimation();

        if (playerTransform == null || !_agent.isOnNavMesh) return;

        // Si le joueur actif actuel est mort ou null, tente de cibler un autre membre vivant du groupe
        if (playerTransform == null || (playerTransform.TryGetComponent<PlayerHealth>(out var playerHp) && playerHp.IsDead))
        {
            Transform fallback = FindNearestLivingPartyMember();
            if (fallback != null)
            {
                playerTransform = fallback;
            }
            else
            {
                _agent.isStopped = true;
                _state = AIState.Idle;
                SetCombatEngaged(false);
                return;
            }
        }

        // Applique le knockback proprement sans casser le NavMesh
        if (_knockbackVelocity.sqrMagnitude > 0.05f)
        {
            _agent.Move(_knockbackVelocity * Time.deltaTime);
            _knockbackVelocity = Vector3.Lerp(_knockbackVelocity, Vector3.zero, knockbackDamping * Time.deltaTime);
        }

        // Récupère l'IQ actuel (0 à 1)
        float iq = PlayerHabitTracker.Instance != null ? PlayerHabitTracker.Instance.GlobalIntelligence : 0f;
        _agent.speed = Mathf.Lerp(baseSpeed, maxAdaptedSpeed, iq);

        float dist = Vector3.Distance(transform.position, playerTransform.position);

        // Désengage si le joueur s'éloigne suffisamment dans l'open world
        if (_state != AIState.Idle && dist > Mathf.Max(disengageRange, detectionRange + 2f))
        {
            _state = AIState.Idle;
            _agent.isStopped = true;
            SetCombatEngaged(false);
            return;
        }

        switch (_state)
        {
            case AIState.Idle:
                if (dist <= detectionRange)
                {
                    _state = AIState.Chase;
                    SetCombatEngaged(true);
                }
                break;

            case AIState.Chase:
                HandleChase(dist, iq);
                break;

            case AIState.Flank:
                HandleFlank(dist);
                break;

            case AIState.Attack:
                HandleAttack(dist, iq);
                break;

            case AIState.Windup:
                HandleWindup(dist, iq);
                break;

            case AIState.Guard:
                _stateTimer -= Time.deltaTime;
                FacePlayer();
                if (_stateTimer <= 0f)
                {
                    _agent.isStopped = false;
                    _state = AIState.Chase;
                }
                break;

            case AIState.Evade:
                _stateTimer -= Time.deltaTime;
                if (_stateTimer <= 0f || _agent.remainingDistance <= 0.4f)
                    _state = AIState.Chase;
                break;
        }
    }

    private void HandleChase(float dist, float iq)
    {
        if (dist <= attackRange)
        {
            _state = AIState.Attack;
            return;
        }

        // Si l'ennemi est assez malin (IQ > 0.35), il tente de te contourner !
        if (iq > 0.35f && dist < 8f && Random.value < iq * 0.02f)
        {
            StartFlank();
            return;
        }

        _agent.isStopped = false;
        _agent.SetDestination(playerTransform.position);
    }

    private void StartFlank()
    {
        _state = AIState.Flank;
        _stateTimer = 1.5f;
        _flankSign = -_flankSign;

        Vector3 dirToPlayer = (playerTransform.position - transform.position).normalized;
        Vector3 sideDir = Vector3.Cross(Vector3.up, dirToPlayer) * _flankSign;
        Vector3 flankPoint = playerTransform.position + sideDir * 3.5f;

        if (NavMesh.SamplePosition(flankPoint, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            _agent.SetDestination(hit.position);
        else
            _state = AIState.Chase;
    }

    private void HandleFlank(float dist)
    {
        _stateTimer -= Time.deltaTime;
        if (_stateTimer <= 0f || dist <= attackRange || _agent.remainingDistance <= 0.5f)
            _state = AIState.Chase;
    }

    private void HandleAttack(float dist, float iq)
    {
        if (dist > attackRange * 1.25f)
        {
            _agent.isStopped = false;
            _state = AIState.Chase;
            return;
        }

        _agent.isStopped = true;
        FacePlayer();

        // Si le joueur spamme le Dash, l'ennemi esquive de côté au lieu de se faire rush
        float dashSpam = PlayerHabitTracker.Instance != null ? PlayerHabitTracker.Instance.DashSpamScore : 0f;
        if (dashSpam >= 50f && Random.value < 0.03f)
        {
            TriggerEvade();
            return;
        }

        float currentCooldown = Mathf.Lerp(baseAttackCooldown, minAttackCooldown, iq);
        if (Time.time >= _lastAttackTime + currentCooldown)
        {
            // Déclenche une préparation lisible (telegraph) avant le coup pour permettre l'esquive
            _state = AIState.Windup;
            _stateTimer = Mathf.Lerp(baseAttackWindup, minAttackWindup, iq);
            _strikeVariant = (_strikeVariant + 1) % 2;
            _humanoidRig?.TriggerWindup(_stateTimer, _strikeVariant);
            TriggerFlash(telegraphColor, _stateTimer + 0.05f);

            Vector3 glintPos = _humanoidRig != null && _humanoidRig.WeaponTip != null
                ? _humanoidRig.WeaponTip.position
                : transform.position + transform.forward * 0.55f + Vector3.up * 1.35f;
            CombatSlashVfx.SpawnHitBurst(glintPos, telegraphColor, 0.42f, 0.22f);
        }
    }

    private void HandleWindup(float dist, float iq)
    {
        _agent.isStopped = true;
        FacePlayer();
        _stateTimer -= Time.deltaTime;

        if (_stateTimer <= 0f)
        {
            ClearFlash();
            _lastAttackTime = Time.time;
            ExecuteStrike(dist, iq);
            _state = AIState.Attack;
        }
    }

    private void ExecuteStrike(float dist, float iq)
    {
        _strikeAnimEndTime = Time.time + 0.28f;
        _humanoidRig?.TriggerStrike(_strikeVariant);
        // Petit lunge en avant + slash visuel rouge/magenta
        Vector3 forward = transform.forward;
        if (_agent.isOnNavMesh)
            _agent.Move(forward * 0.48f);

        Vector3 slashOrigin = transform.position + forward * 1.15f + Vector3.up * 1.05f;
        Quaternion slashTilt = _strikeVariant == 0
            ? Quaternion.Euler(0f, -20f, 14f)
            : Quaternion.Euler(0f, 20f, -14f);
        CombatSlashVfx.SpawnSlash(
            slashOrigin,
            transform.rotation * slashTilt,
            enemySlashColor,
            1.18f,
            0.22f,
            _strikeVariant == 0 ? 440f : -440f);

        Debug.Log($"{name} t'attaque ! (IQ: {Mathf.RoundToInt(iq * 100)}%)");

        // Vérifie si le joueur est toujours à portée au moment de l'impact
        float strikeDist = Vector3.Distance(transform.position, playerTransform.position);
        if (strikeDist <= attackRange * 1.45f && playerTransform.TryGetComponent<IDamageable>(out var playerTarget))
        {
            Vector3 kb = (playerTransform.position - transform.position).normalized * 5.5f;
            playerTarget.TakeDamage(attackDamage, kb);
            CombatSlashVfx.SpawnHitBurst(playerTransform.position + Vector3.up * 1.0f, enemySlashColor, 0.65f);
        }
    }

    private void TriggerEvade()
    {
        _state = AIState.Evade;
        _stateTimer = 0.7f;
        _agent.isStopped = false;

        Vector3 side = transform.right * (Random.value > 0.5f ? 1f : -1f);
        Vector3 evadeTarget = transform.position + (side - transform.forward * 0.5f).normalized * evadeDistance;

        if (NavMesh.SamplePosition(evadeTarget, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            _agent.SetDestination(hit.position);
            Vector3 evadeDir = (hit.position - transform.position).normalized;
            CombatSlashVfx.SpawnDashBurst(transform.position + Vector3.up * 0.95f, evadeDir, enemySlashColor);
            CombatSlashVfx.SpawnDashAfterimage(transform, enemySlashColor, 0.26f);
            Debug.Log($"{name} a anticipé ton Dash et esquive ! ⚡");
        }
        else
        {
            _state = AIState.Chase;
        }
    }

    public void TakeDamage(float amount, Vector3 knockback)
    {
        if (_isDead) return;

        // Si l'ennemi est en garde, il bloque 80% des dégâts !
        if (_state == AIState.Guard)
        {
            float reduced = amount * 0.2f;
            _currentHealth = Mathf.Max(0f, _currentHealth - reduced);
            TriggerFlash(guardColor, 0.14f);
            CombatSlashVfx.SpawnHitBurst(transform.position + transform.forward * 0.65f + Vector3.up * 1.05f, guardColor, 0.7f);
            Debug.Log($"{name} a PARÉ ton coup ! 🛡️ Dégâts réduits : {reduced}");
            if (_currentHealth <= 0f) Die();
            return;
        }

        _currentHealth = Mathf.Max(0f, _currentHealth - amount);
        _knockbackVelocity = new Vector3(knockback.x, 0f, knockback.z);
        _hitFlinch = 1f;
        _humanoidRig?.TriggerHitFlinch();
        TriggerFlash(hitFlashColor, 0.12f);

        if (_currentHealth <= 0f)
        {
            Die();
            return;
        }

        // Si attaqué hors portée de détection (embuscade), engage immédiatement le combat
        if (_state == AIState.Idle)
        {
            _state = AIState.Chase;
            if (_agent.isOnNavMesh) _agent.isStopped = false;
            SetCombatEngaged(true);
        }

        // Un gros coup peut interrompre la préparation d'attaque si on n'est pas encore à IQ max
        if (_state == AIState.Windup && amount >= 30f)
        {
            _state = AIState.Chase;
            Debug.Log($"{name} a été déstabilisé par ton finisher !");
        }

        // Réaction adaptative : si tu spammes les combos, il lève sa garde !
        float comboSpam = PlayerHabitTracker.Instance != null ? PlayerHabitTracker.Instance.ComboSpamScore : 0f;
        if (comboSpam >= 45f && Random.value < (comboSpam / 100f))
        {
            _state = AIState.Guard;
            _stateTimer = guardDuration;
            if (_agent.isOnNavMesh) _agent.isStopped = true;
            Debug.Log($"{name} s'adapte à tes combos et passe en GARDE ! 🛡️");
        }
    }

    private void FacePlayer()
    {
        Vector3 lookDir = playerTransform.position - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), 10f * Time.deltaTime);
    }

    private void Die()
    {
        if (_isDead) return;
        _isDead = true;
        SetCombatEngaged(false);
        ClearFlash();

        CombatSlashVfx.SpawnHitBurst(transform.position + Vector3.up * 1.0f, enemySlashColor, 1.35f, 0.28f);
        CombatSlashVfx.SpawnFinisherShockwave(transform.position, enemySlashColor, 1.85f, 0.28f);
        Debug.Log($"{name} éliminé ! 💀");

        if (_guardShield != null) _guardShield.SetActive(false);
        if (_hpBarRoot != null) _hpBarRoot.gameObject.SetActive(false);
        if (_agent != null) _agent.enabled = false;
        foreach (var col in GetComponentsInChildren<Collider>())
            col.enabled = false;

        if (_humanoidRig != null)
        {
            _humanoidRig.TriggerDeath();
            Destroy(gameObject, 0.75f);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void SyncHumanoidRigState()
    {
        EnemyAnimState animState = _state switch
        {
            AIState.Chase => EnemyAnimState.Chase,
            AIState.Flank => EnemyAnimState.Flank,
            AIState.Evade => EnemyAnimState.Evade,
            AIState.Attack => EnemyAnimState.AttackReady,
            AIState.Windup => EnemyAnimState.Windup,
            AIState.Guard => EnemyAnimState.Guard,
            _ => EnemyAnimState.Idle
        };
        _humanoidRig.SetCombatState(animState, _flankSign, playerTransform);
    }

    public void SetTargetTransform(Transform newTarget)
    {
        if (newTarget != null)
            playerTransform = newTarget;
    }

    private Transform FindNearestLivingPartyMember()
    {
        PlayerHealth[] members = FindObjectsByType<PlayerHealth>();
        Transform best = null;
        float bestSqr = float.MaxValue;
        for (int i = 0; i < members.Length; i++)
        {
            if (members[i] == null || members[i].IsDead) continue;
            float sqr = (members[i].transform.position - transform.position).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = members[i].transform;
            }
        }
        return best;
    }

    private void TriggerFlash(Color color, float duration)
    {
        _flashEndTime = Time.time + duration;
        _isFlashing = true;

        if (_bodyRenderers == null) return;
        for (int i = 0; i < _bodyRenderers.Length; i++)
        {
            Renderer r = _bodyRenderers[i];
            if (r == null) continue;
            r.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorId, color);
            _propBlock.SetColor(EmissionColorId, color * 1.5f);
            r.SetPropertyBlock(_propBlock);
        }
    }

    private void ClearFlash()
    {
        _isFlashing = false;
        if (_bodyRenderers == null) return;
        for (int i = 0; i < _bodyRenderers.Length; i++)
        {
            if (_bodyRenderers[i] != null)
                _bodyRenderers[i].SetPropertyBlock(null);
        }
    }

    private void CreateGuardShieldVisual()
    {
        _guardShield = new GameObject("GuardShieldVisual");
        Transform parentAnchor = (_humanoidRig != null && _humanoidRig.ShieldAnchor != null)
            ? _humanoidRig.ShieldAnchor
            : transform;
        _guardShield.transform.SetParent(parentAnchor, false);
        if (_humanoidRig != null && _humanoidRig.ShieldAnchor != null)
        {
            _guardShield.transform.localPosition = new Vector3(0f, -0.10f, 0.14f);
            _guardShield.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
        }
        else
        {
            _guardShield.transform.localPosition = new Vector3(0f, 1.05f, 0.72f);
        }

        // Sleek translucent glowing hexagonal holographic barrier
        var mf = _guardShield.AddComponent<MeshFilter>();
        mf.sharedMesh = BuildHexShieldMesh(0.46f);

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        _guardShieldMat = new Material(shader);
        Color holoCol = new Color(guardColor.r, guardColor.g, guardColor.b, 0.48f);
        if (_guardShieldMat.HasProperty(BaseColorId)) _guardShieldMat.SetColor(BaseColorId, holoCol);
        if (_guardShieldMat.HasProperty("_Surface")) _guardShieldMat.SetFloat("_Surface", 1f);
        if (_guardShieldMat.HasProperty("_SrcBlend")) _guardShieldMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (_guardShieldMat.HasProperty("_DstBlend")) _guardShieldMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (_guardShieldMat.HasProperty("_Cull")) _guardShieldMat.SetFloat("_Cull", 0f);
        if (_guardShieldMat.HasProperty("_ZWrite")) _guardShieldMat.SetFloat("_ZWrite", 0f);
        _guardShieldMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        _guardShieldMat.SetOverrideTag("RenderType", "Transparent");
        _guardShieldMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        var rend = _guardShield.AddComponent<MeshRenderer>();
        rend.sharedMaterial = _guardShieldMat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        _guardShield.SetActive(false);
    }

    private static Mesh BuildHexShieldMesh(float radius)
    {
        var verts = new Vector3[7];
        var colors = new Color[7];
        var tris = new int[18];
        verts[0] = Vector3.zero;
        colors[0] = new Color(1f, 0.92f, 0.55f, 0.32f);
        for (int i = 0; i < 6; i++)
        {
            float a = (i * 60f + 30f) * Mathf.Deg2Rad;
            verts[i + 1] = new Vector3(Mathf.Cos(a) * radius * 0.85f, Mathf.Sin(a) * radius, 0f);
            colors[i + 1] = new Color(1f, 0.84f, 0.25f, 0.95f);
            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 1;
            tris[i * 3 + 2] = (i == 5) ? 1 : (i + 2);
        }
        var m = new Mesh { name = "HoloHexShield" };
        m.vertices = verts;
        m.colors = colors;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private void UpdateGuardShieldVisual()
    {
        if (_guardShield == null) return;
        bool shouldShow = _state == AIState.Guard;
        if (_guardShield.activeSelf != shouldShow)
            _guardShield.SetActive(shouldShow);
    }

    private void CreateWorldHealthBar()
    {
        var root = new GameObject("WorldHealthBar");
        root.transform.SetParent(transform, false);
        root.transform.localPosition = new Vector3(0f, 2.35f, 0f);
        _hpBarRoot = root.transform;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        _hpBgMat = new Material(shader);
        if (_hpBgMat.HasProperty(BaseColorId)) _hpBgMat.SetColor(BaseColorId, new Color(0.08f, 0.09f, 0.12f, 1f));

        _hpFillMat = new Material(shader);
        if (_hpFillMat.HasProperty(BaseColorId)) _hpFillMat.SetColor(BaseColorId, enemySlashColor);

        var bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bg.name = "HP_Bg";
        bg.transform.SetParent(_hpBarRoot, false);
        bg.transform.localScale = new Vector3(1.18f, 0.14f, 0.04f);
        if (bg.TryGetComponent<Collider>(out var bgCol)) Destroy(bgCol);
        var bgRend = bg.GetComponent<Renderer>();
        bgRend.sharedMaterial = _hpBgMat;
        bgRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fill.name = "HP_Fill";
        fill.transform.SetParent(_hpBarRoot, false);
        fill.transform.localPosition = new Vector3(0f, 0f, -0.025f);
        fill.transform.localScale = new Vector3(1.12f, 0.09f, 0.04f);
        if (fill.TryGetComponent<Collider>(out var fillCol)) Destroy(fillCol);
        var fillRend = fill.GetComponent<Renderer>();
        fillRend.sharedMaterial = _hpFillMat;
        fillRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _hpBarFill = fill.transform;
    }

    private void UpdateWorldHealthBar()
    {
        if (_hpBarRoot == null || _hpBarFill == null) return;

        Camera cam = Camera.main;
        if (cam != null)
            _hpBarRoot.rotation = Quaternion.LookRotation(_hpBarRoot.position - cam.transform.position);

        float ratio = HealthNormalized;
        const float maxWidth = 1.12f;
        float width = maxWidth * ratio;
        _hpBarFill.localScale = new Vector3(Mathf.Max(0.001f, width), 0.09f, 0.04f);
        _hpBarFill.localPosition = new Vector3(-(maxWidth - width) * 0.5f, 0f, -0.025f);

        if (_hpFillMat != null && _hpFillMat.HasProperty(BaseColorId))
        {
            Color barColor = _state == AIState.Guard
                ? guardColor
                : (_state == AIState.Windup ? telegraphColor : enemySlashColor);
            _hpFillMat.SetColor(BaseColorId, barColor);
        }
    }

    private void WrapBodyVisualsForAnimation()
    {
        var visualObj = new GameObject("VisualPivot");
        visualObj.transform.SetParent(transform, false);
        _visualRoot = visualObj.transform;

        // Reparent existing static visual children under VisualPivot so they tilt/bob cleanly
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child == _visualRoot) continue;
            child.SetParent(_visualRoot, true);
        }
    }

    private void UpdateEnemyProceduralAnimation()
    {
        if (_visualRoot == null) return;

        float dt = Time.deltaTime;
        _hitFlinch = Mathf.Max(0f, _hitFlinch - dt * 4.5f);

        float speedRatio = _agent != null ? Mathf.Clamp01(_agent.velocity.magnitude / Mathf.Max(0.1f, maxAdaptedSpeed)) : 0f;
        float bob = Mathf.Sin(Time.time * (speedRatio > 0.1f ? 9f : 2.6f)) * (speedRatio > 0.1f ? 0.06f : 0.03f);

        Vector3 targetPos = new Vector3(0f, bob, 0f);
        Vector3 targetEuler = new Vector3(speedRatio * 14f, 0f, 0f);

        if (_state == AIState.Windup)
        {
            // Dramatic coiled pullback telegraph
            targetPos = new Vector3(0f, -0.08f, -0.18f);
            targetEuler = new Vector3(-22f, -18f, 0f);
        }
        else if (Time.time < _strikeAnimEndTime)
        {
            // Explosive forward strike follow-through
            targetPos = new Vector3(0f, -0.04f, 0.28f);
            targetEuler = new Vector3(26f, 24f, 0f);
        }
        else if (_state == AIState.Guard)
        {
            // Braced defensive crouch
            targetPos = new Vector3(0f, -0.12f, -0.06f);
            targetEuler = new Vector3(-6f, 12f, 0f);
        }
        else if (_state == AIState.Flank || _state == AIState.Evade)
        {
            targetEuler = new Vector3(16f, 0f, _flankSign * -14f);
        }

        if (_hitFlinch > 0.01f)
        {
            targetEuler.x -= _hitFlinch * 24f;
            targetPos.z -= _hitFlinch * 0.16f;
        }

        _visualRoot.localPosition = Vector3.Lerp(_visualRoot.localPosition, targetPos, 14f * dt);
        _visualRoot.localRotation = Quaternion.Slerp(_visualRoot.localRotation, Quaternion.Euler(targetEuler), 14f * dt);
    }
}


