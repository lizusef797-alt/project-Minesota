using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sputnik
{
    // The distant canopy is ordinary editable scene geometry. Close to each camera, render
    // the original Blender plants from their evaluated Geometry Nodes instance transforms.
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class MillerWoodland : MonoBehaviour
    {
        public TextAsset placement;
        public Transform prototypes;
        public Transform canopy;
        public int InstanceCount { get; private set; }
        public int CellCount => cells.Count;
        public int LastDetailedCells { get; private set; }

        sealed class Species
        {
            public int kind;
            public MeshFilter[] parts;
            public Material[] materials;
        }
        sealed class Batch
        {
            public Species species;
            public Matrix4x4[] poses;
        }
        sealed class Tile
        {
            public Bounds bounds;
            public MeshRenderer[] distant;
            public List<Batch> batches=new List<Batch>();
        }
        readonly List<Tile> cells=new List<Tile>();
        readonly List<MeshRenderer> hidden=new List<MeshRenderer>();
        readonly Plane[] planes=new Plane[6];
        Matrix4x4 placementMatrix;
        TextAsset loaded;

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering+=BeforeCamera;
            RenderPipelineManager.endCameraRendering+=AfterCamera;
        }
        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering-=BeforeCamera;
            RenderPipelineManager.endCameraRendering-=AfterCamera;
            RestoreCanopy();
            cells.Clear();loaded=null;
        }
        void RestoreCanopy()
        {
            foreach(var renderer in hidden)if(renderer)renderer.forceRenderingOff=false;
            hidden.Clear();
        }
        void AfterCamera(ScriptableRenderContext context,Camera camera) => RestoreCanopy();

        void ReadPlacement()
        {
            cells.Clear();InstanceCount=0;placementMatrix=transform.localToWorldMatrix;
            using var stream=new MemoryStream(placement.bytes,false);
            using var reader=new BinaryReader(stream);
            if(reader.ReadUInt32()!=0x3130574D)throw new InvalidDataException("Miller woodland placement");
            var species=new Species[reader.ReadInt32()];
            int count=reader.ReadInt32();
            for(int j=0;j<species.Length;j++)
            {
                var parts=prototypes.Find("Plant "+j).GetComponentsInChildren<MeshFilter>(true);
                var group=new Species{kind=reader.ReadInt32(),parts=parts,materials=new Material[parts.Length]};
                for(int p=0;p<parts.Length;p++)group.materials[p]=parts[p].GetComponent<MeshRenderer>().sharedMaterial;
                species[j]=group;
            }
            for(int i=0;i<count;i++)
            {
                int x=reader.ReadInt32(),z=reader.ReadInt32(),n=reader.ReadInt32();
                var proxy=canopy.Find("Woodland "+x+" "+z);
                var tile=new Tile{distant=proxy?proxy.GetComponentsInChildren<MeshRenderer>():Array.Empty<MeshRenderer>()};
                var poses=new Dictionary<int,List<Matrix4x4>>();
                for(int j=0;j<n;j++)
                {
                    int id=reader.ReadInt32();
                    var pos=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    var scale=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    var rotation=Quaternion.Euler(0,reader.ReadSingle(),0);
                    var centre=transform.TransformPoint(pos);
                    if(j==0)tile.bounds=new Bounds(centre,Vector3.zero);else tile.bounds.Encapsulate(centre);
                    if(!poses.TryGetValue(id,out var matrices))poses[id]=matrices=new List<Matrix4x4>();
                    matrices.Add(placementMatrix*Matrix4x4.TRS(pos,rotation,scale));
                }
                tile.bounds.Expand(new Vector3(22,56,22));
                foreach(var pair in poses)
                    for(int start=0;start<pair.Value.Count;start+=256)
                        tile.batches.Add(new Batch{species=species[pair.Key],poses=pair.Value.GetRange(start,Mathf.Min(256,pair.Value.Count-start)).ToArray()});
                cells.Add(tile);InstanceCount+=n;
            }
            loaded=placement;
        }
        void BeforeCamera(ScriptableRenderContext context,Camera cam)
        {
            if(!placement||!prototypes||!canopy||!gameObject.scene.IsValid()||!SystemInfo.supportsInstancing)return;
            if(cam.cameraType!=CameraType.Game&&cam.cameraType!=CameraType.SceneView)return;
            if(loaded!=placement||placementMatrix!=transform.localToWorldMatrix)ReadPlacement();
            GeometryUtility.CalculateFrustumPlanes(cam,planes);
            var position=cam.transform.position;LastDetailedCells=0;
            foreach(var tile in cells)
            {
                float distance=tile.bounds.SqrDistance(position);
                if(distance>180f*180f||!GeometryUtility.TestPlanesAABB(planes,tile.bounds))continue;
                foreach(var renderer in tile.distant)if(renderer){renderer.forceRenderingOff=true;hidden.Add(renderer);}
                LastDetailedCells++;
                foreach(var batch in tile.batches)
                {
                    if(batch.species.kind==2&&distance>75f*75f)continue;
                    for(int p=0;p<batch.species.parts.Length;p++)
                    {
                        var part=batch.species.parts[p];
                        var material=batch.species.materials[p];
                        if(!part || !material || !part.sharedMesh)
                        {
                            // A model reimport can replace the subassets between scene-view renders.
                            loaded=null;
                            continue;
                        }
                        var rp=new RenderParams(material){
                            camera=cam,worldBounds=tile.bounds,layer=gameObject.layer,
                            shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false};
                        Graphics.RenderMeshInstanced(rp,part.sharedMesh,0,batch.poses);
                    }
                }
            }
        }
    }
}
