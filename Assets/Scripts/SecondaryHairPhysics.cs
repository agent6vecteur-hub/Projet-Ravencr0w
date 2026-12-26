using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Real-time spring-damper hair physics driver for Glitchborn characters (Raven & Cami).
/// Simulates a 3D damped pendulum anchored to the Head bone reacting to character velocity,
/// turning inertia, jumps/landings, gravity, and ambient wind gusts, and feeds the resulting
/// world-space displacement vectors into Glitchborn/HairPhysics via MaterialPropertyBlock.
/// </summary>
[DefaultExecutionOrder(20)]
public class SecondaryHairPhysics : MonoBehaviour
{
    private static readonly int HairHeadPosId = Shader.PropertyToID("_HairHeadPosWS");
    private static readonly int HairSpringOffsetId = Shader.PropertyToID("_HairSpringOffsetWS");
    private static readonly int HairWindId = Shader.PropertyToID("_HairWindWS");

    [Header("Spring-Damper Physics")]
    [SerializeField] private float springStiffness = 52f;
    [SerializeField] private float springDamping = 7.5f;
    [SerializeField] private float inertiaStrength = 0.042f;
    [SerializeField] private float turnWhipStrength = 0.065f;
    [SerializeField] private float verticalBounceStrength = 0.032f;
    [SerializeField] private float maxDisplacement = 0.22f;

    [Header("Ambient Breeze")]
    [SerializeField] private Vector3 windDirection = new Vector3(0.65f, -0.05f, 0.75f);
    [SerializeField] private float windStrength = 0.028f;
    [SerializeField] private float windGustSpeed = 1.35f;

    [Header("Head Pivot Offset (Local)")]
    [SerializeField] private Vector3 headCrownOffset = new Vector3(0f, 0.06f, 0f);

    private Animator _animator;
    private Transform _headBone;
    private readonly List<Renderer> _hairRenderers = new List<Renderer>(8);
    private MaterialPropertyBlock _mpb;

    private Vector3 _prevHeadPos;
    private Vector3 _prevHeadForward;
    private Vector3 _springOffset;
    private Vector3 _springVelocity;
    private float _simTime;
    private float _noiseSeed;
    private bool _initialized;

    private void Awake()
    {
        _mpb = new MaterialPropertyBlock();
        _noiseSeed = Random.Range(0f, 100f);
        RefreshBindings();
    }

    private void OnEnable()
    {
        RefreshBindings();
    }

    public void RefreshBindings()
    {
        _hairRenderers.Clear();
        _animator = GetComponentInChildren<Animator>(true);
        _headBone = (_animator != null && _animator.isHuman)
            ? _animator.GetBoneTransform(HumanBodyBones.Head)
            : null;

        Renderer[] all = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Renderer r = all[i];
            if (r == null) continue;
            bool isHair = r.name.ToLowerInvariant().Contains("hair");
            if (!isHair)
            {
                Material[] mats = r.sharedMaterials;
                for (int j = 0; j < mats.Length; j++)
                {
                    if (mats[j] != null && (mats[j].name.ToLowerInvariant().Contains("hair")
                                            || mats[j].shader.name == "Glitchborn/HairPhysics"))
                    {
                        isHair = true;
                        break;
                    }
                }
            }
            if (isHair)
                _hairRenderers.Add(r);
        }

        if (_headBone != null)
        {
            _prevHeadPos = GetHeadPivotWS();
            _prevHeadForward = _headBone.forward;
            _initialized = true;
        }
    }

    private void LateUpdate()
    {
        if (_headBone == null)
        {
            RefreshBindings();
            if (_headBone == null) return;
        }

        if (_hairRenderers.Count == 0)
            return;

        Vector3 headPos = GetHeadPivotWS();
        Vector3 headFwd = _headBone.forward;

        if (!_initialized)
        {
            _prevHeadPos = headPos;
            _prevHeadForward = headFwd;
            _initialized = true;
        }

        float dt = Time.deltaTime;
        if (dt > 0.0001f)
        {
            // Clamp dt for stability during frame spikes
            float stepDt = Mathf.Min(dt, 0.04f);
            _simTime += stepDt;

            // Linear head velocity -> hair trails opposite to movement direction
            Vector3 headVel = (headPos - _prevHeadPos) / stepDt;
            Vector3 horizVel = new Vector3(headVel.x, 0f, headVel.z);
            Vector3 targetLag = -Vector3.ClampMagnitude(horizVel, 12f) * inertiaStrength;

            // Vertical bounce (jumping pulls hair down, falling lifts hair slightly up)
            float clampedYVel = Mathf.Clamp(headVel.y, -10f, 10f);
            targetLag.y += -clampedYVel * verticalBounceStrength;

            // Turning whip inertia
            Vector3 fwdDelta = (headFwd - _prevHeadForward) / stepDt;
            targetLag -= Vector3.ClampMagnitude(fwdDelta, 8f) * turnWhipStrength;

            // Clamp target rest deflection
            targetLag = Vector3.ClampMagnitude(targetLag, maxDisplacement);

            // Second-order damped spring integration toward targetLag
            Vector3 displacement = _springOffset - targetLag;
            Vector3 accel = -springStiffness * displacement - springDamping * _springVelocity;
            _springVelocity += accel * stepDt;
            _springOffset += _springVelocity * stepDt;
            _springOffset = Vector3.ClampMagnitude(_springOffset, maxDisplacement);

            _prevHeadPos = headPos;
            _prevHeadForward = headFwd;
        }

        // Smooth organic breeze
        Vector3 windDir = windDirection.sqrMagnitude > 0.001f ? windDirection.normalized : Vector3.forward;
        float gust = Mathf.PerlinNoise(_noiseSeed, _simTime * windGustSpeed * 0.45f);
        float sway = Mathf.Sin(_simTime * windGustSpeed + _noiseSeed) * 0.5f + 0.5f;
        Vector3 windVec = windDir * (windStrength * (0.45f + 0.85f * gust * sway));

        Vector4 headParam = new Vector4(headPos.x, headPos.y, headPos.z, 1f);
        Vector4 springParam = new Vector4(_springOffset.x, _springOffset.y, _springOffset.z, 0f);
        Vector4 windParam = new Vector4(windVec.x, windVec.y, windVec.z, _simTime);

        for (int i = 0; i < _hairRenderers.Count; i++)
        {
            Renderer r = _hairRenderers[i];
            if (r == null) continue;
            r.GetPropertyBlock(_mpb);
            _mpb.SetVector(HairHeadPosId, headParam);
            _mpb.SetVector(HairSpringOffsetId, springParam);
            _mpb.SetVector(HairWindId, windParam);
            r.SetPropertyBlock(_mpb);
        }
    }

    private Vector3 GetHeadPivotWS()
    {
        return _headBone.position + _headBone.rotation * headCrownOffset;
    }
}
