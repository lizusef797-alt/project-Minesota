using UnityEngine;

namespace Sputnik
{
    // Scene 01 flow: maps each play mode to its touch layout and reacts to story events.
    public class SceneDirector : MonoBehaviour
    {
        public PlayerController player;
        public ShiftEndGame shiftEnd;

        void Start()
        {
            GameState.I.ModeChanged += (_, m) => Apply(m);
            GameClock.I.SamMessage += OnSamMessage;
            Apply(GameState.I.Mode);
            MobileControls.I.Toast("SHIFT END · джойстик — идти, свайп справа — поворот", 4f);
        }

        void Apply(PlayMode m)
        {
            var mc = MobileControls.I;
            mc.ShowStick(m == PlayMode.MiniGame || m == PlayMode.Walking);
            mc.ShowLook(m == PlayMode.MiniGame || m == PlayMode.Walking || m == PlayMode.Seated || m == PlayMode.InCar);
            mc.ShowFire(m == PlayMode.MiniGame);
            mc.ShowCrouch(m == PlayMode.Walking);
            mc.ShowCrosshair(m == PlayMode.Walking || m == PlayMode.InCar);   // in the car it aims at the radio, lights, glovebox
            mc.ShowScreenTouch(m == PlayMode.Desktop);
            switch (m)
            {
                case PlayMode.MiniGame:
                    mc.SetAction(null, null);
                    mc.SetSecondary("Свернуть игру", player.ExitGameToDesktop);
                    break;
                case PlayMode.Seated:
                    mc.SetAction("За компьютер", player.EnterDesktop);
                    mc.SetSecondary("Встать", player.StandUp);
                    break;
                case PlayMode.Desktop:
                    mc.SetAction(null, null);
                    mc.SetSecondary("Встать", player.StandUp);
                    break;
                case PlayMode.Walking:
                    mc.SetAction(null, null);
                    mc.SetSecondary(null, null);
                    break;
                default:
                    mc.SetAction(null, null);
                    mc.SetSecondary(null, null);
                    break;
            }
            if (shiftEnd) shiftEnd.SetActiveSession(m == PlayMode.MiniGame);
        }

        void OnSamMessage()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
            // Walking/Seated: the phone peeks with a banner; Desktop: the PC shows its own notification.
            if (PhoneUI.I == null || GameState.I.Mode == PlayMode.MiniGame)
                MobileControls.I.Toast("Сэм · 1 новое сообщение", 5f);
        }
    }
}
