using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Sputnik
{
    public sealed class ChapterHandoff : MonoBehaviour
    {
        static ChapterHandoff active;
        CanvasGroup curtain;
        public static bool Busy => active;
        public static bool Begin(string destination)
        {
            if(active||string.IsNullOrWhiteSpace(destination)||!Application.CanStreamedLevelBeLoaded(destination))return false;
            var root=new GameObject("Chapter cut",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup),typeof(GraphicRaycaster));
            DontDestroyOnLoad(root);
            active=root.AddComponent<ChapterHandoff>();
            var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32766;
            active.curtain=root.GetComponent<CanvasGroup>();active.curtain.alpha=0;active.curtain.blocksRaycasts=true;
            var black=new GameObject("Black",typeof(RectTransform),typeof(Image));
            var rect=black.GetComponent<RectTransform>();rect.SetParent(root.transform,false);
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            black.GetComponent<Image>().color=Color.black;
            active.StartCoroutine(active.Cut(destination));
            return true;
        }

        IEnumerator Fade(float from,float to)
        {
            const float seconds=.25f;
            for(float t=0;t<seconds;t+=Time.unscaledDeltaTime)
            {
                curtain.alpha=Mathf.Lerp(from,to,t/seconds);
                yield return null;
            }
            curtain.alpha=to;
        }
        IEnumerator Cut(string destination)
        {
            yield return Fade(0,1);
            // Keep a frame of black on screen. The empty scene holds no references to either level.
            yield return null;
            var empty=SceneManager.CreateScene("Chapter handoff "+Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(empty);
            for(int i=SceneManager.sceneCount-1;i>=0;i--)
            {
                var old=SceneManager.GetSceneAt(i);
                if(old!=empty&&old.isLoaded)yield return SceneManager.UnloadSceneAsync(old,UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            }
            yield return null;
            GC.Collect();
            yield return Resources.UnloadUnusedAssets();
            yield return SceneManager.LoadSceneAsync(destination,LoadSceneMode.Single);
            yield return null;
            yield return Fade(1,0);
            Destroy(gameObject);
        }
        void OnDestroy(){if(active==this)active=null;}
    }
}
