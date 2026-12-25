using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Allows the player to drag horizontally across the Pause Menu's 3D Mid-Action Freeze Showcase
/// to orbit the showcase camera 360 degrees around the frozen character while Time.timeScale == 0.
/// </summary>
public class PauseShowcaseOrbitDrag : MonoBehaviour, IDragHandler
{
    [SerializeField] private PauseActionShowcaseCamera showcaseCamera;
    [SerializeField] private float dragDegreesPerPixel = 0.35f;

    public void BindCamera(PauseActionShowcaseCamera cam)
    {
        showcaseCamera = cam;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (showcaseCamera == null)
            showcaseCamera = FindAnyObjectByType<PauseActionShowcaseCamera>();

        if (showcaseCamera != null)
            showcaseCamera.AddOrbitDelta(-eventData.delta.x * dragDegreesPerPixel);
    }
}
