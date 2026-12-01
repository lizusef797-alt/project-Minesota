using UnityEngine;

namespace Sputnik
{
    // Doors, fridge, microwave, cabinets. Axis and angle are baked from Blender data.
    public class HingedOpenable : Interactable
    {
        [Tooltip("World-space hinge axis (Unity space) at build time.")]
        public Vector3 worldAxis = Vector3.up;
        public float openAngle = -90f;
        [Tooltip("The scene transform shows the fully open pose.")]
        public bool startsOpen;
        public float speed = 140f;
        public string openLabel = "Открыть", closeLabel = "Закрыть";
        public bool locked;
        public string lockedLabel = "Заперто";

        Quaternion closedLocal;
        Vector3 localAxis;
        float angle, target;

        public bool IsOpen => target != 0f;
        public bool FullyOpen => Mathf.Approximately(angle, openAngle);

        void Awake()
        {
            closedLocal = transform.localRotation;
            localAxis = Quaternion.Inverse(transform.rotation) * worldAxis.normalized;
            if (startsOpen)
            {
                angle = target = openAngle;
                closedLocal *= Quaternion.AngleAxis(-openAngle, localAxis);
            }
        }

        public override string Prompt => locked ? lockedLabel : (IsOpen ? closeLabel : openLabel);
        public override bool CanInteract => !locked;
        public override void Interact(PlayerController p) => SetOpen(!IsOpen);
        public void SetOpen(bool open) { target = open ? openAngle : 0f; enabled = true; }

        void Update()
        {
            angle = Mathf.MoveTowards(angle, target, speed * Time.deltaTime);
            transform.localRotation = closedLocal * Quaternion.AngleAxis(angle, localAxis);
            if (Mathf.Approximately(angle, target)) enabled = false;
        }
    }
}
