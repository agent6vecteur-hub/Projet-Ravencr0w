using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// High-impact procedural 3D combat & movement VFX for Glitchborn (100% native URP/Unlit, NaN-safe):
/// - Smooth tapered 24-segment curved plasma slash ribbons + flying needle sparks + soft light flash
/// - Finisher expanding dual shockwave rings
/// - High-velocity hit impact bursts with diamond flash star, shockwave ring, and radial spark needles
/// - Cyber-glitch dash sonic ring, backward-streaming speed needles, and fading holographic character afterimages
/// </summary>
public sealed class CombatSlashVfx : MonoBehaviour
{
    private enum EffectMode { Slash, HitBurst, Shockwave, DashBurst, Afterimage }

    private struct SparkNeedle
    {
        public Transform Transform;
        public Vector3 Velocity;
        public Vector3 BaseScale;
    }

    private EffectMode _mode;
    private float _duration;
    private float _elapsed;
    private Vector3 _startScale;
    private Vector3 _endScale;
    private float _sweepSpeed;
    private Color _baseColor;
    private float _startAlpha = 1f;

    private readonly List<Material> _materials = new List<Material>(4);
    private readonly List<Mesh> _meshes = new List<Mesh>(4);
    private readonly List<SparkNeedle> _sparks = new List<SparkNeedle>(20);
    private Light _flashLight;
    private float _lightPeakIntensity;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    // =========================================================================
    // PUBLIC SPAWN API
    // =========================================================================

    public static void SpawnSlash(Vector3 position, Quaternion rotation, Color color, float scale = 1f, float duration = 0.20f, float sweepSpeed = 420f)
    {
        var root = new GameObject("CombatSlashVfx");
        root.transform.SetPositionAndRotation(position, rotation);
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitSlash(color, scale, duration, sweepSpeed);
    }

    public static void SpawnHitBurst(Vector3 position, Color color, float scale = 0.65f, float duration = 0.22f)
    {
        var root = new GameObject("CombatHitBurst");
        root.transform.position = position;
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitHitBurst(color, scale, duration);
    }

    public static void SpawnFinisherShockwave(Vector3 position, Color color, float radius = 2.6f, float duration = 0.30f)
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

    public static void SpawnDashAfterimage(Transform characterRoot, Color color, float lifetime = 0.26f)
    {
        if (characterRoot == null) return;

        var root = new GameObject("DashAfterimageVfx");
        root.transform.SetPositionAndRotation(characterRoot.position, characterRoot.rotation);
        var vfx = root.AddComponent<CombatSlashVfx>();
        vfx.InitAfterimage(characterRoot, color, lifetime);
    }

    // =========================================================================
    // EFFECT INITIALIZERS
    // =========================================================================

    private void InitSlash(Color color, float scale, float duration, float sweepSpeed)
    {
        _mode = EffectMode.Slash;
        _duration = Mathf.Max(0.08f, duration);
        _sweepSpeed = sweepSpeed * 0.58f;
        _baseColor = ClampColor(color);
        _startAlpha = 0.88f;

        Material outerMat = CreateTransparentUnlitMaterial(_baseColor, 0.72f);
        Mesh outerMesh = BuildCrescentRibbonMesh(24, 0.56f, 1.38f, 155f);
        AttachMeshObject("SlashOuterArc", outerMesh, outerMat, Vector3.zero, Quaternion.identity);

        Color coreColor = Color.Lerp(_baseColor, Color.white, 0.65f);
        Material coreMat = CreateTransparentUnlitMaterial(coreColor, 0.94f);
        Mesh coreMesh = BuildCrescentRibbonMesh(20, 1.06f, 1.40f, 148f);
        AttachMeshObject("SlashCoreEdge", coreMesh, coreMat, new Vector3(0f, 0.01f, 0f), Quaternion.identity);

        SpawnSparkNeedles(coreColor, 12, 4.8f * scale, 0.36f * scale, 0.032f * scale, directionalBackward: false, arcMode: true);
        AddFlashLight(_baseColor, 1.25f * scale, 4.0f * scale);

        _startScale = Vector3.one * (scale * 0.78f);
        _endScale = Vector3.one * (scale * 1.24f);
        transform.localScale = _startScale;
    }

    private void InitHitBurst(Color color, float scale, float duration)
    {
        _mode = EffectMode.HitBurst;
        _duration = Mathf.Max(0.10f, duration);
        _sweepSpeed = 120f;
        _baseColor = ClampColor(color);
        _startAlpha = 0.94f;

        Material ringMat = CreateTransparentUnlitMaterial(_baseColor, 0.80f);
        Mesh ringMesh = BuildRingMesh(24, 0.46f, 0.78f);
        Quaternion ringRot = Camera.main != null
            ? Quaternion.LookRotation(Camera.main.transform.forward) * Quaternion.Euler(90f, 0f, 0f)
            : Quaternion.Euler(90f, 0f, 0f);
        AttachMeshObject("HitRing", ringMesh, ringMat, Vector3.zero, ringRot);

        Color coreCol = Color.Lerp(_baseColor, Color.white, 0.72f);
        Material coreMat = CreateTransparentUnlitMaterial(coreCol, 0.95f);
        Mesh starMesh = BuildImpactFlashMesh();
        AttachMeshObject("HitCore", starMesh, coreMat, Vector3.zero, Random.rotation);

        SpawnSparkNeedles(coreCol, 14, 7.2f * scale, 0.38f * scale, 0.032f * scale, directionalBackward: false, arcMode: false);
        AddFlashLight(_baseColor, 1.5f * scale, 4.2f * scale);

        _startScale = Vector3.one * (scale * 0.35f);
        _endScale = Vector3.one * (scale * 1.62f);
        transform.localScale = _startScale;
    }

    private void InitShockwave(Color color, float radius, float duration)
    {
        _mode = EffectMode.Shockwave;
        _duration = Mathf.Max(0.14f, duration);
        _sweepSpeed = 65f;
        _baseColor = ClampColor(color);
        _startAlpha = 0.82f;

        Material ringMat = CreateTransparentUnlitMaterial(_baseColor, 0.75f);
        Mesh ringMesh = BuildRingMesh(32, 0.66f, 1.0f);
        AttachMeshObject("GroundWaveOuter", ringMesh, ringMat, new Vector3(0f, 0.08f, 0f), Quaternion.identity);

        Color innerCol = Color.Lerp(_baseColor, Color.white, 0.55f);
        Material innerMat = CreateTransparentUnlitMaterial(innerCol, 0.85f);
        Mesh innerMesh = BuildRingMesh(28, 0.86f, 0.98f);
        AttachMeshObject("GroundWaveInner", innerMesh, innerMat, new Vector3(0f, 0.10f, 0f), Quaternion.identity);

        SpawnSparkNeedles(innerCol, 14, 5.5f, 0.32f, 0.030f, directionalBackward: false, arcMode: false);
        AddFlashLight(_baseColor, 1.6f, radius * 2.0f);

        _startScale = Vector3.one * 0.35f;
        _endScale = Vector3.one * radius;
        transform.localScale = _startScale;
    }

    private void InitDashBurst(Color color)
    {
        _mode = EffectMode.DashBurst;
        _duration = 0.26f;
        _sweepSpeed = 0f;
        _baseColor = ClampColor(color);
        _startAlpha = 0.78f;

        Material ringMat = CreateTransparentUnlitMaterial(_baseColor, 0.70f);
        Mesh ringMesh = BuildRingMesh(28, 0.60f, 0.92f);
        AttachMeshObject("DashSonicRing", ringMesh, ringMat, Vector3.zero, Quaternion.Euler(90f, 0f, 0f));

        Color streakCol = Color.Lerp(_baseColor, Color.white, 0.50f);
        SpawnSparkNeedles(streakCol, 14, 9.0f, 0.62f, 0.026f, directionalBackward: true, arcMode: false);
        AddFlashLight(_baseColor, 1.25f, 3.8f);

        _startScale = new Vector3(0.45f, 0.45f, 0.45f);
        _endScale = new Vector3(1.68f, 1.68f, 1.25f);
        transform.localScale = _startScale;
    }

    private void InitAfterimage(Transform characterRoot, Color color, float lifetime)
    {
        _mode = EffectMode.Afterimage;
        _duration = Mathf.Max(0.10f, lifetime);
        _sweepSpeed = 0f;
        _baseColor = ClampColor(color);
        _startAlpha = 0.42f;

        Material ghostMat = CreateTransparentUnlitMaterial(_baseColor, _startAlpha);
        var renderers = characterRoot.GetComponentsInChildren<MeshRenderer>(false);
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null || !mr.enabled) continue;
            if (mr.name.StartsWith("HP_") || mr.name.Contains("GuardShield") || mr.name.Contains("Reticle"))
                continue;

            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            var clone = new GameObject("Ghost_" + mr.name);
            clone.transform.SetParent(transform, false);
            clone.transform.position = mr.transform.position;
            clone.transform.rotation = mr.transform.rotation;
            clone.transform.localScale = mr.transform.lossyScale;

            var cmf = clone.AddComponent<MeshFilter>();
            cmf.sharedMesh = mf.sharedMesh;
            var cmr = clone.AddComponent<MeshRenderer>();
            cmr.sharedMaterial = ghostMat;
            cmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cmr.receiveShadows = false;
        }

        _startScale = Vector3.one;
        _endScale = new Vector3(1.04f, 1.02f, 1.04f);
    }

    // =========================================================================
    // UPDATE & CLEANUP
    // =========================================================================

    private void Update()
    {
        float dt = Time.deltaTime;
        _elapsed += dt;
        float t = Mathf.Clamp01(_elapsed / _duration);
        float easeOut = 1f - (1f - t) * (1f - t);

        if (_mode == EffectMode.Afterimage)
        {
            transform.position += Vector3.up * (0.30f * dt);
            transform.localScale = Vector3.Lerp(_startScale, _endScale, easeOut);
        }
        else
        {
            transform.localScale = Vector3.Lerp(_startScale, _endScale, easeOut);
            if (Mathf.Abs(_sweepSpeed) > 0.01f)
                transform.Rotate(0f, _sweepSpeed * dt, 0f, Space.Self);
        }

        // Advance detached needle sparks cleanly
        float sparkScaleFactor = Mathf.Clamp01(1f - t * t);
        for (int i = 0; i < _sparks.Count; i++)
        {
            var s = _sparks[i];
            if (s.Transform == null) continue;
            s.Transform.localPosition += s.Velocity * dt;
            s.Velocity *= Mathf.Clamp01(1f - 3.5f * dt);
            s.Transform.localScale = new Vector3(
                s.BaseScale.x * sparkScaleFactor,
                s.BaseScale.y * sparkScaleFactor,
                s.BaseScale.z * (0.4f + 0.6f * sparkScaleFactor));
            _sparks[i] = s;
        }

        float fade = (1f - t) * (1f - t * 0.35f);
        for (int i = 0; i < _materials.Count; i++)
        {
            Material mat = _materials[i];
            if (mat == null) continue;
            Color faded = new Color(_baseColor.r, _baseColor.g, _baseColor.b, _startAlpha * fade);
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, faded);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, faded);
        }

        if (_flashLight != null)
            _flashLight.intensity = _lightPeakIntensity * Mathf.Pow(1f - t, 2f);

        if (_elapsed >= _duration)
            Destroy(gameObject);
    }

    private void OnDestroy()
    {
        for (int i = 0; i < _materials.Count; i++)
            if (_materials[i] != null) Destroy(_materials[i]);
        for (int i = 0; i < _meshes.Count; i++)
            if (_meshes[i] != null) Destroy(_meshes[i]);
    }

    // =========================================================================
    // PROCEDURAL MESH BUILDERS (100% URP-NATIVE, ZERO NaN)
    // =========================================================================

    private void SpawnSparkNeedles(Color color, int count, float speed, float length, float thickness, bool directionalBackward, bool arcMode)
    {
        Material sparkMat = CreateTransparentUnlitMaterial(color, 0.92f);
        Mesh needleMesh = BuildSparkNeedleMesh();
        _meshes.Add(needleMesh);

        for (int i = 0; i < count; i++)
        {
            Vector3 dir;
            Vector3 startPos;

            if (directionalBackward)
            {
                Vector2 jitter = Random.insideUnitCircle * 0.55f;
                startPos = new Vector3(jitter.x, jitter.y, Random.Range(-0.3f, 0.3f));
                dir = (Vector3.back + new Vector3(jitter.x * 0.35f, jitter.y * 0.35f, 0f)).normalized;
            }
            else if (arcMode)
            {
                float u = (i + 0.5f) / count;
                float angle = Mathf.Lerp(-72f, 72f, u) * Mathf.Deg2Rad;
                dir = new Vector3(Mathf.Sin(angle), Random.Range(-0.22f, 0.28f), Mathf.Cos(angle)).normalized;
                startPos = dir * Random.Range(0.75f, 1.25f);
            }
            else
            {
                dir = Random.onUnitSphere;
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
                startPos = dir * Random.Range(0.12f, 0.32f);
            }

            var go = new GameObject("Spark_" + i);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = startPos;
            go.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);
            Vector3 baseScale = new Vector3(thickness, thickness, length * Random.Range(0.65f, 1.25f));
            go.transform.localScale = baseScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = needleMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sparkMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _sparks.Add(new SparkNeedle
            {
                Transform = go.transform,
                Velocity = dir * (speed * Random.Range(0.55f, 1.15f)),
                BaseScale = baseScale
            });
        }
    }

    private void AttachMeshObject(string objName, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot)
    {
        _meshes.Add(mesh);
        var go = new GameObject(objName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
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

    private Material CreateTransparentUnlitMaterial(Color color, float alpha)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        Color c = new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
        if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, c);
        if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, c);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f); // Clean Alpha Blend (zero HDR bloom NaN)
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        _materials.Add(mat);
        return mat;
    }

    private static Color ClampColor(Color c)
    {
        return new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
    }

    private static Mesh BuildCrescentRibbonMesh(int segments, float innerRadius, float outerRadius, float arcDegrees)
    {
        int vertCount = (segments + 1) * 2;
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var tris = new int[segments * 6];

        float halfRad = arcDegrees * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float angle = Mathf.Lerp(-halfRad, halfRad, u);
            float taper = Mathf.Sin(u * Mathf.PI);
            float thickness = Mathf.Lerp(0.025f, outerRadius - innerRadius, Mathf.Pow(taper, 0.65f));
            float rOut = outerRadius;
            float rIn = Mathf.Max(0.05f, rOut - thickness);

            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);

            int vi = i * 2;
            verts[vi] = new Vector3(sin * rIn, 0f, cos * rIn);
            verts[vi + 1] = new Vector3(sin * rOut, 0f, cos * rOut);
            normals[vi] = Vector3.up;
            normals[vi + 1] = Vector3.up;
            uvs[vi] = new Vector2(u, 0f);
            uvs[vi + 1] = new Vector2(u, 1f);

            if (i < segments)
            {
                int ti = i * 6;
                tris[ti] = vi;
                tris[ti + 1] = vi + 1;
                tris[ti + 2] = vi + 3;
                tris[ti + 3] = vi;
                tris[ti + 4] = vi + 3;
                tris[ti + 5] = vi + 2;
            }
        }

        var mesh = new Mesh { name = "CrescentSlashMesh" };
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildRingMesh(int segments, float innerRadius, float outerRadius)
    {
        int vertCount = (segments + 1) * 2;
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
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
            normals[vi] = Vector3.up;
            normals[vi + 1] = Vector3.up;

            if (i < segments)
            {
                int ti = i * 6;
                tris[ti] = vi;
                tris[ti + 1] = vi + 1;
                tris[ti + 2] = vi + 3;
                tris[ti + 3] = vi;
                tris[ti + 4] = vi + 3;
                tris[ti + 5] = vi + 2;
            }
        }

        var mesh = new Mesh { name = "ShockwaveRingMesh" };
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildImpactFlashMesh()
    {
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var tris = new List<int>();

        System.Action<Vector3, Vector3, Vector3> AddBlade = (axis, side, norm) =>
        {
            int b = verts.Count;
            verts.Add(axis * 0.95f);
            verts.Add(side * 0.14f);
            verts.Add(-axis * 0.95f);
            verts.Add(-side * 0.14f);
            normals.Add(norm); normals.Add(norm); normals.Add(norm); normals.Add(norm);
            tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
            tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
        };

        AddBlade(Vector3.right, Vector3.up, Vector3.forward);
        AddBlade(Vector3.up, Vector3.forward, Vector3.right);
        AddBlade(Vector3.forward, Vector3.right, Vector3.up);

        var mesh = new Mesh { name = "ImpactStarMesh" };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildSparkNeedleMesh()
    {
        // Crisp 4-sided elongated diamond needle pointing along +Z
        var verts = new Vector3[]
        {
            new Vector3(0f, 0f, 0.5f),
            new Vector3(0.5f, 0f, 0f),
            new Vector3(0f, 0.5f, 0f),
            new Vector3(-0.5f, 0f, 0f),
            new Vector3(0f, -0.5f, 0f),
            new Vector3(0f, 0f, -0.5f)
        };
        var tris = new int[]
        {
            0, 1, 2,  0, 2, 3,  0, 3, 4,  0, 4, 1,
            5, 2, 1,  5, 3, 2,  5, 4, 3,  5, 1, 4
        };
        var mesh = new Mesh { name = "SparkNeedleMesh" };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
