namespace Sputnik
{
    public sealed class MillerDeparture : Interactable
    {
        public PineBendNight chapter;
        public override bool CanInteract => chapter&&chapter.State==PineBendNight.Phase.Complete;
        public override string Prompt => CanInteract?"Сесть за руль и продолжить путь":null;
        public override void Interact(PlayerController player)
        {
            if(CanInteract&&player==chapter.player)chapter.LeaveStation();
        }
    }
}
