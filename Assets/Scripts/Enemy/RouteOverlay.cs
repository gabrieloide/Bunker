using System.Collections.Generic;
using Bunker.Simulation;
using UnityEngine;

// Shows the player where everybody will walk: the enemy routes (allies walk them too, backwards). While the player drags a card
// they are chevrons moving towards the bunker inside a dark backing strip, with a ring on every enemy flag; otherwise a thin still dashed line,
// because both sides walk it and arrows towards the bunker would read as allies going the wrong way.
public class RouteOverlay : MonoBehaviour
{
    const string LineMaterialPath = "RouteLine";
    const string RingMaterialPath = "EnemyFlagRing";
    const string FlagPrefabPath = "EnemyFlagStand";
    const string SortingLayer = "Background";
    const int BackingSortingOrder = 10;
    const int InnerSortingOrder = 11;
    const float BackingHalfWidth = 0.1875f; // 3 art pixels
    const float InnerHalfWidth = 0.125f;    // 2 art pixels
    const float BackingDashHalfWidth = 2f;  // 2 art pixels so the dark backing frames 1px inner dashes
    const float SweepDuration = 0.35f;
    const float SweepCompleteDistance = 1e6f;

    // Two-layer monochrome palette matching AllyRoadOverlay
    static readonly Color BackingColor = new Color32(34, 35, 35, 255);
    static readonly Color InnerColor = new Color32(240, 246, 240, 255);
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int DashedId = Shader.PropertyToID("_Dashed");
    static readonly int LengthId = Shader.PropertyToID("_Length");
    static readonly int SpacingId = Shader.PropertyToID("_Spacing");
    static readonly int SpeedId = Shader.PropertyToID("_Speed");
    static readonly int DashHalfWidthId = Shader.PropertyToID("_DashHalfWidth");
    static readonly int SweepDistanceId = Shader.PropertyToID("_SweepDistance");

    GameObject visuals, rings, flagPrefab;
    MeshRenderer backingRenderer;
    MeshRenderer innerRenderer;
    MaterialPropertyBlock routeBlock;
    bool? planning;
    float maxRouteLength;
    float sweepElapsed;
    bool sweeping;
    Material lineMaterial;
    readonly List<Mesh> meshes = new List<Mesh>();

    public static RouteOverlay Create(IEnumerable<EnemyMovement> routes)
    {
        var overlay = new GameObject("RouteOverlay").AddComponent<RouteOverlay>();
        overlay.Build(routes);
        return overlay;
    }

    void Build(IEnumerable<EnemyMovement> routes)
    {
        lineMaterial = Resources.Load<Material>(LineMaterialPath);
        var ringMaterial = Resources.Load<Material>(RingMaterialPath);
        if (lineMaterial == null || ringMaterial == null)
        {
            Debug.LogError($"RouteOverlay: missing Resources/{LineMaterialPath} or Resources/{RingMaterialPath} material.");
            enabled = false;
            return;
        }

        flagPrefab = Resources.Load<GameObject>(FlagPrefabPath);
        visuals = new GameObject("Visuals");
        visuals.transform.SetParent(transform, false);
        rings = new GameObject("Rings");
        rings.transform.SetParent(visuals.transform, false);

        var backingMesh = CreateMeshObject(
            "EnemyRouteBacking", BackingColor, BackingSortingOrder,
            length: 16f, spacing: 8f, out backingRenderer, dashHalfWidth: BackingDashHalfWidth);
        var innerMesh = CreateMeshObject(
            "EnemyRoutes", InnerColor, InnerSortingOrder,
            length: 2f, spacing: 8f, out innerRenderer, speed: 6f);

        var routeList = new List<EnemyMovement>();
        if (routes != null)
        {
            foreach (var route in routes)
            {
                if (route == null) continue;
                routeList.Add(route);
                AddRings(route, ringMaterial);
            }
        }

        maxRouteLength = 0f;
        BuildRouteMesh(routeList, BackingHalfWidth, backingMesh);
        BuildRouteMesh(routeList, InnerHalfWidth, innerMesh);
    }

    void BuildRouteMesh(IReadOnlyList<EnemyMovement> routes, float halfWidth, Mesh targetMesh)
    {
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        for (int i = 0; i < routes.Count; i++)
        {
            var route = routes[i];
            var polyline = Polyline(route);
            RouteGeometry.AppendStrip(polyline, halfWidth, vertices, uvs, triangles);
            AppendForkLinks(route, polyline, halfWidth, vertices, uvs, triangles);
        }

        // Each strip's uv.x starts at 0 (main routes and fork links alike), so the sweep
        // finishes when it reaches the longest single strip's uv.x rather than their sum.
        for (int i = 0; i < uvs.Count; i++)
            if (uvs[i].x > maxRouteLength)
                maxRouteLength = uvs[i].x;

        Apply(targetMesh, vertices, uvs, triangles);
    }

    static List<Vector3> Polyline(EnemyMovement route)
    {
        var polyline = new List<Vector3>();
        foreach (var (position, _) in route.BuildRoute())
            polyline.Add(position);
        return polyline;
    }

    // From the last flag of a forking route to the first flag of each branch
    static void AppendForkLinks(EnemyMovement route, IReadOnlyList<Vector3> polyline, float halfWidth, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
    {
        if (!route.Forks || polyline.Count == 0) return;

        Vector3 fork = polyline[polyline.Count - 1];
        var link = new List<Vector3>();
        foreach (var branch in route.branches)
        {
            if (branch == null || branch.points == null || branch.points.Length == 0) continue;
            link.Clear();
            link.Add(fork);
            if (RouteGeometry.TryGetCorner(fork, branch.points[0], false, out Vector3 corner))
                link.Add(corner);
            link.Add(branch.points[0]);
            RouteGeometry.AppendStrip(link, halfWidth, vertices, uvs, triangles);
        }
    }

    void AddRings(EnemyMovement route, Material ringMaterial)
    {
        if (route.points == null) return;
        int ringCount = route.Forks ? route.points.Length : route.points.Length - 1; // the bunker is no flag
        for (int i = 0; i < ringCount; i++)
        {
            var ringObject = new GameObject("EnemyFlagRing", typeof(MeshFilter), typeof(MeshRenderer));
            ringObject.transform.SetParent(rings.transform, false);
            Vector3 position = route.points[i];
            position.z = 0f;
            ringObject.transform.position = position;

            var ring = ringObject.AddComponent<DottedRing>();
            ringObject.GetComponent<MeshRenderer>().sharedMaterial = ringMaterial;
            ring.SetColor(BackingColor);
            ring.SetRadius(route.flagRadius);

            // The white flag marks the enemy territory; the ring around it only shows while planning
            if (flagPrefab != null)
                Instantiate(flagPrefab, position, Quaternion.identity, transform);
        }
    }

    Mesh CreateMeshObject(
        string objectName, Color color, int sortingOrder, float length, float spacing,
        out MeshRenderer layerRenderer, float? speed = null, float? dashHalfWidth = null)
    {
        var meshObject = new GameObject(objectName, typeof(MeshFilter), typeof(MeshRenderer));
        meshObject.transform.SetParent(visuals.transform, false);

        var mesh = new Mesh { name = objectName };
        meshes.Add(mesh);
        meshObject.GetComponent<MeshFilter>().sharedMesh = mesh;

        layerRenderer = meshObject.GetComponent<MeshRenderer>();
        layerRenderer.sharedMaterial = lineMaterial;
        layerRenderer.sortingLayerName = SortingLayer;
        layerRenderer.sortingOrder = sortingOrder;
        layerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        layerRenderer.receiveShadows = false;

        var block = new MaterialPropertyBlock();
        block.SetColor(ColorId, color);
        block.SetFloat(LengthId, length);
        block.SetFloat(SpacingId, spacing);
        if (speed.HasValue)
            block.SetFloat(SpeedId, speed.Value);
        if (dashHalfWidth.HasValue)
            block.SetFloat(DashHalfWidthId, dashHalfWidth.Value);
        layerRenderer.SetPropertyBlock(block);
        return mesh;
    }

    static void Apply(Mesh mesh, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
    {
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
    }

    void Update()
    {
        if (visuals == null || backingRenderer == null || innerRenderer == null) return;
        bool plan = GameManager.instance != null && GameManager.instance.onDrag;
        if (planning != plan)
        {
            bool isInitial = !planning.HasValue;
            planning = plan;

            rings.SetActive(plan);
            float dashed = plan ? 0f : 1f;
            if (isInitial)
            {
                sweeping = false;
                SetLayerProperties(dashed, SweepCompleteDistance);
            }
            else
            {
                sweepElapsed = 0f;
                sweeping = true;
                SetLayerProperties(dashed, 0f);
            }
            return;
        }

        if (!sweeping) return;

        sweepElapsed += Time.unscaledDeltaTime;
        float t = SweepDuration > 0f ? Mathf.Clamp01(sweepElapsed / SweepDuration) : 1f;
        float distance = t >= 1f ? SweepCompleteDistance : Mathf.Lerp(0f, maxRouteLength, t);
        if (t >= 1f)
            sweeping = false;

        SetLayerProperties(null, distance);
    }

    void SetLayerProperties(float? dashed, float sweepDistance)
    {
        ApplyLayerProperties(backingRenderer, dashed, sweepDistance);
        ApplyLayerProperties(innerRenderer, dashed, sweepDistance);
    }

    void ApplyLayerProperties(MeshRenderer target, float? dashed, float sweepDistance)
    {
        if (target == null) return;
        routeBlock ??= new MaterialPropertyBlock();
        target.GetPropertyBlock(routeBlock);
        if (dashed.HasValue)
            routeBlock.SetFloat(DashedId, dashed.Value);
        routeBlock.SetFloat(SweepDistanceId, sweepDistance);
        target.SetPropertyBlock(routeBlock);
    }

    void OnDestroy()
    {
        foreach (var mesh in meshes)
            if (mesh != null) Destroy(mesh);
    }
}
