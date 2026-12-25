using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Renders a live close-up 3D face portrait of the currently controlled party character
/// into a dedicated RenderTexture for the HUD portrait monitor.
/// Tracks the Humanoid Head bone in LateUpdate so idle breathing, glitch VFX, turns, and attacks stay framed.
/// </summary>
public class CharacterPortraitCamera : MonoBehaviour
{
    [Header("Render Output")]
    [SerializeField] private UnityEngine.UI.RawImage targetRawImage;
    [SerializeField] private int textureResolution = 256;

    [Header("Framing")]
    [SerializeField] private float fieldOfView = 25f;
    [SerializeField] private float cameraDistance = 0.68f;
    [SerializeField] private float verticalOffset = 0.035f;
    [SerializeField] private float yawAngleDegrees = 15f;
    [SerializeField] private float headLerpToCrown = 0.34f;
    [SerializeField] private float directionSmoothSpeed = 16f;

    [Header("Backdrop & Studio Fill Light")]
    [SerializeField] private Color baseBackdropColor = new Color(0.035f, 0.052f, 0.090f, 1f);
    [SerializeField] private float keyLightIntensity = 0.92f;
    [SerializeField] private float keyLightRange = 1.9f;

    public RenderTexture PortraitTexture => _renderTexture;
    public Transform CurrentTargetRoot => _targetRoot;

    private Camera _portraitCamera;
    private Light _portraitKeyLight;
    private RenderTexture _renderTexture;

    private Transform _targetRoot;
    private Animator _targetAnimator;
    private Transform _headBone;
    private Transform _headTopBone;
    private Vector3 _smoothedLookFromDir = Vector3.forward;
    private bool _snapNextFrame = true;

    private void Awake()
    {
        EnsureRenderResources();
    }

    private void OnEnable()
    {
        EnsureRenderResources();
        RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += HandleEndCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= HandleEndCameraRendering;

        if (_portraitKeyLight != null)
            _portraitKeyLight.enabled = false;
    }

    private void OnDestroy()
    {
        if (targetRawImage != null && targetRawImage.texture == _renderTexture)
            targetRawImage.texture = null;

        if (_portraitCamera != null)
            _portraitCamera.targetTexture = null;

        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
            _renderTexture = null;
        }
    }

    public void BindRawImage(UnityEngine.UI.RawImage rawImage)
    {
        targetRawImage = rawImage;
        EnsureRenderResources();
        if (targetRawImage != null)
            targetRawImage.texture = _renderTexture;
    }

    public void SetTarget(GameObject characterObject, Color accentColor)
    {
        EnsureRenderResources();

        if (characterObject == null)
        {
            _targetRoot = null;
            _targetAnimator = null;
            _headBone = null;
            _headTopBone = null;
            return;
        }

        _targetRoot = characterObject.transform;
        _targetAnimator = characterObject.GetComponentInChildren<Animator>();
        _headBone = null;
        _headTopBone = null;

        if (_targetAnimator != null && _targetAnimator.isHuman)
        {
            _headBone = _targetAnimator.GetBoneTransform(HumanBodyBones.Head);
            if (_headBone != null && _headBone.childCount > 0)
                _headTopBone = _headBone.GetChild(0);
        }

        if (_headBone == null)
        {
            Transform[] allTransforms = characterObject.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                string n = allTransforms[i].name;
                if (n.EndsWith("Head") || n.Contains("mixamorig:Head"))
                {
                    if (!n.Contains("Top_End"))
                    {
                        _headBone = allTransforms[i];
                        if (_headBone.childCount > 0)
                            _headTopBone = _headBone.GetChild(0);
                        break;
                    }
                }
            }
        }

        if (_portraitCamera != null)
        {
            Color tintedBg = Color.Lerp(baseBackdropColor, accentColor, 0.11f);
            tintedBg.a = 1f;
            _portraitCamera.backgroundColor = tintedBg;
        }

        _snapNextFrame = true;
        UpdateCameraPose(immediate: true);
    }

    private void LateUpdate()
    {
        UpdateCameraPose(immediate: _snapNextFrame);
        _snapNextFrame = false;
    }

    private void UpdateCameraPose(bool immediate)
    {
        if (_portraitCamera == null || _targetRoot == null) return;

        Vector3 faceCenter;
        if (_headBone != null)
        {
            if (_headTopBone != null)
            {
                faceCenter = Vector3.Lerp(_headBone.position, _headTopBone.position, headLerpToCrown);
            }
            else
            {
                faceCenter = _headBone.position + _headBone.up * 0.10f;
            }
        }
        else
        {
            faceCenter = _targetRoot.position + Vector3.up * 1.56f;
        }

        Vector3 rootFwd = Vector3.ProjectOnPlane(_targetRoot.forward, Vector3.up);
        if (rootFwd.sqrMagnitude < 0.0001f)
            rootFwd = Vector3.forward;
        else
            rootFwd.Normalize();

        Vector3 headFwd = rootFwd;
        if (_headBone != null)
        {
            Vector3 projectedHead = Vector3.ProjectOnPlane(_headBone.forward, Vector3.up);
            if (projectedHead.sqrMagnitude > 0.0001f && Vector3.Dot(projectedHead.normalized, rootFwd) > -0.25f)
                headFwd = projectedHead.normalized;
        }

        Vector3 blendedFront = Vector3.Slerp(rootFwd, headFwd, 0.5f).normalized;
        Vector3 desiredDir = (Quaternion.AngleAxis(yawAngleDegrees, Vector3.up) * blendedFront).normalized;

        if (immediate || _smoothedLookFromDir.sqrMagnitude < 0.001f)
        {
            _smoothedLookFromDir = desiredDir;
        }
        else
        {
            float t = 1f - Mathf.Exp(-directionSmoothSpeed * Time.unscaledDeltaTime);
            _smoothedLookFromDir = Vector3.Slerp(_smoothedLookFromDir, desiredDir, t).normalized;
        }

        Vector3 camPos = faceCenter + _smoothedLookFromDir * cameraDistance + Vector3.up * verticalOffset;
        Vector3 toFace = faceCenter - camPos;
        Quaternion camRot = toFace.sqrMagnitude > 0.00001f
            ? Quaternion.LookRotation(toFace.normalized, Vector3.up)
            : Quaternion.identity;

        _portraitCamera.transform.SetPositionAndRotation(camPos, camRot);

        if (_portraitKeyLight != null)
        {
            Vector3 lightPos = camPos + _portraitCamera.transform.up * 0.18f - _portraitCamera.transform.right * 0.16f;
            _portraitKeyLight.transform.position = lightPos;
        }
    }

    private void EnsureRenderResources()
    {
        if (_renderTexture == null)
        {
            int res = Mathf.Clamp(textureResolution, 128, 512);
            _renderTexture = new RenderTexture(res, res, 16, RenderTextureFormat.ARGB32)
            {
                name = "HUD_LiveFacePortrait_RT",
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _renderTexture.Create();
        }

        if (_portraitCamera == null)
        {
            _portraitCamera = GetComponent<Camera>();
            if (_portraitCamera == null)
                _portraitCamera = gameObject.AddComponent<Camera>();
        }

        _portraitCamera.clearFlags = CameraClearFlags.SolidColor;
        _portraitCamera.backgroundColor = baseBackdropColor;
        _portraitCamera.orthographic = false;
        _portraitCamera.fieldOfView = fieldOfView;
        _portraitCamera.nearClipPlane = 0.08f;
        _portraitCamera.farClipPlane = 1.05f;
        _portraitCamera.depth = -50f;
        _portraitCamera.allowHDR = true;
        _portraitCamera.allowMSAA = true;
        _portraitCamera.targetTexture = _renderTexture;

        int uiMask = LayerMask.GetMask("UI");
        _portraitCamera.cullingMask = uiMask != 0 ? ~uiMask : ~0;

        UniversalAdditionalCameraData urpCamData = _portraitCamera.GetUniversalAdditionalCameraData();
        if (urpCamData != null)
        {
            urpCamData.renderPostProcessing = false;
            urpCamData.renderShadows = false;
            urpCamData.requiresColorOption = CameraOverrideOption.Off;
            urpCamData.requiresDepthOption = CameraOverrideOption.Off;
        }

        if (_portraitKeyLight == null)
        {
            Transform existingLight = transform.Find("PortraitKeyLight");
            GameObject lightGo = existingLight != null ? existingLight.gameObject : new GameObject("PortraitKeyLight");
            if (existingLight == null)
                lightGo.transform.SetParent(transform, false);

            _portraitKeyLight = lightGo.GetComponent<Light>();
            if (_portraitKeyLight == null)
                _portraitKeyLight = lightGo.AddComponent<Light>();

            _portraitKeyLight.type = LightType.Point;
            _portraitKeyLight.color = new Color(0.95f, 0.97f, 1f, 1f);
            _portraitKeyLight.intensity = keyLightIntensity;
            _portraitKeyLight.range = keyLightRange;
            _portraitKeyLight.shadows = LightShadows.None;
            _portraitKeyLight.enabled = false;
        }

        if (targetRawImage != null && targetRawImage.texture != _renderTexture)
        {
            targetRawImage.texture = _renderTexture;
            targetRawImage.color = Color.white;
        }
    }

    private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (cam == _portraitCamera && _portraitKeyLight != null)
            _portraitKeyLight.enabled = true;
    }

    private void HandleEndCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (cam == _portraitCamera && _portraitKeyLight != null)
            _portraitKeyLight.enabled = false;
    }
}
