using UnityEngine;

namespace Sputnik
{
    // Looks through the crosshair while walking and offers the context action
    // for the nearest visible interactable within reach.
    // Trigger targets without a prompt (kitchen spots that are idle) are transparent;
    // the first solid collider that is not an active interactable blocks the view.
    public class Interactor : MonoBehaviour
    {
        public PlayerController player;
        public float reach = 2.2f;
        public float radius = 0.08f;
        public LayerMask mask = ~0;

        Interactable current;
        string shownPrompt;
        bool shownCan;
        readonly RaycastHit[] hits = new RaycastHit[24];

        public Interactable Current => current;

        void Update()
        {
            var gs = GameState.I; var mc = MobileControls.I;
            if (gs == null || mc == null) return;
            if (gs.Mode != PlayMode.Walking || gs.Paused || player.Busy) { Clear(); return; }

            var hit = Probe();
            string prompt = hit != null ? hit.Prompt : null;
            bool can = hit != null && hit.CanInteract;
            if (hit != current || prompt != shownPrompt || can != shownCan)
            {
                current = hit; shownPrompt = prompt; shownCan = can;
                if (hit != null && can) mc.SetAction(prompt, () => { if (current != null && current.CanInteract) current.Interact(player); });
                else if (hit != null) mc.SetAction(prompt, () => { });
                else mc.SetAction(null, null);
            }
        }

        // Interactable with a prompt that the crosshair points at most directly, or null.
        // Candidates are collected along a forgiving sphere cast up to the first solid
        // non-interactive collider; among them the one whose bounds centre lies closest
        // to the view line (relative to its size) wins, so small props next to each
        // other (mug / tea box / kettle) can be picked precisely on a phone screen.
        public Interactable Probe()
        {
            var cam = player.cam.transform;
            Vector3 o = cam.position, dir = cam.forward;
            int n = Physics.SphereCastNonAlloc(o, radius, dir, hits, reach, mask, QueryTriggerInteraction.Collide);
            for (int i = 1; i < n; i++)
            {
                var k = hits[i]; int j = i - 1;
                while (j >= 0 && hits[j].distance > k.distance) { hits[j + 1] = hits[j]; j--; }
                hits[j + 1] = k;
            }
            var self = player.transform;
            Interactable best = null; float bestScore = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(self)) continue;
                var it = c.GetComponentInParent<Interactable>();
                // HingedOpenable disables itself while idle, so 'enabled' is not checked
                bool usable = it != null && hits[i].distance <= it.maxDistance && !string.IsNullOrEmpty(it.Prompt);
                if (usable)
                {
                    var bd = c.bounds;
                    float t = Mathf.Max(0f, Vector3.Dot(bd.center - o, dir));
                    Vector3 p = o + dir * t;
                    float miss = Vector3.Distance(p, bd.ClosestPoint(p));
                    float off = Vector3.Distance(p, bd.center) / Mathf.Max(bd.extents.magnitude, 0.05f);
                    float score = miss / Mathf.Max(radius, 0.01f) + off;
                    if (score < bestScore) { bestScore = score; best = it; }
                }
                if (!c.isTrigger)
                {
                    // a solid prop only grazed by the sphere edge (chair back in front of
                    // the table) does not hide what the centre of the crosshair points at
                    if (usable) break;
                    RaycastHit rh;
                    if (c.Raycast(new Ray(o, dir), out rh, reach)) break;
                }
            }
            return best;
        }

        void Clear()
        {
            if (current == null && shownPrompt == null) return;
            current = null; shownPrompt = null; shownCan = false;
        }
    }
}
