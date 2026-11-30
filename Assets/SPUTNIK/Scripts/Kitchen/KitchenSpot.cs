using UnityEngine;

namespace Sputnik
{
    // Touch target of the kitchen snack (trigger collider). All logic lives in KitchenSnack.
    public class KitchenSpot : Interactable
    {
        public KitchenSnack snack;
        public KitchenSnack.Spot id;

        public override string Prompt => snack != null ? snack.PromptFor(id) : null;
        public override bool CanInteract => snack != null && snack.CanUse(id);
        public override void Interact(PlayerController player) { if (snack != null) snack.Use(id); }
    }
}
