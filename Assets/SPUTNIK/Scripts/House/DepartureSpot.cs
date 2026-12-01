using UnityEngine;

namespace Sputnik
{
    // Touch target of step 6 (shovel, cargo floor, driver's seat). All logic lives in HouseDeparture.
    public class DepartureSpot : Interactable
    {
        public HouseDeparture dep;
        public HouseDeparture.Spot spot;

        public override string Prompt => dep != null ? dep.PromptFor(spot) : null;
        public override bool CanInteract => dep != null && dep.CanUse(spot);
        public override void Interact(PlayerController player) { if (dep != null) dep.Use(spot); }
    }
}
