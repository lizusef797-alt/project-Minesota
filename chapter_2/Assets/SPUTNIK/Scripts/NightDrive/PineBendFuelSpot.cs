namespace Sputnik
{
    public sealed class PineBendFuelSpot : Interactable
    {
        public PineBendNight station;
        public bool tank;
        public override string Prompt => station?station.Prompt(tank):null;
        public override bool CanInteract => !string.IsNullOrEmpty(Prompt);
        public override void Interact(PlayerController player) { if(CanInteract)station.Use(tank,player); }
    }
}
