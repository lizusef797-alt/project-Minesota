using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Sputnik
{
    // Things carried in hand (the shovel; the mug, plate and sandwich in the kitchen) are drawn by a URP overlay camera on their own layer: after the world and
    // on a cleared depth buffer, so they never sink into walls, doors or the car.
    // The overlay camera runs only while something is held. For that time post-processing moves from the main camera
    // to the overlay (URP applies it once, on the last camera of a stack), so the picture looks the same.
    [RequireComponent(typeof(Camera))]
    public class HeldItemView : MonoBehaviour
    {
        public const int Layer = 29;             // unnamed layer, like PcDesktop.Layer (30)

        Camera main, overlay;
        UniversalAdditionalCameraData mainData, overlayData;
        bool mainPost;
        readonly Dictionary<GameObject, Dictionary<Transform, int>> held = new Dictionary<GameObject, Dictionary<Transform, int>>();

        public bool OverlayOn => overlay && overlay.enabled;
        public Camera Overlay => overlay;
        public int HeldCount => held.Count;

        // Draw 'go' and its children over the world (on == true) or put them back into the world (on == false).
        public static void Hold(Camera cam, GameObject go, bool on)
        {
            if (!cam || !go) return;
            var v = cam.GetComponent<HeldItemView>();
            if (!v) { if (!on) return; v = cam.gameObject.AddComponent<HeldItemView>(); }
            v.Set(go, on);
        }

        void Awake()
        {
            main = GetComponent<Camera>();
            mainData = main.GetUniversalAdditionalCameraData();
            mainPost = mainData.renderPostProcessing;
            main.cullingMask &= ~(1 << Layer);

            var go = new GameObject("HeldItemCamera");
            go.transform.SetParent(transform, false);
            overlay = go.AddComponent<Camera>();
            overlay.cullingMask = 1 << Layer;
            overlay.nearClipPlane = 0.01f; overlay.farClipPlane = 4f;
            overlay.fieldOfView = main.fieldOfView;
            overlay.allowHDR = main.allowHDR; overlay.allowMSAA = main.allowMSAA;
            overlay.useOcclusionCulling = false;
            overlayData = overlay.GetUniversalAdditionalCameraData();
            overlayData.renderType = CameraRenderType.Overlay;
            overlayData.renderShadows = false;
            overlayData.requiresColorOption = CameraOverrideOption.Off;
            overlayData.requiresDepthOption = CameraOverrideOption.Off;
            overlayData.volumeLayerMask = mainData.volumeLayerMask;
            overlayData.antialiasing = mainData.antialiasing;
            overlayData.dithering = mainData.dithering;
            overlayData.stopNaN = mainData.stopNaN;
            overlayData.renderPostProcessing = false;
            overlay.enabled = false;
            mainData.cameraStack.Add(overlay);
        }

        void OnDestroy()
        {
            if (mainData != null && overlay) mainData.cameraStack.Remove(overlay);
            if (mainData != null) mainData.renderPostProcessing = mainPost;
        }

        void Set(GameObject go, bool on)
        {
            if (on && !held.ContainsKey(go))
            {
                var layers = new Dictionary<Transform, int>();
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) { layers[t] = t.gameObject.layer; t.gameObject.layer = Layer; }
                held[go] = layers;
            }
            else if (!on)
            {
                Dictionary<Transform, int> layers;
                if (held.TryGetValue(go, out layers))
                {
                    // children that left while held get their own layer back; ones that arrived take the root's
                    int rootLayer = layers.ContainsKey(go.transform) ? layers[go.transform] : 0;
                    foreach (var kv in layers) if (kv.Key && kv.Key.gameObject.layer == Layer) kv.Key.gameObject.layer = kv.Value;
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                        if (t.gameObject.layer == Layer && !layers.ContainsKey(t)) t.gameObject.layer = rootLayer;
                    held.Remove(go);
                }
            }
            bool any = held.Count > 0;
            overlay.enabled = any;
            overlayData.renderPostProcessing = any && mainPost;
            mainData.renderPostProcessing = mainPost && !any;
        }

        void LateUpdate()
        {
            if (overlay.enabled) overlay.fieldOfView = main.fieldOfView;     // the run FOV kick
        }
    }
}
