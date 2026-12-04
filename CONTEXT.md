# Project Glitchborn — Context Memory

> **Last Updated:** 2026-12-05 | **Unity Version:** `6000.6.6f1` (URP `17.6.0`, StandaloneWindows64)

## 1. Project Overview
Action-RPG prototype featuring a 2-character switchable party (Melee Striker + Ranged Support), an AI companion system, and habit-learning adaptive enemies.

### Key Installed Packages (`Packages/manifest.json`)
- **Rendering & UI:** `com.unity.render-pipelines.universal` (17.6.0), `com.unity.ugui` (2.6.0), UI Toolkit (`UIDocument`)
- **Gameplay & AI:** `com.unity.inputsystem` (1.20.0), `com.unity.ai.navigation` (2.0.16), `com.unity.cinemachine` (6.6.0), `com.unity.probuilder` (6.1.4)
- **Utilities & Tooling:** `com.coplaydev.unity-mcp` (MCPForUnity), `com.cysharp.unitask`, `com.kyrylokuzyk.primetween` (local `.tgz`), `com.unity.nuget.newtonsoft-json` (3.2.2)
- **Unity AI (Inactive/Unlicensed):** `com.unity.ai.assistant` (2.22.0-pre.1), `com.unity.ai.inference` (2.6.1)

### Folder Structure (`Assets/`)
- `Scenes/` — `SampleScene.unity` (sole scene, Build Index `0`: combat test arena with NavMesh, Player, SupportAlly, 2 AdaptiveEnemies, GameSystems, UI)
- `Scripts/` — 25 C# scripts total:
  - Root (20): locomotion, combat, lock-on, camera, party/companion AI, adaptive enemy AI, stealth, checkpoints, procedural rigs, VFX, HUD
  - `Inventory/` (3): `ItemData.cs`, `PlayerInventory.cs`, `InventoryUIController.cs`
  - `Editor/GeminiAssetStudio/` (2 + `.uss`): `GeminiAssetStudioWindow.cs`, `GeminiApiClient.cs`
- `UI/` — UI Toolkit (`CombatHUD.uxml/uss`, `InventoryUI.uxml/uss`, theme/panel settings) & uGUI (`GlitchbornHUD/GlitchbornHUD.prefab` + sprites)
- `Prefabs/` — `PlayerPlaceholder.prefab`, `SupportPlaceholder.prefab`, `AdaptiveEnemyPlaceholder.prefab`
- `Materials/` — Arena, mannequin, player/support, and enemy URP materials
- `Settings/` — URP PC/Mobile renderers & Volume profiles
- `Audio/`, `Models/` — Currently empty (placeholder stage)

---

## 2. Current Status

### Working Systems
- **Movement & Camera:** `PlayerMovement` (walk/sprint/jump/dash with i-frames, lunge, knockback, dash afterimages) & `ThirdPersonCamera` (free orbit, wall collision, lock-on framing, shake).
- **2-Character Party & Companion AI:** `PartyManager` (`Q` / Gamepad LB swaps active control between `Player` Striker and `SupportAlly`; auto-swaps on death) & `CompanionAI` (NavMesh follow/warp, autonomous `MeleeStriker` / `RangedSupport` combat, periodic Nano-Heal pulse).
- **Combat & VFX:** `IDamageable`, `PlayerCombat` (3-hit Striker melee combo), `SupportCombat` + `SupportProjectile` (auto close-range 3-hit fists vs. mid/long-range Pulse Blaster with aim assist), `PlayerHealth` (HP, i-frames, hit/dodge flash, respawn), `TargetLockOn` (acquire/cycle targets + 3D reticle), `CombatSlashVfx` (procedural URP/Unlit slashes, hit bursts, shockwaves, dash rings/afterimages).
- **Adaptive Enemy AI:** `PlayerHabitTracker` (tracks `DashSpamScore`, `ComboSpamScore`, `GlobalIntelligence` during combat) + `AdaptiveEnemyAI` (Idle/Chase/Flank/Attack/Windup/Guard/Evade FSM, dynamic speed/cooldowns, anti-combo hex Guard shield, anti-dash Evade, world HP bar).
- **Procedural Rigs:** `PlayerPlaceholderRig` & `EnemyHumanoidRig` (19-joint procedural locomotion, attack poses, hit flinch, death collapse).
- **Inventory Framework & UI:** `ItemData` (`ScriptableObject`), `PlayerInventory` (4 Armor, 3 Weapon, 4 Capacity, 12 Backpack slots), `InventoryUIController` (UI Toolkit overlay on `I`, pauses controls & unlocks cursor, equip/unequip).
- **Active HUD & Checkpoints:** `GlitchbornHUD` (uGUI Canvas on `GlitchbornHUDCanvas`: HP bar + damage trail, stealth bar, lock-on reticle, Game Over + Respawn button), `PlayerLockOn` (adapter over `TargetLockOn`), `CheckpointManager` (checkpoint storage & respawn).
- **Editor Tooling:** `Tools/Glitchborn/Gemini Asset Studio` (`GeminiAssetStudioWindow` + `GeminiApiClient`) for generating textures/URP materials and enemy TTS voice lines.

### In-Progress / Partial
- **Dual HUD Overlap:** `GlitchbornHUDCanvas` (uGUI) is active in `SampleScene`, while `CombatHUD` (`CombatHUDController` UI Toolkit) is disabled. `PartyManager` updates `CombatHUDController` (ally HP, AI telemetry, combat toasts), whereas `GlitchbornHUD` only binds to a single character and lacks party-switch/AI telemetry updates.
- **Stealth System (`CamiStealth`):** Energy drain/regen and UI events are implemented, but no player input binding or enemy stealth-detection logic is wired yet.
- **Inventory Gameplay Integration:** No `ItemData` assets exist yet; equipped stats (`bonusDamage`, `bonusArmor`, `bonusMaxHealth`) are not yet applied to combat/health, and no world pickup system exists.
- **Art, Models & Audio:** `Assets/Models/` and `Assets/Audio/` are empty; characters/enemies use placeholder procedural rigs; `GlitchbornHUD` SFX `UnityEvent` hooks are unwired.
- **World / Levels:** Only `SampleScene.unity` test arena exists; no placed checkpoints or additional levels.

---

## 3. Recent Changes
- **2026-12-05:** Scanned project structure, scripts, `SampleScene`, and packages via Unity MCP; initialized `CONTEXT.md` and `.agent/rules/context-memory.md`; updated Unity 6 `.gitignore` (added `.idea/`, `.DS_Store`, `Thumbs.db` and verified heavy/IDE folders are ignored).
- **2026-11-29 (late):** Polished procedural rigs (`PlayerPlaceholderRig`, `EnemyHumanoidRig`), `AdaptiveEnemyAI`, `CombatSlashVfx`, `PlayerMovement`, `PlayerCombat`, `SupportCombat`, and `SampleScene.unity`.
- **2026-11-29 (mid):** Added uGUI `GlitchbornHUD`, `CamiStealth`, `PlayerLockOn` adapter, `CheckpointManager`, and `PlayerHealth` respawn hooks.
- **2026-11-29 (early):** Implemented `PartyManager`, `CompanionAI`, `SupportProjectile`, `TargetLockOn`, `ThirdPersonCamera`, UI Toolkit `CombatHUDController` & `InventoryUIController`, and `GeminiAssetStudio`.

---

## 4. Active Tasks / Next Steps
1. **Unify HUD Architecture:** Decide between uGUI `GlitchbornHUD` and UI Toolkit `CombatHUDController` (or bridge them) so party switching, ally HP, adaptive AI telemetry, stealth bar, and full-party Game Over/Respawn work seamlessly together.
2. **Wire Stealth Gameplay:** Bind an Input System action to `CamiStealth.SetStealthActive` and make `AdaptiveEnemyAI` respect stealth state in detection/disengage checks.
3. **Connect Inventory to Gameplay:** Create initial `ItemData` assets, apply equipped stat bonuses to `PlayerHealth`/`PlayerCombat`/`SupportCombat`, and add loot pickups.
4. **Audio & Visual Assets:** Populate `Assets/Audio/` (combat/HUD SFX, enemy taunts) and plan replacement of placeholder rigs when 3D models arrive.
5. **Level Expansion:** Add checkpoint triggers and build playable environment scenes beyond `SampleScene.unity`.

---

## 5. Known Issues / Constraints
- **Unity 6 (`6000.6.6f1`) API Rules:** Always use Unity 6 APIs (`FindAnyObjectByType`, `FindObjectsByType`, `Rigidbody.linearVelocity`, Input System `1.20.0`, URP `17.6.0` shaders/`_BaseColor`). Never use deprecated legacy APIs (`FindObjectOfType`, legacy `Input` class).
- **C# Script Naming:** Every `MonoBehaviour`/`ScriptableObject` file name MUST exactly match its class name.
- **Dependency Safety:** Never overwrite or remove working scripts without checking scene, prefab, and script dependencies first:
  - `PartyManager` -> `PlayerMovement`, `PlayerCombat`, `SupportCombat`, `CompanionAI`, `TargetLockOn`, `ThirdPersonCamera`, `InventoryUIController`, `CombatHUDController`, `AdaptiveEnemyAI`
  - `GlitchbornHUD` -> `PlayerHealth`, `CamiStealth`, `PlayerLockOn` (wraps `TargetLockOn`), `CheckpointManager`
- **Death / Party-Switch Edge Case:** `GlitchbornHUD.HandlePlayerDied()` pauses `Time.timeScale = 0` on single-character `OnPlayerDied`, which can conflict with `PartyManager.HandleAnyMemberDied()` auto-switching to a living ally.
- **Checkpoint Fallback Ambiguity:** `CheckpointManager` falls back to `FindAnyObjectByType<PlayerHealth>()` if unassigned; with 2 party members present, always keep explicit references serialized.
- **Console Noise:** `com.unity.ai.assistant` logs `NoSubscription` errors on startup (`generators.ai.unity.com`); C# compilation is clean (0 compile errors).
