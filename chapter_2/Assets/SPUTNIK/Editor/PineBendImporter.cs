using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sputnik.Editor
{
    // Baked Blender triangles in Unity metres, one mesh per material and movable group.
    [ScriptedImporter(6, "pinebend")]
    public sealed class PineBendImporter : ScriptedImporter
    {
        [Serializable] class MaterialTable { public Surface[] materials; }
        [Serializable] class Surface { public string name, texture; public Vector3 rgb; public float emit, metal, rough; public bool glass; }
        [Serializable] class Point { public Vector3 pos,forward,up; }
        [Serializable] class Part { public string name; public Vector3 pivot; }
        [Serializable] class Layout { public Vector3[] roadAxis; public Point[] route; public Vector3 dock; public Part[] rig; }
        const string SurfaceShader="Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader";
        static string ReadString(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
        // Unity must finish importing these assets before it imports the mesh bundle.
        static string[] GatherDependenciesFromSourceFile(string assetPath)
        {
            string directory=Path.GetDirectoryName(assetPath).Replace('\\','/')+"/";
            var dependencies=new HashSet<string>{SurfaceShader,directory+"MillerWoodland.bytes",directory+"PineBendLayout.json"};
            using var source=File.OpenRead(assetPath);
            using var gzip=new GZipStream(source,CompressionMode.Decompress);
            using var reader=new BinaryReader(gzip);
            if(Encoding.ASCII.GetString(reader.ReadBytes(4))!="PB02")return Array.Empty<string>();
            foreach(var surface in JsonUtility.FromJson<MaterialTable>(ReadString(reader)).materials)
                if(!string.IsNullOrEmpty(surface.texture))dependencies.Add(directory+surface.texture);
            var paths=new List<string>(dependencies);
            paths.Sort(StringComparer.Ordinal);
            return paths.ToArray();
        }
        public override void OnImportAsset(AssetImportContext ctx)
        {
            using var input = File.OpenRead(ctx.assetPath);
            using var unpack = new GZipStream(input, CompressionMode.Decompress);
            using var r = new BinaryReader(unpack);
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "PB02") throw new InvalidDataException("Unknown Pine Bend mesh format");
            var surfaces = JsonUtility.FromJson<MaterialTable>(ReadString(r)).materials;
            var materials = new Material[surfaces.Length];
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(SurfaceShader);
            for (int i=0; i<surfaces.Length; i++)
            {
                var s=surfaces[i];
                var m=new Material(shader) {name=s.name,enableInstancing=true};
                var c=new Color(s.rgb.x,s.rgb.y,s.rgb.z).gamma;
                if (!string.IsNullOrEmpty(s.texture))
                {
                    string path=Path.GetDirectoryName(ctx.assetPath).Replace('\\','/')+"/"+s.texture;
                    ctx.DependsOnArtifact(path);
                    var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    m.SetTexture("_BaseMap",tex);
                    if (s.emit>0) m.SetTexture("_EmissionMap",tex);
                    if (s.name=="Pine Bend | grocery lithography")
                    {
                        // Soft bounce from the aisle fluorescents on printed labels.
                        m.SetTexture("_EmissionMap",tex);
                        m.SetColor("_EmissionColor",Color.white*.19f);
                        m.EnableKeyword("_EMISSION");
                    }
                }
                m.SetColor("_BaseColor",c);m.SetFloat("_Metallic",s.metal);m.SetFloat("_Smoothness",1-s.rough);m.SetFloat("_Cull",0);
                if (s.emit>0) { m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",c*Mathf.Min(s.emit,1.8f)); }
                if (s.name=="Leaf sprays")
                {
                    m.SetFloat("_AlphaClip",1);m.SetFloat("_Cutoff",.42f);m.EnableKeyword("_ALPHATEST_ON");
                    m.SetOverrideTag("RenderType","TransparentCutout");m.renderQueue=2450;
                }
                if(s.name.StartsWith("Rain •"))
                {
                    m.SetFloat("_SmoothnessTextureChannel",1);m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                    m.SetFloat("_Smoothness",.9f);
                }
                if(s.glass)
                {
                    c.a=.055f;m.SetColor("_BaseColor",c);m.SetFloat("_Surface",1);m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);m.SetFloat("_ZWrite",0);
                    m.SetOverrideTag("RenderType","Transparent");m.renderQueue=3000;
                    m.SetFloat("_EnvironmentReflections",0);m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                    m.SetFloat("_SpecularHighlights",0);m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                }
                ctx.AddObjectToAsset("mat"+i,m);materials[i]=m;
            }
            var root=new GameObject("Pine Bend");var groups=new Dictionary<string,Transform>();
            Transform Section(string name)
            {
                var section=new GameObject(name).transform;section.SetParent(root.transform,false);return section;
            }
            var road=Section("Miller Road");var land=Section("Watershed");var canopy=Section("Forest sectors");
            var models=Section("Plant prototypes");models.gameObject.SetActive(false);
            int batches=r.ReadInt32();
            for(int j=0;j<batches;j++)
            {
                string key=ReadString(r);int mi=r.ReadInt32(),n=r.ReadInt32(),nix=r.ReadInt32();
                var vertices=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];
                for(int i=0;i<n;i++)
                {
                    vertices[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    normals[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                }
                var idx=new int[nix];for(int i=0;i<nix;i++)idx[i]=r.ReadInt32();
                var mesh=new Mesh {name=key+" "+surfaces[mi].name,indexFormat=n>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                mesh.vertices=vertices;mesh.normals=normals;if(!key.StartsWith("Woodland "))mesh.uv=uv;mesh.SetTriangles(idx,0,true);
                ctx.AddObjectToAsset("mesh"+j,mesh);
                if(!groups.TryGetValue(key,out var parent))
                {
                    parent=new GameObject(key).transform;
                    var section=key.StartsWith("Miller Road ")?road:key.StartsWith("Watershed ")?land:
                        key.StartsWith("Woodland ")?canopy:key.StartsWith("Plant ")?models:root.transform;
                    parent.SetParent(section,false);groups.Add(key,parent);
                }
                var part=new GameObject(surfaces[mi].name);part.transform.SetParent(parent,false);
                part.AddComponent<MeshFilter>().sharedMesh=mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial=materials[mi];
                if(parent.parent==land||(parent.parent==road&&(surfaces[mi].name.StartsWith("Rain •")||surfaces[mi].name.StartsWith("Moss •")||surfaces[mi].name.StartsWith("Crushed stone"))))
                    part.AddComponent<MeshCollider>().sharedMesh=mesh;
                else mesh.UploadMeshData(true);
            }
            string directory=Path.GetDirectoryName(ctx.assetPath).Replace('\\','/')+"/";
            string placements=directory+"MillerWoodland.bytes",layoutPath=directory+"PineBendLayout.json";
            ctx.DependsOnArtifact(placements);ctx.DependsOnArtifact(layoutPath);
            var woodland=root.AddComponent<MillerWoodland>();
            woodland.prototypes=models;woodland.canopy=canopy;woodland.placement=AssetDatabase.LoadAssetAtPath<TextAsset>(placements);
            var data=JsonUtility.FromJson<Layout>(AssetDatabase.LoadAssetAtPath<TextAsset>(layoutPath).text);
            var parked=data.route[data.route.Length-1];
            foreach(var part in data.rig)
            {
                var moving=groups["Movement "+part.name];
                moving.SetParent(groups["Volvo"],false);moving.localPosition=part.pivot;
            }
            groups["Volvo"].SetPositionAndRotation(parked.pos,Quaternion.LookRotation(parked.forward,parked.up));
            groups["Nozzle"].position=data.dock;
            var landmarks=Section("Route landmarks");
            void Landmark(string name,Vector3 position)
            {
                var mark=new GameObject(name).transform;mark.SetParent(landmarks,false);mark.localPosition=position;
            }
            Landmark("Road start",data.roadAxis[0]);Landmark("Chapter start",data.route[0].pos);
            Landmark("Pine Bend - km 5.014",parked.pos);Landmark("Road end",data.roadAxis[data.roadAxis.Length-1]);
            ctx.AddObjectToAsset("PineBend",root);ctx.SetMainObject(root);
        }
    }
}
