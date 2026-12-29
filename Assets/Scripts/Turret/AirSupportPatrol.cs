using System.Collections;
using Unity.Entities;
using UnityEngine;

// Shared flight and zone-patrol movement for air support units (Helicopter, Air Strike).
public static class AirSupportPatrol
{
    public static IEnumerator FlyTo(Transform unit, Vector3 target, float speed)
    {
        if (unit == null)
            yield break;

        target.z = unit.position.z;
        Face(unit, target.x - unit.position.x);
        float moveSpeed = Mathf.Max(0.1f, speed);
        while (unit != null && (unit.position - target).sqrMagnitude > 1e-4f)
        {
            unit.position = Vector3.MoveTowards(unit.position, target, moveSpeed * Time.deltaTime);
            yield return null;
        }
    }

    public static IEnumerator Patrol(
        SimulationBridge bridge,
        Entity entity,
        Transform unit,
        AirSupportCardDefinition def,
        Vector3 site)
    {
        float end = Time.time + def.hoverTime;
        Vector3 waypoint = site;
        while (Time.time < end && unit != null)
        {
            Vector3 position = unit.position;
            if (SimulationBridge.TryGetNearestEnemy(site, def.patrolRadius, position, out Vector3 enemy))
                waypoint = new Vector3(enemy.x, enemy.y, position.z);
            else if ((position - waypoint).sqrMagnitude < 0.04f)
                waypoint = site + (Vector3)(Random.insideUnitCircle * def.patrolRadius);

            Face(unit, waypoint.x - position.x);
            position = Vector3.MoveTowards(position, waypoint, def.patrolSpeed * Time.deltaTime);
            unit.position = position;
            if (bridge != null)
                bridge.MoveHovering(entity, position);
            yield return null;
        }
    }

    // Same convention as allies and builders: the art faces right, negative x scale faces left
    public static void Face(Transform unit, float dx)
    {
        if (unit == null || Mathf.Abs(dx) < 1e-4f)
            return;
        var scale = unit.localScale;
        scale.x = Mathf.Abs(scale.x) * (dx < 0f ? -1f : 1f);
        unit.localScale = scale;
    }
}
