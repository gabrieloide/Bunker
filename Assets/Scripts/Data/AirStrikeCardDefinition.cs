using UnityEngine;

[CreateAssetMenu(fileName = "New Air Strike Card", menuName = "Bunker/Cards/Air Strike")]
public class AirStrikeCardDefinition : AirSupportCardDefinition
{
    public AirStrikeCardDefinition()
    {
        life = 55f;
        damage = 15f;
        bulletPen = 8f;
        fireRate = 1.5f;
        range = 6.5f;
        baseDamageMultiplier = 0.2f;
        patrolRadius = 5.5f;
        patrolSpeed = 4.5f;
        hoverTime = 8f;
        flySpeed = 9f;
    }
}
