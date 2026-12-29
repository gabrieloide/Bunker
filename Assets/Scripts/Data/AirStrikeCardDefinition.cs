using UnityEngine;

[CreateAssetMenu(fileName = "New Air Strike Card", menuName = "Bunker/Cards/Air Strike")]
public class AirStrikeCardDefinition : CardDefinition
{
    [Header("Air Strike")]
    [Tooltip("Enemies can shoot it down while it patrols")]
    [Min(1f)] public float life = 55f;
    [Min(0f)] public float damage = 15f;
    [Min(0f)] public float bulletPen = 8f;
    [Tooltip("Shots per second while patrolling")]
    [Min(0f)] public float fireRate = 1.5f;
    [Tooltip("Shooting range (wider than Helicopter)")]
    [Range(1f, 25f)] public float range = 6.5f;
    [Tooltip("Damage multiplier against the enemy base (0.2 = 20%), so it cannot solo it")]
    [Range(0f, 1f)] public float baseDamageMultiplier = 0.2f;
    [Tooltip("Radius of the zone it patrols around the drop point")]
    [Min(0.5f)] public float patrolRadius = 5.5f;
    [Tooltip("Flight speed while patrolling the zone")]
    [Min(0.1f)] public float patrolSpeed = 4.5f;
    [Tooltip("Seconds it patrols the zone before flying home")]
    [Min(0.5f)] public float hoverTime = 8f;
    [Tooltip("Flight speed to and from the drop point")]
    [Min(0.1f)] public float flySpeed = 9f;

    [HideInInspector] [Min(1)] public int shotCount = 5;
    [HideInInspector] [Min(0.02f)] public float shotInterval = 0.37f;
}
