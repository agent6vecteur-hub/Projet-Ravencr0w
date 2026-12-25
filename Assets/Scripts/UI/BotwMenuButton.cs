using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

/// <summary>
/// Minimalist & Cyber-Tactical menu button feedback (used on both MainMenu and PauseMenu).
/// Smoothly animates label color/opacity, optional glass card background, subtle shift, and accent bar
/// on mouse hover or gamepad/keyboard selection using unscaled-time PrimeTween.
/// </summary>
[RequireComponent(typeof(UnityEngine.UI.Button))]
public class BotwMenuButton : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    ISelectHandler,
    IDeselectHandler,
    IPointerDownHandler
{
    [Header("Visual References")]
    [SerializeField] private TMP_Text labelText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private RectTransform contentRoot;
    [SerializeField] private UnityEngine.UI.Image selectionAccent;
    [SerializeField] private UnityEngine.UI.Image cardBackground;
    [SerializeField] private UnityEngine.UI.Image cardBorder;

    [Header("Colors & Motion")]
    [SerializeField] private Color normalTextColor = new Color(0.92f, 0.94f, 0.98f, 0.76f);
    [SerializeField] private Color highlightedTextColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color pressedTextColor = new Color(0.22f, 0.74f, 0.97f, 1f);
    [SerializeField] private Color disabledTextColor = new Color(0.60f, 0.65f, 0.74f, 0.35f);
    [SerializeField] private Color accentColor = new Color(0.22f, 0.74f, 0.97f, 1f);
    [SerializeField] private Color normalBgColor = new Color(0.055f, 0.086f, 0.153f, 0f);
    [SerializeField] private Color highlightedBgColor = new Color(0.110f, 0.169f, 0.286f, 0.95f);
    [SerializeField] private float hoverShiftLeft = 14f;
    [SerializeField] private float transitionDuration = 0.16f;

    [Header("Optional Audio Hooks")]
    [SerializeField] private UnityEvent onHighlightedSfx;
    [SerializeField] private UnityEvent onClickedSfx;

    private UnityEngine.UI.Button _button;
    private float _baseContentX;
    private bool _baseCaptured;
    private bool _isPointerOver;
    private bool _isSelected;
    private bool _isHighlighted;

    public UnityEngine.UI.Button Button => _button != null ? _button : (_button = GetComponent<UnityEngine.UI.Button>());

    private void Awake()
    {
        _button = GetComponent<UnityEngine.UI.Button>();

        if (labelText == null)
            labelText = GetComponentInChildren<TMP_Text>(true);

        if (contentRoot == null && labelText != null)
            contentRoot = labelText.rectTransform;

        CaptureBasePosition();
        ApplyVisualState(highlighted: false, instant: true);
    }

    private void OnEnable()
    {
        CaptureBasePosition();
        _isPointerOver = false;
        _isSelected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
        ApplyVisualState(_isSelected, instant: true);

        if (_button != null)
            _button.onClick.AddListener(HandleButtonClicked);
    }

    private void OnDisable()
    {
        if (_button != null)
            _button.onClick.RemoveListener(HandleButtonClicked);

        StopActiveTweens();
        _isPointerOver = false;
        _isSelected = false;
        _isHighlighted = false;
    }

    private void OnDestroy()
    {
        StopActiveTweens();
    }

    public void SetAccentTheme(Color newAccent)
    {
        accentColor = newAccent;
        pressedTextColor = newAccent;
        ApplyVisualState(_isHighlighted, instant: true);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!IsInteractable()) return;
        _isPointerOver = true;

        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != gameObject)
            EventSystem.current.SetSelectedGameObject(gameObject);

        RefreshHighlightState();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isPointerOver = false;
        RefreshHighlightState();
    }

    public void OnSelect(BaseEventData eventData)
    {
        if (!IsInteractable()) return;
        _isSelected = true;
        RefreshHighlightState();
    }

    public void OnDeselect(BaseEventData eventData)
    {
        _isSelected = false;
        RefreshHighlightState();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!IsInteractable() || labelText == null) return;
        Tween.StopAll(labelText);
        Tween.Color(labelText, pressedTextColor, 0.06f, Ease.OutQuad, useUnscaledTime: true);
    }

    public void ForceResetVisuals()
    {
        _isPointerOver = false;
        _isSelected = false;
        ApplyVisualState(highlighted: false, instant: true);
    }

    private void HandleButtonClicked()
    {
        onClickedSfx?.Invoke();
    }

    private bool IsInteractable()
    {
        return _button != null && _button.interactable && isActiveAndEnabled;
    }

    private void CaptureBasePosition()
    {
        if (_baseCaptured || contentRoot == null) return;
        _baseContentX = contentRoot.anchoredPosition.x;
        _baseCaptured = true;
    }

    private void RefreshHighlightState()
    {
        bool shouldHighlight = IsInteractable() && (_isPointerOver || _isSelected);
        if (shouldHighlight == _isHighlighted)
            return;

        if (shouldHighlight)
            onHighlightedSfx?.Invoke();

        ApplyVisualState(shouldHighlight, instant: false);
    }

    private void ApplyVisualState(bool highlighted, bool instant)
    {
        _isHighlighted = highlighted;
        StopActiveTweens();

        bool interactable = _button == null || _button.interactable;
        Color targetColor = !interactable
            ? disabledTextColor
            : (highlighted ? highlightedTextColor : normalTextColor);
        float targetX = _baseContentX - (highlighted ? hoverShiftLeft : 0f);
        float targetAccentAlpha = (interactable && highlighted) ? accentColor.a : 0f;

        Color targetSubColor = highlighted
            ? new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f)
            : new Color(0.58f, 0.66f, 0.78f, 0.72f);

        Color targetBg = highlighted ? highlightedBgColor : normalBgColor;
        Color targetBorder = highlighted
            ? new Color(accentColor.r, accentColor.g, accentColor.b, 0.78f)
            : new Color(0.22f, 0.31f, 0.45f, 0.42f);

        if (instant || !gameObject.activeInHierarchy)
        {
            if (labelText != null)
                labelText.color = targetColor;

            if (subtitleText != null)
                subtitleText.color = targetSubColor;

            if (contentRoot != null)
            {
                Vector2 pos = contentRoot.anchoredPosition;
                pos.x = targetX;
                contentRoot.anchoredPosition = pos;
            }

            if (selectionAccent != null)
            {
                Color c = accentColor;
                c.a = targetAccentAlpha;
                selectionAccent.color = c;
            }

            if (cardBackground != null && normalBgColor.a + highlightedBgColor.a > 0.001f)
                cardBackground.color = targetBg;

            if (cardBorder != null)
                cardBorder.color = targetBorder;

            return;
        }

        if (labelText != null)
            Tween.Color(labelText, targetColor, transitionDuration, Ease.OutQuad, useUnscaledTime: true);

        if (subtitleText != null)
            Tween.Color(subtitleText, targetSubColor, transitionDuration, Ease.OutQuad, useUnscaledTime: true);

        if (contentRoot != null)
            Tween.UIAnchoredPositionX(contentRoot, targetX, transitionDuration, Ease.OutCubic, useUnscaledTime: true);

        if (selectionAccent != null)
        {
            Color baseAccent = accentColor;
            baseAccent.a = selectionAccent.color.a;
            selectionAccent.color = baseAccent;
            Tween.Alpha(selectionAccent, targetAccentAlpha, transitionDuration, Ease.OutQuad, useUnscaledTime: true);
        }

        if (cardBackground != null && normalBgColor.a + highlightedBgColor.a > 0.001f)
            Tween.Color(cardBackground, targetBg, transitionDuration, Ease.OutQuad, useUnscaledTime: true);

        if (cardBorder != null)
            Tween.Color(cardBorder, targetBorder, transitionDuration, Ease.OutQuad, useUnscaledTime: true);
    }

    private void StopActiveTweens()
    {
        if (labelText != null) Tween.StopAll(labelText);
        if (subtitleText != null) Tween.StopAll(subtitleText);
        if (contentRoot != null) Tween.StopAll(contentRoot);
        if (selectionAccent != null) Tween.StopAll(selectionAccent);
        if (cardBackground != null) Tween.StopAll(cardBackground);
        if (cardBorder != null) Tween.StopAll(cardBorder);
    }
}
