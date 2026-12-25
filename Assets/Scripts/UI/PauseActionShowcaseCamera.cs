using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Renders a live, isolated 3D freeze-frame showcase of the currently played character
/// in their exact mid-action pose while the game is paused (Time.timeScale == 0).
/// Includes a procedural neon holo-projection ground ring, 3-point studio lighting,
/// subtle bullet-time unscaled parallax sway, and interactive 360-degree mouse drag orbit.
/// </summary>
public class PauseActionShowcaseCamera : MonoBehaviour
{
    private const int ShowcaseLayer = 30;

    [Header("Render Output")]
    [SerializeField] private UnityEngine.UI.RawImage targetRawImage;
    [SerializeField] private int textureWidth = 960;
    [SerializeField] private int textureHeight = 760;

    [Header("Framing & Bullet-Time Orbit")]
    [SerializeField] private float fieldOfView = 28f;
    [SerializeField] private float baseYawDegrees = 22f;
    [SerializeField] private float pitchDegrees = 5f;
    [SerializeField] private float distanceMultiplier = 1.12f;
    [SerializeField] private float idleSwayAmplitude = 7.0f;
    [SerializeField] private float idleSwayFrequency = 0.65f;
    [SerializeField] private float orbitSmoothSpeed = 14f;

    [Header("Studio Lighting & Backdrop")]
    [SerializeField] private bool transparentBackdrop = false;
    [SerializeField] private Color baseBackdropColor = new Color(0.024f, 0.038f, 0.070f, 1f);
    [SerializeField] private float keyLightIntensity = 1.45f;
    [SerializeField] private float fillLightIntensity = 0.65f;
    [SerializeField] private float rimLightIntensity = 2.85f;

    public RenderTexture ShowcaseTexture => _renderTexture;

    private struct SavedLayerEntry
    {
        public GameObject target;
        public int originalLayer;
    }

    private Camera _camera;
    private Light _keyLight;
    private Light _fillLight;
    private Light _rimLight;
    private RenderTexture _renderTexture;

    private GameObject _holoStageRoot;
    private MeshRenderer _outerRingRenderer;
    private MeshRenderer _innerRingRenderer;
    private Material _holoRingOuterMat;
    private Material _holoRingInnerMat;
    private Mesh _outerRingMesh;
    private Mesh _innerRingMesh;

    private Transform _targetRoot;
    private Vector3 _focusCenter;
    private Vector3 _baseFrontDir = Vector3.forward;
    private float _framingDistance = 2.35f;
    private float _userYawOffset;
    private float _currentYawOffset;
    private float _currentZoomFactor = 1f;
    private float _targetZoomFactor = 1f;
    private float _pauseStartTime;
    private bool _isShowcaseActive;

    private readonly List<SavedLayerEntry> _isolatedObjects = new List<SavedLayerEntry>(48);

    private void Awake()
    {
        EnsureRenderResources();
        if (_camera != null && !_isShowcaseActive)
            _camera.enabled = false;
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += HandleEndCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= HandleEndCameraRendering;
        RestoreIsolatedLayers();
        SetLightsEnabled(false);
        if (_holoStageRoot != null)
            _holoStageRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        RestoreIsolatedLayers();

        if (targetRawImage != null && targetRawImage.texture == _renderTexture)
            targetRawImage.texture = null;

        if (_camera != null)
            _camera.targetTexture = null;

        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
            _renderTexture = null;
        }

        if (_holoStageRoot != null) Destroy(_holoStageRoot);
        if (_holoRingOuterMat != null) Destroy(_holoRingOuterMat);
        if (_holoRingInnerMat != null) Destroy(_holoRingInnerMat);
        if (_outerRingMesh != null) Destroy(_outerRingMesh);
        if (_innerRingMesh != null) Destroy(_innerRingMesh);
    }

    public void BindRawImage(UnityEngine.UI.RawImage rawImage)
    {
        targetRawImage = rawImage;
        EnsureRenderResources();
        if (targetRawImage != null)
        {
            targetRawImage.texture = _renderTexture;
            targetRawImage.color = Color.white;
        }
    }

    public void SetTransparentBackdrop(bool transparent)
    {
        transparentBackdrop = transparent;
        if (_camera != null)
        {
            _camera.allowHDR = !transparentBackdrop;
            if (transparentBackdrop)
                _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        }
    }

    public void AddOrbitDelta(float deltaYawDegrees)
    {
        _userYawOffset += deltaYawDegrees;
    }

    public string BeginShowcase(GameObject activeCharacter, Color accentColor, out float animNormalizedTime)
    {
        animNormalizedTime = 0f;
        EnsureRenderResources();
        RestoreIsolatedLayers();

        if (activeCharacter == null)
        {
            _isShowcaseActive = false;
            if (_camera != null) _camera.enabled = false;
            if (_holoStageRoot != null) _holoStageRoot.SetActive(false);
            return "STANDBY";
        }

        _targetRoot = activeCharacter.transform;
        _pauseStartTime = Time.unscaledTime;
        _userYawOffset = 0f;
        _currentYawOffset = 0f;
        _currentZoomFactor = 1.06f;
        _targetZoomFactor = 1.0f;

        IsolateCharacterRenderers(activeCharacter);
        ComputeFrozenFraming(activeCharacter, out float feetY);
        PositionAndTintHoloStage(activeCharacter.transform.position, feetY, accentColor);

        if (_camera != null)
        {
            if (transparentBackdrop)
            {
                _camera.allowHDR = false;
                _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
            else
            {
                _camera.allowHDR = true;
                Color bg = Color.Lerp(baseBackdropColor, accentColor, 0.07f);
                bg.a = 1f;
                _camera.backgroundColor = bg;
            }
            _camera.enabled = true;
        }

        if (_rimLight != null)
            _rimLight.color = Color.Lerp(accentColor, Color.white, 0.20f);

        _isShowcaseActive = true;
        UpdateCameraTransform(immediate: true);

        return DescribeFrozenActionState(activeCharacter, out animNormalizedTime);
    }

    public void EndShowcase()
    {
        _isShowcaseActive = false;
        RestoreIsolatedLayers();
        SetLightsEnabled(false);

        if (_holoStageRoot != null)
            _holoStageRoot.SetActive(false);

        if (_camera != null)
            _camera.enabled = false;
    }

    private void LateUpdate()
    {
        if (!_isShowcaseActive || _camera == null || _targetRoot == null)
            return;

        if (_holoStageRoot != null && _holoStageRoot.activeSelf)
            _holoStageRoot.transform.Rotate(0f, 12f * Time.unscaledDeltaTime, 0f, Space.Self);

        UpdateCameraTransform(immediate: false);
    }

    private void UpdateCameraTransform(bool immediate)
    {
        float elapsed = Time.unscaledTime - _pauseStartTime;
        float idleSway = Mathf.Sin(elapsed * idleSwayFrequency) * idleSwayAmplitude;
        float desiredOffset = _userYawOffset + idleSway;

        if (immediate)
        {
            _currentYawOffset = desiredOffset;
            _currentZoomFactor = _targetZoomFactor;
        }
        else
        {
            float t = 1f - Mathf.Exp(-orbitSmoothSpeed * Time.unscaledDeltaTime);
            _currentYawOffset = Mathf.Lerp(_currentYawOffset, desiredOffset, t);
            _currentZoomFactor = Mathf.Lerp(_currentZoomFactor, _targetZoomFactor, t);
        }

        float totalYaw = baseYawDegrees + _currentYawOffset;
        Quaternion orbitRot = Quaternion.AngleAxis(totalYaw, Vector3.up);
        Vector3 flatDir = (orbitRot * _baseFrontDir).normalized;

        Vector3 rightAxis = Vector3.Cross(Vector3.up, flatDir).normalized;
        Vector3 pitchedDir = (Quaternion.AngleAxis(-pitchDegrees, rightAxis) * flatDir).normalized;

        float dist = _framingDistance * _currentZoomFactor;
        Vector3 camPos = _focusCenter + pitchedDir * dist;
        Vector3 toFocus = _focusCenter - camPos;
        Quaternion camRot = toFocus.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(toFocus.normalized, Vector3.up)
            : Quaternion.identity;

        _camera.transform.SetPositionAndRotation(camPos, camRot);

        if (_keyLight != null)
            _keyLight.transform.position = camPos + _camera.transform.up * 0.85f - _camera.transform.right * 0.80f;

        if (_fillLight != null)
            _fillLight.transform.position = camPos - _camera.transform.up * 0.15f + _camera.transform.right * 1.15f;

        if (_rimLight != null)
            _rimLight.transform.position = _focusCenter - pitchedDir * 1.45f + Vector3.up * 0.75f + _camera.transform.right * 0.85f;
    }

    private void IsolateCharacterRenderers(GameObject activeCharacter)
    {
        Renderer[] renderers = activeCharacter.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            GameObject go = r.gameObject;
            if (go == activeCharacter) continue;

            _isolatedObjects.Add(new SavedLayerEntry { target = go, originalLayer = go.layer });
            go.layer = ShowcaseLayer;
        }

        CombatSlashVfx[] slashes = FindObjectsByType<CombatSlashVfx>();
        for (int i = 0; i < slashes.Length; i++)
        {
            if (slashes[i] == null || !slashes[i].gameObject.activeInHierarchy) continue;
            if (Vector3.Distance(slashes[i].transform.position, activeCharacter.transform.position) <= 3.2f)
            {
                Renderer[] vfxRenderers = slashes[i].GetComponentsInChildren<Renderer>(true);
                for (int j = 0; j < vfxRenderers.Length; j++)
                {
                    GameObject vgo = vfxRenderers[j].gameObject;
                    _isolatedObjects.Add(new SavedLayerEntry { target = vgo, originalLayer = vgo.layer });
                    vgo.layer = ShowcaseLayer;
                }
            }
        }

        SupportProjectile[] shots = FindObjectsByType<SupportProjectile>();
        for (int i = 0; i < shots.Length; i++)
        {
            if (shots[i] == null || !shots[i].gameObject.activeInHierarchy) continue;
            if (Vector3.Distance(shots[i].transform.position, activeCharacter.transform.position) <= 3.8f)
            {
                Renderer[] projRenderers = shots[i].GetComponentsInChildren<Renderer>(true);
                for (int j = 0; j < projRenderers.Length; j++)
                {
                    GameObject pgo = projRenderers[j].gameObject;
                    _isolatedObjects.Add(new SavedLayerEntry { target = pgo, originalLayer = pgo.layer });
                    pgo.layer = ShowcaseLayer;
                }
            }
        }
    }

    private void RestoreIsolatedLayers()
    {
        for (int i = 0; i < _isolatedObjects.Count; i++)
        {
            SavedLayerEntry entry = _isolatedObjects[i];
            if (entry.target != null)
                entry.target.layer = entry.originalLayer;
        }
        _isolatedObjects.Clear();
    }

    private void ComputeFrozenFraming(GameObject activeCharacter, out float feetY)
    {
        Vector3 rootFwd = Vector3.ProjectOnPlane(activeCharacter.transform.forward, Vector3.up);
        _baseFrontDir = rootFwd.sqrMagnitude > 0.0001f ? rootFwd.normalized : Vector3.forward;

        Renderer[] renderers = activeCharacter.GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        Bounds combined = new Bounds(activeCharacter.transform.position + Vector3.up * 0.9f, Vector3.one);

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!hasBounds)
            {
                combined = r.bounds;
                hasBounds = true;
            }
            else
            {
                combined.Encapsulate(r.bounds);
            }
        }

        feetY = hasBounds ? combined.min.y : activeCharacter.transform.position.y;

        Animator anim = activeCharacter.GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
        {
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);

            if (hips != null && head != null)
            {
                Vector3 torsoAnchor = chest != null
                    ? Vector3.Lerp(hips.position, chest.position, 0.48f)
                    : Vector3.Lerp(hips.position, head.position, 0.42f);
                _focusCenter = hasBounds
                    ? new Vector3(
                        Mathf.Lerp(torsoAnchor.x, combined.center.x, 0.42f),
                        Mathf.Lerp(combined.center.y, torsoAnchor.y, 0.25f),
                        Mathf.Lerp(torsoAnchor.z, combined.center.z, 0.42f))
                    : torsoAnchor;
            }
            else
            {
                _focusCenter = combined.center;
            }
        }
        else
        {
            _focusCenter = combined.center;
        }

        float halfHeight = Mathf.Max(0.72f, combined.extents.y);
        float halfHorizontal = Mathf.Max(0.45f, Mathf.Max(combined.extents.x, combined.extents.z));
        float aspect = textureHeight > 0 ? (float)textureWidth / textureHeight : 1.25f;
        float halfFovRad = fieldOfView * 0.5f * Mathf.Deg2Rad;
        float tanHalfV = Mathf.Max(0.15f, Mathf.Tan(halfFovRad));
        float tanHalfH = tanHalfV * aspect;

        float distForHeight = halfHeight / tanHalfV;
        float distForWidth = halfHorizontal / tanHalfH;
        _framingDistance = Mathf.Clamp(Mathf.Max(distForHeight, distForWidth) * distanceMultiplier, 1.70f, 4.10f);
    }

    private void PositionAndTintHoloStage(Vector3 charRootPos, float feetY, Color accentColor)
    {
        EnsureHoloStageBuilt();
        if (_holoStageRoot == null) return;

        float stageY = Mathf.Min(charRootPos.y, feetY) + 0.008f;
        _holoStageRoot.transform.position = new Vector3(_focusCenter.x, stageY, _focusCenter.z);
        _holoStageRoot.SetActive(true);

        if (_holoRingOuterMat != null)
        {
            Color outerCol = accentColor;
            outerCol.a = 0.62f;
            _holoRingOuterMat.SetColor("_BaseColor", outerCol);
            _holoRingOuterMat.color = outerCol;
        }

        if (_holoRingInnerMat != null)
        {
            Color innerCol = Color.Lerp(accentColor, Color.white, 0.35f);
            innerCol.a = 0.32f;
            _holoRingInnerMat.SetColor("_BaseColor", innerCol);
            _holoRingInnerMat.color = innerCol;
        }
    }

    private void EnsureHoloStageBuilt()
    {
        if (_holoStageRoot != null) return;

        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlitShader == null)
            unlitShader = Shader.Find("Sprites/Default");

        _holoRingOuterMat = CreateTransparentUnlitMaterial(unlitShader, new Color(0.91f, 0.27f, 0.78f, 0.62f));
        _holoRingInnerMat = CreateTransparentUnlitMaterial(unlitShader, new Color(1f, 0.65f, 0.92f, 0.32f));

        // Scene-root object: must NOT be parented to the moving camera, or it would follow the camera every frame
        _holoStageRoot = new GameObject("ShowcaseHoloStage");
        _holoStageRoot.layer = ShowcaseLayer;

        _outerRingMesh = BuildFlatRingMesh("HoloOuterRing", 0.64f, 0.665f, 64, includeTicks: true);
        GameObject outerGo = new GameObject("OuterRing");
        outerGo.transform.SetParent(_holoStageRoot.transform, false);
        outerGo.layer = ShowcaseLayer;
        outerGo.AddComponent<MeshFilter>().sharedMesh = _outerRingMesh;
        MeshRenderer outerMr = outerGo.AddComponent<MeshRenderer>();
        outerMr.sharedMaterial = _holoRingOuterMat;
        outerMr.shadowCastingMode = ShadowCastingMode.Off;
        outerMr.receiveShadows = false;
        outerMr.enabled = false;
        _outerRingRenderer = outerMr;

        _innerRingMesh = BuildFlatRingMesh("HoloInnerRing", 0.42f, 0.432f, 48, includeTicks: false);
        GameObject innerGo = new GameObject("InnerRing");
        innerGo.transform.SetParent(_holoStageRoot.transform, false);
        innerGo.layer = ShowcaseLayer;
        innerGo.AddComponent<MeshFilter>().sharedMesh = _innerRingMesh;
        MeshRenderer innerMr = innerGo.AddComponent<MeshRenderer>();
        innerMr.sharedMaterial = _holoRingInnerMat;
        innerMr.shadowCastingMode = ShadowCastingMode.Off;
        innerMr.receiveShadows = false;
        innerMr.enabled = false;
        _innerRingRenderer = innerMr;

        _holoStageRoot.SetActive(false);
    }

    private static Material CreateTransparentUnlitMaterial(Shader shader, Color col)
    {
        Material mat = new Material(shader);
        mat.SetFloat("_Surface", 1f); // Transparent in URP Unlit
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", (float)CullMode.Off);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.SetColor("_BaseColor", col);
        mat.color = col;
        return mat;
    }

    private static Mesh BuildFlatRingMesh(string meshName, float innerRadius, float outerRadius, int segments, bool includeTicks)
    {
        int tickCount = includeTicks ? 8 : 0;
        int ringVerts = (segments + 1) * 2;
        var verts = new Vector3[ringVerts + tickCount * 4];
        var tris = new int[segments * 6 + tickCount * 6];

        for (int i = 0; i <= segments; i++)
        {
            float angle = ((float)i / segments) * Mathf.PI * 2f;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            verts[i * 2] = new Vector3(cos * innerRadius, 0f, sin * innerRadius);
            verts[i * 2 + 1] = new Vector3(cos * outerRadius, 0f, sin * outerRadius);
        }

        int ti = 0;
        for (int i = 0; i < segments; i++)
        {
            int v0 = i * 2;
            int v1 = v0 + 1;
            int v2 = v0 + 2;
            int v3 = v0 + 3;
            tris[ti++] = v0; tris[ti++] = v1; tris[ti++] = v2;
            tris[ti++] = v2; tris[ti++] = v1; tris[ti++] = v3;
        }

        for (int k = 0; k < tickCount; k++)
        {
            float angle = ((float)k / tickCount) * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 perp = new Vector3(-dir.z, 0f, dir.x) * 0.012f;
            float r0 = outerRadius + 0.02f;
            float r1 = outerRadius + (k % 2 == 0 ? 0.095f : 0.05f);

            int bv = ringVerts + k * 4;
            verts[bv] = dir * r0 - perp;
            verts[bv + 1] = dir * r1 - perp;
            verts[bv + 2] = dir * r0 + perp;
            verts[bv + 3] = dir * r1 + perp;

            tris[ti++] = bv; tris[ti++] = bv + 1; tris[ti++] = bv + 2;
            tris[ti++] = bv + 2; tris[ti++] = bv + 1; tris[ti++] = bv + 3;
        }

        Mesh m = new Mesh { name = meshName };
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static string DescribeFrozenActionState(GameObject activeCharacter, out float normalizedTime)
    {
        normalizedTime = 0f;
        if (activeCharacter == null) return "STASIS // STANDBY";

        if (activeCharacter.TryGetComponent<PlayerMovement>(out var movement) && movement.IsDashing)
            return "MID-ACTION // TACTICAL DASH";

        Animator anim = activeCharacter.GetComponentInChildren<Animator>();
        if (anim != null && anim.runtimeAnimatorController != null)
        {
            AnimatorStateInfo info = anim.GetCurrentAnimatorStateInfo(0);
            normalizedTime = Mathf.Repeat(info.normalizedTime, 1f);

            if (info.IsName("MeleeAttack3")) return "MID-ACTION // BLADE FINISHER III";
            if (info.IsName("MeleeAttack2")) return "MID-ACTION // BLADE SLASH II";
            if (info.IsName("MeleeAttack1")) return "MID-ACTION // BLADE SLASH I";
            if (info.IsName("RangedShot")) return "MID-ACTION // PULSE DISCHARGE";
            if (info.IsName("Dash")) return "MID-ACTION // PHASE DASH";
            if (info.IsName("Jump")) return "MID-ACTION // AIRBORNE";
            if (info.IsName("Guard")) return "MID-ACTION // DEFENSIVE GUARD";
            if (info.IsName("Run")) return "MID-ACTION // SPRINTING";
            if (info.IsName("Walk")) return "MID-ACTION // ADVANCING";
        }

        if (activeCharacter.TryGetComponent<CharacterController>(out var cc) && !cc.isGrounded)
            return "MID-ACTION // AIRBORNE";

        return "MID-ACTION // COMBAT READY";
    }

    private void EnsureRenderResources()
    {
        if (_renderTexture == null)
        {
            int w = Mathf.Clamp(textureWidth, 256, 2048);
            int h = Mathf.Clamp(textureHeight, 256, 2048);
            _renderTexture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
            {
                name = "Pause_ActionFreezeShowcase_RT",
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _renderTexture.Create();
        }

        if (_camera == null)
        {
            _camera = GetComponent<Camera>();
            if (_camera == null)
                _camera = gameObject.AddComponent<Camera>();
        }

        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = transparentBackdrop ? new Color(0f, 0f, 0f, 0f) : baseBackdropColor;
        _camera.orthographic = false;
        _camera.fieldOfView = fieldOfView;
        _camera.nearClipPlane = 0.12f;
        _camera.farClipPlane = 10f;
        _camera.depth = -45f;
        _camera.cullingMask = 1 << ShowcaseLayer;
        _camera.allowHDR = !transparentBackdrop;
        _camera.allowMSAA = true;
        _camera.targetTexture = _renderTexture;

        UniversalAdditionalCameraData urpData = _camera.GetUniversalAdditionalCameraData();
        if (urpData != null)
        {
            urpData.renderPostProcessing = false;
            urpData.renderShadows = false;
            urpData.requiresColorOption = CameraOverrideOption.Off;
            urpData.requiresDepthOption = CameraOverrideOption.Off;
        }

        _keyLight = EnsureStudioPointLight("ShowcaseKeyLight", new Color(0.96f, 0.98f, 1f, 1f), keyLightIntensity, 6.5f);
        _fillLight = EnsureStudioPointLight("ShowcaseFillLight", new Color(0.65f, 0.78f, 1f, 1f), fillLightIntensity, 6.0f);
        _rimLight = EnsureStudioPointLight("ShowcaseRimLight", new Color(0.91f, 0.27f, 0.78f, 1f), rimLightIntensity, 5.5f);

        if (targetRawImage != null && targetRawImage.texture != _renderTexture)
        {
            targetRawImage.texture = _renderTexture;
            targetRawImage.color = Color.white;
        }
    }

    private Light EnsureStudioPointLight(string childName, Color col, float intensity, float range)
    {
        Transform existing = transform.Find(childName);
        GameObject go = existing != null ? existing.gameObject : new GameObject(childName);
        if (existing == null) go.transform.SetParent(transform, false);

        Light l = go.GetComponent<Light>();
        if (l == null) l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = col;
        l.intensity = intensity;
        l.range = range;
        l.cullingMask = 1 << ShowcaseLayer;
        l.shadows = LightShadows.None;
        l.enabled = false;
        return l;
    }

    private void SetLightsEnabled(bool on)
    {
        if (_keyLight != null) _keyLight.enabled = on;
        if (_fillLight != null) _fillLight.enabled = on;
        if (_rimLight != null) _rimLight.enabled = on;
    }

    private void SetRingRenderersEnabled(bool on)
    {
        bool stageLive = on && _holoStageRoot != null && _holoStageRoot.activeSelf;
        if (_outerRingRenderer != null) _outerRingRenderer.enabled = stageLive;
        if (_innerRingRenderer != null) _innerRingRenderer.enabled = stageLive;
    }

    // Lights and holo rings only exist while the showcase camera renders, so they never leak into the main game view
    private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (cam == _camera)
        {
            SetLightsEnabled(true);
            SetRingRenderersEnabled(true);
        }
    }

    private void HandleEndCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (cam == _camera)
        {
            SetLightsEnabled(false);
            SetRingRenderersEnabled(false);
        }
    }
}
