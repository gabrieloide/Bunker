// Air support, queued during preparation and launched when the wave starts: drop it on any cell
// (path and scenery included) and the plane flies out of the bunker, patrols a wide zone around
// that cell with long-range fire, then flies home.
public class AirAttackCard : Card
{
    AirStrikeCardDefinition Strike => definition as AirStrikeCardDefinition;

    // It flies off, so it doesn't hold the cell
    protected override bool OccupiesCell => false;
    protected override bool InTerritory => true;
    protected override bool HasObstacleBelow()
    {
        if (!PlacementGrid.Available) return false;
        var cell = FootprintCell();
        return !PlacementGrid.HasGround(cell) && !PlacementGrid.IsPath(cell);
    }
    // The ring shows the wide patrol zone
    protected override float PlacedRange => Strike != null ? Strike.patrolRadius : 0f;

    protected override void CardBehaviour()
    {
        AirSupportQueue.Enqueue(definition, DropOrigin);
    }
}
