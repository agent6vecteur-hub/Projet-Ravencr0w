using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// Manages Project Glitchborn's "New Game" intro flow:
/// - Plays (or skips) the placeholder intro cutscene when StartNewGame() is called.
/// - Safely teleports Cami (the starting player) onto the high-altitude FallingSkyLid platform
///   by temporarily disabling any CharacterController before moving the transform.
/// - Triggers FallingSkyLid.StartFalling() so the damaged sky-box lid collapses inward into the map.
/// </summary>
[DefaultExecutionOrder(20)]
public class IntroSequenceManager : MonoBehaviour
{
    private static bool _pendingNewGameIntro;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        _pendingNewGameIntro = false;
    }

    /// <summary>
    /// Called by MainMenuManager when the player clicks "New Game" so the intro sequence
    /// launches automatically as soon as SampleScene finishes loading.
    /// </summary>
    public static void RequestNewGameOnSceneLoad()
    {
        _pendingNewGameIntro = true;
    }

    public static void ClearPendingNewGame()
    {
        _pendingNewGameIntro = false;
    }

    [Header("Intro Cutscene Flow")]
    [Tooltip("When true, skips the placeholder intro cutscene immediately and spawns Cami on the falling sky lid.")]
    [SerializeField] private bool skipIntroCutscene = true;
    [SerializeField] private bool autoStartOnSceneLoad = false;
    [SerializeField] private float placeholderCutsceneDuration = 4.0f;

    [Header("Sky-Box Lid Spawn References")]
    [SerializeField] private Transform skyLidSpawnPoint;
    [SerializeField] private FallingSkyLid fallingSkyLid;
    [SerializeField] private TutorialSequenceManager tutorialSequenceManager;
    [SerializeField] private GameObject playerObject;
    [SerializeField] private PartyManager partyManager;
    [Tooltip("PartyManager roster index for Cami (default 1 = SupportAlly). Set to -1 to skip party activation.")]
    [SerializeField] private int startingPartyIndex = 1;

    [Header("Events")]
    [SerializeField] private UnityEvent onIntroCutsceneStarted;
    [SerializeField] private UnityEvent onIntroCompletedAndSpawned;

    public bool IsRunningIntro => _isRunningIntro;

    private Coroutine _introRoutine;
    private bool _isRunningIntro;

    private void Start()
    {
        if (_pendingNewGameIntro || autoStartOnSceneLoad)
        {
            _pendingNewGameIntro = false;
            StartNewGame();
        }
    }

    private void OnDestroy()
    {
        if (_introRoutine != null)
        {
            StopCoroutine(_introRoutine);
            _introRoutine = null;
        }
    }

    /// <summary>
    /// Public entry point ready to be wired directly to a "New Game" UI Button.
    /// </summary>
    public void StartNewGame()
    {
        if (_introRoutine != null)
            StopCoroutine(_introRoutine);

        if (tutorialSequenceManager == null)
            tutorialSequenceManager = FindAnyObjectByType<TutorialSequenceManager>();

        // Hide Raven and hold Phase 1 enemies before the sky lid starts descending
        if (tutorialSequenceManager != null)
            tutorialSequenceManager.PrepareForIntro();

        _introRoutine = StartCoroutine(PlayIntroCutscene());
    }

    /// <summary>
    /// Placeholder intro cutscene coroutine. Immediately proceeds to spawning Cami when
    /// skipIntroCutscene is true, or waits until the placeholder finishes / the player presses Space or Escape.
    /// </summary>
    public IEnumerator PlayIntroCutscene()
    {
        _isRunningIntro = true;
        onIntroCutsceneStarted?.Invoke();

        if (!skipIntroCutscene && placeholderCutsceneDuration > 0f)
        {
            Debug.Log("[IntroSequenceManager] Playing placeholder intro cutscene (Press Space or Escape to skip)...");
            float elapsed = 0f;
            while (elapsed < placeholderCutsceneDuration)
            {
                if (WasSkipPressedThisFrame())
                {
                    Debug.Log("[IntroSequenceManager] Intro cutscene skipped by player.");
                    break;
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        ExecuteSkyLidSpawnAndCollapse();
        _isRunningIntro = false;
        _introRoutine = null;
    }

    private void ExecuteSkyLidSpawnAndCollapse()
    {
        // Reset the lid to its starting high-altitude position if it was previously triggered
        if (fallingSkyLid != null)
            fallingSkyLid.ResetLid();

        // Ensure Cami is the active controlled party member if PartyManager is present
        if (partyManager == null)
            partyManager = FindAnyObjectByType<PartyManager>();

        if (partyManager != null && startingPartyIndex >= 0 && partyManager.Members != null && startingPartyIndex < partyManager.Members.Length)
        {
            partyManager.ActivateMember(startingPartyIndex, force: true);
            if (playerObject == null)
                playerObject = partyManager.Members[startingPartyIndex]?.characterObject;
        }

        if (playerObject == null)
            playerObject = GameObject.Find("SupportAlly") ?? GameObject.Find("Player");

        TeleportPlayerToSkyLid(playerObject, skyLidSpawnPoint);

        if (fallingSkyLid != null)
        {
            if (playerObject != null)
                fallingSkyLid.SetRider(playerObject.transform);
            fallingSkyLid.StartFalling();
        }
        else
        {
            Debug.LogWarning("[IntroSequenceManager] FallingSkyLid reference is not assigned; skipping lid descent.");
            if (tutorialSequenceManager != null)
                tutorialSequenceManager.StartTutorial();
        }

        onIntroCompletedAndSpawned?.Invoke();
    }

    private static void TeleportPlayerToSkyLid(GameObject targetPlayer, Transform spawnPoint)
    {
        if (targetPlayer == null || spawnPoint == null)
        {
            Debug.LogWarning("[IntroSequenceManager] Missing playerObject or skyLidSpawnPoint; skipping teleport.");
            return;
        }

        CharacterController cc = targetPlayer.GetComponent<CharacterController>();
        bool hadCcEnabled = cc != null && cc.enabled;
        if (hadCcEnabled)
            cc.enabled = false;

        NavMeshAgent nav = targetPlayer.GetComponent<NavMeshAgent>();
        bool hadNavEnabled = nav != null && nav.enabled;
        if (hadNavEnabled)
            nav.enabled = false;

        targetPlayer.transform.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);
        Physics.SyncTransforms();

        if (hadCcEnabled)
            cc.enabled = true;
    }

    private static bool WasSkipPressedThisFrame()
    {
        if (Keyboard.current != null &&
            (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame))
            return true;

        if (Gamepad.current != null &&
            (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame))
            return true;

        return false;
    }
}
