using System;
using UnityEngine;

namespace Sputnik
{
    // Single monotonic game clock. Starts on the first player input, freezes on pause.
    // Sam's message arrives exactly 120 s of game time after the first input.
    public class GameClock : MonoBehaviour
    {
        public static GameClock I { get; private set; }

        public float samMessageAt = 120f;
        [Tooltip("Test speed-up. Ignored in non-development builds.")]
        public float debugSpeed = 1f;
        [Tooltip("House time at the first input, minutes after midnight (23:40).")]
        public float startMinutes = 23 * 60 + 40;

        public bool Started { get; private set; }
        public double Elapsed { get; private set; }
        public bool SamMessageSent { get; private set; }
        public event Action SamMessage;

        void Awake() { I = this; }
        void OnDestroy() { if (I == this) I = null; }

        public void NotifyInput() { Started = true; }

        public float Speed => Debug.isDebugBuild ? Mathf.Max(1f, debugSpeed) : 1f;

        void Update()
        {
            if (!Started || (GameState.I != null && GameState.I.Paused)) return;
            Elapsed += Time.deltaTime * Speed;
            if (!SamMessageSent && Elapsed >= samMessageAt)
            {
                SamMessageSent = true;
                SamMessage?.Invoke();
            }
        }

        public string HouseTime
        {
            get
            {
                double m = startMinutes + Elapsed / 60.0;
                int h = (int)(m / 60) % 24, mm = (int)m % 60;
                return $"{h:00}:{mm:00}";
            }
        }
    }
}
