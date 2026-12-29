using System.Collections.Generic;
using Bunker.Simulation;
using UnityEngine;

// Renders player-built ally roads and the live monochrome drag preview using the project's
// black-and-white RouteLine material with a lateral lane offset so ally roads stay legible
// even when sharing terrain with enemy routes (solid dark backing + outward white chevrons).
public class AllyRoadOverlay : MonoBehaviour
{
    const string LineMaterialPath = "RouteLine";
    const string SortingLayer = "Background";
    const int BackingSortingOrder = 12;
    const int BuiltSortingOrder = 13;
    const int PreviewBackingSortingOrder = 14;
    const int PreviewSortingOrder = 15;
    const float LaneOffset = 0.14f;
    const float BackingHalfWidth = 0.1875f;
    const float InnerHalfWidth = 0.125f;
    const float BackingDashHalfWidth = 2f; // 2 art pixels so dark backing frames 1px white dashes in prep

    static readonly Color BackingColor = new Color32(34, 35, 35, 255);
    static readonly Color BuiltColor = new Color32(240, 246, 240, 255);
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int DashedId = Shader.PropertyToID("_Dashed");
    static readonly int LengthId = Shader.PropertyToID("_Length");
    static readonly int SpacingId = Shader.PropertyToID("_Spacing");
    static readonly int SpeedId = Shader.PropertyToID("_Speed");
    static readonly int DashHalfWidthId = Shader.PropertyToID("_DashHalfWidth");
    static readonly int SweepDistanceId = Shader.PropertyToID("_SweepDistance");
    static readonly int SweepByKeyId = Shader.PropertyToID("_SweepByKey");
    const float SweepDuration = 0.35f;
    const float SweepCompleteDistance = 1e6f;

    public static AllyRoadOverlay Instance { get; private set; }
    public bool ShowingArrows { get; private set; }

    Material lineMaterial;
    Mesh backingMesh;
    Mesh builtMesh;
    Mesh previewBackingMesh;
    Mesh previewMesh;
    MeshRenderer backingRenderer;
    MeshRenderer builtRenderer;
    GameObject previewObject;
    MaterialPropertyBlock sweepBlock;
    bool sweeping;
    bool wasPreparation = true;
    float sweepElapsed;
    float maxSweepKey;
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Vector2> uvs = new List<Vector2>();
    readonly List<int> triangles = new List<int>();
    readonly List<Vector3> polyline = new List<Vector3>();

    public static AllyRoadOverlay EnsureExists()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("AllyRoadOverlay");
        return go.AddComponent<AllyRoadOverlay>();
    }

    void Awake()
    {
        Instance = this;
        lineMaterial = Resources.Load<Material>(LineMaterialPath);
        if (lineMaterial == null)
        {
            Debug.LogError($"AllyRoadOverlay: missing Resources/{LineMaterialPath} material.");
            enabled = false;
            return;
        }

        backingMesh = CreateLayer(
            "BuiltAllyRoadBacking", BackingColor, BackingSortingOrder,
            length: 16f, spacing: 8f, out backingRenderer, dashHalfWidth: BackingDashHalfWidth);
        builtMesh = CreateLayer(
            "BuiltAllyRoads", BuiltColor, BuiltSortingOrder,
            length: 2f, spacing: 8f, out builtRenderer, speed: 6f);

        previewObject = new GameObject("AllyRoadPreviewRoot");
        previewObject.transform.SetParent(transform, false);
        previewBackingMesh = CreateLayer(
            "AllyRoadPreviewBacking", BackingColor, PreviewBackingSortingOrder,
            length: 16f, spacing: 8f, out _, out _, parent: previewObject.transform);
        previewMesh = CreateLayer(
            "AllyRoadPreview", BuiltColor, PreviewSortingOrder,
            length: 3f, spacing: 8f, out _, out _, speed: 10f, parent: previewObject.transform);
        previewObject.SetActive(false);

        AllyRoadNetwork.Changed += OnNetworkChanged;
        RebuildBuilt();
    }

    void OnDestroy()
    {
        AllyRoadNetwork.Changed -= OnNetworkChanged;
        if (Instance == this) Instance = null;
        if (backingMesh != null) Destroy(backingMesh);
        if (builtMesh != null) Destroy(builtMesh);
        if (previewBackingMesh != null) Destroy(previewBackingMesh);
        if (previewMesh != null) Destroy(previewMesh);
    }

    public void ShowPreview(Vector3Int anchorCell, IReadOnlyList<Vector3Int> plannedCells, float halfWidth = InnerHalfWidth)
    {
        if (previewMesh == null || previewBackingMesh == null || previewObject == null) return;
        if (plannedCells == null || plannedCells.Count == 0)
        {
            HidePreview();
            return;
        }

        polyline.Clear();
        polyline.Add(AllyRoadNetwork.CellToWorld(anchorCell));
        for (int i = 0; i < plannedCells.Count; i++)
            polyline.Add(AllyRoadNetwork.CellToWorld(plannedCells[i]));

        float previewInner = halfWidth > 0f ? Mathf.Min(halfWidth, InnerHalfWidth) : InnerHalfWidth;
        float previewBacking = previewInner + (BackingHalfWidth - InnerHalfWidth);

        BuildSinglePolylineMesh(previewBackingMesh, previewBacking);
        BuildSinglePolylineMesh(previewMesh, previewInner);
        previewObject.SetActive(true);
    }

    void BuildSinglePolylineMesh(Mesh targetMesh, float halfWidth)
    {
        vertices.Clear();
        uvs.Clear();
        triangles.Clear();
        RouteGeometry.AppendStrip(polyline, halfWidth, LaneOffset, vertices, uvs, triangles);
        ApplyMesh(targetMesh, vertices, uvs, triangles);
    }

    public void HidePreview()
    {
        if (previewObject != null && previewObject.activeSelf)
            previewObject.SetActive(false);
    }

    void Update()
    {
        bool isPrep = SimulationBridge.IsPreparationPhase;
        if (isPrep != wasPreparation)
        {
            wasPreparation = isPrep;
            if (isPrep)
            {
                sweeping = false;
                ShowingArrows = false;
                SetSweepProperties(0f, -1f);
                return;
            }

            sweepElapsed = 0f;
            sweeping = true;
            ShowingArrows = true;
            SetSweepProperties(0f, 0f);
            return;
        }

        if (!sweeping) return;

        sweepElapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(sweepElapsed / SweepDuration);
        float distance = t >= 1f ? SweepCompleteDistance : Mathf.Lerp(0f, maxSweepKey, t);
        if (t >= 1f)
            sweeping = false;

        SetSweepProperties(null, distance);
    }

    void OnNetworkChanged() => RebuildBuilt();

    void RebuildBuilt()
    {
        if (backingMesh == null || builtMesh == null) return;

        maxSweepKey = 0f;
        RebuildBuiltLayer(backingMesh, BackingHalfWidth);
        RebuildBuiltLayer(builtMesh, InnerHalfWidth);

        bool isPrep = SimulationBridge.IsPreparationPhase;
        wasPreparation = isPrep;
        ShowingArrows = !isPrep;
        sweeping = false;
        SetSweepProperties(0f, isPrep ? -1f : SweepCompleteDistance);
    }

    void RebuildBuiltLayer(Mesh mesh, float halfWidth)
    {
        vertices.Clear();
        uvs.Clear();
        triangles.Clear();

        var segments = AllyRoadNetwork.Segments;
        for (int s = 0; s < segments.Count; s++)
        {
            var seg = segments[s];
            if (seg.Count == 0) continue;

            // Connect from the nearest prior cell (bunker or earlier segment) toward the tip so chevrons point outward
            Vector3Int anchor = FindSegmentAnchor(seg[0], s);
            polyline.Clear();
            polyline.Add(AllyRoadNetwork.CellToWorld(anchor));
            for (int i = 0; i < seg.Count; i++)
                polyline.Add(AllyRoadNetwork.CellToWorld(seg[i]));

            RouteGeometry.AppendStrip(polyline, halfWidth, LaneOffset, vertices, uvs, triangles);
        }

        for (int i = 0; i < uvs.Count; i++)
            if (uvs[i].x > maxSweepKey)
                maxSweepKey = uvs[i].x;

        ApplyMesh(mesh, vertices, uvs, triangles);
    }

    void SetSweepProperties(float? sweepByKey, float sweepDistance)
    {
        ApplySweepToRenderer(backingRenderer, sweepByKey, sweepDistance);
        ApplySweepToRenderer(builtRenderer, sweepByKey, sweepDistance);
    }

    void ApplySweepToRenderer(MeshRenderer target, float? sweepByKey, float sweepDistance)
    {
        if (target == null) return;
        sweepBlock ??= new MaterialPropertyBlock();
        target.GetPropertyBlock(sweepBlock);
        if (sweepByKey.HasValue)
            sweepBlock.SetFloat(SweepByKeyId, sweepByKey.Value);
        sweepBlock.SetFloat(SweepDistanceId, sweepDistance);
        target.SetPropertyBlock(sweepBlock);
    }

    static Vector3Int FindSegmentAnchor(Vector3Int firstCell, int segmentIndex)
    {
        Vector3Int best = AllyRoadNetwork.BunkerCell;
        int bestDist = Manhattan(best, firstCell);
        var segments = AllyRoadNetwork.Segments;
        for (int s = 0; s < segmentIndex; s++)
        {
            var prev = segments[s];
            for (int i = 0; i < prev.Count; i++)
            {
                int d = Manhattan(prev[i], firstCell);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = prev[i];
                }
            }
        }
        return best;
    }

    static int Manhattan(Vector3Int a, Vector3Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);

    Mesh CreateLayer(
        string layerName, Color color, int order, float length, float spacing,
        out MeshRenderer layerRenderer, float? speed = null, float? dashHalfWidth = null)
    {
        return CreateLayer(layerName, color, order, length, spacing, out layerRenderer, out _, speed, dashHalfWidth, transform);
    }

    Mesh CreateLayer(
        string layerName, Color color, int order, float length, float spacing,
        out MeshRenderer layerRenderer, out GameObject layerObject,
        float? speed = null, float? dashHalfWidth = null, Transform parent = null)
    {
        layerObject = new GameObject(layerName, typeof(MeshFilter), typeof(MeshRenderer));
        layerObject.transform.SetParent(parent != null ? parent : transform, false);

        var mesh = new Mesh { name = layerName };
        layerObject.GetComponent<MeshFilter>().sharedMesh = mesh;

        layerRenderer = layerObject.GetComponent<MeshRenderer>();
        layerRenderer.sharedMaterial = lineMaterial;
        layerRenderer.sortingLayerName = SortingLayer;
        layerRenderer.sortingOrder = order;
        layerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        layerRenderer.receiveShadows = false;

        var block = new MaterialPropertyBlock();
        block.SetColor(ColorId, color);
        block.SetFloat(DashedId, 0f);
        block.SetFloat(LengthId, length);
        block.SetFloat(SpacingId, spacing);
        if (speed.HasValue)
            block.SetFloat(SpeedId, speed.Value);
        if (dashHalfWidth.HasValue)
            block.SetFloat(DashHalfWidthId, dashHalfWidth.Value);
        layerRenderer.SetPropertyBlock(block);
        return mesh;
    }

    static void ApplyMesh(Mesh mesh, List<Vector3> verts, List<Vector2> uvList, List<int> tris, List<Vector2> uv1List = null)
    {
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvList);
        if (uv1List != null)
            mesh.SetUVs(1, uv1List);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
    }
}
