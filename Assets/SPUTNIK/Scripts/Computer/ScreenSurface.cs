using System.Collections.Generic;
using UnityEngine;

namespace Sputnik
{
    // Geometry of the monitor's 16:9 display quad (PC_Monitor_Display_UV_16x9).
    // Maps phone-screen touches to display UV and finds a camera pose that frames
    // the display on any phone aspect ratio.
    public class ScreenSurface : MonoBehaviour
    {
        [SerializeField, HideInInspector] Vector3 p00, eu, ev;   // local space (baked in the editor: Android meshes are not readable): origin (uv 0,0) and full-range U / V edges
        [SerializeField, HideInInspector] bool ready;

        void Init()
        {
            if (ready) return;
            var m = GetComponent<MeshFilter>().sharedMesh;
            var v = m.vertices;
            var uv = new List<Vector2>();
            m.GetUVs(0, uv);
            int i00 = 0, i10 = 0, i01 = 0;
            for (int i = 0; i < uv.Count; i++)
            {
                if (uv[i].x + uv[i].y < uv[i00].x + uv[i00].y) i00 = i;
                if (uv[i].x - uv[i].y > uv[i10].x - uv[i10].y) i10 = i;
                if (uv[i].y - uv[i].x > uv[i01].y - uv[i01].x) i01 = i;
            }
            float du = Mathf.Max(1e-4f, uv[i10].x - uv[i00].x), dv = Mathf.Max(1e-4f, uv[i01].y - uv[i00].y);
            eu = (v[i10] - v[i00]) / du;
            ev = (v[i01] - v[i00]) / dv;
            p00 = v[i00] - eu * uv[i00].x - ev * uv[i00].y;
            ready = true;
        }

        // Re-reads the mesh (editor build time, before static batching) and stores the result.
        public void Bake() { ready = false; Init(); }

        public Vector3 Origin { get { Init(); return transform.TransformPoint(p00); } }
        public Vector3 U { get { Init(); return transform.TransformVector(eu); } }
        public Vector3 V { get { Init(); return transform.TransformVector(ev); } }
        public Vector3 Center => Origin + (U + V) * 0.5f;

        public Vector3 Normal(Vector3 viewer)
        {
            var n = Vector3.Cross(U, V).normalized;
            return Vector3.Dot(n, viewer - Center) < 0 ? -n : n;
        }

        // Intersects the touch ray with the display plane. Returns false if the plane is missed;
        // uv may lie outside 0..1 (useful for drags that leave the screen).
        public bool ScreenToUV(Camera cam, Vector2 screenPos, out Vector2 uv)
        {
            uv = default;
            var ray = cam.ScreenPointToRay(screenPos);
            var o = Origin; var u = U; var v = V;
            var n = Vector3.Cross(u, v);
            float den = Vector3.Dot(n, ray.direction);
            if (Mathf.Abs(den) < 1e-7f) return false;
            float t = Vector3.Dot(n, o - ray.origin) / den;
            if (t <= 0) return false;
            var d = ray.origin + ray.direction * t - o;
            float uu = Vector3.Dot(u, u), uvv = Vector3.Dot(u, v), vv = Vector3.Dot(v, v);
            float du = Vector3.Dot(d, u), dv = Vector3.Dot(d, v);
            float det = uu * vv - uvv * uvv;
            if (Mathf.Abs(det) < 1e-12f) return false;
            uv = new Vector2((du * vv - dv * uvv) / det, (dv * uu - du * uvv) / det);
            return true;
        }

        // Eye pose in front of the display so it fills `fill` of the limiting screen dimension.
        public Pose FramingPose(Camera cam, Vector3 viewerHint, float fill)
        {
            float w = U.magnitude, h = V.magnitude;
            float vt = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float ht = vt * Mathf.Max(0.5f, cam.aspect);
            float d = Mathf.Max(w / (2f * fill * ht), h / (2f * fill * vt));
            var n = Normal(viewerHint);
            return new Pose(Center + n * d, Quaternion.LookRotation(-n, Vector3.up));
        }
    }
}
