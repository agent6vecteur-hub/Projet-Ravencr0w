using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// High-complexity glowing plasma lance projectile fired by SupportCombat (Cami).
/// Features a high-poly tapered incandescent core, scrolling HDR plasma shroud,
/// dual counter-rotating orbital energy rings, dynamic volumetric TrailRenderer, and traveling point light.
/// </summary>
public sealed class SupportProjectile : MonoBehaviour
{
    private Vector3 _velocity;
    private float _damage;
    private float _knockbackForce;
    private float _lifetime;
    private Transform _ownerRoot;
    private LayerMask _enemyMask;
    private LayerMask _worldMask;
    private Color _color;
    private Action<float> _onEnemyHit;

    private readonly List<Material> _materials = new List<Material>(4);
    private readonly List<Mesh> _meshes = new List<Mesh>(4);
    private Transform _orbitalRingA;
    private Transform _orbitalRingB;
    private readonly Collider[] _overlapBuffer = new Collider[8];

    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
    private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
    private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");

    public static void Spawn(
        Vector3 origin,
        Vector3 direction,
        float speed,
        float damage,
        float knockbackForce,
        float maxRange,
        Transform ownerRoot,
        LayerMask enemyMask,
        Color color,
        Action<float> onEnemyHit = null)
    {
        var root = new GameObject("SupportPulseBolt");
        Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
        root.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(dir));

        var proj = root.AddComponent<SupportProjectile>();
        proj.Init(dir * speed, damage, knockbackForce, maxRange / Mathf.Max(1f, speed), ownerRoot, enemyMask, color, onEnemyHit);
    }

    private void Init(
        Vector3 velocity,
        float damage,
        float knockbackForce,
        float lifetime,
        Transform ownerRoot,
        LayerMask enemyMask,
        Color color,
        Action<float> onEnemyHit)
    {
        _velocity = velocity;
        _damage = damage;
        _knockbackForce = knockbackForce;
        _lifetime = Mathf.Clamp(lifetime, 0.25f, 3.0f);
        _ownerRoot = ownerRoot;
        _enemyMask = enemyMask.value != 0 ? enemyMask : ~0;
        _worldMask = LayerMask.GetMask("Default");
        _color = color;
        _onEnemyHit = onEnemyHit;

        Color hdrEdge = new Color(Mathf.Clamp01(color.r), Mathf.Clamp01(color.g), Mathf.Clamp01(color.b), 1f) * 2.6f;
        Color hdrCore = Color.Lerp(color, Color.white, 0.82f) * 3.6f;

        // 1. High-poly 24-segment tapered Plasma Spear Core
        Material coreMat = CreateEnergyMaterial(Color.white * 3.8f, hdrCore, 1.0f, 6f, new Vector2(0f, -8f), 0f);
        Mesh coreMesh = BuildTaperedLanceMesh(24, radius: 0.055f, frontLen: 0.42f, backLen: 0.65f);
        AttachVisual("PlasmaCoreLance", coreMesh, coreMat, Vector3.zero, Quaternion.identity);

        // 2. Outer translucent scrolling plasma shroud
        Material shroudMat = CreateEnergyMaterial(hdrCore * 0.8f, hdrEdge, 0.72f, 8f, new Vector2(2f, -12f), 1.8f);
        Mesh shroudMesh = BuildTaperedLanceMesh(24, radius: 0.135f, frontLen: 0.52f, backLen: 0.92f);
        AttachVisual("PlasmaOuterShroud", shroudMesh, shroudMat, Vector3.zero, Quaternion.identity);

        // 3. Dual counter-rotating orbital energy rings
        Material ringMat = CreateEnergyMaterial(Color.white * 3.0f, hdrEdge, 0.90f, 5f, new Vector2(6f, 0f), 0f);
        Mesh ringMesh = BuildOrbitRingMesh(32, 0.14f, 0.19f);
        _orbitalRingA = AttachVisual("OrbitRingA", ringMesh, ringMat, new Vector3(0f, 0f, -0.05f), Quaternion.Euler(75f, 0f, 0f));
        _orbitalRingB = AttachVisual("OrbitRingB", ringMesh, ringMat, new Vector3(0f, 0f, -0.22f), Quaternion.Euler(-75f, 0f, 45f));

        // 4. Volumetric HDR TrailRenderer tail
        var trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.16f;
        trail.minVertexDistance = 0.06f;
        trail.startWidth = 0.22f;
        trail.endWidth = 0.01f;
        trail.numCornerVertices = 4;
        trail.numCapVertices = 4;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        Material trailMat = CreateEnergyMaterial(hdrCore, hdrEdge, 0.85f, 6f, new Vector2(-10f, 0f), 0f);
        trail.sharedMaterial = trailMat;

        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 0.45f), new GradientColorKey(color * 0.5f, 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.55f, 0.45f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = grad;

        // 5. Traveling HDR Point Light
        var lightGo = new GameObject("BoltLight");
        lightGo.transform.SetParent(transform, false);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = 2.2f;
        l.range = 4.2f;
        l.shadows = LightShadows.None;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        _lifetime -= dt;
        if (_lifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        if (_orbitalRingA != null) _orbitalRingA.Rotate(0f, 540f * dt, 180f * dt, Space.Self);
        if (_orbitalRingB != null) _orbitalRingB.Rotate(0f, -620f * dt, -220f * dt, Space.Self);

        if (TryHitOverlappingEnemy())
            return;

        Vector3 step = _velocity * dt;
        float stepDist = step.magnitude;
        if (stepDist > 0.0001f)
        {
            Vector3 dir = step / stepDist;

            if (Physics.SphereCast(transform.position, 0.35f, dir, out RaycastHit enemyHit, stepDist, _enemyMask, QueryTriggerInteraction.Ignore))
            {
                if (TryDamageCollider(enemyHit.collider, enemyHit.point))
                    return;
            }

            if (Physics.SphereCast(transform.position, 0.10f, dir, out RaycastHit worldHit, stepDist, _worldMask, QueryTriggerInteraction.Ignore))
            {
                if (_ownerRoot == null || worldHit.transform.root != _ownerRoot)
                {
                    if (worldHit.collider.GetComponentInParent<PlayerHealth>() == null)
                    {
                        CombatSlashVfx.SpawnHitBurst(worldHit.point, _color, 0.55f, 0.18f);
                        Destroy(gameObject);
                        return;
                    }
                }
            }
        }

        transform.position += step;
    }

    private bool TryHitOverlappingEnemy()
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, 0.30f, _overlapBuffer, _enemyMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (TryDamageCollider(_overlapBuffer[i], transform.position))
                return true;
        }
        return false;
    }

    private bool TryDamageCollider(Collider col, Vector3 hitPoint)
    {
        if (col == null) return false;
        if (_ownerRoot != null && col.transform.root == _ownerRoot) return false;
        if (col.GetComponentInParent<PlayerHealth>() != null) return false;

        IDamageable target = col.GetComponentInParent<IDamageable>();
        if (target == null) return false;

        Vector3 kb = _velocity.normalized * _knockbackForce;
        target.TakeDamage(_damage, kb);
        _onEnemyHit?.Invoke(_damage);
        CombatSlashVfx.SpawnHitBurst(hitPoint, _color, 0.82f, 0.24f);
        Destroy(gameObject);
        return true;
    }

    private void OnDestroy()
    {
        for (int i = 0; i < _materials.Count; i++)
            if (_materials[i] != null) Destroy(_materials[i]);
        for (int i = 0; i < _meshes.Count; i++)
            if (_meshes[i] != null) Destroy(_meshes[i]);
    }

    private Transform AttachVisual(string nameStr, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot)
    {
        _meshes.Add(mesh);
        var go = new GameObject(nameStr);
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

    private Material CreateEnergyMaterial(Color coreCol, Color edgeCol, float alpha, float noiseScale, Vector2 scroll, float fresnel)
    {
        Shader shader = Shader.Find("Glitchborn/EnergyVfx") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var mat = new Material(shader);
        if (mat.HasProperty(CoreColorId)) mat.SetColor(CoreColorId, coreCol);
        if (mat.HasProperty(EdgeColorId)) mat.SetColor(EdgeColorId, edgeCol);
        if (mat.HasProperty(AlphaId)) mat.SetFloat(AlphaId, alpha);
        if (mat.HasProperty(NoiseScaleId)) mat.SetFloat(NoiseScaleId, noiseScale);
        if (mat.HasProperty(ScrollSpeedId)) mat.SetVector(ScrollSpeedId, new Vector4(scroll.x, scroll.y, 0f, 0f));
        if (mat.HasProperty(FresnelPowerId)) mat.SetFloat(FresnelPowerId, fresnel);
        _materials.Add(mat);
        return mat;
    }

    private static Mesh BuildTaperedLanceMesh(int slices, float radius, float frontLen, float backLen)
    {
        int vertCount = slices + 2;
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color[vertCount];
        var tris = new int[slices * 6];

        verts[0] = new Vector3(0f, 0f, frontLen);
        normals[0] = Vector3.forward;
        uvs[0] = new Vector2(0.5f, 1f);
        colors[0] = Color.white;

        verts[1] = new Vector3(0f, 0f, -backLen);
        normals[1] = Vector3.back;
        uvs[1] = new Vector2(0.5f, 0f);
        colors[1] = new Color(1f, 1f, 1f, 0.25f);

        for (int i = 0; i < slices; i++)
        {
            float ang = (i / (float)slices) * Mathf.PI * 2f;
            Vector3 n = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
            verts[i + 2] = n * radius;
            normals[i + 2] = n;
            uvs[i + 2] = new Vector2(i / (float)slices, 0.5f);
            colors[i + 2] = Color.white;

            int next = (i + 1) % slices + 2;
            int ti = i * 6;
            tris[ti] = 0; tris[ti + 1] = i + 2; tris[ti + 2] = next;
            tris[ti + 3] = 1; tris[ti + 4] = next; tris[ti + 5] = i + 2;
        }

        var mesh = new Mesh { name = "PlasmaLanceMesh" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildOrbitRingMesh(int segments, float innerR, float outerR)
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
            float s = Mathf.Sin(ang);
            float c = Mathf.Cos(ang);
            int vi = i * 2;
            verts[vi] = new Vector3(s * innerR, 0f, c * innerR);
            verts[vi + 1] = new Vector3(s * outerR, 0f, c * outerR);
            normals[vi] = normals[vi + 1] = Vector3.up;
            uvs[vi] = new Vector2(u, 0f); uvs[vi + 1] = new Vector2(u, 1f);
            colors[vi] = colors[vi + 1] = Color.white;

            if (i < segments)
            {
                int ti = i * 6;
                tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 3;
                tris[ti + 3] = vi; tris[ti + 4] = vi + 3; tris[ti + 5] = vi + 2;
            }
        }

        var mesh = new Mesh { name = "BoltOrbitRing" };
        mesh.vertices = verts; mesh.normals = normals; mesh.uv = uvs; mesh.colors = colors; mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }
}
