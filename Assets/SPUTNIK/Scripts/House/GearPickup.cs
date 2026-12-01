using UnityEngine;

namespace Sputnik
{
    // Touch target of a stage-5 pickup (car keys, compass). All logic lives in HouseGearUp.
    public class GearPickup : Interactable
    {
        public HouseGearUp gear;
        public HouseGearUp.Item item;

        public override string Prompt => gear != null ? gear.PromptFor(item) : null;
        public override bool CanInteract => gear != null && gear.CanTake(item);
        public override void Interact(PlayerController player) { if (gear != null) gear.Take(item); }
    }
}
