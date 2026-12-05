using System.Collections.Generic;
using UnityEngine;

// Builds a limited segment of player-designed ally road within FlagTerritory (outside EnemyTerritory).
// Shows a live monochrome preview of the planned grid tiles while dragging.
public class RoadCard : Card
{
    readonly List<Vector3Int> plannedCells = new List<Vector3Int>();
    readonly List<Vector3Int> committedCells = new List<Vector3Int>();
    Vector3Int plannedAnchor;
    bool hasValidPlan;
    bool hasCapturedPlan;

    int MaxTilesPerCard => definition is RoadCardDefinition road ? road.maxTilesPerCard : 5;
    float HalfWidth => definition is RoadCardDefinition road ? road.halfWidth : 0.16f;

    protected override bool SnapsToGrid => true;
    protected override bool OccupiesCell => false;
    protected override bool InTerritory => true;
    protected override bool HasObstacleBelow() => false;

    public override bool CanPlaceNow
    {
        get
        {
            if (!PlayableNow) return false;
            RefreshPlan();
            return hasValidPlan;
        }
    }

    protected override bool AllowPlacement() => CanPlaceNow;

    protected override void ShowPlacementFeedback(bool valid)
    {
        var overlay = AllyRoadOverlay.EnsureExists();
        if (valid && hasValidPlan)
        {
            overlay.ShowPreview(plannedAnchor, plannedCells, HalfWidth);
            PlacementCrossIndicator.Hide();
        }
        else
        {
            overlay.HidePreview();
            Vector3 crossPos = TryGetPreviewPosition(out Vector3 target) ? target : PointerWorld();
            PlacementCrossIndicator.Show(crossPos);
        }
    }

    protected override void HidePlacementFeedback()
    {
        if (AllyRoadOverlay.Instance != null)
            AllyRoadOverlay.Instance.HidePreview();
        base.HidePlacementFeedback();
    }

    protected override void OnDestroy()
    {
        if (AllyRoadOverlay.Instance != null)
            AllyRoadOverlay.Instance.HidePreview();
        base.OnDestroy();
    }

    protected override void OnPlacementAccepted()
    {
        if (!hasValidPlan || plannedCells.Count == 0)
            RefreshPlan();

        committedCells.Clear();
        hasCapturedPlan = hasValidPlan && plannedCells.Count > 0;
        if (hasCapturedPlan)
            committedCells.AddRange(plannedCells);
    }

    protected override void CardBehaviour()
    {
        List<Vector3Int> cellsToCommit;
        if (hasCapturedPlan)
        {
            cellsToCommit = new List<Vector3Int>(committedCells);
            committedCells.Clear();
            hasCapturedPlan = false;
        }
        else
        {
            RefreshPlan(DropOrigin);
            if (!hasValidPlan || plannedCells.Count == 0)
                return;
            cellsToCommit = new List<Vector3Int>(plannedCells);
        }

        if (cellsToCommit.Count == 0)
            return;

        CommitRoad(cellsToCommit);
    }

    void CommitRoad(List<Vector3Int> cellsToCommit)
    {
        if (!AllyRoadNetwork.CommitSegment(cellsToCommit))
            return;

        if (SimulationBridge.Instance != null)
            SimulationBridge.Instance.SyncAllyRoadPath();
    }

    void RefreshPlan() => RefreshPlan(PointerWorld());

    void RefreshPlan(Vector3 targetWorldPos)
    {
        if (!AllyRoadNetwork.Initialized)
        {
            Vector3 fallbackBunker = BuilderSquad.Instance != null ? BuilderSquad.Instance.transform.position : Vector3.zero;
            int maxTiles = LevelSetup.Current != null ? LevelSetup.Current.maxAllyRoadTiles : 12;
            AllyRoadNetwork.Initialize(fallbackBunker, maxTiles);
        }

        hasValidPlan = AllyRoadNetwork.TryPlanSegment(targetWorldPos, MaxTilesPerCard, out var cells, out plannedAnchor);
        plannedCells.Clear();
        if (hasValidPlan)
            plannedCells.AddRange(cells);
    }
}
