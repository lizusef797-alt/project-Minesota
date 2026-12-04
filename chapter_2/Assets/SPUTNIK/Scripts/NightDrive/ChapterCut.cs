using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Sputnik
{
    // A cutscene signal can call FinishCutscene once its outgoing shot is ready to cut.
    // The destination is assigned when that chapter is ready to ship.
    public sealed class ChapterCut : MonoBehaviour
    {
        [SerializeField] string nextScene;
        public void FinishCutscene()
        {
            if(!string.IsNullOrWhiteSpace(nextScene))ChapterHandoff.Begin(nextScene);
        }
    }
}
