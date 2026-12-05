using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

/// <summary>
/// Minimalist Breath of the Wild-style transparent menu button feedback.
/// Smoothly animates label color/opacity, subtle leftward shift, and accent bar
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
    [SerializeField] private RectTransform contentRoot;
    [SerializeField] private UnityEngine.UI.Image selectionAccent;

    [Header("Colors & Motion")]
    [SerializeField] private Color normalTextColor = new Color(0.92f, 0.94f, 0.98f, 0.68f);
    [SerializeField] private Color highlightedTextColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color pressedTextColor = new Color(0.22f, 0.74f, 0.97f, 1f);
    [SerializeField] private Color disabledTextColor = new Color(0.60f, 0.65f, 0.74f, 0.35f);
    [SerializeField] private Color accentColor = new Color(0.22f, 0.74f, 0.97f, 1f);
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

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!IsInteractable()) return;
        _isPointerOver = true;

        // Keep keyboard/gamepad EventSystem focus synchronized with mouse hover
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

        if (instant || !gameObject.activeInHierarchy)
        {
            if (labelText != null)
                labelText.color = targetColor;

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
            return;
        }

        if (labelText != null)
            Tween.Color(labelText, targetColor, transitionDuration, Ease.OutQuad, useUnscaledTime: true);

        if (contentRoot != null)
            Tween.UIAnchoredPositionX(contentRoot, targetX, transitionDuration, Ease.OutCubic, useUnscaledTime: true);

        if (selectionAccent != null)
            Tween.Alpha(selectionAccent, targetAccentAlpha, transitionDuration, Ease.OutQuad, useUnscaledTime: true);
    }

    private void StopActiveTweens()
    {
        if (labelText != null) Tween.StopAll(labelText);
        if (contentRoot != null) Tween.StopAll(contentRoot);
        if (selectionAccent != null) Tween.StopAll(selectionAccent);
    }
}
