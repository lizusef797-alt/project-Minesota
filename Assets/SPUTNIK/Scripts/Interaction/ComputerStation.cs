using UnityEngine;

namespace Sputnik
{
    // The desk PC: sit back down and resume SHIFT END.
    public class ComputerStation : Interactable
    {
        public override string Prompt => "Сесть за ПК";
        public override void Interact(PlayerController p) => p.SitDown();
    }
}
