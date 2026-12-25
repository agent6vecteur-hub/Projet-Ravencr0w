using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// High-complexity AAA procedural 3D combat, dash, impact, and cyber-glitch VFX for Glitchborn.
/// Powered by custom URP 17.6 HDR Additive Plasma (Glitchborn/EnergyVfx) and Holographic Fresnel
/// (Glitchborn/HoloGhost) shaders with high-poly ribbons, 3D helixes, jagged lightning arcs,
/// hemispherical energy domes, baked SkinnedMeshRenderer hologram afterimages, and dynamic lights.
/// </summary>
public sealed class CombatSlashVfx : MonoBehaviour
{
    private enum EffectMode { Slash, HitBurst, Shockwave, DashBurst, Afterimage, GlitchPulse }

    private struct DynamicElement
    {
        public Transform Transform;
        public Vector3 Velocity;
        public Vector3 AngularVelocity;
        public Vector3 BaseScale;
        public float GravityScale;
        public float Drag;
    }

    private struct RotatingSubLayer
    {
        public Transform Transform;
        public Vector3 AngularVelocity;
        public Vector3 StartScale;
        public Vector3 EndScale;
    }

    private EffectMode _mode;
    private float _duration;
    private float _elapsed;
    private Vector3 _startScale;
    private Vector3 _endScale;
    private float _sweepSpeed;
    private Color _baseColor;
    private float _startAlpha = 1f;

    private readonly List<Material> _energyMaterials = new List<Material>(8);
    private readonly List<Material> _holoMaterials = new List<Material>(4);
    private readonly List<Mesh> _meshes = new List<Mesh>(16);
    private readonly List<DynamicElement> _particles = new List<DynamicElement>(48);
    private readonly List<RotatingSubLayer> _subLayers = new List<RotatingSubLayer>(8);
    private Light _flashLight;
    private float _lightPeakIntensity;

    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
    private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
    private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
    private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");
    private static readonly int HoloColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    // =========================================================================
    // PUBLIC SPAWN API (100% Compatible with Existing Callers)
    // =========================================================================

    public static void SpawnSlash(Vector3 position, Quaternion rotation, Color color, float scale = 1f, float duration = 0.24f, float sweepSpeed = 420f)
    {
        var root = new GameObject("CombatSlashVfx");
        root.transform.SetPositionAndRotation(position, rotation);
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitSlash(color, scale, duration, sweepSpeed);
    }

    public static void SpawnHitBurst(Vector3 position, Color color, float scale = 0.65f, float duration = 0.26f)
    {
        var root = new GameObject("CombatHitBurst");
        root.transform.position = position;
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitHitBurst(color, scale, duration);
    }

    public static void SpawnFinisherShockwave(Vector3 position, Color color, float radius = 2.6f, float duration = 0.40f)
    {
        var root = new GameObject("FinisherShockwaveVfx");
        root.transform.position = position;
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitShockwave(color, radius, duration);
    }

    public static void SpawnDashBurst(Vector3 position, Vector3 dashDirection, Color color)
    {
        Vector3 dir = dashDirection.sqrMagnitude > 0.001f ? dashDirection.normalized : Vector3.forward;
        var root = new GameObject("DashBurstVfx");
        root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(dir, Vector3.up));
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitDashBurst(color);
    }

    public static void SpawnDashAfterimage(Transform characterRoot, Color color, float lifetime = 0.30f)
    {
        if (characterRoot == null) return;

        var root = new GameObject("DashAfterimageVfx");
        root.transform.SetPositionAndRotation(characterRoot.position, characterRoot.rotation);
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitAfterimage(characterRoot, color, lifetime);
    }

    public static void SpawnGlitchPulse(Vector3 position, Color color, float duration = 0.32f)
    {
        var root = new GameObject("CyberGlitchPulseVfx");
        root.transform.position = position;
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitGlitchPulse(color, duration);
    }

    // =========================================================================
    // 1. MULTI-LAYERED HIGH-POLY PLASMA SLASH
    // =========================================================================

    private void InitSlash(Color color, float scale, float duration, float sweepSpeed)
    {
        _mode = EffectMode.Slash;
        _duration = Mathf.Max(0.14f, duration * 1.15f);
        _sweepSpeed = sweepSpeed * 0.52f;
        _baseColor = ClampColor(color);
        _startAlpha = 1.0f;

        Color hdrEdge = _baseColor * 2.4f;
        Color hdrCore = Color.Lerp(_baseColor, Color.white, 0.78f) * 3.2f;

        // Layer 1: Wide 96-segment plasma wake ribbon with scrolling FBM energy
        Material wakeMat = CreateEnergyMaterial(hdrCore * 0.75f, hdrEdge, 0.92f, noiseScale: 5.5f, scroll: new Vector2(-4.2f, 1.4f));
        Mesh wakeMesh = BuildCrescentRibbonMesh(96, 0.42f, 1.48f, 175f, waveAmp: 0.04f);
        AttachMeshObject("SlashPlasmaWake", wakeMesh, wakeMat, Vector3.zero, Quaternion.identity);

        // Layer 2: Razor-sharp incandescent 96-segment leading blade core
        Material coreMat = CreateEnergyMaterial(Color.white * 3.6f, hdrCore, 1.0f, noiseScale: 8.5f, scroll: new Vector2(-6.5f, 0.5f));
        Mesh coreMesh = BuildCrescentRibbonMesh(96, 1.18f, 1.50f, 165f, waveAmp: 0.012f);
        AttachMeshObject("SlashRazorCore", coreMesh, coreMat, new Vector3(0f, 0.015f, 0f), Quaternion.identity);

        // Layer 3: 72-segment 3D helical energy ribbon twisting around the slash arc
        Material helixMat = CreateEnergyMaterial(hdrCore, hdrEdge * 1.15f, 0.85f, noiseScale: 9.0f, scroll: new Vector2(-8.0f, 2.0f));
        Mesh helixMesh = BuildHelixArcRibbonMesh(72, 1.12f, 0.14f, 0.09f, 155f, turns: 3.5f);
        AttachMeshObject("SlashHelixRibbon", helixMesh, helixMat, Vector3.zero, Quaternion.identity);

        // Layer 4: 3 jagged 3D lightning arcs crackling along the blade curve
        Material boltMat = CreateEnergyMaterial(Color.white * 3.8f, hdrEdge * 1.3f, 0.95f, noiseScale: 12f, scroll: new Vector2(9f, 0f));
        for (int b = 0; b < 3; b++)
        {
            float r = Mathf.Lerp(0.85f, 1.42f, b / 2f);
            float yOff = (b - 1) * 0.06f;
            Mesh boltMesh = BuildArcLightningMesh(28, r, 150f, jitter: 0.09f, thickness: 0.022f);
            AttachMeshObject($"SlashLightning_{b}", boltMesh, boltMat, new Vector3(0f, yOff, 0f), Quaternion.identity);
        }

        // Layer 5: 28 high-velocity spark needles + 10 spinning crystal shards
        SpawnDynamicSparks(hdrCore, hdrEdge, 28, 6.8f * scale, 0.42f * scale, 0.030f * scale, directionalBackward: false, arcMode: true, gravity: 2.2f);
        SpawnEnergyShards(hdrEdge, 10, 4.2f * scale, 0.09f * scale, arcMode: true);

        AddFlashLight(_baseColor, 2.6f * scale, 5.5f * scale);

        _startScale = Vector3.one * (scale * 0.72f);
        _endScale = Vector3.one * (scale * 1.30f);
        transform.localScale = _startScale;
    }

    // =========================================================================
    // 2. KINETIC HIT IMPACT EXPLOSION
    // =========================================================================

    private void InitHitBurst(Color color, float scale, float duration)
    {
        _mode = EffectMode.HitBurst;
        _duration = Mathf.Max(0.16f, duration * 1.2f);
        _sweepSpeed = 140f;
        _baseColor = ClampColor(color);
        _startAlpha = 1.0f;

        Color hdrEdge = _baseColor * 2.5f;
        Color hdrCore = Color.Lerp(_baseColor, Color.white, 0.80f) * 3.4f;

        // 1. High-poly Fresnel energy core sphere
        Material sphereMat = CreateEnergyMaterial(Color.white * 3.5f, hdrEdge, 0.95f, noiseScale: 6.5f, scroll: new Vector2(3.5f, -3.5f), fresnelPower: 2.2f);
        Mesh sphereMesh = BuildUvSphereMesh(24, 14, 0.34f);
        Transform sphereTf = AttachMeshObject("ImpactCoreSphere", sphereMesh, sphereMat, Vector3.zero, Quaternion.identity);
        _subLayers.Add(new RotatingSubLayer { Transform = sphereTf, AngularVelocity = new Vector3(120f, 210f, 90f), StartScale = Vector3.one * 0.4f, EndScale = Vector3.one * 1.45f });

        // 2. Dual counter-rotating 64-segment gyroscopic plasma shock rings
        Material ringMatA = CreateEnergyMaterial(hdrCore, hdrEdge, 0.92f, noiseScale: 7.0f, scroll: new Vector2(-4f, 1.5f));
        Mesh ringMeshA = BuildRingMesh(64, 0.42f, 0.92f);
        Quaternion baseRot = Camera.main != null
            ? Quaternion.LookRotation(Camera.main.transform.forward) * Quaternion.Euler(90f, 0f, 0f)
            : Quaternion.Euler(90f, 0f, 0f);
        Transform ringA = AttachMeshObject("ImpactRingOuter", ringMeshA, ringMatA, Vector3.zero, baseRot);
        _subLayers.Add(new RotatingSubLayer { Transform = ringA, AngularVelocity = new Vector3(0f, 260f, 0f), StartScale = Vector3.one * 0.35f, EndScale = Vector3.one * 1.75f });

        Material ringMatB = CreateEnergyMaterial(Color.white * 3.0f, hdrEdge, 0.88f, noiseScale: 9.0f, scroll: new Vector2(5f, -2f));
        Mesh ringMeshB = BuildRingMesh(48, 0.62f, 0.78f);
        Transform ringB = AttachMeshObject("ImpactRingCross", ringMeshB, ringMatB, Vector3.zero, baseRot * Quaternion.Euler(55f, 35f, 0f));
        _subLayers.Add(new RotatingSubLayer { Transform = ringB, AngularVelocity = new Vector3(0f, -320f, 0f), StartScale = Vector3.one * 0.25f, EndScale = Vector3.one * 1.95f });

        // 3. 12-spike 3D volumetric star flare
        Material starMat = CreateEnergyMaterial(Color.white * 3.8f, hdrCore, 1.0f, noiseScale: 5f, scroll: new Vector2(2f, 2f));
        Mesh starMesh = BuildMultiSpikeStarMesh(12, 1.15f, 0.11f);
        AttachMeshObject("ImpactStarFlare", starMesh, starMat, Vector3.zero, Random.rotation);

        // 4. 4 radial jagged lightning bolts snapping outward
        Material boltMat = CreateEnergyMaterial(Color.white * 3.8f, hdrEdge * 1.4f, 0.95f, noiseScale: 10f, scroll: new Vector2(8f, 0f));
        for (int i = 0; i < 4; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
            Mesh bolt = BuildRadialLightningMesh(14, dir.normalized * 1.25f, jitter: 0.14f, thickness: 0.022f);
            AttachMeshObject($"ImpactBolt_{i}", bolt, boltMat, Vector3.zero, Quaternion.identity);
        }

        // 5. 28 sparks + 8 spinning shards
        SpawnDynamicSparks(hdrCore, hdrEdge, 28, 8.5f * scale, 0.45f * scale, 0.032f * scale, directionalBackward: false, arcMode: false, gravity: 5.5f);
        SpawnEnergyShards(hdrEdge, 8, 5.5f * scale, 0.085f * scale, arcMode: false);

        AddFlashLight(_baseColor, 3.0f * scale, 5.8f * scale);

        _startScale = Vector3.one * (scale * 0.42f);
        _endScale = Vector3.one * (scale * 1.55f);
        transform.localScale = _startScale;
    }

    // =========================================================================
    // 3. FINISHER GROUND SHATTER & ENERGY DOME SHOCKWAVE
    // =========================================================================

    private void InitShockwave(Color color, float radius, float duration)
    {
        _mode = EffectMode.Shockwave;
        _duration = Mathf.Max(0.24f, duration * 1.25f);
        _sweepSpeed = 55f;
        _baseColor = ClampColor(color);
        _startAlpha = 1.0f;

        Color hdrEdge = _baseColor * 2.5f;
        Color hdrCore = Color.Lerp(_baseColor, Color.white, 0.72f) * 3.3f;

        // 1. Expanding 32x16 Hemispherical Plasma Energy Dome
        Material domeMat = CreateEnergyMaterial(hdrCore * 0.7f, hdrEdge, 0.68f, noiseScale: 5.0f, scroll: new Vector2(1.8f, -3.2f), fresnelPower: 2.6f);
        Mesh domeMesh = BuildHemisphereMesh(36, 16, 0.92f);
        Transform domeTf = AttachMeshObject("EnergyDome", domeMesh, domeMat, new Vector3(0f, 0.02f, 0f), Quaternion.identity);
        _subLayers.Add(new RotatingSubLayer { Transform = domeTf, AngularVelocity = new Vector3(0f, 95f, 0f), StartScale = new Vector3(0.35f, 0.25f, 0.35f), EndScale = new Vector3(1.05f, 0.72f, 1.05f) });

        // 2. Triple Concentric Ground Shockwave Rings
        Material outerMat = CreateEnergyMaterial(hdrCore, hdrEdge, 0.92f, noiseScale: 7.5f, scroll: new Vector2(-3.5f, 2.5f));
        Mesh outerMesh = BuildRingMesh(96, 0.56f, 1.04f);
        AttachMeshObject("GroundWaveOuter", outerMesh, outerMat, new Vector3(0f, 0.06f, 0f), Quaternion.identity);

        Material innerMat = CreateEnergyMaterial(Color.white * 3.5f, hdrCore, 0.98f, noiseScale: 10f, scroll: new Vector2(5f, -1.5f));
        Mesh innerMesh = BuildRingMesh(72, 0.88f, 0.99f);
        AttachMeshObject("GroundWaveInner", innerMesh, innerMat, new Vector3(0f, 0.09f, 0f), Quaternion.identity);

        Material cyberRingMat = CreateEnergyMaterial(hdrCore, hdrEdge * 1.2f, 0.85f, noiseScale: 4f, scroll: new Vector2(2f, 0f));
        Mesh cyberRingMesh = BuildSegmentedCyberRingMesh(16, 0.42f, 0.52f);
        Transform cyberTf = AttachMeshObject("GroundCyberTicks", cyberRingMesh, cyberRingMat, new Vector3(0f, 0.11f, 0f), Quaternion.identity);
        _subLayers.Add(new RotatingSubLayer { Transform = cyberTf, AngularVelocity = new Vector3(0f, -180f, 0f), StartScale = Vector3.one * 0.4f, EndScale = Vector3.one * 1.15f });

        // 3. 12 Erupting Vertical Energy Spikes around perimeter
        Material pillarMat = CreateEnergyMaterial(Color.white * 2.8f, hdrEdge, 0.88f, noiseScale: 6f, scroll: new Vector2(0f, -6f));
        Mesh spikeMesh = BuildSparkNeedleMesh();
        _meshes.Add(spikeMesh);
        for (int i = 0; i < 12; i++)
        {
            float ang = (i / 12f) * Mathf.PI * 2f + Random.Range(-0.1f, 0.1f);
            float dist = Random.Range(0.45f, 0.88f);
            Vector3 pos = new Vector3(Mathf.Cos(ang) * dist, 0.05f, Mathf.Sin(ang) * dist);
            var go = new GameObject($"EnergyPillar_{i}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(-90f + Random.Range(-14f, 14f), ang * Mathf.Rad2Deg, 0f);
            Vector3 baseScale = new Vector3(0.065f, 0.065f, Random.Range(0.45f, 0.90f));
            go.transform.localScale = baseScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = spikeMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = pillarMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _particles.Add(new DynamicElement
            {
                Transform = go.transform,
                Velocity = new Vector3(Mathf.Cos(ang) * 0.45f, Random.Range(1.2f, 2.4f), Mathf.Sin(ang) * 0.45f),
                AngularVelocity = Vector3.zero,
                BaseScale = baseScale,
                GravityScale = 0f,
                Drag = 2.5f
            });
        }

        // 4. 6 Ground-hugging jagged lightning bolts
        Material boltMat = CreateEnergyMaterial(Color.white * 3.8f, hdrEdge * 1.4f, 0.95f, noiseScale: 12f, scroll: new Vector2(9f, 0f));
        for (int i = 0; i < 6; i++)
        {
            float ang = (i / 6f) * Mathf.PI * 2f;
            Vector3 endPt = new Vector3(Mathf.Cos(ang) * 1.05f, 0.12f, Mathf.Sin(ang) * 1.05f);
            Mesh bolt = BuildRadialLightningMesh(16, endPt, jitter: 0.10f, thickness: 0.020f);
            AttachMeshObject($"GroundBolt_{i}", bolt, boltMat, new Vector3(0f, 0.08f, 0f), Quaternion.identity);
        }

        // 5. 36 rising sparks & ember shards
        SpawnDynamicSparks(hdrCore, hdrEdge, 32, 6.2f, 0.36f, 0.028f, directionalBackward: false, arcMode: false, gravity: -1.8f);
        SpawnEnergyShards(hdrEdge, 12, 4.5f, 0.08f, arcMode: false);

        AddFlashLight(_baseColor, 3.6f, radius * 2.6f);

        _startScale = Vector3.one * 0.30f;
        _endScale = Vector3.one * radius;
        transform.localScale = _startScale;
    }

    // =========================================================================
    // 4. SUPERSONIC PHASE-DASH CONE & SLIPSTREAM VORTEX
    // =========================================================================

    private void InitDashBurst(Color color)
    {
        _mode = EffectMode.DashBurst;
        _duration = 0.30f;
        _sweepSpeed = 0f;
        _baseColor = ClampColor(color);
        _startAlpha = 1.0f;

        Color hdrEdge = _baseColor * 2.5f;
        Color hdrCore = Color.Lerp(_baseColor, Color.white, 0.72f) * 3.2f;

        // 1. 64-segment Hollow Supersonic Mach Cone along dash axis
        Material coneMat = CreateEnergyMaterial(hdrCore * 0.8f, hdrEdge, 0.80f, noiseScale: 7.0f, scroll: new Vector2(0f, 7.5f), fresnelPower: 1.6f);
        Mesh coneMesh = BuildHollowConeMesh(64, frontRadius: 0.18f, backRadius: 1.05f, length: 1.95f);
        Transform coneTf = AttachMeshObject("DashMachCone", coneMesh, coneMat, new Vector3(0f, 0f, -0.35f), Quaternion.identity);
        _subLayers.Add(new RotatingSubLayer { Transform = coneTf, AngularVelocity = new Vector3(0f, 0f, 240f), StartScale = new Vector3(0.45f, 0.45f, 0.55f), EndScale = new Vector3(1.45f, 1.45f, 1.35f) });

        // 2. Triple staggered sonic shock rings
        Material ringMat = CreateEnergyMaterial(Color.white * 3.2f, hdrEdge, 0.92f, noiseScale: 8f, scroll: new Vector2(5f, 0f));
        for (int i = 0; i < 3; i++)
        {
            Mesh ringMesh = BuildRingMesh(48, 0.55f + i * 0.06f, 0.82f + i * 0.05f);
            Transform rTf = AttachMeshObject($"DashSonicRing_{i}", ringMesh, ringMat, new Vector3(0f, 0f, -i * 0.45f), Quaternion.Euler(90f, 0f, 0f));
            float endMult = 1.35f + i * 0.32f;
            _subLayers.Add(new RotatingSubLayer { Transform = rTf, AngularVelocity = new Vector3(0f, (i % 2 == 0 ? 180f : -180f), 0f), StartScale = Vector3.one * 0.35f, EndScale = Vector3.one * endMult });
        }

        // 3. 36 supersonic backward-streaming speed needles
        SpawnDynamicSparks(hdrCore, hdrEdge, 36, 11.5f, 0.85f, 0.025f, directionalBackward: true, arcMode: false, gravity: 0f);
        AddFlashLight(_baseColor, 2.5f, 4.8f);

        _startScale = new Vector3(0.55f, 0.55f, 0.55f);
        _endScale = new Vector3(1.55f, 1.55f, 1.20f);
        transform.localScale = _startScale;
    }

    // =========================================================================
    // 5. BAKED SKINNED-MESH HOLOGRAM AFTERIMAGE (WORKS ON RAVEN & CAMI!)
    // =========================================================================

    private void InitAfterimage(Transform characterRoot, Color color, float lifetime)
    {
        _mode = EffectMode.Afterimage;
        _duration = Mathf.Max(0.14f, lifetime);
        _sweepSpeed = 0f;
        _baseColor = ClampColor(color);
        _startAlpha = 0.68f;

        Material holoMat = CreateHoloGhostMaterial(_baseColor * 2.4f, _startAlpha);

        // Bake ALL enabled SkinnedMeshRenderers (Raven's & Cami's full animated bodies!)
        SkinnedMeshRenderer[] skinned = characterRoot.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        for (int i = 0; i < skinned.Length; i++)
        {
            SkinnedMeshRenderer smr = skinned[i];
            if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;

            Mesh baked = new Mesh { name = "BakedHolo_" + smr.name };
            smr.BakeMesh(baked, useScale: false);
            _meshes.Add(baked);

            var clone = new GameObject("HoloSkinned_" + smr.name);
            clone.transform.SetParent(transform, false);
            clone.transform.position = smr.transform.position;
            clone.transform.rotation = smr.transform.rotation;
            clone.transform.localScale = smr.transform.lossyScale;

            var mf = clone.AddComponent<MeshFilter>();
            mf.sharedMesh = baked;
            var mr = clone.AddComponent<MeshRenderer>();
            mr.sharedMaterial = holoMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // Also capture rigid weapon MeshRenderers (EnergyBlade, PulseBlaster)
        MeshRenderer[] rigid = characterRoot.GetComponentsInChildren<MeshRenderer>(false);
        for (int i = 0; i < rigid.Length; i++)
        {
            MeshRenderer mr = rigid[i];
            if (mr == null || !mr.enabled) continue;
            if (mr.name.StartsWith("HP_") || mr.name.Contains("GuardShield") || mr.name.Contains("Reticle"))
                continue;

            var srcMf = mr.GetComponent<MeshFilter>();
            if (srcMf == null || srcMf.sharedMesh == null) continue;

            var clone = new GameObject("HoloRigid_" + mr.name);
            clone.transform.SetParent(transform, false);
            clone.transform.position = mr.transform.position;
            clone.transform.rotation = mr.transform.rotation;
            clone.transform.localScale = mr.transform.lossyScale;

            var mf = clone.AddComponent<MeshFilter>();
            mf.sharedMesh = srcMf.sharedMesh;
            var cmr = clone.AddComponent<MeshRenderer>();
            cmr.sharedMaterial = holoMat;
            cmr.shadowCastingMode = ShadowCastingMode.Off;
            cmr.receiveShadows = false;
        }

        _startScale = Vector3.one;
        _endScale = new Vector3(1.03f, 1.015f, 1.03f);
    }

    // =========================================================================
    // 6. CYBER-GLITCH IDLE PULSE & DIGITAL SHARD SCATTER
    // =========================================================================

    private void InitGlitchPulse(Color color, float duration)
    {
        _mode = EffectMode.GlitchPulse;
        _duration = Mathf.Max(0.18f, duration);
        _sweepSpeed = 110f;
        _baseColor = ClampColor(color);
        _startAlpha = 0.85f;

        Color hdrEdge = _baseColor * 2.2f;
        Color hdrCore = Color.Lerp(_baseColor, Color.white, 0.65f) * 2.8f;

        Material ringMat = CreateEnergyMaterial(hdrCore, hdrEdge, 0.72f, noiseScale: 10f, scroll: new Vector2(6f, 0f));
        Mesh cyberMesh = BuildSegmentedCyberRingMesh(12, 0.42f, 0.50f);
        Transform r1 = AttachMeshObject("GlitchRingA", cyberMesh, ringMat, Vector3.zero, Quaternion.Euler(Random.Range(-18f, 18f), 0f, Random.Range(-18f, 18f)));
        _subLayers.Add(new RotatingSubLayer { Transform = r1, AngularVelocity = new Vector3(0f, 220f, 0f), StartScale = Vector3.one * 0.75f, EndScale = Vector3.one * 1.45f });

        SpawnEnergyShards(hdrEdge, 14, 2.2f, 0.055f, arcMode: false);
        AddFlashLight(_baseColor, 1.4f, 3.2f);

        _startScale = Vector3.one * 0.85f;
        _endScale = Vector3.one * 1.25f;
        transform.localScale = _startScale;
    }

    // =========================================================================
    // RUNTIME UPDATE & RESOURCE CLEANUP
    // =========================================================================

    private void Update()
    {
        float dt = Time.deltaTime;
        _elapsed += dt;
        float t = Mathf.Clamp01(_elapsed / _duration);
        float easeOut = 1f - (1f - t) * (1f - t);

        if (_mode == EffectMode.Afterimage)
        {
            transform.position += Vector3.up * (0.18f * dt);
            transform.localScale = Vector3.Lerp(_startScale, _endScale, easeOut);
        }
        else
        {
            transform.localScale = Vector3.Lerp(_startScale, _endScale, easeOut);
            if (Mathf.Abs(_sweepSpeed) > 0.01f)
                transform.Rotate(0f, _sweepSpeed * dt, 0f, Space.Self);
        }

        // Animate independent sub-layers (domes, gyroscopic rings, Mach cones)
        for (int i = 0; i < _subLayers.Count; i++)
        {
            var sub = _subLayers[i];
            if (sub.Transform == null) continue;
            sub.Transform.Rotate(sub.AngularVelocity * dt, Space.Self);
            sub.Transform.localScale = Vector3.Lerp(sub.StartScale, sub.EndScale, easeOut);
        }

        // Advance sparks & spinning shards
        float scaleFade = Mathf.Clamp01(1f - t * t);
        for (int i = 0; i < _particles.Count; i++)
        {
            var p = _particles[i];
            if (p.Transform == null) continue;
            p.Velocity += Vector3.down * (p.GravityScale * dt);
            p.Velocity *= Mathf.Clamp01(1f - p.Drag * dt);
            p.Transform.localPosition += p.Velocity * dt;
            if (p.AngularVelocity.sqrMagnitude > 0.01f)
                p.Transform.Rotate(p.AngularVelocity * dt, Space.Self);
            else if (p.Velocity.sqrMagnitude > 0.05f)
                p.Transform.localRotation = Quaternion.LookRotation(p.Velocity.normalized, Vector3.up);

            p.Transform.localScale = new Vector3(
                p.BaseScale.x * scaleFade,
                p.BaseScale.y * scaleFade,
                p.BaseScale.z * (0.35f + 0.65f * scaleFade));
            _particles[i] = p;
        }

        // Animate procedural noise dissolve & alpha fade on EnergyVfx materials
        float fade = (1f - t) * (1f - t * 0.25f);
        float dissolve = Mathf.SmoothStep(0f, 1.05f, Mathf.Pow(t, 1.15f));
        for (int i = 0; i < _energyMaterials.Count; i++)
        {
            Material mat = _energyMaterials[i];
            if (mat == null) continue;
            if (mat.HasProperty(AlphaId)) mat.SetFloat(AlphaId, _startAlpha * fade);
            if (mat.HasProperty(DissolveId)) mat.SetFloat(DissolveId, dissolve);
        }

        for (int i = 0; i < _holoMaterials.Count; i++)
        {
            Material mat = _holoMaterials[i];
            if (mat == null) continue;
            if (mat.HasProperty(AlphaId)) mat.SetFloat(AlphaId, _startAlpha * fade);
        }

        if (_flashLight != null)
            _flashLight.intensity = _lightPeakIntensity * Mathf.Pow(1f - t, 2.2f);

        if (_elapsed >= _duration)
            Destroy(gameObject);
    }

    private void OnDestroy()
    {
        for (int i = 0; i < _energyMaterials.Count; i++)
            if (_energyMaterials[i] != null) Destroy(_energyMaterials[i]);
        for (int i = 0; i < _holoMaterials.Count; i++)
            if (_holoMaterials[i] != null) Destroy(_holoMaterials[i]);
        for (int i = 0; i < _meshes.Count; i++)
            if (_meshes[i] != null) Destroy(_meshes[i]);
    }

    // =========================================================================
    // PARTICLE & MATERIAL HELPERS
    // =========================================================================

    private void SpawnDynamicSparks(Color coreCol, Color edgeCol, int count, float speed, float length, float thickness, bool directionalBackward, bool arcMode, float gravity)
    {
        Material sparkMat = CreateEnergyMaterial(coreCol, edgeCol, 0.96f, noiseScale: 4f, scroll: Vector2.zero);
        Mesh needleMesh = BuildSparkNeedleMesh();
        _meshes.Add(needleMesh);

        for (int i = 0; i < count; i++)
        {
            Vector3 dir;
            Vector3 startPos;

            if (directionalBackward)
            {
                Vector2 jitter = Random.insideUnitCircle * 0.65f;
                startPos = new Vector3(jitter.x, jitter.y, Random.Range(-0.4f, 0.35f));
                dir = (Vector3.back + new Vector3(jitter.x * 0.32f, jitter.y * 0.32f, 0f)).normalized;
            }
            else if (arcMode)
            {
                float u = (i + 0.5f) / count;
                float angle = Mathf.Lerp(-82f, 82f, u) * Mathf.Deg2Rad;
                dir = new Vector3(Mathf.Sin(angle), Random.Range(-0.28f, 0.34f), Mathf.Cos(angle)).normalized;
                startPos = dir * Random.Range(0.70f, 1.38f);
            }
            else
            {
                dir = Random.onUnitSphere;
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
                startPos = dir * Random.Range(0.10f, 0.35f);
            }

            var go = new GameObject($"Spark_{i}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = startPos;
            go.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);
            Vector3 baseScale = new Vector3(thickness, thickness, length * Random.Range(0.55f, 1.45f));
            go.transform.localScale = baseScale;

            go.AddComponent<MeshFilter>().sharedMesh = needleMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sparkMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _particles.Add(new DynamicElement
            {
                Transform = go.transform,
                Velocity = dir * (speed * Random.Range(0.45f, 1.25f)),
                AngularVelocity = Vector3.zero,
                BaseScale = baseScale,
                GravityScale = gravity,
                Drag = 3.2f
            });
        }
    }

    private void SpawnEnergyShards(Color edgeCol, int count, float speed, float size, bool arcMode)
    {
        Material shardMat = CreateEnergyMaterial(Color.white * 2.5f, edgeCol * 1.2f, 0.90f, noiseScale: 6f, scroll: new Vector2(3f, 2f));
        Mesh shardMesh = BuildCrystalShardMesh();
        _meshes.Add(shardMesh);

        for (int i = 0; i < count; i++)
        {
            Vector3 dir;
            Vector3 startPos;
            if (arcMode)
            {
                float angle = Random.Range(-80f, 80f) * Mathf.Deg2Rad;
                dir = new Vector3(Mathf.Sin(angle), Random.Range(-0.15f, 0.45f), Mathf.Cos(angle)).normalized;
                startPos = dir * Random.Range(0.65f, 1.25f);
            }
            else
            {
                dir = Random.onUnitSphere;
                if (dir.y < 0f) dir.y = -dir.y * 0.6f;
                dir = dir.normalized;
                startPos = dir * Random.Range(0.15f, 0.45f);
            }

            var go = new GameObject($"Shard_{i}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = startPos;
            go.transform.localRotation = Random.rotation;
            Vector3 baseScale = new Vector3(size * Random.Range(0.5f, 1.1f), size * Random.Range(0.8f, 1.6f), size * Random.Range(0.4f, 0.9f));
            go.transform.localScale = baseScale;

            go.AddComponent<MeshFilter>().sharedMesh = shardMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = shardMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _particles.Add(new DynamicElement
            {
                Transform = go.transform,
                Velocity = dir * (speed * Random.Range(0.5f, 1.2f)),
                AngularVelocity = Random.onUnitSphere * Random.Range(240f, 640f),
                BaseScale = baseScale,
                GravityScale = 3.8f,
                Drag = 2.0f
            });
        }
    }

    private Transform AttachMeshObject(string objName, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot)
    {
        _meshes.Add(mesh);
        var go = new GameObject(objName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;

        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go.transform;
    }

    private void AddFlashLight(Color color, float intensity, float range)
    {
        var lightGo = new GameObject("FlashLight");
        lightGo.transform.SetParent(transform, false);
        _flashLight = lightGo.AddComponent<Light>();
        _flashLight.type = LightType.Point;
        _flashLight.color = color;
        _flashLight.intensity = intensity;
        _flashLight.range = range;
        _flashLight.shadows = LightShadows.None;
        _lightPeakIntensity = intensity;
    }

    private Material CreateEnergyMaterial(Color coreColor, Color edgeColor, float alpha, float noiseScale, Vector2 scroll, float fresnelPower = 0f)
    {
        Shader shader = Shader.Find("Glitchborn/EnergyVfx") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var mat = new Material(shader);
        if (mat.HasProperty(CoreColorId)) mat.SetColor(CoreColorId, coreColor);
        if (mat.HasProperty(EdgeColorId)) mat.SetColor(EdgeColorId, edgeColor);
        if (mat.HasProperty(AlphaId)) mat.SetFloat(AlphaId, alpha);
        if (mat.HasProperty(DissolveId)) mat.SetFloat(DissolveId, 0f);
        if (mat.HasProperty(NoiseScaleId)) mat.SetFloat(NoiseScaleId, noiseScale);
        if (mat.HasProperty(ScrollSpeedId)) mat.SetVector(ScrollSpeedId, new Vector4(scroll.x, scroll.y, 0f, 0f));
        if (mat.HasProperty(FresnelPowerId)) mat.SetFloat(FresnelPowerId, fresnelPower);
        if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, edgeColor);
        _energyMaterials.Add(mat);
        return mat;
    }

    private Material CreateHoloGhostMaterial(Color hdrColor, float alpha)
    {
        Shader shader = Shader.Find("Glitchborn/HoloGhost") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var mat = new Material(shader);
        if (mat.HasProperty(HoloColorId)) mat.SetColor(HoloColorId, hdrColor);
        if (mat.HasProperty(AlphaId)) mat.SetFloat(AlphaId, alpha);
        if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, hdrColor);
        _holoMaterials.Add(mat);
        return mat;
    }

    private static Color ClampColor(Color c)
    {
        return new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
    }

    // =========================================================================
    // HIGH-POLY PROCEDURAL MESH GENERATORS
    // =========================================================================

    private static Mesh BuildCrescentRibbonMesh(int segments, float innerRadius, float outerRadius, float arcDegrees, float waveAmp)
    {
        int vertCount = (segments + 1) * 2;
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color[vertCount];
        var tris = new int[segments * 6];

        float halfRad = arcDegrees * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float angle = Mathf.Lerp(-halfRad, halfRad, u);
            float taper = Mathf.Sin(u * Mathf.PI);
            float thickness = Mathf.Lerp(0.015f, outerRadius - innerRadius, Mathf.Pow(taper, 0.55f));
            float rOut = outerRadius + Mathf.Sin(u * Mathf.PI * 5f) * waveAmp * taper;
            float rIn = Mathf.Max(0.04f, rOut - thickness);

            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);
            float yWave = Mathf.Sin(u * Mathf.PI * 3f) * waveAmp * taper;

            int vi = i * 2;
            verts[vi] = new Vector3(sin * rIn, yWave * 0.5f, cos * rIn);
            verts[vi + 1] = new Vector3(sin * rOut, yWave, cos * rOut);
            normals[vi] = Vector3.up;
            normals[vi + 1] = Vector3.up;
            uvs[vi] = new Vector2(u, 0f);
            uvs[vi + 1] = new Vector2(u, 1f);
            colors[vi] = new Color(1f, 1f, 1f, taper * 0.65f);
            colors[vi + 1] = new Color(1f, 1f, 1f, taper);

            if (i < segments)
            {
                int ti = i * 6;
                tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 3;
                tris[ti + 3] = vi; tris[ti + 4] = vi + 3; tris[ti + 5] = vi + 2;
            }
        }

        var mesh = new Mesh { name = "HighPolyCrescentSlash" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildHelixArcRibbonMesh(int segments, float arcRadius, float helixRadius, float ribbonWidth, float arcDegrees, float turns)
    {
        int vertCount = (segments + 1) * 2;
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color[vertCount];
        var tris = new int[segments * 6];

        float halfRad = arcDegrees * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float angle = Mathf.Lerp(-halfRad, halfRad, u);
            float taper = Mathf.Sin(u * Mathf.PI);

            Vector3 radial = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            Vector3 center = radial * arcRadius;

            float twist = u * turns * Mathf.PI * 2f;
            Vector3 offsetDir = (radial * Mathf.Cos(twist) + Vector3.up * Mathf.Sin(twist)).normalized;
            Vector3 bitangent = (-radial * Mathf.Sin(twist) + Vector3.up * Mathf.Cos(twist)).normalized;

            Vector3 p = center + offsetDir * (helixRadius * taper);
            float halfW = ribbonWidth * 0.5f * taper;

            int vi = i * 2;
            verts[vi] = p - bitangent * halfW;
            verts[vi + 1] = p + bitangent * halfW;
            normals[vi] = offsetDir;
            normals[vi + 1] = offsetDir;
            uvs[vi] = new Vector2(u, 0f);
            uvs[vi + 1] = new Vector2(u, 1f);
            colors[vi] = new Color(1f, 1f, 1f, taper);
            colors[vi + 1] = new Color(1f, 1f, 1f, taper);

            if (i < segments)
            {
                int ti = i * 6;
                tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 3;
                tris[ti + 3] = vi; tris[ti + 4] = vi + 3; tris[ti + 5] = vi + 2;
            }
        }

        var mesh = new Mesh { name = "HelixArcRibbon" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildArcLightningMesh(int segments, float radius, float arcDegrees, float jitter, float thickness)
    {
        var pts = new Vector3[segments + 1];
        float halfRad = arcDegrees * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float ang = Mathf.Lerp(-halfRad, halfRad, u);
            float env = Mathf.Sin(u * Mathf.PI);
            float r = radius + Random.Range(-jitter, jitter) * env;
            float y = Random.Range(-jitter, jitter) * env;
            pts[i] = new Vector3(Mathf.Sin(ang) * r, y, Mathf.Cos(ang) * r);
        }
        return BuildPolylineRibbonMesh(pts, thickness, "ArcLightning");
    }

    private static Mesh BuildRadialLightningMesh(int segments, Vector3 endPoint, float jitter, float thickness)
    {
        var pts = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float env = Mathf.Sin(u * Mathf.PI);
            pts[i] = Vector3.Lerp(Vector3.zero, endPoint, u) + Random.insideUnitSphere * (jitter * env);
        }
        return BuildPolylineRibbonMesh(pts, thickness, "RadialLightning");
    }

    private static Mesh BuildPolylineRibbonMesh(Vector3[] pts, float thickness, string meshName)
    {
        int n = pts.Length;
        var verts = new Vector3[n * 4];
        var uvs = new Vector2[n * 4];
        var colors = new Color[n * 4];
        var tris = new int[(n - 1) * 12];

        for (int i = 0; i < n; i++)
        {
            float u = (float)i / (n - 1);
            Vector3 tangent = i < n - 1 ? (pts[i + 1] - pts[i]) : (pts[i] - pts[i - 1]);
            if (tangent.sqrMagnitude < 0.0001f) tangent = Vector3.forward;
            tangent.Normalize();
            Vector3 sideA = Vector3.Cross(tangent, Vector3.up);
            if (sideA.sqrMagnitude < 0.01f) sideA = Vector3.Cross(tangent, Vector3.right);
            sideA.Normalize();
            Vector3 sideB = Vector3.Cross(tangent, sideA).normalized;

            float w = thickness * Mathf.Lerp(0.35f, 1.0f, Mathf.Sin(u * Mathf.PI));
            int vi = i * 4;
            verts[vi] = pts[i] - sideA * w;
            verts[vi + 1] = pts[i] + sideA * w;
            verts[vi + 2] = pts[i] - sideB * w;
            verts[vi + 3] = pts[i] + sideB * w;

            uvs[vi] = new Vector2(u, 0f); uvs[vi + 1] = new Vector2(u, 1f);
            uvs[vi + 2] = new Vector2(u, 0f); uvs[vi + 3] = new Vector2(u, 1f);
            Color c = new Color(1f, 1f, 1f, Mathf.Sin(u * Mathf.PI));
            colors[vi] = c; colors[vi + 1] = c; colors[vi + 2] = c; colors[vi + 3] = c;

            if (i < n - 1)
            {
                int ti = i * 12;
                tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 5;
                tris[ti + 3] = vi; tris[ti + 4] = vi + 5; tris[ti + 5] = vi + 4;
                tris[ti + 6] = vi + 2; tris[ti + 7] = vi + 3; tris[ti + 8] = vi + 7;
                tris[ti + 9] = vi + 2; tris[ti + 10] = vi + 7; tris[ti + 11] = vi + 6;
            }
        }

        var mesh = new Mesh { name = meshName };
        mesh.vertices = verts; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildRingMesh(int segments, float innerRadius, float outerRadius)
    {
        int vertCount = (segments + 1) * 2;
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color[vertCount];
        var tris = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float angle = u * Mathf.PI * 2f;
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);

            int vi = i * 2;
            verts[vi] = new Vector3(sin * innerRadius, 0f, cos * innerRadius);
            verts[vi + 1] = new Vector3(sin * outerRadius, 0f, cos * outerRadius);
            normals[vi] = Vector3.up; normals[vi + 1] = Vector3.up;
            uvs[vi] = new Vector2(u, 0f); uvs[vi + 1] = new Vector2(u, 1f);
            colors[vi] = new Color(1f, 1f, 1f, 0.7f);
            colors[vi + 1] = Color.white;

            if (i < segments)
            {
                int ti = i * 6;
                tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 3;
                tris[ti + 3] = vi; tris[ti + 4] = vi + 3; tris[ti + 5] = vi + 2;
            }
        }

        var mesh = new Mesh { name = "HighPolyRing" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildSegmentedCyberRingMesh(int tickCount, float innerR, float outerR)
    {
        var verts = new Vector3[tickCount * 4];
        var normals = new Vector3[tickCount * 4];
        var uvs = new Vector2[tickCount * 4];
        var colors = new Color[tickCount * 4];
        var tris = new int[tickCount * 6];

        float step = (Mathf.PI * 2f) / tickCount;
        float halfArc = step * 0.30f;

        for (int i = 0; i < tickCount; i++)
        {
            float cAng = i * step;
            float a0 = cAng - halfArc;
            float a1 = cAng + halfArc;

            int v = i * 4;
            verts[v] = new Vector3(Mathf.Sin(a0) * innerR, 0f, Mathf.Cos(a0) * innerR);
            verts[v + 1] = new Vector3(Mathf.Sin(a0) * outerR, 0f, Mathf.Cos(a0) * outerR);
            verts[v + 2] = new Vector3(Mathf.Sin(a1) * innerR, 0f, Mathf.Cos(a1) * innerR);
            verts[v + 3] = new Vector3(Mathf.Sin(a1) * outerR, 0f, Mathf.Cos(a1) * outerR);
            normals[v] = normals[v + 1] = normals[v + 2] = normals[v + 3] = Vector3.up;
            uvs[v] = new Vector2(0f, 0f); uvs[v + 1] = new Vector2(0f, 1f);
            uvs[v + 2] = new Vector2(1f, 0f); uvs[v + 3] = new Vector2(1f, 1f);
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = Color.white;

            int t = i * 6;
            tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 3;
            tris[t + 3] = v; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
        }

        var mesh = new Mesh { name = "SegmentedCyberRing" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildHemisphereMesh(int slices, int stacks, float radius)
    {
        int vertCount = (slices + 1) * (stacks + 1);
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color[vertCount];
        var tris = new int[slices * stacks * 6];

        int vi = 0;
        for (int y = 0; y <= stacks; y++)
        {
            float v = (float)y / stacks;
            float phi = v * Mathf.PI * 0.5f;
            float sinP = Mathf.Sin(phi);
            float cosP = Mathf.Cos(phi);

            for (int x = 0; x <= slices; x++)
            {
                float u = (float)x / slices;
                float theta = u * Mathf.PI * 2f;
                Vector3 n = new Vector3(Mathf.Cos(theta) * cosP, sinP, Mathf.Sin(theta) * cosP);
                verts[vi] = n * radius;
                normals[vi] = n;
                uvs[vi] = new Vector2(u, v);
                colors[vi] = new Color(1f, 1f, 1f, Mathf.Sin(v * Mathf.PI * 0.85f + 0.15f));
                vi++;
            }
        }

        int ti = 0;
        int stride = slices + 1;
        for (int y = 0; y < stacks; y++)
        {
            for (int x = 0; x < slices; x++)
            {
                int a = y * stride + x;
                int b = a + stride;
                tris[ti++] = a; tris[ti++] = b; tris[ti++] = a + 1;
                tris[ti++] = a + 1; tris[ti++] = b; tris[ti++] = b + 1;
            }
        }

        var mesh = new Mesh { name = "EnergyDomeHemisphere" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildUvSphereMesh(int slices, int stacks, float radius)
    {
        int vertCount = (slices + 1) * (stacks + 1);
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color[vertCount];
        var tris = new int[slices * stacks * 6];

        int vi = 0;
        for (int y = 0; y <= stacks; y++)
        {
            float v = (float)y / stacks;
            float phi = (v - 0.5f) * Mathf.PI;
            float sinP = Mathf.Sin(phi);
            float cosP = Mathf.Cos(phi);

            for (int x = 0; x <= slices; x++)
            {
                float u = (float)x / slices;
                float theta = u * Mathf.PI * 2f;
                Vector3 n = new Vector3(Mathf.Cos(theta) * cosP, sinP, Mathf.Sin(theta) * cosP);
                verts[vi] = n * radius;
                normals[vi] = n;
                uvs[vi] = new Vector2(u, v);
                colors[vi] = Color.white;
                vi++;
            }
        }

        int ti = 0;
        int stride = slices + 1;
        for (int y = 0; y < stacks; y++)
        {
            for (int x = 0; x < slices; x++)
            {
                int a = y * stride + x;
                int b = a + stride;
                tris[ti++] = a; tris[ti++] = b; tris[ti++] = a + 1;
                tris[ti++] = a + 1; tris[ti++] = b; tris[ti++] = b + 1;
            }
        }

        var mesh = new Mesh { name = "PlasmaCoreSphere" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildHollowConeMesh(int segments, float frontRadius, float backRadius, float length)
    {
        int vertCount = (segments + 1) * 2;
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color[vertCount];
        var tris = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float ang = u * Mathf.PI * 2f;
            float cx = Mathf.Cos(ang);
            float sy = Mathf.Sin(ang);
            Vector3 n = new Vector3(cx, sy, 0.35f).normalized;

            int vi = i * 2;
            verts[vi] = new Vector3(cx * frontRadius, sy * frontRadius, length * 0.5f);
            verts[vi + 1] = new Vector3(cx * backRadius, sy * backRadius, -length * 0.5f);
            normals[vi] = n; normals[vi + 1] = n;
            uvs[vi] = new Vector2(u, 1f); uvs[vi + 1] = new Vector2(u, 0f);
            colors[vi] = Color.white;
            colors[vi + 1] = new Color(1f, 1f, 1f, 0.15f);

            if (i < segments)
            {
                int ti = i * 6;
                tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 3;
                tris[ti + 3] = vi; tris[ti + 4] = vi + 3; tris[ti + 5] = vi + 2;
            }
        }

        var mesh = new Mesh { name = "DashMachCone" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildMultiSpikeStarMesh(int spikePairs, float length, float width)
    {
        var verts = new List<Vector3>(spikePairs * 4);
        var uvs = new List<Vector2>(spikePairs * 4);
        var colors = new List<Color>(spikePairs * 4);
        var tris = new List<int>(spikePairs * 6);

        for (int i = 0; i < spikePairs; i++)
        {
            Vector3 axis = Random.onUnitSphere;
            if (axis.sqrMagnitude < 0.01f) axis = Vector3.up;
            axis.Normalize();
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(axis, Vector3.right);
            side.Normalize();

            float len = length * Random.Range(0.55f, 1.15f);
            float w = width * Random.Range(0.7f, 1.2f);
            int b = verts.Count;
            verts.Add(axis * len);
            verts.Add(side * w);
            verts.Add(-axis * len);
            verts.Add(-side * w);
            uvs.Add(new Vector2(0.5f, 1f)); uvs.Add(new Vector2(0f, 0.5f));
            uvs.Add(new Vector2(0.5f, 0f)); uvs.Add(new Vector2(1f, 0.5f));
            colors.Add(Color.white); colors.Add(Color.white); colors.Add(Color.white); colors.Add(Color.white);
            tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
            tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
        }

        var mesh = new Mesh { name = "MultiSpikeImpactStar" };
        mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(colors); mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildSparkNeedleMesh()
    {
        var verts = new[]
        {
            new Vector3(0f, 0f, 0.55f),
            new Vector3(0.5f, 0f, 0f),
            new Vector3(0f, 0.5f, 0f),
            new Vector3(-0.5f, 0f, 0f),
            new Vector3(0f, -0.5f, 0f),
            new Vector3(0f, 0f, -0.55f)
        };
        var uvs = new[]
        {
            new Vector2(0.5f, 1f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f)
        };
        var colors = new[] { Color.white, Color.white, Color.white, Color.white, Color.white, Color.white };
        var tris = new[]
        {
            0, 1, 2,  0, 2, 3,  0, 3, 4,  0, 4, 1,
            5, 2, 1,  5, 3, 2,  5, 4, 3,  5, 1, 4
        };
        var mesh = new Mesh { name = "SparkNeedle" };
        mesh.vertices = verts; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildCrystalShardMesh()
    {
        var verts = new[]
        {
            new Vector3(0f, 0.7f, 0f),
            new Vector3(0.45f, 0.05f, 0.25f),
            new Vector3(-0.45f, 0.05f, 0.25f),
            new Vector3(0f, 0.05f, -0.5f),
            new Vector3(0f, -0.7f, 0f)
        };
        var uvs = new[]
        {
            new Vector2(0.5f, 1f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f)
        };
        var colors = new[] { Color.white, Color.white, Color.white, Color.white, Color.white };
        var tris = new[]
        {
            0, 1, 2,  0, 2, 3,  0, 3, 1,
            4, 2, 1,  4, 3, 2,  4, 1, 3
        };
        var mesh = new Mesh { name = "CrystalShard" };
        mesh.vertices = verts; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
