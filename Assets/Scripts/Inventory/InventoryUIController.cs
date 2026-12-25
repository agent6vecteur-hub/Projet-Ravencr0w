using System;
using System.Collections.Generic;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Modern Translucent Frosted-Glass Inventory UI for Glitchborn.
/// Matches the cyber-tactical Pause Menu aesthetic:
/// - Real-time blurred 3D world backdrop (URP Gaussian DepthOfField Volume) + translucent obsidian glass cards.
/// - Center live 3D character showcase (Raven or Cami) with transparent backdrop, neon holo-stage ring, and 360-degree drag orbit.
/// - Header Raven / Cami switcher tabs allowing the player to inspect and modify either character's equipment & backpack at any time.
/// - Press I (or Gamepad Select) to toggle; press Q / Tab to switch between Raven & Cami while open; Escape to close.
/// </summary>
public class InventoryUIController : MonoBehaviour
{
    private static readonly Color RavenAccentColor = new Color(0.910f, 0.271f, 0.784f, 1f); // #E845C8
    private static readonly Color CamiAccentColor = new Color(0.133f, 0.827f, 0.933f, 1f);  // #22D3EE

    private static readonly Color SlotEmptyBg = new Color(0.055f, 0.082f, 0.145f, 0.56f);
    private static readonly Color SlotFilledBg = new Color(0.085f, 0.125f, 0.215f, 0.74f);
    private static readonly Color SlotSelectedBg = new Color(0.140f, 0.185f, 0.300f, 0.86f);
    private static readonly Color SlotIdleBorder = new Color(0.45f, 0.56f, 0.72f, 0.26f);

    private static readonly Color TabInactiveBg = new Color(0.065f, 0.095f, 0.165f, 0.58f);
    private static readonly Color TabInactiveBorder = new Color(0.45f, 0.56f, 0.72f, 0.28f);
    private static readonly Color TabInactiveText = new Color(0.68f, 0.75f, 0.85f, 0.90f);

    [Serializable]
    public class SlotViewRefs
    {
        public InventorySlotGroup group;
        public int index;
        public UnityEngine.UI.Button button;
        public UnityEngine.UI.Image background;
        public UnityEngine.UI.Image border;
        public UnityEngine.UI.Image iconImage;
        public TMP_Text slotLabelText;
        public TMP_Text itemNameText;
    }

    [Header("Input")]
    [SerializeField] private bool allowKeyboardToggle = true;

    [Header("Root & Frosted Blur")]
    [SerializeField] private GameObject inventoryRoot;
    [SerializeField] private CanvasGroup backdropCanvasGroup;
    [SerializeField] private CanvasGroup mainPanelCanvasGroup;
    [SerializeField] private RectTransform mainPanelRect;
    [SerializeField] private Volume blurVolume;

    [Header("Character Switcher Tabs")]
    [SerializeField] private UnityEngine.UI.Button ravenTabButton;
    [SerializeField] private UnityEngine.UI.Image ravenTabBg;
    [SerializeField] private UnityEngine.UI.Image ravenTabBorder;
    [SerializeField] private TMP_Text ravenTabTitleText;
    [SerializeField] private TMP_Text ravenTabSubText;

    [SerializeField] private UnityEngine.UI.Button camiTabButton;
    [SerializeField] private UnityEngine.UI.Image camiTabBg;
    [SerializeField] private UnityEngine.UI.Image camiTabBorder;
    [SerializeField] private TMP_Text camiTabTitleText;
    [SerializeField] private TMP_Text camiTabSubText;

    [SerializeField] private UnityEngine.UI.Button closeButton;

    [Header("Center Live 3D Showcase")]
    [SerializeField] private PauseActionShowcaseCamera showcaseCamera;
    [SerializeField] private UnityEngine.UI.RawImage showcaseRawImage;
    [SerializeField] private TMP_Text showcaseCharacterNameText;
    [SerializeField] private TMP_Text showcaseRoleText;
    [SerializeField] private TMP_Text showcaseActiveTagText;
    [SerializeField] private UnityEngine.UI.Image showcaseActiveTagBg;
    [SerializeField] private TMP_Text statHpValueText;
    [SerializeField] private TMP_Text statSyncValueText;
    [SerializeField] private TMP_Text statDmgValueText;
    [SerializeField] private TMP_Text statArmorValueText;

    [Header("Inventory Slots & Inspector")]
    [SerializeField] private SlotViewRefs[] slotViews;
    [SerializeField] private TMP_Text backpackCountText;
    [SerializeField] private TMP_Text inspectorSlotLabelText;
    [SerializeField] private TMP_Text inspectorItemTitleText;
    [SerializeField] private TMP_Text inspectorCategoryText;
    [SerializeField] private TMP_Text inspectorDescriptionText;
    [SerializeField] private TMP_Text inspectorStatsText;
    [SerializeField] private UnityEngine.UI.Button inspectorActionButton;
    [SerializeField] private TMP_Text inspectorActionButtonText;

    [Header("Dynamic Theme Accent Graphics")]
    [SerializeField] private UnityEngine.UI.Image[] themeAccentImages;
    [SerializeField] private TMP_Text[] themeAccentTexts;

    [Header("Animation Timings (Unscaled Time)")]
    [SerializeField] private float openFadeDuration = 0.22f;
    [SerializeField] private float closeFadeDuration = 0.16f;
    [SerializeField] private float panelScaleStart = 0.965f;

    public bool IsOpen { get; private set; }
    public int SelectedCharacterIndex => _selectedCharacterIndex;

    private readonly GameObject[] _partyCharacters = new GameObject[2];
    private readonly PlayerInventory[] _partyInventories = new PlayerInventory[2];
    private GameObject _activePartyCharacter;
    private int _selectedCharacterIndex;

    private bool _hasSelection;
    private InventorySlotGroup _selectedGroup;
    private int _selectedSlotIndex;
    private float _lastSlotClickTime = -10f;
    private InventorySlotGroup _lastClickedGroup;
    private int _lastClickedIndex = -1;

    private PauseMenuManager _pauseMenu;
    private GlitchbornHUD _gameplayHud;
    private bool _hidGameplayHud;
    private readonly List<Behaviour> _suspendedGameplayBehaviours = new List<Behaviour>(16);
    private VolumeProfile _runtimeBlurProfile;
    private Tween _blurTween;

    private void Awake()
    {
        if (showcaseCamera != null && showcaseRawImage != null)
        {
            showcaseCamera.SetTransparentBackdrop(true);
            showcaseCamera.BindRawImage(showcaseRawImage);
        }

        EnsureBlurVolumeReady();
        HideImmediate();
    }

    private void OnEnable()
    {
        if (ravenTabButton != null) ravenTabButton.onClick.AddListener(HandleSelectRaven);
        if (camiTabButton != null) camiTabButton.onClick.AddListener(HandleSelectCami);
        if (closeButton != null) closeButton.onClick.AddListener(HandleCloseClicked);
        if (inspectorActionButton != null) inspectorActionButton.onClick.AddListener(HandleInspectorActionClicked);

        if (slotViews != null)
        {
            for (int i = 0; i < slotViews.Length; i++)
            {
                SlotViewRefs slot = slotViews[i];
                if (slot == null || slot.button == null) continue;
                InventorySlotGroup capturedGroup = slot.group;
                int capturedIndex = slot.index;
                slot.button.onClick.AddListener(() => HandleSlotClicked(capturedGroup, capturedIndex));
            }
        }
    }

    private void OnDisable()
    {
        if (ravenTabButton != null) ravenTabButton.onClick.RemoveListener(HandleSelectRaven);
        if (camiTabButton != null) camiTabButton.onClick.RemoveListener(HandleSelectCami);
        if (closeButton != null) closeButton.onClick.RemoveListener(HandleCloseClicked);
        if (inspectorActionButton != null) inspectorActionButton.onClick.RemoveListener(HandleInspectorActionClicked);

        if (slotViews != null)
        {
            for (int i = 0; i < slotViews.Length; i++)
            {
                if (slotViews[i]?.button != null)
                    slotViews[i].button.onClick.RemoveAllListeners();
            }
        }

        UnsubscribeAllInventories();
    }

    private void Start()
    {
        _pauseMenu = FindAnyObjectByType<PauseMenuManager>();
        _gameplayHud = FindAnyObjectByType<GlitchbornHUD>();
        RefreshPartyRoster();
    }

    private void OnDestroy()
    {
        StopAllManagedTweens();
        UnsubscribeAllInventories();

        if (showcaseCamera != null)
            showcaseCamera.EndShowcase();

        if (blurVolume != null)
            blurVolume.weight = 0f;

        if (_runtimeBlurProfile != null)
        {
            Destroy(_runtimeBlurProfile);
            _runtimeBlurProfile = null;
        }

        RestoreGameplayHudVisibility();

        if (IsOpen)
            Time.timeScale = 1f;
    }

    private void Update()
    {
        if (!allowKeyboardToggle) return;
        if (_pauseMenu != null && _pauseMenu.IsPaused) return;

        bool togglePressed = Keyboard.current != null && Keyboard.current.iKey.wasPressedThisFrame;
        if (!togglePressed && Gamepad.current != null && Gamepad.current.selectButton.wasPressedThisFrame)
            togglePressed = true;

        bool escapePressed = IsOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        if (!escapePressed && IsOpen && Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame)
            escapePressed = true;

        if (togglePressed)
        {
            SetOpen(!IsOpen);
            return;
        }

        if (escapePressed)
        {
            SetOpen(false);
            return;
        }

        if (IsOpen)
        {
            bool switchChar = Keyboard.current != null &&
                (Keyboard.current.qKey.wasPressedThisFrame || Keyboard.current.tabKey.wasPressedThisFrame);
            if (!switchChar && Gamepad.current != null &&
                (Gamepad.current.leftShoulder.wasPressedThisFrame || Gamepad.current.rightShoulder.wasPressedThisFrame))
                switchChar = true;

            if (switchChar)
                SelectCharacter(_selectedCharacterIndex == 0 ? 1 : 0);
        }
    }

    public void SetActiveCharacter(GameObject activeGo)
    {
        _activePartyCharacter = activeGo;
        RefreshPartyRoster();

        if (activeGo != null)
        {
            for (int i = 0; i < _partyCharacters.Length; i++)
            {
                if (_partyCharacters[i] == activeGo)
                {
                    if (!IsOpen)
                        _selectedCharacterIndex = i;
                    break;
                }
            }
        }

        if (IsOpen)
            RefreshAllUI();
    }

    public void SelectCharacter(int index)
    {
        RefreshPartyRoster();
        int clamped = Mathf.Clamp(index, 0, _partyCharacters.Length - 1);
        if (_partyCharacters[clamped] == null)
            return;

        _selectedCharacterIndex = clamped;
        _hasSelection = false;

        if (IsOpen)
        {
            BindShowcaseToSelectedCharacter();
            RefreshAllUI();
        }
    }

    public void SetOpen(bool open)
    {
        if (IsOpen == open) return;
        if (open && _pauseMenu != null && _pauseMenu.IsPaused) return;

        IsOpen = open;

        if (IsOpen)
        {
            RefreshPartyRoster();

            // Default to whichever character the player is currently controlling
            if (_activePartyCharacter != null)
            {
                for (int i = 0; i < _partyCharacters.Length; i++)
                {
                    if (_partyCharacters[i] == _activePartyCharacter)
                    {
                        _selectedCharacterIndex = i;
                        break;
                    }
                }
            }

            _hasSelection = false;
            Time.timeScale = 0f;
            SuspendGameplayControls();
            SetGameplayHudVisible(false);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (inventoryRoot != null)
                inventoryRoot.SetActive(true);

            BindShowcaseToSelectedCharacter();
            RefreshAllUI();

            StopAllManagedTweens();

            if (blurVolume != null)
            {
                blurVolume.gameObject.SetActive(true);
                blurVolume.enabled = true;
                _blurTween = Tween.Custom(blurVolume.weight, 1f, openFadeDuration, onValueChange: v =>
                {
                    if (blurVolume != null) blurVolume.weight = v;
                }, Ease.OutQuad, useUnscaledTime: true);
            }

            if (backdropCanvasGroup != null)
            {
                backdropCanvasGroup.alpha = 0f;
                backdropCanvasGroup.interactable = true;
                backdropCanvasGroup.blocksRaycasts = true;
                Tween.Alpha(backdropCanvasGroup, 1f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);
            }

            if (mainPanelCanvasGroup != null)
            {
                mainPanelCanvasGroup.alpha = 0f;
                mainPanelCanvasGroup.interactable = true;
                mainPanelCanvasGroup.blocksRaycasts = true;
                Tween.Alpha(mainPanelCanvasGroup, 1f, openFadeDuration, Ease.OutQuad, useUnscaledTime: true);
            }

            if (mainPanelRect != null)
            {
                mainPanelRect.localScale = Vector3.one * panelScaleStart;
                Tween.Scale(mainPanelRect, Vector3.one, openFadeDuration, Ease.OutCubic, useUnscaledTime: true);
            }

            Canvas.ForceUpdateCanvases();
        }
        else
        {
            Time.timeScale = 1f;

            if (showcaseCamera != null)
                showcaseCamera.EndShowcase();

            RestoreGameplayControls();
            RestoreGameplayHudVisibility();

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);

            StopAllManagedTweens();

            if (blurVolume != null)
            {
                _blurTween = Tween.Custom(blurVolume.weight, 0f, closeFadeDuration, onValueChange: v =>
                {
                    if (blurVolume != null) blurVolume.weight = v;
                }, Ease.OutQuad, useUnscaledTime: true);
            }

            if (mainPanelCanvasGroup != null)
            {
                mainPanelCanvasGroup.interactable = false;
                mainPanelCanvasGroup.blocksRaycasts = false;
                Tween.Alpha(mainPanelCanvasGroup, 0f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true);
            }

            if (backdropCanvasGroup != null)
            {
                backdropCanvasGroup.interactable = false;
                backdropCanvasGroup.blocksRaycasts = false;
                Tween.Alpha(backdropCanvasGroup, 0f, closeFadeDuration, Ease.OutQuad, useUnscaledTime: true)
                    .OnComplete(this, static ctrl =>
                    {
                        if (ctrl != null && !ctrl.IsOpen)
                            ctrl.HideImmediate();
                    });
            }
            else
            {
                HideImmediate();
            }
        }
    }

    public void SelectSlot(InventorySlotGroup group, int index)
    {
        _hasSelection = true;
        _selectedGroup = group;
        _selectedSlotIndex = index;
        RefreshSlotsAndInspector();
    }

    private void HandleSelectRaven() => SelectCharacter(0);
    private void HandleSelectCami() => SelectCharacter(1);
    private void HandleCloseClicked() => SetOpen(false);

    private void HandleSlotClicked(InventorySlotGroup group, int index)
    {
        float now = Time.unscaledTime;
        bool isDoubleClick = _hasSelection && _lastClickedGroup == group && _lastClickedIndex == index && (now - _lastSlotClickTime) < 0.35f;
        _lastSlotClickTime = now;
        _lastClickedGroup = group;
        _lastClickedIndex = index;

        _hasSelection = true;
        _selectedGroup = group;
        _selectedSlotIndex = index;

        if (isDoubleClick)
            PerformPrimaryActionOnSelectedSlot();
        else
            RefreshSlotsAndInspector();
    }

    private void HandleInspectorActionClicked()
    {
        PerformPrimaryActionOnSelectedSlot();
    }

    private void PerformPrimaryActionOnSelectedSlot()
    {
        if (!_hasSelection) return;
        PlayerInventory inv = GetSelectedInventory();
        if (inv == null) return;

        ItemData item = inv.GetSlot(_selectedGroup, _selectedSlotIndex);
        if (item == null) return;

        if (_selectedGroup == InventorySlotGroup.Backpack)
        {
            if (inv.TryAutoEquipFromBackpack(_selectedSlotIndex))
                _hasSelection = false;
        }
        else
        {
            if (inv.TryUnequipToBackpack(_selectedGroup, _selectedSlotIndex))
                _hasSelection = false;
        }

        RefreshAllUI();
    }

    private void RefreshPartyRoster()
    {
        UnsubscribeAllInventories();

        PartyManager party = FindAnyObjectByType<PartyManager>();
        if (party != null && party.Members != null)
        {
            for (int i = 0; i < Mathf.Min(2, party.Members.Length); i++)
            {
                GameObject go = party.Members[i]?.characterObject;
                _partyCharacters[i] = go;
                _partyInventories[i] = go != null ? go.GetComponent<PlayerInventory>() : null;
            }

            if (_activePartyCharacter == null && party.ActiveMember != null)
                _activePartyCharacter = party.ActiveMember.characterObject;
        }

        if (_partyCharacters[0] == null)
        {
            GameObject raven = GameObject.Find("Player");
            if (raven != null)
            {
                _partyCharacters[0] = raven;
                _partyInventories[0] = raven.GetComponent<PlayerInventory>();
            }
        }

        if (_partyCharacters[1] == null)
        {
            GameObject cami = GameObject.Find("SupportAlly");
            if (cami != null)
            {
                _partyCharacters[1] = cami;
                _partyInventories[1] = cami.GetComponent<PlayerInventory>();
            }
        }

        for (int i = 0; i < _partyInventories.Length; i++)
        {
            if (_partyInventories[i] != null)
                _partyInventories[i].OnInventoryChanged += HandleSelectedInventoryChanged;
        }
    }

    private void UnsubscribeAllInventories()
    {
        for (int i = 0; i < _partyInventories.Length; i++)
        {
            if (_partyInventories[i] != null)
                _partyInventories[i].OnInventoryChanged -= HandleSelectedInventoryChanged;
        }
    }

    private void HandleSelectedInventoryChanged()
    {
        if (IsOpen)
            RefreshAllUI();
    }

    private GameObject GetSelectedCharacter()
    {
        if (_selectedCharacterIndex >= 0 && _selectedCharacterIndex < _partyCharacters.Length)
            return _partyCharacters[_selectedCharacterIndex];
        return null;
    }

    private PlayerInventory GetSelectedInventory()
    {
        if (_selectedCharacterIndex >= 0 && _selectedCharacterIndex < _partyInventories.Length)
            return _partyInventories[_selectedCharacterIndex];
        return null;
    }

    private bool IsCamiSelected()
    {
        GameObject selected = GetSelectedCharacter();
        if (selected != null)
            return selected.GetComponent<SupportCombat>() != null || selected.name.Contains("Support");
        return _selectedCharacterIndex == 1;
    }

    private Color GetCurrentAccentColor() => IsCamiSelected() ? CamiAccentColor : RavenAccentColor;

    private void BindShowcaseToSelectedCharacter()
    {
        if (showcaseCamera == null)
            showcaseCamera = FindAnyObjectByType<PauseActionShowcaseCamera>();

        GameObject selected = GetSelectedCharacter();
        Color accent = GetCurrentAccentColor();

        if (showcaseCamera != null)
        {
            showcaseCamera.SetTransparentBackdrop(true);
            if (showcaseRawImage != null)
                showcaseCamera.BindRawImage(showcaseRawImage);
            showcaseCamera.BeginShowcase(selected, accent, out _);
        }
    }

    private void RefreshAllUI()
    {
        bool isCami = IsCamiSelected();
        Color accent = GetCurrentAccentColor();
        GameObject selectedChar = GetSelectedCharacter();

        // Update theme accents
        if (themeAccentImages != null)
        {
            for (int i = 0; i < themeAccentImages.Length; i++)
            {
                if (themeAccentImages[i] == null) continue;
                float preservedAlpha = themeAccentImages[i].color.a;
                Color c = accent;
                c.a = preservedAlpha > 0.01f ? preservedAlpha : 0.85f;
                themeAccentImages[i].color = c;
            }
        }

        if (themeAccentTexts != null)
        {
            for (int i = 0; i < themeAccentTexts.Length; i++)
            {
                if (themeAccentTexts[i] != null)
                    themeAccentTexts[i].color = accent;
            }
        }

        BotwMenuButton[] menuBtns = inventoryRoot != null
            ? inventoryRoot.GetComponentsInChildren<BotwMenuButton>(true)
            : GetComponentsInChildren<BotwMenuButton>(true);
        for (int i = 0; i < menuBtns.Length; i++)
        {
            if (menuBtns[i] != null)
                menuBtns[i].SetAccentTheme(accent);
        }

        // Update Raven / Cami Switcher Tabs
        UpdateCharacterTabVisuals(
            ravenTabBg, ravenTabBorder, ravenTabTitleText, ravenTabSubText,
            isSelected: !isCami,
            tabAccent: RavenAccentColor,
            isControlling: _activePartyCharacter != null && _activePartyCharacter == _partyCharacters[0],
            roleLabel: "MELEE STRIKER");

        UpdateCharacterTabVisuals(
            camiTabBg, camiTabBorder, camiTabTitleText, camiTabSubText,
            isSelected: isCami,
            tabAccent: CamiAccentColor,
            isControlling: _activePartyCharacter != null && _activePartyCharacter == _partyCharacters[1],
            roleLabel: "RANGED SUPPORT");

        // Update Center Showcase Header & Telemetry
        if (showcaseCharacterNameText != null)
            showcaseCharacterNameText.text = isCami ? "CAMI" : "RAVEN";

        if (showcaseRoleText != null)
            showcaseRoleText.text = isCami
                ? "RANGED SUPPORT  •  PULSE BLASTER"
                : "MELEE STRIKER  •  ENERGY BLADE";

        bool isActiveInParty = selectedChar != null && selectedChar == _activePartyCharacter;
        if (showcaseActiveTagText != null)
        {
            showcaseActiveTagText.text = isActiveInParty ? "ACTIVE LEAD" : "STANDBY ALLY";
            showcaseActiveTagText.color = accent;
        }
        if (showcaseActiveTagBg != null)
        {
            Color pillBg = accent;
            pillBg.a = 0.16f;
            showcaseActiveTagBg.color = pillBg;
        }

        RefreshCharacterStats(selectedChar, GetSelectedInventory());
        RefreshSlotsAndInspector();
    }

    private static void UpdateCharacterTabVisuals(
        UnityEngine.UI.Image bg,
        UnityEngine.UI.Image border,
        TMP_Text titleText,
        TMP_Text subText,
        bool isSelected,
        Color tabAccent,
        bool isControlling,
        string roleLabel)
    {
        if (bg != null)
        {
            if (isSelected)
            {
                Color activeBg = Color.Lerp(new Color(0.08f, 0.11f, 0.19f, 0.88f), tabAccent, 0.24f);
                activeBg.a = 0.86f;
                bg.color = activeBg;
            }
            else
            {
                bg.color = TabInactiveBg;
            }
        }

        if (border != null)
        {
            Color b = isSelected ? tabAccent : TabInactiveBorder;
            b.a = isSelected ? 0.92f : 0.28f;
            border.color = b;
        }

        if (titleText != null)
            titleText.color = isSelected ? Color.white : TabInactiveText;

        if (subText != null)
        {
            subText.text = isControlling ? $"{roleLabel}  •  ACTIVE" : roleLabel;
            subText.color = isSelected ? tabAccent : new Color(0.55f, 0.63f, 0.75f, 0.85f);
        }
    }

    private void RefreshCharacterStats(GameObject character, PlayerInventory inv)
    {
        float curHp = 100f;
        float maxHp = 100f;
        if (character != null && character.TryGetComponent<PlayerHealth>(out var hp))
        {
            curHp = hp.CurrentHealth;
            maxHp = hp.MaxHealth;
        }

        float syncRatio = 1f;
        if (character != null && character.TryGetComponent<CamiStealth>(out var stealth))
            syncRatio = stealth.EnergyNormalized;

        float bonusDmg = 0f;
        float bonusArmor = 0f;
        float bonusHp = 0f;

        if (inv != null)
        {
            AccumulateGroupStats(inv, InventorySlotGroup.Armor, ref bonusDmg, ref bonusArmor, ref bonusHp);
            AccumulateGroupStats(inv, InventorySlotGroup.Weapon, ref bonusDmg, ref bonusArmor, ref bonusHp);
            AccumulateGroupStats(inv, InventorySlotGroup.Capacity, ref bonusDmg, ref bonusArmor, ref bonusHp);
        }

        if (statHpValueText != null)
            statHpValueText.text = bonusHp > 0f
                ? $"{Mathf.CeilToInt(curHp)}/{Mathf.CeilToInt(maxHp + bonusHp)}"
                : $"{Mathf.CeilToInt(curHp)}/{Mathf.CeilToInt(maxHp)}";

        if (statSyncValueText != null)
            statSyncValueText.text = $"{Mathf.RoundToInt(syncRatio * 100f)}%";

        if (statDmgValueText != null)
            statDmgValueText.text = bonusDmg > 0f ? $"+{bonusDmg:0}" : "+0";

        if (statArmorValueText != null)
            statArmorValueText.text = bonusArmor > 0f ? $"+{bonusArmor:0}" : "+0";
    }

    private static void AccumulateGroupStats(
        PlayerInventory inv,
        InventorySlotGroup group,
        ref float dmg,
        ref float armor,
        ref float hp)
    {
        int count = inv.GetSlotCount(group);
        for (int i = 0; i < count; i++)
        {
            ItemData item = inv.GetSlot(group, i);
            if (item == null) continue;
            dmg += item.bonusDamage;
            armor += item.bonusArmor;
            hp += item.bonusMaxHealth;
        }
    }

    private void RefreshSlotsAndInspector()
    {
        PlayerInventory inv = GetSelectedInventory();
        Color accent = GetCurrentAccentColor();

        int backpackUsed = 0;

        if (slotViews != null)
        {
            for (int i = 0; i < slotViews.Length; i++)
            {
                SlotViewRefs view = slotViews[i];
                if (view == null) continue;

                ItemData item = inv != null ? inv.GetSlot(view.group, view.index) : null;
                if (view.group == InventorySlotGroup.Backpack && item != null)
                    backpackUsed++;

                bool isSelected = _hasSelection && _selectedGroup == view.group && _selectedSlotIndex == view.index;

                if (view.slotLabelText != null)
                {
                    view.slotLabelText.text = PlayerInventory.GetSlotLabel(view.group, view.index);
                    view.slotLabelText.color = isSelected
                        ? accent
                        : new Color(0.60f, 0.70f, 0.84f, 0.88f);
                }

                if (view.itemNameText != null)
                {
                    if (item != null)
                    {
                        view.itemNameText.text = string.IsNullOrWhiteSpace(item.displayName) ? item.name : item.displayName;
                        view.itemNameText.color = Color.white;
                    }
                    else
                    {
                        view.itemNameText.text = "EMPTY";
                        view.itemNameText.color = new Color(0.50f, 0.58f, 0.70f, 0.62f);
                    }
                }

                if (view.iconImage != null)
                {
                    if (item != null && item.icon != null)
                    {
                        view.iconImage.enabled = true;
                        view.iconImage.sprite = item.icon;
                        view.iconImage.color = Color.white;
                    }
                    else
                    {
                        view.iconImage.enabled = false;
                        view.iconImage.sprite = null;
                    }
                }

                if (view.background != null)
                {
                    if (isSelected)
                        view.background.color = Color.Lerp(SlotSelectedBg, accent, 0.16f);
                    else
                        view.background.color = item != null ? SlotFilledBg : SlotEmptyBg;
                }

                if (view.border != null)
                {
                    if (isSelected)
                    {
                        Color b = accent;
                        b.a = 0.95f;
                        view.border.color = b;
                    }
                    else if (item != null)
                    {
                        Color b = accent;
                        b.a = 0.45f;
                        view.border.color = b;
                    }
                    else
                    {
                        view.border.color = SlotIdleBorder;
                    }
                }
            }
        }

        if (backpackCountText != null)
            backpackCountText.text = $"{backpackUsed} / {PlayerInventory.BackpackSlotCount} USED";

        RefreshInspectorPanel(inv, accent);
    }

    private void RefreshInspectorPanel(PlayerInventory inv, Color accent)
    {
        string charName = IsCamiSelected() ? "CAMI" : "RAVEN";

        if (!_hasSelection)
        {
            if (inspectorSlotLabelText != null)
                inspectorSlotLabelText.text = $"{charName} // LOADOUT INSPECTOR";
            if (inspectorItemTitleText != null)
                inspectorItemTitleText.text = "Select any gear or backpack slot";
            if (inspectorCategoryText != null)
                inspectorCategoryText.text = "STANDBY";
            if (inspectorDescriptionText != null)
                inspectorDescriptionText.text = "Click a slot to inspect its stats, double-click to quick-equip or unequip, or press [Q] to switch between Raven and Cami.";
            if (inspectorStatsText != null)
                inspectorStatsText.text = "DMG +0   •   ARMOR +0   •   HP +0";
            if (inspectorActionButton != null)
                inspectorActionButton.interactable = false;
            if (inspectorActionButtonText != null)
            {
                inspectorActionButtonText.text = "NO SLOT SELECTED";
                inspectorActionButtonText.color = new Color(0.60f, 0.68f, 0.80f, 0.55f);
            }
            return;
        }

        string slotLabel = PlayerInventory.GetSlotLabel(_selectedGroup, _selectedSlotIndex);
        ItemData item = inv != null ? inv.GetSlot(_selectedGroup, _selectedSlotIndex) : null;

        if (inspectorSlotLabelText != null)
            inspectorSlotLabelText.text = $"{charName} // {slotLabel}";

        if (item == null)
        {
            if (inspectorItemTitleText != null)
                inspectorItemTitleText.text = "EMPTY SLOT";
            if (inspectorCategoryText != null)
                inspectorCategoryText.text = _selectedGroup.ToString().ToUpperInvariant();
            if (inspectorDescriptionText != null)
                inspectorDescriptionText.text = $"No item currently assigned to {charName}'s {slotLabel} slot.";
            if (inspectorStatsText != null)
                inspectorStatsText.text = "—";
            if (inspectorActionButton != null)
                inspectorActionButton.interactable = false;
            if (inspectorActionButtonText != null)
            {
                inspectorActionButtonText.text = "SLOT EMPTY";
                inspectorActionButtonText.color = new Color(0.60f, 0.68f, 0.80f, 0.55f);
            }
            return;
        }

        if (inspectorItemTitleText != null)
            inspectorItemTitleText.text = string.IsNullOrWhiteSpace(item.displayName) ? item.name : item.displayName;

        if (inspectorCategoryText != null)
        {
            if (item.category == ItemCategory.Armor)
            {
                inspectorCategoryText.text = $"ARMOR • {item.armorSlot.ToString().ToUpperInvariant()}";
            }
            else if (item.category == ItemCategory.Weapon && item.weaponClass != WeaponClass.None)
            {
                string ownerTag = item.GetOwnerTag();
                inspectorCategoryText.text = string.IsNullOrEmpty(ownerTag)
                    ? item.GetWeaponClassDisplayName()
                    : $"{item.GetWeaponClassDisplayName()} • {ownerTag}";
            }
            else
            {
                inspectorCategoryText.text = item.category.ToString().ToUpperInvariant();
            }
        }

        if (inspectorDescriptionText != null)
            inspectorDescriptionText.text = string.IsNullOrWhiteSpace(item.description)
                ? "Tactical Glitchborn field module."
                : item.description;

        if (inspectorStatsText != null)
        {
            string stats = $"DMG +{item.bonusDamage:0}   •   ARMOR +{item.bonusArmor:0}   •   HP +{item.bonusMaxHealth:0}";
            if (item.cooldownSeconds > 0f)
                stats += $"   •   CD {item.cooldownSeconds:0.0}s";
            inspectorStatsText.text = stats;
        }

        bool canEquipThisChar = inv == null || inv.CanEquipItem(item);
        bool canAct = _selectedGroup != InventorySlotGroup.Backpack
            || (item.category != ItemCategory.Material && canEquipThisChar);
        if (inspectorActionButton != null)
            inspectorActionButton.interactable = canAct;

        if (inspectorActionButtonText != null)
        {
            if (_selectedGroup == InventorySlotGroup.Backpack)
            {
                if (item.category == ItemCategory.Material)
                    inspectorActionButtonText.text = "MATERIAL (STORED)";
                else if (!canEquipThisChar)
                    inspectorActionButtonText.text = string.IsNullOrEmpty(item.GetOwnerTag()) ? "CANNOT EQUIP" : item.GetOwnerTag();
                else
                    inspectorActionButtonText.text = $"EQUIP ON {charName}";
            }
            else
            {
                inspectorActionButtonText.text = "UNEQUIP TO BACKPACK";
            }
            inspectorActionButtonText.color = canAct
                ? new Color(0.97f, 0.99f, 1f, 1f)
                : new Color(0.60f, 0.68f, 0.80f, 0.55f);
        }
    }

    private void EnsureBlurVolumeReady()
    {
        if (blurVolume == null)
            return;

        blurVolume.isGlobal = true;
        blurVolume.priority = 100f;
        blurVolume.weight = 0f;

        // Build a dedicated runtime Gaussian DepthOfField profile so it never depends on sub-asset serialization
        if (_runtimeBlurProfile == null)
        {
            _runtimeBlurProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _runtimeBlurProfile.name = "InventoryFrostedBlurProfile_Runtime";
            DepthOfField dof = _runtimeBlurProfile.Add<DepthOfField>(true);
            dof.active = true;
            dof.mode.overrideState = true;
            dof.mode.value = DepthOfFieldMode.Gaussian;
            dof.gaussianStart.overrideState = true;
            dof.gaussianStart.value = 0f;
            dof.gaussianEnd.overrideState = true;
            dof.gaussianEnd.value = 0.01f;
            dof.gaussianMaxRadius.overrideState = true;
            dof.gaussianMaxRadius.value = 1.5f;
            dof.highQualitySampling.overrideState = true;
            dof.highQualitySampling.value = true;
        }

        blurVolume.sharedProfile = _runtimeBlurProfile;
    }

    private void SetGameplayHudVisible(bool visible)
    {
        if (_gameplayHud == null)
            _gameplayHud = FindAnyObjectByType<GlitchbornHUD>();

        if (_gameplayHud == null) return;

        if (!visible)
        {
            if (_gameplayHud.gameObject.activeSelf)
            {
                _gameplayHud.gameObject.SetActive(false);
                _hidGameplayHud = true;
            }
        }
        else
        {
            RestoreGameplayHudVisibility();
        }
    }

    private void RestoreGameplayHudVisibility()
    {
        if (_hidGameplayHud && _gameplayHud != null)
            _gameplayHud.gameObject.SetActive(true);
        _hidGameplayHud = false;
    }

    private void SuspendGameplayControls()
    {
        _suspendedGameplayBehaviours.Clear();

        SuspendEnabledInstances<ThirdPersonCamera>();
        SuspendEnabledInstances<PartyManager>();
        SuspendEnabledInstances<PlayerMovement>();
        SuspendEnabledInstances<PlayerCombat>();
        SuspendEnabledInstances<SupportCombat>();
    }

    private void SuspendEnabledInstances<T>() where T : Behaviour
    {
        T[] instances = FindObjectsByType<T>();
        for (int i = 0; i < instances.Length; i++)
        {
            if (instances[i] != null && instances[i].enabled)
            {
                instances[i].enabled = false;
                _suspendedGameplayBehaviours.Add(instances[i]);
            }
        }
    }

    private void RestoreGameplayControls()
    {
        for (int i = 0; i < _suspendedGameplayBehaviours.Count; i++)
        {
            Behaviour b = _suspendedGameplayBehaviours[i];
            if (b != null)
                b.enabled = true;
        }
        _suspendedGameplayBehaviours.Clear();
    }

    private void HideImmediate()
    {
        if (backdropCanvasGroup != null)
        {
            backdropCanvasGroup.alpha = 0f;
            backdropCanvasGroup.interactable = false;
            backdropCanvasGroup.blocksRaycasts = false;
        }

        if (mainPanelCanvasGroup != null)
        {
            mainPanelCanvasGroup.alpha = 0f;
            mainPanelCanvasGroup.interactable = false;
            mainPanelCanvasGroup.blocksRaycasts = false;
        }

        if (blurVolume != null)
            blurVolume.weight = 0f;

        if (inventoryRoot != null)
            inventoryRoot.SetActive(false);
    }

    private void StopAllManagedTweens()
    {
        if (_blurTween.isAlive)
            _blurTween.Stop();
        if (backdropCanvasGroup != null) Tween.StopAll(backdropCanvasGroup);
        if (mainPanelCanvasGroup != null) Tween.StopAll(mainPanelCanvasGroup);
        if (mainPanelRect != null) Tween.StopAll(mainPanelRect);
    }
}
