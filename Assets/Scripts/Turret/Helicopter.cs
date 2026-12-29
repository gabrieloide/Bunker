using System.Collections;
using Unity.Entities;
using UnityEngine;

// Placed prefab of the helicopter card: flies from the bunker to the drop point, then patrols a zone
// around it as a shooting tower for the card's hover time, then flies home and disappears.
public class Helicopter : MonoBehaviour
{
    HelicopterCardDefinition definition;
    Entity hoveringEntity;

    public void Launch(HelicopterCardDefinition def, Vector3 home, Vector3 site)
    {
        definition = def;
        StartCoroutine(Run(home, site));
    }

    IEnumerator Run(Vector3 home, Vector3 site)
    {
        transform.position = home;
        yield return AirSupportPatrol.FlyTo(transform, site, definition.flySpeed);

        var bridge = SimulationBridge.Instance;
        hoveringEntity = bridge != null ? bridge.StartHovering(definition, gameObject, site) : Entity.Null;
        yield return AirSupportPatrol.Patrol(bridge, hoveringEntity, transform, definition, site);
        ReleaseHovering(bridge);

        yield return AirSupportPatrol.FlyTo(transform, home, definition.flySpeed);
        Destroy(gameObject);
    }

    void ReleaseHovering(SimulationBridge bridge)
    {
        if (hoveringEntity == Entity.Null)
            return;
        Entity toRelease = hoveringEntity;
        hoveringEntity = Entity.Null;
        if (bridge != null)
            bridge.StopHovering(toRelease);
    }

    void OnDestroy()
    {
        ReleaseHovering(SimulationBridge.Instance);
    }
}
