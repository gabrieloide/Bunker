using System.Collections;
using Unity.Entities;
using UnityEngine;

// Placed prefab of the Air Strike card: flies from the bunker to the chosen drop point,
// patrols a wide zone around it as a long-range mobile tower, then flies home and disappears.
public class AirAttackManager : MonoBehaviour, ICardConfigurable
{
    const string PlaneSortingLayer = "Entity";
    const int PlaneSortingOrder = 10;
    const int ShadowSortingOrder = -1;
    const float ShadowOffsetY = -0.7f;

    [SerializeField] Sfx PlaneSound = Sfx.PlaneFlyby;
    [SerializeField] GameObject PlaneGO;
    [SerializeField] GameObject ShadowPlaneGO;

    AirStrikeCardDefinition definition;
    GameObject activePlane;
    Entity hoveringEntity;

    public void Configure(CardDefinition card) => definition = card as AirStrikeCardDefinition;

    void Start()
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

        yield return AirSupportPatrol.FlyTo(activePlane.transform, site, definition.flySpeed);
        if (activePlane == null)
        {
            Destroy(gameObject);
            yield break;
        }

        var bridge = SimulationBridge.Instance;
        hoveringEntity = bridge != null ? bridge.StartHovering(definition, activePlane, site) : Entity.Null;
        yield return AirSupportPatrol.Patrol(bridge, hoveringEntity, activePlane.transform, definition, site);
        ReleaseHovering(bridge);

        if (activePlane != null)
        {
            yield return AirSupportPatrol.FlyTo(activePlane.transform, home, definition.flySpeed);
            if (activePlane != null)
                Destroy(activePlane);
        }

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
        if (activePlane != null)
            Destroy(activePlane);
    }
}
