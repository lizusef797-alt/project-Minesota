using UnityEngine;

namespace Sputnik
{
    public abstract class Interactable : MonoBehaviour
    {
        public float maxDistance = 2.0f;
        public abstract string Prompt { get; }
        public virtual bool CanInteract => true;
        public abstract void Interact(PlayerController player);
    }
}
