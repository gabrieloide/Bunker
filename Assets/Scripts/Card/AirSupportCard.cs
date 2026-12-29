// Base card for queued air support units (Helicopter, Air Strike): snaps to the grid,
// shows the patrol radius ring while dragging, and enqueues launch at wave start.
public abstract class AirSupportCard : Card
{
    AirSupportCardDefinition AirSupport => definition as AirSupportCardDefinition;

    // It flies off, so it doesn't hold the cell
    protected override bool OccupiesCell => false;
    protected override bool InTerritory => true;

    protected override bool HasObstacleBelow()
    {
        if (!PlacementGrid.Available) return false;
        var cell = FootprintCell();
        return !PlacementGrid.HasGround(cell) && !PlacementGrid.IsPath(cell);
    }

    // The ring shows the patrol zone
    protected override float PlacedRange => AirSupport != null ? AirSupport.patrolRadius : 0f;

    protected override void CardBehaviour()
    {
        AirSupportQueue.Enqueue(definition, DropOrigin);
    }
}
