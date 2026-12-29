using System.Collections;
using Unity.Entities;
using UnityEngine;

// Placed prefab of the Air Strike card: flies from the bunker to the chosen drop point,
// patrols a wide zone around it as a long-range mobile tower (chasing enemies inside the zone
// or patrolling around the site), then flies home and disappears.
public class AirAttackManager : TurretStats, ICardConfigurable
{
    const string PlaneSortingLayer = "Entity";
    const int PlaneSortingOrder = 10;
    const int ShadowSortingOrder = -1;
    const float ShadowOffsetY = -0.7f;

    [SerializeField] Sfx PlaneSound = Sfx.PlaneFlyby;
    [SerializeField] Sfx PlaneShoot = Sfx.PlaneShot;

    [SerializeField] GameObject BulletAA;
    [SerializeField] GameObject PlaneGO;
    [SerializeField] GameObject ShadowPlaneGO;

    [SerializeField] float offsetPlaneY;
    [SerializeField] float airPlaneSpeed;
    [SerializeField] private float distance;
    [SerializeField] private float threshold;

    AirStrikeCardDefinition definition;
    GameObject activePlane;
    Entity hoveringEntity;

    public void Configure(CardDefinition card) => definition = card as AirStrikeCardDefinition;

    private void Start()
    {
        if (definition == null)
        {
            Debug.LogWarning($"[AirAttackManager] {name} was spawned without an AirStrikeCardDefinition.", this);
            Destroy(gameObject);
            return;
        }
        if (PlaneGO == null)
        {
            Debug.LogWarning($"[AirAttackManager] {name} is missing PlaneGO.", this);
            Destroy(gameObject);
            return;
        }

        Vector3 site = new Vector3(transform.position.x, transform.position.y, 0f);
        Vector3 home = BuilderSquad.Instance != null
            ? new Vector3(BuilderSquad.Instance.transform.position.x, BuilderSquad.Instance.transform.position.y, 0f)
            : new Vector3(site.x - 15f, site.y, 0f);

        StartCoroutine(Run(home, site));
    }

    IEnumerator Run(Vector3 home, Vector3 site)
    {
        SoundBank.Play(PlaneSound);

        activePlane = Instantiate(PlaneGO, home, Quaternion.identity);
        if (activePlane.TryGetComponent<Rigidbody2D>(out var rb))
        {
            rb.linearVelocity = Vector2.zero;
            rb.simulated = false;
        }
        if (activePlane.TryGetComponent<SpriteRenderer>(out var planeSr))
        {
            planeSr.sortingLayerName = PlaneSortingLayer;
            planeSr.sortingOrder = PlaneSortingOrder;
        }
        if (ShadowPlaneGO != null)
        {
            var shadow = Instantiate(ShadowPlaneGO, activePlane.transform);
            shadow.transform.localPosition = new Vector3(0f, ShadowOffsetY, 0f);
            shadow.transform.localRotation = Quaternion.identity;
            if (shadow.TryGetComponent<SpriteRenderer>(out var shadowSr))
            {
                shadowSr.sortingLayerName = PlaneSortingLayer;
                shadowSr.sortingOrder = ShadowSortingOrder;
            }
        }

        yield return FlyTo(activePlane, site, definition.flySpeed);
        if (activePlane == null)
        {
            Destroy(gameObject);
            yield break;
        }

        var bridge = SimulationBridge.Instance;
        hoveringEntity = bridge != null ? bridge.StartHovering(definition, activePlane, site) : Entity.Null;
        yield return Patrol(bridge, hoveringEntity, activePlane, site);
        ReleaseHovering(bridge);

        if (activePlane != null)
        {
            yield return FlyTo(activePlane, home, definition.flySpeed);
            if (activePlane != null)
                Destroy(activePlane);
        }

        Destroy(gameObject);
    }

    IEnumerator Patrol(SimulationBridge bridge, Entity entity, GameObject plane, Vector3 site)
    {
        float end = Time.time + definition.hoverTime;
        Vector3 waypoint = site;
        while (Time.time < end && plane != null)
        {
            Vector3 position = plane.transform.position;
            if (SimulationBridge.TryGetNearestEnemy(site, definition.patrolRadius, position, out Vector3 enemy))
                waypoint = new Vector3(enemy.x, enemy.y, position.z);
            else if ((position - waypoint).sqrMagnitude < 0.04f)
                waypoint = site + (Vector3)(Random.insideUnitCircle * definition.patrolRadius);

            Face(plane, waypoint.x - position.x);
            position = Vector3.MoveTowards(position, waypoint, definition.patrolSpeed * Time.deltaTime);
            plane.transform.position = position;
            if (bridge != null)
                bridge.MoveHovering(entity, position);
            yield return null;
        }
    }

    static IEnumerator FlyTo(GameObject plane, Vector3 target, float speed)
    {
        if (plane == null)
            yield break;

        target.z = plane.transform.position.z;
        Face(plane, target.x - plane.transform.position.x);
        float moveSpeed = Mathf.Max(0.1f, speed);
        while (plane != null && (plane.transform.position - target).sqrMagnitude > 1e-4f)
        {
            plane.transform.position = Vector3.MoveTowards(plane.transform.position, target, moveSpeed * Time.deltaTime);
            yield return null;
        }
    }

    static void Face(GameObject plane, float dx)
    {
        if (plane == null || Mathf.Abs(dx) < 1e-4f)
            return;
        var scale = plane.transform.localScale;
        scale.x = Mathf.Abs(scale.x) * (dx < 0f ? -1f : 1f);
        plane.transform.localScale = scale;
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
        if (activePlane != null)
            Destroy(activePlane);
    }
}
