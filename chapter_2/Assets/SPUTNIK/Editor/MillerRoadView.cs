using System;
using UnityEditor;
using UnityEngine;

namespace Sputnik.Editor
{
    public static class MillerRoadView
    {
        const string Menu="SPUTNIK/Глава 2/Показать всю трассу";
        [Serializable] class Survey { public Vector3[] roadAxis; }
        static Hash128 surveyRevision;
        static Vector3[] axis;

        static Vector3[] Axis(PineBendNight chapter)
        {
            var revision=AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(chapter.routeData));
            if(axis==null||surveyRevision!=revision)
            {
                axis=JsonUtility.FromJson<Survey>(chapter.routeData.text).roadAxis;
                surveyRevision=revision;
            }
            return axis;
        }
        [MenuItem(Menu,true)]
        static bool CanFrame() => !Application.isPlaying&&UnityEngine.SceneManagement.SceneManager.GetActiveScene().path==PineBendSceneBuilder.ScenePath;

        [MenuItem(Menu)]
        public static void Frame()
        {
            var chapter=UnityEngine.Object.FindFirstObjectByType<PineBendNight>();
            if(!chapter)return;
            var points=Axis(chapter);var site=chapter.site;
            var bounds=new Bounds(site.TransformPoint(points[0]),Vector3.zero);
            foreach(var p in points)bounds.Encapsulate(site.TransformPoint(p));
            var view=SceneView.lastActiveSceneView?SceneView.lastActiveSceneView:EditorWindow.GetWindow<SceneView>();
            Selection.activeGameObject=chapter.gameObject;
            view.orthographic=true;
            view.LookAtDirect(bounds.center,Quaternion.LookRotation(Vector3.down,Vector3.left),bounds.extents.magnitude*1.08f);
            view.drawGizmos=true;view.Focus();view.Repaint();
        }

        [DrawGizmo(GizmoType.Selected)]
        static void Draw(PineBendNight chapter,GizmoType gizmo)
        {
            if(!chapter.site||!chapter.routeData)return;
            var points=Axis(chapter);
            using(new Handles.DrawingScope(new Color(1f,.72f,.30f),chapter.site.localToWorldMatrix))
            {
                var old=Handles.zTest;Handles.zTest=UnityEngine.Rendering.CompareFunction.Always;
                Handles.DrawAAPolyLine(2f,points);
                foreach(Transform mark in chapter.site.Find("Route landmarks"))
                    Handles.Label(mark.localPosition,mark.name);
                Handles.zTest=old;
            }
        }
    }
}
