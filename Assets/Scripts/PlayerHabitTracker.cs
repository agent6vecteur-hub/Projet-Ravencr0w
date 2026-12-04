using System.Collections.Generic;
using UnityEngine;

public class PlayerHabitTracker : MonoBehaviour
{
    public static PlayerHabitTracker Instance { get; private set; }

    [Header("Vitesse d'apprentissage")]
    [SerializeField] private float dashLearnAmount = 20f;
    [SerializeField] private float comboLearnAmount = 15f;
    [SerializeField] private float intelligenceGainPerAction = 0.03f;
    [SerializeField] private float habitDecayPerSecond = 2.5f;

    // Scores entre 0 et 100
    public float DashSpamScore { get; private set; }
    public float ComboSpamScore { get; private set; }

    // Niveau d'intelligence global (0 = débutant, 1 = mode tryhard)
    public float GlobalIntelligence { get; private set; }

    // L'IA n'apprend que lorsqu'au moins un ennemi est activement en combat
    private readonly HashSet<AdaptiveEnemyAI> _engagedEnemies = new HashSet<AdaptiveEnemyAI>();
    public bool IsInCombat
    {
        get
        {
            PruneDestroyedEnemies();
            return _engagedEnemies.Count > 0;
        }
    }
    public int EngagedEnemyCount
    {
        get
        {
            PruneDestroyedEnemies();
            return _engagedEnemies.Count;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Update()
    {
        // Les ennemis oublient très doucement si tu changes de style de jeu
        DashSpamScore = Mathf.Max(0f, DashSpamScore - habitDecayPerSecond * Time.deltaTime);
        ComboSpamScore = Mathf.Max(0f, ComboSpamScore - habitDecayPerSecond * Time.deltaTime);
    }

    public void SetEnemyEngaged(AdaptiveEnemyAI enemy, bool engaged)
    {
        if (enemy == null) return;

        if (engaged)
            _engagedEnemies.Add(enemy);
        else
            _engagedEnemies.Remove(enemy);
    }

    public void RegisterDash()
    {
        if (!IsInCombat) return;

        DashSpamScore = Mathf.Min(100f, DashSpamScore + dashLearnAmount);
        IncreaseIntelligence();
    }

    public void RegisterAttack(int comboIndex)
    {
        if (!IsInCombat) return;

        // Les coups de fin de combo font monter l'adaptation encore plus vite
        float bonus = comboIndex >= 2 ? 1.5f : 1f;
        ComboSpamScore = Mathf.Min(100f, ComboSpamScore + comboLearnAmount * bonus);
        IncreaseIntelligence();
    }

    private void IncreaseIntelligence()
    {
        GlobalIntelligence = Mathf.Clamp01(GlobalIntelligence + intelligenceGainPerAction);
    }

    private void PruneDestroyedEnemies()
    {
        _engagedEnemies.RemoveWhere(e => e == null || !e.gameObject.activeInHierarchy);
    }
}


