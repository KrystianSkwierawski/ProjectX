using Assets.Scripts.Areas.Hideout;
using UnityEngine;

namespace Assets.Scripts.Areas.Inventory.Mono
{
    public sealed class StashStation : MonoBehaviour
    {
        public const float InteractionDistance = 5f;

        public HideoutBuilding Building => GetComponentInParent<HideoutBuilding>();

        public bool IsAvailable
        {
            get
            {
                var building = Building;

                return building != null && building.BuildingId == HideoutBuildingEnum.Stash && building.IsComplete;
            }
        }

        public bool IsInRange(Transform player)
        {
            return Vector3.Distance(player.position, transform.position) <= InteractionDistance;
        }
    }
}
