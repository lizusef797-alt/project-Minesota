using UnityEngine;
using UnityEngine.UI;

namespace Sputnik
{
    [DefaultExecutionOrder(40)]
    [DisallowMultipleComponent]
    public sealed class PineBendRadio : MonoBehaviour
    {
        const string Assets = "PineBendRadio/";
        PineBendNight chapter;
        Transform car;
        AudioSource station, dial, road, bridge;
        AudioClip tuneIn, switchOff;
        AudioLowPassFilter speaker;
        Material screen;
        Texture2D face;
        bool powered, driving;
        internal bool StartPowered {get;set;} = true;
        internal bool Powered => station ? powered : StartPowered;
        Vector3 lastPosition;
        double programStart, tuneUntil;

        bool InCar => chapter.State == PineBendNight.Phase.Approach || chapter.State == PineBendNight.Phase.Departing;

        void Start()
        {
            chapter = GetComponent<PineBendNight>();
            car = chapter.site.Find("Volvo");
            lastPosition = car.position;
            var lcd = car.Find("Wagon radio LCD.001").GetComponent<Renderer>();
            var dashboard = lcd.localBounds.center;
            station = Source("Pine Bend FM", dashboard, true);
            speaker = station.gameObject.AddComponent<AudioLowPassFilter>();
            speaker.lowpassResonanceQ = 1;
            speaker.cutoffFrequency = 6800;
            station.clip = Resources.Load<AudioClip>(Assets + "NightShift");
            dial = Source("Tuner switch", dashboard, false);
            dial.volume = .58f;
            tuneIn = Resources.Load<AudioClip>(Assets + "TuneIn");
            switchOff = Resources.Load<AudioClip>(Assets + "SwitchOff");
            road = Source("Wet pavement", new Vector3(0, .35f, 0), true);
            road.clip = Resources.Load<AudioClip>(Assets + "WetPavement");
            road.spread = 155;
            road.volume = 0;
            bridge = Source("Pine Creek bridge deck", road.transform.localPosition, true);
            bridge.clip = Resources.Load<AudioClip>("MillerNight/BridgeDeck");
            bridge.spread = road.spread;
            bridge.volume = 0;
            screen = lcd.material;
            face = Resources.Load<Texture2D>(Assets + "Dial91");
            screen.EnableKeyword("_EMISSION");
            AddMusicCredits();
            driving = InCar;
            programStart = AudioSettings.dspTime + .42;
            SetPower(StartPowered);
        }

        AudioSource Source(string sourceName, Vector3 position, bool loop)
        {
            var mount = new GameObject(sourceName);
            mount.transform.SetParent(car, false);
            mount.transform.localPosition = position;
            var source = mount.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1.4f;
            source.maxDistance = 8;
            source.spread = 65;
            return source;
        }

        void Update()
        {
            if (GameState.I.Paused || Time.deltaTime <= 0) return;
            if (driving != InCar)
            {
                driving = InCar;
                RefreshControl();
            }

            float speed = Vector3.Distance(lastPosition, car.position) / Time.deltaTime;
            lastPosition = car.position;
            float speedFraction = driving ? Mathf.Clamp01(speed / 19f) : 0;
            float deck = chapter.BridgeDeckMix;
            bridge.volume = .39f * deck * speedFraction;
            if(bridge.volume>0 && !bridge.isPlaying)bridge.Play();
            if(bridge.volume==0 && bridge.isPlaying)bridge.Stop();
            float roadLevel = (.33f-.12f*deck) * speedFraction;
            road.volume = Mathf.MoveTowards(road.volume, roadLevel, Time.deltaTime * .55f);
            road.pitch = Mathf.Lerp(.85f, 1.03f, speedFraction);
            if (road.volume > 0 && !road.isPlaying) road.Play();
            if (road.volume == 0 && road.isPlaying) road.Stop();

            speaker.cutoffFrequency = Mathf.MoveTowards(speaker.cutoffFrequency, driving ? 6800 : 1250, 13000 * Time.deltaTime);
            float gain = powered && AudioSettings.dspTime >= tuneUntil ? (driving ? .78f : .28f) : 0;
            station.volume = Mathf.MoveTowards(station.volume, gain, 3f * Time.deltaTime);
        }

        void Toggle()
        {
            if (InCar && !GameState.I.Paused) SetPower(!powered);
        }

        void SetPower(bool on)
        {
            powered = on;
            station.Stop();
            station.volume = 0;
            dial.Stop();
            dial.clip = on ? tuneIn : switchOff;
            dial.Play();
            if (on)
            {
                // DSP time freezes on game pause and continues while the receiver is off.
                tuneUntil = AudioSettings.dspTime + .42;
                station.time = (float)((tuneUntil - programStart) % station.clip.length);
                station.PlayScheduled(tuneUntil);
            }
            screen.SetTexture("_BaseMap", on ? face : null);
            screen.SetTexture("_EmissionMap", on ? face : null);
            screen.SetColor("_BaseColor", on ? Color.white : new Color(.035f, .045f, .041f));
            screen.SetColor("_EmissionColor", on ? Color.white * .55f : Color.black);
            RefreshControl();
        }

        internal void RefreshControl()
        {
            if (driving && !chapter.EncounterFocused) MobileControls.I.SetSecondary(powered ? "Выключить радио" : "Включить радио", Toggle);
            else MobileControls.I.SetSecondary(null, null);
        }

        void AddMusicCredits()
        {
            var panel = MobileControls.I.transform.Find("MobileHUD/PausePanel");
            var credit = Instantiate(panel.Find("Title").GetComponent<Text>(), panel, false);
            credit.name = "Pine Bend FM credits";
            credit.rectTransform.anchorMin = new Vector2(.04f, .035f);
            credit.rectTransform.anchorMax = new Vector2(.96f, .16f);
            credit.rectTransform.offsetMin = credit.rectTransform.offsetMax = Vector2.zero;
            credit.fontSize = 24;
            credit.color = new Color(.77f, .80f, .77f);
            credit.raycastTarget = false;
            credit.text = "Pine Bend 91.7 FM  •  Kevin MacLeod\nNight on the Docks - Sax  /  I Knew a Guy\nincompetech.com  •  CC BY 4.0  •  creativecommons.org/licenses/by/4.0/";
        }

        void OnDestroy()
        {
            if (dial)
            {
                dial.Stop();
                dial.clip = null;
            }
            // These preloaded switch samples belong exclusively to this chapter.
            if (tuneIn) Resources.UnloadAsset(tuneIn);
            if (switchOff) Resources.UnloadAsset(switchOff);
            if (screen) Destroy(screen);
        }
    }
}
