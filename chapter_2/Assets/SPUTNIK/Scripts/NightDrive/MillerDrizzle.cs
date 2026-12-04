using UnityEngine;
using UnityEngine.Rendering;

namespace Sputnik
{
    // One dynamic mesh for the headlight rain and the beads attached to the Volvo glass.
    public sealed class MillerDrizzle : MonoBehaviour
    {
        const int Air = 104, Glass = 38, Count = Air + Glass;
        struct Drop { public Vector3 position; public float seed, age, lifetime; }
        readonly Drop[] drops = new Drop[Count];
        readonly Vector3[] vertices = new Vector3[Count * 4];
        readonly Color32[] colors = new Color32[Count * 4];
        readonly System.Random noise = new System.Random(24091);
        Mesh mesh;
        Material ink;
        Vector3 last;
        float speed;

        float Range(float a, float b) => Mathf.Lerp(a, b, (float)noise.NextDouble());

        void Start()
        {
            last = transform.position;
            ink = new Material(Resources.Load<Shader>("MillerNight/PineBendOptics"));
            ink.mainTexture = Resources.Load<Texture2D>("MillerNight/DrizzleOptics");
            var r = gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = ink;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            mesh = new Mesh { name = "Miller Road drizzle" };
            mesh.MarkDynamic();
            var indices = new int[Count * 6];
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < Count; ++i)
            {
                int v = 4*i, t = 6*i;
                float u = i < Air ? 0f : .5f;
                uv[v] = new Vector2(u,0); uv[v+1] = new Vector2(u+.5f,0);
                uv[v+2] = new Vector2(u+.5f,1); uv[v+3] = new Vector2(u,1);
                indices[t]=v; indices[t+1]=v+2; indices[t+2]=v+1;
                indices[t+3]=v; indices[t+4]=v+3; indices[t+5]=v+2;
                ResetDrop(i,true);
            }
            mesh.vertices=vertices; mesh.uv=uv; mesh.triangles=indices;
            mesh.bounds=new Bounds(new Vector3(0,2,10),new Vector3(20,12,24));
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        }

        void ResetDrop(int i, bool scatter)
        {
            ref Drop d = ref drops[i];
            d.seed = Range(0,1);
            if (i < Air)
            {
                d.position = new Vector3(Range(-5.4f,5.4f), Range(.28f,4.7f), scatter ? Range(2,20) : Range(15,21));
                return;
            }
            float x = Mathf.Clamp(-.385f + (i%2==0 ? -1 : 1)*Range(.24f,.85f),-.66f,.66f);
            float h = Range(1.055f,1.31f);
            d.position = new Vector3(x,h,.603f-(h-1.04f)*1.01f-.036f*x*x);
            d.lifetime = Range(2.6f,7.5f);
            d.age = scatter ? Range(0,d.lifetime) : 0;
        }

        void LateUpdate()
        {
            float dt=Time.deltaTime;
            if(dt<=0) return;
            speed=Mathf.MoveTowards(speed,Mathf.Min(25,Vector3.Distance(last,transform.position)/dt),dt*35);
            last=transform.position;
            for(int i=0;i<Count;i++)
            {
                ref Drop d=ref drops[i];
                Vector3 p=d.position, w, h; Color c;
                if(i<Air)
                {
                    p += new Vector3(.20f,-1.3f-d.seed*.6f,-speed)*dt;
                    d.position=p;
                    if(p.z<1.6f||p.y<.12f) { ResetDrop(i,false); p=d.position; }
                    float beam=1-Mathf.SmoothStep(0,1,Mathf.Abs(Mathf.Abs(p.x)-.62f)/(.2f+.39f*p.z));
                    beam*=1-Mathf.SmoothStep(0,1,Mathf.Max(0,p.y-.72f)/(.15f+.21f*p.z));
                    float fade=Mathf.Clamp01((p.z-1.65f)*.7f)*Mathf.Clamp01((21-p.z)*.35f);
                    Vector3 travel=new Vector3(.20f,-1.4f,-speed);
                    h=travel*(.0028f+.0028f*d.seed);
                    // A streak near the optical axis still has a visible vertical component.
                    h.y-=.016f;
                    w=Vector3.right*(.0038f+p.z*.0007f);
                    c=new Color(.68f,.78f,.87f,beam*fade*(.28f+.42f*d.seed));
                }
                else
                {
                    d.age+=dt;
                    if(d.age>d.lifetime)ResetDrop(i,false);
                    p=d.position;
                    float slip=.018f*Mathf.Pow(d.age/d.lifetime,2);
                    p+=new Vector3(0,-slip,slip);
                    float radius=.0011f+.0023f*d.seed;
                    w=Vector3.right*radius; h=new Vector3(0,radius,-radius);
                    float fade=Mathf.Clamp01(d.age*3f)*Mathf.Clamp01((d.lifetime-d.age)*2.5f);
                    c=new Color(.75f,.85f,.91f,fade*(.27f+.30f*d.seed));
                }
                int j=4*i;
                vertices[j]=p-w-h;vertices[j+1]=p+w-h;vertices[j+2]=p+w+h;vertices[j+3]=p-w+h;
                colors[j]=colors[j+1]=colors[j+2]=colors[j+3]=(Color32)c;
            }
            mesh.vertices=vertices;mesh.colors32=colors;
        }

        void OnDestroy()
        {
            if(mesh) Destroy(mesh);
            if(ink) Destroy(ink);
        }
    }
}
