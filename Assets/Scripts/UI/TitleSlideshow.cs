using System.Collections.Generic;
using PrimeTween;
using UnityEngine;

/// <summary>
/// Full-screen Breath of the Wild-style background slideshow for the MainMenu scene.
/// Crossfades between two layered UnityEngine.UI.Image components with a subtle Ken Burns zoom.
/// Stops all active tweens before starting new transitions and in OnDestroy to prevent null errors.
/// </summary>
public class TitleSlideshow : MonoBehaviour
{
    [Header("Layered Background Images")]
    [SerializeField] private UnityEngine.UI.Image layerA;
    [SerializeField] private UnityEngine.UI.Image layerB;

    [Header("Slideshow Artworks")]
    [SerializeField] private List<Sprite> slides = new List<Sprite>();

    [Header("Timing & Ken Burns Motion")]
    [SerializeField] private float slideHoldDuration = 6.0f;
    [SerializeField] private float crossfadeDuration = 1.2f;
    [SerializeField] private float kenBurnsStartScale = 1.0f;
    [SerializeField] private float kenBurnsEndScale = 1.06f;
    [SerializeField] private bool randomizeStartSlide = true;
    [SerializeField] private bool randomizeOrder = true;

    public int CurrentSlideIndex => _currentIndex;

    private int _currentIndex;
    private bool _usingLayerA = true;
    private Tween _cycleDelayTween;

    private void Awake()
    {
        ConfigureImageLayer(layerA);
        ConfigureImageLayer(layerB);
    }

    private void Start()
    {
        InitializeSlideshow();
    }

    private void OnDestroy()
    {
        KillAllTweens();
    }

    public void SetSlides(List<Sprite> newSlides)
    {
        slides = newSlides ?? new List<Sprite>();
        InitializeSlideshow();
    }

    private void InitializeSlideshow()
    {
        KillAllTweens();

        if (layerA == null || layerB == null)
            return;

        if (slides == null || slides.Count == 0)
        {
            SetImageAlpha(layerA, 0f);
            SetImageAlpha(layerB, 0f);
            return;
        }

        _currentIndex = randomizeStartSlide && slides.Count > 1
            ? Random.Range(0, slides.Count)
            : 0;
        _usingLayerA = true;

        ApplySlideToLayer(layerA, slides[_currentIndex]);
        SetImageAlpha(layerA, 0f);
        layerA.rectTransform.localScale = Vector3.one * kenBurnsStartScale;

        SetImageAlpha(layerB, 0f);
        layerB.rectTransform.localScale = Vector3.one * kenBurnsStartScale;

        layerA.transform.SetAsLastSibling();
        Tween.Alpha(layerA, 1f, Mathf.Min(crossfadeDuration, 0.9f), Ease.OutSine, useUnscaledTime: true);

        if (slides.Count == 1)
        {
            // Single artwork: gentle continuous Ken Burns breathing motion
            Tween.Scale(
                layerA.rectTransform,
                Vector3.one * kenBurnsStartScale,
                Vector3.one * kenBurnsEndScale,
                slideHoldDuration + crossfadeDuration,
                Ease.InOutSine,
                cycles: -1,
                cycleMode: CycleMode.Yoyo,
                useUnscaledTime: true);
            return;
        }

        StartKenBurns(layerA.rectTransform, slideHoldDuration + crossfadeDuration);
        ScheduleNextTransition();
    }

    private void ScheduleNextTransition()
    {
        _cycleDelayTween.Stop();
        _cycleDelayTween = Tween.Delay(
            this,
            slideHoldDuration,
            static target => target.AdvanceToNextSlide(),
            useUnscaledTime: true);
    }

    private void AdvanceToNextSlide()
    {
        if (this == null || slides == null || slides.Count < 2 || layerA == null || layerB == null)
            return;

        if (randomizeOrder)
        {
            int nextIndex = Random.Range(0, slides.Count - 1);
            if (nextIndex >= _currentIndex)
                nextIndex++;
            _currentIndex = nextIndex;
        }
        else
        {
            _currentIndex = (_currentIndex + 1) % slides.Count;
        }

        UnityEngine.UI.Image outgoing = _usingLayerA ? layerA : layerB;
        UnityEngine.UI.Image incoming = _usingLayerA ? layerB : layerA;
        _usingLayerA = !_usingLayerA;

        // Kill any existing tweens on the incoming layer before reusing it
        Tween.StopAll(incoming);
        Tween.StopAll(incoming.rectTransform);
        Tween.StopAll(outgoing);

        ApplySlideToLayer(incoming, slides[_currentIndex]);
        SetImageAlpha(incoming, 0f);
        incoming.rectTransform.localScale = Vector3.one * kenBurnsStartScale;
        incoming.transform.SetAsLastSibling();

        StartKenBurns(incoming.rectTransform, slideHoldDuration + crossfadeDuration);

        Tween.Alpha(incoming, 1f, crossfadeDuration, Ease.InOutSine, useUnscaledTime: true);
        Tween.Alpha(outgoing, 0f, crossfadeDuration, Ease.InOutSine, useUnscaledTime: true);

        ScheduleNextTransition();
    }

    private void StartKenBurns(RectTransform targetRect, float duration)
    {
        if (targetRect == null) return;
        Tween.StopAll(targetRect);
        targetRect.localScale = Vector3.one * kenBurnsStartScale;
        Tween.Scale(targetRect, Vector3.one * kenBurnsEndScale, duration, Ease.InOutSine, useUnscaledTime: true);
    }

    private static void ConfigureImageLayer(UnityEngine.UI.Image img)
    {
        if (img == null) return;
        img.raycastTarget = false;
        img.preserveAspect = true;

        var fitter = img.GetComponent<UnityEngine.UI.AspectRatioFitter>();
        if (fitter != null)
            fitter.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent;
    }

    private static void ApplySlideToLayer(UnityEngine.UI.Image img, Sprite sprite)
    {
        if (img == null) return;
        img.sprite = sprite;

        var fitter = img.GetComponent<UnityEngine.UI.AspectRatioFitter>();
        if (fitter != null && sprite != null && sprite.rect.height > 0f)
            fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
    }

    private static void SetImageAlpha(UnityEngine.UI.Image img, float alpha)
    {
        if (img == null) return;
        Color c = img.color;
        c.a = alpha;
        img.color = c;
    }

    private void KillAllTweens()
    {
        _cycleDelayTween.Stop();
        Tween.StopAll(this);

        if (layerA != null)
        {
            Tween.StopAll(layerA);
            Tween.StopAll(layerA.rectTransform);
        }

        if (layerB != null)
        {
            Tween.StopAll(layerB);
            Tween.StopAll(layerB.rectTransform);
        }
    }
}
