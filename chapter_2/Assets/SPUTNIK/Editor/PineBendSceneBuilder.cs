using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Sputnik.Editor
{
    public static class PineBendSceneBuilder
    {
        public const string ScenePath="Assets/SPUTNIK/Scenes/S02_PineBend.unity";
        const string Models="Assets/SPUTNIK/Models/PineBend/";
        [MenuItem("SPUTNIK/Create Pine Bend scene")]
        public static void Build()
        {
            if(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))return;
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(Models+"Forecourt.pinebend");
            var data=AssetDatabase.LoadAssetAtPath<TextAsset>(Models+"PineBendLayout.json");
            if(!model || !data)throw new System.InvalidOperationException("Forecourt or route has not imported");
            var old=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var station=(GameObject)PrefabUtility.InstantiatePrefab(model,scene);
                var camGo=new GameObject("Driver view",typeof(Camera),typeof(AudioListener));
                camGo.tag="MainCamera";var cam=camGo.GetComponent<Camera>();cam.fieldOfView=64;cam.nearClipPlane=.065f;cam.farClipPlane=270;
                cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.030f,.044f,.070f);
                var player=new GameObject("Player",typeof(CharacterController),typeof(PlayerController)).GetComponent<PlayerController>();player.cam=cam;player.gameObject.layer=2;
                var sys=new GameObject("Pine Bend night shift",typeof(GameState),typeof(GameClock),typeof(MobileControls),typeof(Interactor));
                var inter=sys.GetComponent<Interactor>();inter.player=player;inter.mask=~(1<<2);
                var story=sys.AddComponent<PineBendNight>();story.site=station.transform;story.routeData=data;story.player=player;story.interactor=inter;story.clock=sys.GetComponent<GameClock>();story.view=cam;
                var light=new GameObject("Forest moon",typeof(Light)).GetComponent<Light>();light.type=LightType.Directional;light.color=new Color(.53f,.65f,.87f);light.intensity=.23f;light.transform.rotation=Quaternion.Euler(38,-40,0);
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.20f,.22f,.27f);
                RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogDensity=.012f;RenderSettings.fogColor=cam.backgroundColor;
                cam.transform.SetPositionAndRotation(new Vector3(20,1.8f,-8),Quaternion.LookRotation(new Vector3(8,0,9)));
                if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new System.IO.IOException(ScenePath);
                if(!EditorBuildSettings.scenes.Any(s=>s.path==ScenePath))
                    EditorBuildSettings.scenes=EditorBuildSettings.scenes.Concat(new[]{new EditorBuildSettingsScene(ScenePath,true)}).ToArray();
            }
            finally{SceneManager.SetActiveScene(old);EditorSceneManager.CloseScene(scene,true);}
        }
    }
}
