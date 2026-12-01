using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sputnik
{
    // Input contexts of scene 01. Each mode isolates its own controls.
    public enum PlayMode { MiniGame, Seated, Walking, Interface, InCar, Final, Desktop }

    [DefaultExecutionOrder(-100)]
    public class GameState : MonoBehaviour
    {
        public static GameState I { get; private set; }

        [SerializeField] PlayMode startMode = PlayMode.MiniGame;
        public PlayMode Mode { get; private set; }
        public bool Paused { get; private set; }

        public event Action<PlayMode, PlayMode> ModeChanged;
        public event Action<bool> PauseChanged;

        void Awake()
        {
            I = this;
            Mode = startMode;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

        void OnDestroy() { if (I == this) I = null; }

        public void SetMode(PlayMode m)
        {
            if (m == Mode) return;
            var old = Mode;
            Mode = m;
            ModeChanged?.Invoke(old, m);
        }

        public void SetPaused(bool p)
        {
            if (p == Paused) return;
            if (p && Mode == PlayMode.Final) return;          // the ending screen has its own buttons
            Paused = p;
            Time.timeScale = p ? 0f : 1f;
            AudioListener.pause = p;
            PauseChanged?.Invoke(p);
        }

        // Android: going to background pauses the scene and its clocks.
        void OnApplicationPause(bool pause) { if (pause) SetPaused(true); }

        public void Restart()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
