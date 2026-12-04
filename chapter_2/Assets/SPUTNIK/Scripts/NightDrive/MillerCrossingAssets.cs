using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Sputnik
{
    // One chapter-local reference to the original skinned FBX, its gallop and the two cabin sounds.
    public sealed class MillerCrossingAssets : ScriptableObject
    {
        public GameObject stag;
        public AnimationClip gallop;
        public AudioClip tires, impact;
    }

    sealed class MillerStagCrossing
    {
        public const float CrossingTime = 32.75f;
        const float Enter = 28.95f, Prompt = 31.10f, Deadline = 31.94f, Contact = 32.61f, Clear = 35.8f;
        enum Beat { Waiting, Watching, Choosing, Swerving, Missed, Finished }
        Beat beat;
        readonly MillerCrossingAssets assets;
        readonly GameObject stag;
        readonly Vector3 center, right, forward;
        readonly AudioSource sound;
        readonly PineBendNight story;
        readonly RectTransform timer;
        readonly Button action;
        readonly PointerRelay press;
        readonly Transform vehicle;
        readonly List<Material> hideMaterials = new List<Material>(4);
        double inputDeadline;
        float now, pressedAt;

        public bool Focused => beat != Beat.Waiting && beat != Beat.Finished;
        public bool Hit => beat == Beat.Missed && now >= Contact;

        public MillerStagCrossing(PineBendNight chapter, Transform car, Vector3 contact, Quaternion road)
        {
            story = chapter;
            vehicle = car;
            center = contact; right = road * Vector3.right; forward = road * Vector3.forward;
            assets = Resources.Load<MillerCrossingAssets>("MillerNight/StagCrossing");
            stag = Object.Instantiate(assets.stag, chapter.site);
            stag.name = "Miller Road crossing stag";
            var hideShader=Resources.Load<Shader>("MillerNight/MillerDeer");
            foreach(var skin in stag.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var original=skin.sharedMaterial;
                var ink=new Material(hideShader) {name=original.name+" at night"};
                ink.SetTexture("_BaseMap",original.GetTexture("_BaseMap"));
                var tint=skin.name=="Stag_Eyes" ? new Color(.22f,.23f,.16f) :
                    skin.name=="Stag_Antlers" ? new Color(.88f,.84f,.72f) : new Color(.94f,.87f,.80f);
                ink.SetColor("_Tint",tint);
                skin.sharedMaterial=ink;
                hideMaterials.Add(ink);
            }
            stag.SetActive(false);
            var speaker = new GameObject("Wet tire slip and cabin impact");
            speaker.transform.SetParent(car, false);
            sound = speaker.AddComponent<AudioSource>();
            sound.playOnAwake = false; sound.spatialBlend = 0;
            var button = MobileControls.I.transform.Find("MobileHUD/SafeArea/Action");
            action = button.GetComponent<Button>();
            press = button.gameObject.AddComponent<PointerRelay>();
            press.down = OnPress;
            var strip = new GameObject("Evasion time", typeof(RectTransform), typeof(Image));
            timer = (RectTransform)strip.transform;
            timer.SetParent(button, false);
            timer.anchorMin = new Vector2(.08f,.08f); timer.anchorMax = new Vector2(.92f,.12f);
            timer.offsetMin = timer.offsetMax = Vector2.zero;
            var bar = strip.GetComponent<Image>(); bar.color = new Color(1,.73f,.29f);
            bar.raycastTarget = false; strip.SetActive(false);
        }

        static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,t));

        public float TravelRate(float t) =>
            1f - .54f * Ease(30,31.12f,t) * (1f - Ease(33.25f,35.65f,t));

        public void Advance(float t)
        {
            now = t;
            if (beat == Beat.Finished || t < Enter) return;
            if (beat == Beat.Waiting)
            {
                beat = Beat.Watching;
                GameState.I.SetMode(PlayMode.Interface); // Also closes and temporarily stows the phone.
                MobileControls.I.ShowCrosshair(false);
                MobileControls.I.ShowLook(false);
                MobileControls.I.SetSecondary(null,null);
                stag.SetActive(true);
            }
            if (beat == Beat.Watching && t >= Prompt)
            {
                beat = Beat.Choosing;
                inputDeadline = Time.timeAsDouble + (Deadline-t)/TravelRate(t);
                MobileControls.I.SetAction("Объехать", OnActionKey);
                timer.gameObject.SetActive(true);
            }
            if (beat == Beat.Choosing)
            {
                timer.anchorMax = new Vector2(Mathf.Lerp(.92f,.08f,Mathf.InverseLerp(Prompt,Deadline,t)),.12f);
                if (t >= Deadline)
                {
                    beat = Beat.Missed;
                    HidePrompt();
                    sound.PlayOneShot(assets.tires,.60f);
                }
            }

            // Cross from the opposite verge. After the near miss the stag bounds off the right shoulder.
            float side = SideAt(t);
            PoseStag(side,Ease(30.79f,30.89f,t));

            if (beat == Beat.Swerving && t >= Clear)
            {
                beat = Beat.Finished;
                Object.Destroy(stag);
                GameState.I.SetMode(PlayMode.Seated);
                MobileControls.I.ShowCrosshair(true);
                MobileControls.I.ShowLook(true);
                story.GetComponent<PineBendRadio>().RefreshControl();
            }
        }

        float SideAt(float t)
        {
            float side=(t-CrossingTime)*(t<CrossingTime ? 3.40f : 5.15f);
            side-=1.55f*(1-Ease(30.78f,31.42f,t));
            if(beat==Beat.Missed) side+=1.55f*Ease(Deadline,Contact,t);
            return side;
        }

        void PoseStag(float side,float verge)
        {
            Vector3 at=center+right*side+forward*(side*.10f);
            if(Physics.Raycast(at+Vector3.up*3f,Vector3.down,out var floor,7f,~(1<<2),QueryTriggerInteraction.Ignore)
                && !floor.collider.transform.IsChildOf(vehicle)) at.y=floor.point.y;
            stag.transform.SetPositionAndRotation(at,Quaternion.LookRotation(-(right+forward*.10f),Vector3.up));
            assets.gallop.SampleAnimation(stag,Mathf.Repeat((side+15f)/2.75f,1f)*assets.gallop.length);
            var lamp=vehicle.TransformPoint(new Vector3(0,.66f,1.98f));
            foreach(var ink in hideMaterials)
            {
                ink.SetVector("_LampOrigin",lamp); ink.SetVector("_LampForward",vehicle.forward);
                ink.SetFloat("_Verge",verge);
            }
        }

        public void Dispose()
        {
            foreach(var ink in hideMaterials) Object.Destroy(ink);
            hideMaterials.Clear();
        }

        void OnPress(PointerEventData contact)
        {
            if(contact.button==PointerEventData.InputButton.Left && action.IsActive() && action.IsInteractable())
                Evade();
        }

        // The shared HUD sends both E and Button.onClick through this callback.
        // Touch has its own pointer-down path; lifting a finger cannot start a manoeuvre.
        void OnActionKey()
        {
            if(Keyboard.current!=null && Keyboard.current.eKey.wasPressedThisFrame) Evade();
        }

        void Evade()
        {
            if (beat != Beat.Choosing || GameState.I.Paused || now >= Deadline || Time.timeAsDouble>=inputDeadline) return;
            pressedAt = now;
            beat = Beat.Swerving;
            HidePrompt();
            sound.PlayOneShot(assets.tires,.80f);
        }

        void HidePrompt()
        {
            MobileControls.I.SetAction(null,null);
            press.enabled=false;
            timer.gameObject.SetActive(false);
        }

        float LaneOffset(float t)
        {
            if (beat != Beat.Swerving) return 0;
            return -3.2f * Ease(pressedAt,32.59f,t) * (1f - Ease(33.18f,35.44f,t));
        }

        public void Steer(float t, float speed, ref Vector3 position, ref Quaternion rotation, ref float steering)
        {
            if(beat==Beat.Missed)
            {
                float skid=Ease(Deadline,Contact,t);
                position-=rotation*Vector3.right*(.65f*skid);
                rotation*=Quaternion.Euler(1.2f*skid,-13*skid,2.4f*skid);
                steering-=16*skid;
                return;
            }
            if (beat != Beat.Swerving) return;
            const float dt=.03f;
            float offset = LaneOffset(t);
            float slope = (LaneOffset(t+dt)-LaneOffset(t-dt))/(2*dt);
            float bend = (LaneOffset(t+dt)-2*offset+LaneOffset(t-dt))/(dt*dt);
            float heading = Mathf.Atan2(slope, speed)*Mathf.Rad2Deg;
            float steer = Mathf.Atan2(2.64f*bend, speed*speed)*Mathf.Rad2Deg;
            position += rotation*Vector3.right*offset;
            rotation *= Quaternion.Euler(0,heading,Mathf.Clamp(-steer*.28f,-2.8f,2.8f));
            steering += Mathf.Clamp(steer,-22,22);
        }

        public IEnumerator Crash(Transform car)
        {
            HidePrompt();
            GameState.I.SetMode(PlayMode.Final);
            MobileControls.I.ShowHud(false);
            MobileControls.I.SetSecondary(null,null);
            var position = car.position; var rotation = car.rotation;
            Vector3 eye = car.InverseTransformPoint(story.view.transform.position);
            Quaternion gaze = Quaternion.Inverse(rotation)*story.view.transform.rotation;
            // This spruce is part of the authored woodland on the outside of the bend.
            Vector3 trunk=center-right*9.7f+forward*6.9f;
            Vector3 into=(forward*.54f-right*.84f).normalized;
            Vector3 stop=trunk-into*2.35f;
            if(Physics.Raycast(stop+Vector3.up*5f,Vector3.down,out var ground,10f,~(1<<2),QueryTriggerInteraction.Ignore))
                stop.y=ground.point.y+.025f;
            Vector3 a=position+car.forward*4.1f, b=stop-into*3.1f;
            float startSide=SideAt(now);
            const float slideSeconds=1.36f;
            for(float t=0;t<slideSeconds;t+=Time.deltaTime)
            {
                float u=t/slideSeconds,v=1-u;
                Vector3 p=v*v*v*position+3*v*v*u*a+3*v*u*u*b+u*u*u*stop;
                Vector3 heading=v*v*(a-position)+2*v*u*(b-a)+u*u*(stop-b);
                Quaternion body=Quaternion.LookRotation(heading,Vector3.up)*Quaternion.Euler(0,-8*Mathf.Sin(u*Mathf.PI),2.4f+2.6f*Mathf.Sin(u*Mathf.PI));
                car.SetPositionAndRotation(p,body);
                story.view.transform.SetPositionAndRotation(car.TransformPoint(eye),body*gaze*Quaternion.Euler(1,-2*u,-2*u));
                PoseStag(startSide+t*5.2f,1f);
                yield return null;
            }
            car.position=stop;
            sound.PlayOneShot(assets.impact,.93f);
            for(float t=0;t<.22f;t+=Time.deltaTime)
            {
                float kick=Mathf.Sin(t/.22f*Mathf.PI)*Mathf.Exp(-7*t);
                story.view.transform.SetPositionAndRotation(car.TransformPoint(eye+new Vector3(.035f,-.08f,.16f)*kick),
                    car.rotation*gaze*Quaternion.Euler(10*kick,0,-4*kick));
                yield return null;
            }
            PlayerPrefs.SetInt("sputnik.ending.MillerRoadCrash",1);
            PlayerPrefs.Save();
            var endings=story.GetComponent<Endings>();
            if(!endings) endings=story.gameObject.AddComponent<Endings>();
            endings.fadeSeconds=.43f;
            endings.ShowCard("Последний поворот","На мокрой дороге Volvo потерял управление.\nТы погиб в аварии на Миллер-роуд.");
            // The chapter-one cut card was framed for a title alone; allow the two-line epilogue to breathe.
            var title = (RectTransform)endings.transform.Find("EndingScreen/Head/Title");
            title.anchoredPosition = new Vector2(0,148);
            var buttons=endings.transform.Find("EndingScreen/Buttons");
            var restart=buttons.Find("Btn_Restart").GetComponent<Button>();
            var retry=Object.Instantiate(restart,buttons);
            retry.name="Btn_RetryStation";
            retry.onClick=new Button.ButtonClickedEvent();
            retry.onClick.AddListener(story.RetryFromStation);
            retry.GetComponentInChildren<Text>().text="Повторить с заправки";
            var primary=(RectTransform)retry.transform;
            primary.sizeDelta=new Vector2(620,108);
            primary.anchoredPosition=new Vector2(0,-185);
            ((RectTransform)retry.GetComponentInChildren<Text>().transform).sizeDelta=new Vector2(590,100);
            ((RectTransform)restart.transform).anchoredPosition=new Vector2(-220,-321);
            ((RectTransform)buttons.Find("Btn_Quit")).anchoredPosition=new Vector2(220,-321);
        }
    }
}
