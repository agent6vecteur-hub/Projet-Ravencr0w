# Project Glitchborn — Context Memory

> **Last Updated:** 2026-12-05 | **Unity Version:** `6000.6.6f1` (URP `17.6.0`, StandaloneWindows64)

## 1. Project Overview
Action-RPG prototype featuring a 2-character switchable party, AI companion combat, habit-learning adaptive enemies, animated Mixamo Humanoid rigs with idle glitch VFX, and a minimalist BOTW-style Title Screen & Pause Menu.

### Playable Main Characters & Models
- **Raven** (Sword — Melee Striker, Female): `Player` in `SampleScene` / `Assets/Prefabs/PlayerPlaceholder.prefab` (`PlayerCombat`, `PartyManager` slot 0). Model: `Assets/Models/Placeholders/base_female_practice.fbx` (`base_female_practiceAvatar`, 1 SMR, scale `0.4708`, `M_Raven_Mixamo.mat`, `EnergyBlade` on `mixamorig:RightHand`). Idle Glitch HDR: **Pink / Purple** `(2.4, 0.35, 2.2)`.
- **Cami** (Pistol/Gun — Ranged Support, Male): `SupportAlly` in `SampleScene` / `Assets/Prefabs/SupportPlaceholder.prefab` (`SupportCombat`, `PartyManager` slot 1). Model: `Assets/Models/Placeholders/Untitled model.fbx` (`Untitled modelAvatar`, 15 SMRs, scale `0.2924`, `M_Cami_Mixamo.mat`, `PulseBlaster` + `MuzzlePoint` on `mixamorig:RightHand`). Idle Glitch HDR: **Light Blue / Cyan** `(0.25, 1.9, 2.6)`.
- **Adaptive Enemies** (`AdaptiveEnemy_Alpha`, `AdaptiveEnemy_Beta`, `AdaptiveEnemyPlaceholder.prefab`): Model: `Untitled model.fbx` (`Untitled modelAvatar`, scale `0.3073`, `EnemyArmorDark.mat`, `EnergyBlade` on `mixamorig:RightHand`, `LeftShieldBracer`/`ShieldAnchor` on `mixamorig:LeftForeArm`, `RightBladeGauntlet` on `mixamorig:RightForeArm`).

### Key Installed Packages (`Packages/manifest.json`)
- **Rendering & UI:** `com.unity.render-pipelines.universal` (17.6.0 — **URP**), `com.unity.ugui` (2.6.0), UI Toolkit (`UIDocument`)
- **Gameplay & AI:** `com.unity.inputsystem` (1.20.0), `com.unity.ai.navigation` (2.0.16), `com.unity.cinemachine` (6.6.0), `com.unity.probuilder` (6.1.4)
- **Utilities & Tooling:** `com.coplaydev.unity-mcp`, `com.cysharp.unitask`, `com.kyrylokuzyk.primetween` (**PrimeTween** — DOTween is not installed), `com.unity.nuget.newtonsoft-json` (3.2.2)
- **Unity AI (Inactive/Unlicensed):** `com.unity.ai.assistant` (2.22.0-pre.1), `com.unity.ai.inference` (2.6.1)

### Folder Structure (`Assets/`)
- `Scenes/` — Build Settings: `[0] MainMenu.unity` (BOTW Title Screen), `[1] SampleScene.unity` (combat arena with Raven, Cami, 2 AdaptiveEnemies, GameSystems, HUD/Inventory/PauseMenu)
- `Animations/` — `GlitchbornHumanoid.controller` + `Humanoid/` (12 Humanoid Muscle `.anim` clips: `Idle`, `Walk`, `Run`, `Jump`, `Dash`, `MeleeAttack1–3`, `RangedShot`, `Windup`, `Guard`, `Death`)
- `Models/Placeholders/` — `base_female_practice.fbx` & `Untitled model.fbx` (Humanoid rigs, cameras/lights disabled)
- `Scripts/` — 32 C# scripts (23 root incl. `SaveSystem.cs`, `IdleGlitchController.cs`, `HumanoidAnimatorBridge.cs`; 4 `UI/`; 3 `Inventory/`; 2 `Editor/GeminiAssetStudio/`)
- `Shaders/` — `CharacterGlitch.shader` (`Glitchborn/CharacterGlitch`, URP 17.6 Lit PBR + vertex slice & RGB split glitch)
- `Materials/`, `UI/`, `Prefabs/`, `Settings/` — Character/enemy/arena materials, BOTW Menus (`Menus/PauseMenu.prefab`), uGUI HUD (`GlitchbornHUD/`), UI Toolkit (`CombatHUD`, `InventoryUI`), prefabs, URP profiles (`Audio/` empty)

---

## 2. Current Status

### Working Systems
- **Mixamo Humanoid Rigs, Animations & Idle Glitch VFX:**
  - `GlitchbornHumanoid.controller` (`IsGrounded` default `true`) + 12 Humanoid Muscle clips (upright grounded `Idle`, 8-phase symmetrical `Walk`/`Run` gait centered around true vertical leg neutral `+0.285` with `+0.58` external arm twist, `Jump`, `Dash`, 3-hit Melee Combos, `RangedShot`, `Windup`, `Guard`, `Death`) — drop-in ready for external Mixamo `.fbx` clips.
  - `HumanoidAnimatorBridge` drives Animator parameters from `CharacterController`/`NavMeshAgent` (with `0.16s` airborne grace timer), `PlayerMovement`, `PlayerCombat`, `SupportCombat`, `PlayerHealth`, and `AdaptiveEnemyAI`.
  - `IdleGlitchController` drives `Glitchborn/CharacterGlitch` directly on Raven's & Cami's `SkinnedMeshRenderer`s via PrimeTween.
- **Title Screen, Save & Pause Menu (uGUI + TMP + PrimeTween):** `SaveSystem`, `TitleSlideshow`, `MainMenuManager` + `BotwMenuButton` (`MainMenu.unity`), `PauseMenuManager` (`PauseMenu.prefab` in `SampleScene`, unscaled-time tweens at `Time.timeScale == 0`).
- **Core Gameplay:** `PlayerMovement`, `ThirdPersonCamera`, `PartyManager` (`Q`/LB swap between Raven & Cami), `CompanionAI`, `PlayerCombat` (Raven), `SupportCombat` + `SupportProjectile` (Cami), `PlayerHealth`, `TargetLockOn` + `PlayerLockOn`, `CombatSlashVfx`, `PlayerHabitTracker` + `AdaptiveEnemyAI`, `InventoryUIController`, `GlitchbornHUD`, `CheckpointManager`, `GeminiAssetStudio`.

### In-Progress / Partial
- **Save Restoration in Gameplay:** `SaveSystem` saves position/HP on Pause -> Title/Quit, but `SampleScene` does not yet restore saved position/HP on load.
- **Dual HUD Overlap:** `GlitchbornHUDCanvas` (uGUI) is active in `SampleScene`, while `CombatHUD` (`CombatHUDController` UI Toolkit) is disabled.
- **Stealth, Inventory & Audio:** `CamiStealth` input/AI detection, `ItemData` assets/stat bonuses/pickups, and `Assets/Audio/` SFX clips are still pending.

---

## 3. Recent Changes
- **2026-12-05 (Model Swap & Biomechanical Animation Fix):** Swapped playable models so **Raven** (`Player`, sword) uses `base_female_practice.fbx` and **Cami** (`SupportAlly`, pistol) uses `Untitled model.fbx`. Fixed `IsGrounded` default (`true`) + `0.16s` airborne coyote timer in `HumanoidAnimatorBridge`, corrected Unity Humanoid muscle signs (`Front = -`, `Back = +`, `Arm Twist In-Out = +0.58`, vertical `Upper Leg Front-Back = +0.285`), and verified upright Idle & symmetrical Walk in Play Mode (0 errors, 0 warnings).
- **2026-12-05 (Mixamo Setup, Idle Glitch & BOTW Menus):** Imported Mixamo FBX rigs into `Assets/Models/Placeholders/`, built `GlitchbornHumanoid.controller` + 12 clips, `CharacterGlitch.shader`, `IdleGlitchController.cs`, `SaveSystem.cs`, `MainMenu.unity` (Build Index 0), and `PauseMenu.prefab` (in `SampleScene.unity`, Build Index 1).
- **2026-12-05 (Repo Setup):** Initialized `CONTEXT.md`, `.agent/rules/context-memory.md`, Unity 6 `.gitignore`, and pushed initial commit (`5a5e795`).

---

## 4. Active Tasks / Next Steps
1. **Optional Mixamo Clip Swaps:** Drop any custom Mixamo `.fbx` animation clips directly into `GlitchbornHumanoid.controller` states whenever desired (no code changes needed).
2. **Apply Loaded Save on Gameplay Start:** Restore Raven/Cami position & HP from `SaveSystem.TryLoad` when continuing into `SampleScene`.
3. **Unify HUD Architecture:** Reconcile uGUI `GlitchbornHUD` with UI Toolkit `CombatHUDController` (party switching, Raven/Cami names, AI telemetry, Game Over/Respawn).
4. **Wire Stealth & Inventory Gameplay:** Bind Input System control to `CamiStealth`, integrate detection in `AdaptiveEnemyAI`, create `ItemData` assets, and apply equipped stats.
5. **Audio:** Populate `Assets/Audio/` and wire SFX hooks on `BotwMenuButton` & `GlitchbornHUD`.

---

## 5. Known Issues / Constraints
- **Unity 6 (`6000.6.6f1`) API Rules:** Use Unity 6.6 APIs (`FindAnyObjectByType<T>()`, parameterless `FindObjectsByType<T>()`, `Rigidbody.linearVelocity`, Input System `1.20.0`, URP `17.6.0`). Never use `FindObjectOfType`, `FindObjectsSortMode`, or legacy `Input`.
- **Humanoid Muscle Conventions:** `Upper Leg Front-Back` (`-90°..+50°`) has true vertical at `+0.285`; `Arm Front-Back` & `Upper Leg Front-Back` use `-` = forward / `+` = back; `Arm Twist In-Out ≈ +0.58` keeps elbows hinging forward; keep `ModelVisual.localPosition == Vector3.zero` and `applyRootMotion = false`.
- **Tween Library:** Use **PrimeTween** (`using PrimeTween;`), call `Tween.StopAll(...)` before overlapping tweens and in `OnDestroy()`, and pass `useUnscaledTime: true` for Pause/UI tweens.
- **C# Script Naming & Dependencies:** Filename MUST match class name; never overwrite working scripts without checking scene/prefab dependencies.
- **Death / Party-Switch Edge Case:** `GlitchbornHUD.HandlePlayerDied()` pauses `Time.timeScale = 0` on single-character death, which can conflict with `PartyManager` auto-switching to a living ally.
- **Console Noise:** `com.unity.ai.assistant` logs `NoSubscription` errors on Editor startup (`generators.ai.unity.com`); project compilation & Play Mode are clean (0 errors, 0 warnings).
