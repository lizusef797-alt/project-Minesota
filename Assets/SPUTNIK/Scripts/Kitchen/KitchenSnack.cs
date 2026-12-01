using System;
using System.Collections;
using UnityEngine;

namespace Sputnik
{
    // Stage 2 · variable snack: one drink (tea OR coffee) and one sandwich (turkey OR cheese) heated in the microwave.
    // Touch only: every step is the Action button (Interactor + KitchenSpot); sip / eat use the Secondary button.
    public class KitchenSnack : MonoBehaviour
    {
        public enum Spot { Mug, MugHome, TeaSpot, CoffeeSpot, CoffeeMachine, TeaBags, Kettle, Sandwich0, Sandwich1, Prep, Plate, MicrowaveInside, MicrowavePanel, TableMug, TablePlate, Sink }
        public enum Drink { None, Tea, Coffee }
        public enum Held { None, Mug, Sandwich, Plate }
        public enum MugAt { Home, Hand, Tea, Coffee, Table }
        public enum PlateAt { Prep, Hand, Microwave, Table }
        public enum KettleState { Cold, Boiling, Boiled }

        public static KitchenSnack I { get; private set; }

        [Header("Scene (filled by SputnikKitchenBuilder)")]
        public PlayerController player;
        public HingedOpenable fridgeDoor, microwaveDoor;
        public Transform mugHome, teaSpot, coffeeSpot, tableMug, prepSpot, tablePlate, turntable, wrapperSpot;
        public Transform mug, mugLiquid, kettle, coffeeStream, coffeeTip, plate, plateFood;
        public Renderer liquidRenderer, kettleLamp;
        public GameObject teaBagInMug, looseWrapper, crumbs;
        public Transform[] sandwiches = new Transform[2];          // root: trigger + "Wrap" + "Food"(HalfA, HalfB)
        public string[] sandwichNames = { "с индейкой", "с сыром" };
        public Material teaMat, coffeeMat, lampOff, lampOn;
        public Light microwaveLight;
        public Bounds kitchenZone = new Bounds(new Vector3(0.1f, 1f, 2.5f), new Vector3(4.6f, 2.6f, 3.2f));

        [Header("Tuning")]
        public Vector2 boilSeconds = new Vector2(8f, 10f);
        public Vector2 brewSeconds = new Vector2(10f, 14f);
        public Vector2 heatSeconds = new Vector2(18f, 22f);
        public int sips = 6;
        public float pourSeconds = 1.4f;
        public float liquidLow = 0.012f, liquidHigh = 0.082f;     // local Y of the liquid disc inside the mug
        public Vector3 holdMug = new Vector3(0.17f, -0.17f, 0.36f);
        public Vector3 holdSandwich = new Vector3(0.12f, -0.15f, 0.32f);
        public Vector3 holdPlate = new Vector3(0.03f, -0.25f, 0.42f);

        // ---------- state ----------
        Held held; int heldSandwich = -1;
        MugAt mugAt = MugAt.Home; Drink drink; bool bagIn; float level; int sipsLeft; bool drinkDone;
        KettleState kettleState; float boilLeft, boilTotal;
        bool brewing; float brewLeft, brewTotal;
        int chosen = -1; bool wrapped = true; bool onPlate;
        PlateAt plateAt = PlateAt.Prep; bool heatStarted, heatRunning, heated, eaten; float heatLeft;
        bool busy, inZone, everEntered, secDirty = true; string secShown;
        Transform food;

        AudioSource handSrc, kettleSrc, kettleFx, coffeeSrc, coffeeFx, mwSrc, mwFx;
        AudioClip clHum, clBoil, clGurgle, clPour, clClick, clDing, clBeep, clSip, clChew, clCrinkle, clClink;

        // ---------- read-only API (tests, later stages) ----------
        public event Action<string> Progress;                     // "drink", "food", "done"
        public Held HeldItem => held;
        public MugAt MugLocation => mugAt;
        public PlateAt PlateLocation => plateAt;
        public KettleState Kettle => kettleState;
        public Drink ChosenDrink => drink;
        public int ChosenSandwich => chosen;
        public float Level => level;
        public int SipsLeft => sipsLeft;
        public bool Brewing => brewing;
        public bool Wrapped => wrapped;
        public bool OnPlate => onPlate;
        public bool HeatStarted => heatStarted;
        public bool Heating => heatRunning;
        public bool Heated => heated;
        public float HeatLeft => heatLeft;
        public bool IsBusy => busy;
        public bool DrinkDone => drinkDone;
        public bool FoodDone => eaten;
        public bool PlateWashed => washed;
        public Vector3 sinkCenter = new Vector3(0.75f, 0.86f, 3.56f);   // basin of the kitchen sink (Meal preparation mesh)
        bool washed;
        // Water (SputnikHouseFixes): the basin is dry until something is washed; then the tap runs, water rises and drains.
        public Transform sinkWater;                                   // unit disc, scaled to the basin at the current level
        public Transform tapStream;                                   // pivot at the top, 1 m long down -Y
        public Vector3 tapTip = new Vector3(0.835f, 1.105f, 3.628f);  // gooseneck outlet
        public Vector2 waterLevels = new Vector2(0.733f, 0.762f);     // basin bottom .. after a wash
        public float tapWidth = 1.6f;
        bool mugWashed; float water; Coroutine drain;
        public bool MugWashed => mugWashed;
        public float Water => water;
        public bool TapRunning => tapStream && tapStream.gameObject.activeSelf;
        // Used dishes have to be washed before leaving the house (HouseDeparture.CanLeave).
        public bool DishesClean => (!eaten || washed) && (!drinkDone || mugWashed);
        public string DirtyDishes
        {
            get
            {
                bool p = eaten && !washed, m = drinkDone && !mugWashed;
                return p && m ? "кружку и тарелку" : p ? "тарелку" : m ? "кружку" : null;
            }
        }
        public bool Done => drinkDone && eaten;
        public bool Started => held != Held.None || mugAt != MugAt.Home || drink != Drink.None || chosen >= 0 || kettleState != KettleState.Cold;
        public string SecondaryLabel => secShown;

        void Awake()
        {
            I = this;
            clHum = SnackSfx.Hum(); clBoil = SnackSfx.Boil(); clGurgle = SnackSfx.Gurgle(); clPour = SnackSfx.Pour();
            clClick = SnackSfx.Click(); clDing = SnackSfx.Ding(); clBeep = SnackSfx.Beep(); clSip = SnackSfx.Sip();
            clChew = SnackSfx.Chew(); clCrinkle = SnackSfx.Crinkle(); clClink = SnackSfx.Clink();
            Vector3 kp = kettle ? kettle.position : transform.position;
            Vector3 cp = coffeeSpot ? coffeeSpot.position : transform.position;
            Vector3 mp = turntable ? turntable.position : transform.position;
            kettleSrc = Src("KettleLoop", kp, true); kettleFx = Src("KettleFx", kp, false);
            coffeeSrc = Src("CoffeeLoop", cp, true); coffeeFx = Src("CoffeeFx", cp, false);
            mwSrc = Src("MicrowaveLoop", mp, true); mwFx = Src("MicrowaveFx", mp, false);
            kettleSrc.clip = clBoil; coffeeSrc.clip = clGurgle; mwSrc.clip = clHum;

            SetLiquid(0f);
            SetWater(0f);
            if (tapStream) tapStream.gameObject.SetActive(false);
            if (teaBagInMug) teaBagInMug.SetActive(false);
            if (looseWrapper) looseWrapper.SetActive(false);
            if (crumbs) crumbs.SetActive(false);
            if (coffeeStream) coffeeStream.gameObject.SetActive(false);
            if (microwaveLight) microwaveLight.enabled = false;
            if (kettleLamp && lampOff) kettleLamp.sharedMaterial = lampOff;
            MakeSinkSpot();
        }

        void MakeSinkSpot()
        {
            var go = new GameObject("Spot_Sink");
            go.transform.SetParent(transform, true);
            go.transform.position = sinkCenter;
            var bc = go.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = new Vector3(0.6f, 0.3f, 0.42f);
            var sp = go.AddComponent<KitchenSpot>(); sp.snack = this; sp.id = Spot.Sink;
        }

        void Start()
        {
            if (player && player.cam)
            {
                var go = new GameObject("HandAudio");
                go.transform.SetParent(player.cam.transform, false);
                handSrc = go.AddComponent<AudioSource>();
                handSrc.playOnAwake = false; handSrc.spatialBlend = 0f; handSrc.volume = 0.55f;
            }
            if (GameState.I != null) GameState.I.ModeChanged += OnMode;
        }

        void OnDestroy()
        {
            if (GameState.I != null) GameState.I.ModeChanged -= OnMode;
            if (I == this) I = null;
        }

        AudioSource Src(string n, Vector3 pos, bool loop)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.loop = loop; a.spatialBlend = 0.85f; a.dopplerLevel = 0f;
            a.minDistance = 0.5f; a.maxDistance = 9f; a.rolloffMode = AudioRolloffMode.Linear; a.volume = loop ? 0.4f : 0.7f;
            return a;
        }

        void Hand(AudioClip c, float vol = 1f) { if (handSrc && c) { handSrc.pitch = UnityEngine.Random.Range(0.94f, 1.06f); handSrc.PlayOneShot(c, vol); } }
        static string Sec(float s) { return Mathf.CeilToInt(Mathf.Max(0f, s)) + " с"; }
        static void Toast(string m, float s = 3f) { if (MobileControls.I) MobileControls.I.Toast(m, s); }
        PlayMode Mode => GameState.I != null ? GameState.I.Mode : PlayMode.Walking;

        // ---------- prompts ----------
        public string PromptFor(Spot s)
        {
            if (busy) return null;
            if (HouseDeparture.I != null && HouseDeparture.I.ShovelHeld) return null;   // the shovel takes both hands
            switch (s)
            {
                case Spot.Mug:
                    if (mugAt == MugAt.Hand || mugWashed) return null;
                    if (brewing) return "Кофе варится · " + Sec(brewLeft);
                    if (held != Held.None) return "Руки заняты";
                    if (level > 0.001f) return drink == Drink.Tea ? "Взять чай" : "Взять кофе";
                    return "Взять кружку";
                case Spot.MugHome: return held == Held.Mug ? "Поставить кружку" : null;
                case Spot.TeaSpot: return held == Held.Mug ? "Поставить к чайнику" : null;
                case Spot.CoffeeSpot: return held == Held.Mug ? "Поставить под кофеварку" : null;
                case Spot.TableMug: return held == Held.Mug ? "Поставить кружку на стол" : null;
                case Spot.TablePlate: return held == Held.Plate ? "Поставить тарелку на стол" : null;
                case Spot.CoffeeMachine:
                    if (brewing) return "Варится · " + Sec(brewLeft);
                    if (drink != Drink.None || bagIn) return null;
                    if (mugAt == MugAt.Coffee) return "Сварить кофе";
                    return held == Held.Mug ? null : "Кофеварка · нужна кружка";
                case Spot.TeaBags:
                    if (bagIn || drink != Drink.None) return null;
                    if (mugAt == MugAt.Tea) return "Опустить пакетик";
                    return held == Held.Mug ? null : "Чай · поставьте кружку к чайнику";
                case Spot.Kettle:
                    if (drink == Drink.Coffee || drinkDone || (drink == Drink.Tea && level > 0.001f)) return null;
                    if (kettleState == KettleState.Cold) return "Включить чайник";
                    if (kettleState == KettleState.Boiling) return "Закипает · " + Sec(boilLeft);
                    if (mugAt == MugAt.Tea) return bagIn ? "Налить кипяток" : "Сначала пакетик";
                    return "Чайник вскипел · нужна кружка";
                case Spot.Sandwich0:
                case Spot.Sandwich1:
                    if (chosen >= 0) return null;
                    if (held != Held.None) return "Руки заняты · сначала поставьте " + (held == Held.Mug ? "кружку" : "тарелку");
                    return "Взять сэндвич " + sandwichNames[s == Spot.Sandwich0 ? 0 : 1];
                case Spot.Prep:
                    if (held == Held.Sandwich)
                    {
                        if (wrapped) return FridgeOpen ? "Сначала закройте холодильник" : "Развернуть сэндвич";
                        return plateAt == PlateAt.Prep ? "Положить на тарелку" : null;
                    }
                    return held == Held.Plate ? "Поставить тарелку" : null;
                case Spot.Plate:
                    if (held != Held.None || !onPlate || washed) return null;
                    if (plateAt == PlateAt.Microwave && !heated && heatStarted) return "Разогрев не закончен";
                    return heated && plateAt == PlateAt.Microwave ? "Забрать тарелку" : "Взять тарелку";
                case Spot.Sink:
                    if (held == Held.Mug) return drinkDone && !mugWashed ? "Помыть кружку" : null;
                    if (held != Held.Plate || !eaten || washed) return null;
                    return "Помыть тарелку";
                case Spot.MicrowaveInside:
                    if (held != Held.Plate || heated) return null;
                    return MicrowaveOpen ? "Поставить в микроволновку" : null;
                case Spot.MicrowavePanel:
                    if (plateAt != PlateAt.Microwave || heated) return null;
                    if (heatRunning) return "Греется · " + Sec(heatLeft);
                    if (MicrowaveOpen) return heatStarted ? "Пауза · закройте дверцу" : "Закройте дверцу";
                    return (heatStarted ? "Продолжить · " : "Разогреть · ") + Sec(heatLeft);
            }
            return null;
        }

        bool FridgeOpen => fridgeDoor != null && fridgeDoor.IsOpen;
        bool MicrowaveOpen => microwaveDoor == null || microwaveDoor.IsOpen;

        public bool CanUse(Spot s)
        {
            if (busy || PromptFor(s) == null) return false;
            switch (s)
            {
                case Spot.Mug: return !brewing && held == Held.None;
                case Spot.Sandwich0:
                case Spot.Sandwich1: return held == Held.None;
                case Spot.CoffeeMachine: return !brewing && mugAt == MugAt.Coffee;
                case Spot.TeaBags: return mugAt == MugAt.Tea;
                case Spot.Kettle: return kettleState == KettleState.Cold || (kettleState == KettleState.Boiled && mugAt == MugAt.Tea && bagIn);
                case Spot.Prep: return !(held == Held.Sandwich && wrapped && FridgeOpen);
                case Spot.Plate: return !(plateAt == PlateAt.Microwave && heatStarted && !heated);
                case Spot.MicrowavePanel: return !heatRunning && !MicrowaveOpen;
            }
            return true;
        }

        // ---------- actions ----------
        public void Use(Spot s)
        {
            if (!CanUse(s)) return;
            switch (s)
            {
                case Spot.Mug:
                    Grab(mug, holdMug, Quaternion.Euler(0f, -25f, 0f));
                    held = Held.Mug; mugAt = MugAt.Hand; Hand(clClink, 0.5f);
                    break;
                case Spot.MugHome: PutMug(mugHome, MugAt.Home); break;
                case Spot.TeaSpot: PutMug(teaSpot, MugAt.Tea); break;
                case Spot.CoffeeSpot: PutMug(coffeeSpot, MugAt.Coffee); break;
                case Spot.TableMug: PutMug(tableMug, MugAt.Table); break;
                case Spot.CoffeeMachine:
                    brewing = true; drink = Drink.Coffee;
                    brewTotal = brewLeft = UnityEngine.Random.Range(brewSeconds.x, brewSeconds.y);
                    if (liquidRenderer && coffeeMat) liquidRenderer.sharedMaterial = coffeeMat;
                    if (coffeeStream) coffeeStream.gameObject.SetActive(true);
                    coffeeFx.PlayOneShot(clClick); coffeeSrc.Play();
                    break;
                case Spot.TeaBags:
                    bagIn = true; drink = Drink.Tea;
                    if (teaBagInMug) teaBagInMug.SetActive(true);
                    if (liquidRenderer && teaMat) liquidRenderer.sharedMaterial = teaMat;
                    kettleFx.PlayOneShot(clCrinkle, 0.5f);
                    break;
                case Spot.Kettle:
                    if (kettleState == KettleState.Cold)
                    {
                        kettleState = KettleState.Boiling;
                        boilTotal = boilLeft = UnityEngine.Random.Range(boilSeconds.x, boilSeconds.y);
                        if (kettleLamp && lampOn) kettleLamp.sharedMaterial = lampOn;
                        kettleFx.PlayOneShot(clClick); kettleSrc.volume = 0.12f; kettleSrc.Play();
                    }
                    else StartCoroutine(Pour());
                    break;
                case Spot.Sandwich0:
                case Spot.Sandwich1:
                    chosen = heldSandwich = s == Spot.Sandwich0 ? 0 : 1;
                    Grab(sandwiches[chosen], holdSandwich, Quaternion.Euler(0f, 25f, 0f));
                    held = Held.Sandwich; Hand(clCrinkle, 0.35f);
                    break;
                case Spot.Prep:
                    if (held == Held.Sandwich && wrapped) Unwrap();
                    else if (held == Held.Sandwich) PlaceOnPlate();
                    else if (held == Held.Plate) PutPlate(prepSpot, PlateAt.Prep);
                    break;
                case Spot.Plate:
                    Grab(plate, holdPlate, Quaternion.identity);
                    held = Held.Plate; plateAt = PlateAt.Hand; Hand(clClink, 0.4f);
                    break;
                case Spot.MicrowaveInside: PutPlate(turntable, PlateAt.Microwave); break;
                case Spot.TablePlate: PutPlate(tablePlate, PlateAt.Table); break;
                case Spot.Sink: StartCoroutine(Wash(held == Held.Mug)); break;
                case Spot.MicrowavePanel:
                    heatStarted = true; heatRunning = true;
                    if (microwaveLight) microwaveLight.enabled = true;
                    mwFx.PlayOneShot(clBeep); mwSrc.Play();
                    break;
            }
            secDirty = true;
        }

        void Grab(Transform t, Vector3 local, Quaternion rot)
        {
            foreach (var c in t.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            t.SetParent(player.cam.transform, false);
            t.localPosition = local; t.localRotation = rot;
            t.gameObject.SetActive(Mode == PlayMode.Walking);
            HeldItemView.Hold(player.cam, t.gameObject, true);   // drawn over the world: no sinking into the microwave, counter or walls
        }

        void Put(Transform t, Transform anchor)
        {
            HeldItemView.Hold(player.cam, t.gameObject, false);
            t.SetParent(transform, true);
            t.SetPositionAndRotation(anchor.position, anchor.rotation);
            t.gameObject.SetActive(true);
            foreach (var c in t.GetComponentsInChildren<Collider>(true)) c.enabled = true;
        }

        void PutMug(Transform anchor, MugAt at) { Put(mug, anchor); mugAt = at; held = Held.None; Hand(clClink, 0.6f); }

        void PutPlate(Transform anchor, PlateAt at)
        {
            Put(plate, anchor); plateAt = at; held = Held.None; Hand(clClink, 0.6f);
            if (at == PlateAt.Microwave && !heatStarted) heatLeft = UnityEngine.Random.Range(heatSeconds.x, heatSeconds.y);
        }

        void Unwrap()
        {
            var sw = sandwiches[chosen];
            var wrap = sw.Find("Wrap"); if (wrap) wrap.gameObject.SetActive(false);
            if (looseWrapper && wrapperSpot)
            {
                looseWrapper.transform.SetPositionAndRotation(wrapperSpot.position, wrapperSpot.rotation);
                looseWrapper.SetActive(true);
            }
            wrapped = false; Hand(clCrinkle, 0.9f);
        }

        void PlaceOnPlate()
        {
            var sw = sandwiches[chosen];
            HeldItemView.Hold(player.cam, sw.gameObject, false);   // the food goes back into the world, onto the plate
            food = sw.Find("Food");
            if (food)
            {
                food.SetParent(plateFood ? plateFood : plate, false);
                food.localPosition = Vector3.zero; food.localRotation = Quaternion.Euler(0f, 20f, 0f);
            }
            sw.SetParent(transform, true);
            sw.gameObject.SetActive(false);
            onPlate = true; held = Held.None; heldSandwich = -1; Hand(clClink, 0.3f);
        }

        void SetLiquid(float l)
        {
            level = Mathf.Clamp01(l);
            if (!mugLiquid) return;
            mugLiquid.gameObject.SetActive(level > 0.001f);
            var p = mugLiquid.localPosition; p.y = Mathf.Lerp(liquidLow, liquidHigh, level); mugLiquid.localPosition = p;
        }

        // ---------- secondary: sip / eat ----------
        void OnSecondary()
        {
            if (busy) return;
            if (held == Held.Mug && level > 0.001f && sipsLeft > 0) StartCoroutine(Sip());
            else if (held == Held.Plate && heated && !eaten) StartCoroutine(Eat());
        }

        IEnumerator Sip()
        {
            busy = true; secDirty = true;
            Vector3 a = holdMug, b = new Vector3(0.03f, -0.06f, 0.17f);
            Quaternion ra = mug.localRotation, rb = Quaternion.Euler(-40f, -10f, 0f);
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.35f) { float e = Mathf.SmoothStep(0, 1, t); mug.localPosition = Vector3.Lerp(a, b, e); mug.localRotation = Quaternion.Slerp(ra, rb, e); yield return null; }
            Hand(clSip, 0.9f);
            float l0 = level, l1 = Mathf.Max(0f, level - 1f / Mathf.Max(1, sips));
            sipsLeft--; if (sipsLeft <= 0) l1 = 0f;
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.45f) { SetLiquid(Mathf.Lerp(l0, l1, t)); yield return null; }
            SetLiquid(l1);
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.35f) { float e = Mathf.SmoothStep(0, 1, t); mug.localPosition = Vector3.Lerp(b, a, e); mug.localRotation = Quaternion.Slerp(rb, ra, e); yield return null; }
            mug.localPosition = a; mug.localRotation = ra;
            if (sipsLeft <= 0 && !drinkDone)
            {
                drinkDone = true;
                Toast((drink == Drink.Tea ? "Чай допит" : "Кофе допит") + " · кружку — в раковину", 3.5f);
                Report("drink");
            }
            busy = false; secDirty = true;
        }

        IEnumerator Eat()
        {
            busy = true; secDirty = true;
            Vector3 a = holdPlate, b = holdPlate + new Vector3(0f, 0.07f, -0.08f);
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.3f) { plate.localPosition = Vector3.Lerp(a, b, Mathf.SmoothStep(0, 1, t)); yield return null; }
            if (food)
            {
                for (int i = 0; i < food.childCount; i++)
                {
                    Hand(clChew, 1f);
                    var half = food.GetChild(i);
                    Vector3 s0 = half.localScale;
                    for (float t = 0; t < 1f; t += Time.deltaTime / 0.55f) { half.localScale = s0 * (1f - 0.5f * t); yield return null; }
                    half.gameObject.SetActive(false);
                }
            }
            if (crumbs) crumbs.SetActive(true);
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.3f) { plate.localPosition = Vector3.Lerp(b, a, Mathf.SmoothStep(0, 1, t)); yield return null; }
            plate.localPosition = a;
            eaten = true;
            Toast("Сэндвич " + sandwichNames[Mathf.Clamp(chosen, 0, 1)] + " съеден · тарелку — в раковину", 3f);
            Report("food");
            busy = false; secDirty = true;
        }

        // Held under the running tap: crumbs / coffee rinsed off, water collects in the basin and drains afterwards.
        // The plate then goes back on the counter by the sink, the mug back to its place by the coffee maker.
        IEnumerator Wash(bool isMug)
        {
            busy = true; secDirty = true;
            var item = isMug ? mug : plate;
            Vector3 a = isMug ? holdMug : holdPlate;
            Vector3 b = a + (isMug ? new Vector3(-0.03f, -0.05f, 0.06f) : new Vector3(0f, -0.06f, 0.06f));
            Quaternion ra = item.localRotation;
            if (drain != null) { StopCoroutine(drain); drain = null; }
            if (handSrc && clPour) handSrc.PlayOneShot(clPour, 0.8f);
            float w0 = water;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.2f)
            {
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 4f)) * Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, (1f - t) * 4f));
                item.localPosition = Vector3.Lerp(a, b, e);
                item.localRotation = ra * (isMug ? Quaternion.Euler(e * 55f, 0f, e * 10f * Mathf.Sin(t * 30f))
                                                 : Quaternion.Euler(e * 12f * Mathf.Sin(t * 30f), 0f, e * 35f));
                if (!isMug && t > 0.3f && crumbs && crumbs.activeSelf) crumbs.SetActive(false);
                SetWater(Mathf.Lerp(w0, 1f, t));
                Tap(t > 0.04f && t < 0.96f);
                yield return null;
            }
            Tap(false);
            drain = StartCoroutine(Drain());
            item.localPosition = a; item.localRotation = ra;
            string what;
            if (isMug)
            {
                mugWashed = true; bagIn = false; SetLiquid(0f);
                if (teaBagInMug) teaBagInMug.SetActive(false);
                PutMug(mugHome, MugAt.Home);
                what = "Кружка вымыта · поставлена на место";
            }
            else
            {
                if (crumbs) crumbs.SetActive(false);
                washed = true;
                PutPlate(prepSpot, PlateAt.Prep);
                what = "Тарелка вымыта";
            }
            var left = DirtyDishes;
            Toast(left != null ? what + " · осталась " + left : what, 3f);
            busy = false; secDirty = true;
        }

        IEnumerator Drain()
        {
            yield return new WaitForSeconds(0.5f);
            float w0 = water;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.5f) { SetWater(Mathf.Lerp(w0, 0f, t)); yield return null; }
            SetWater(0f);
            drain = null;
        }

        float WaterY => Mathf.Lerp(waterLevels.x, waterLevels.y, water);

        void SetWater(float w)
        {
            water = Mathf.Clamp01(w);
            if (!sinkWater) return;
            sinkWater.gameObject.SetActive(water > 0.01f);
            float y = WaterY;
            sinkWater.position = new Vector3(sinkCenter.x - 0.015f, y, sinkCenter.z - 0.01f);
            // the basin widens upwards: 0.18 x 0.11 m half-axes at the bottom (0.731 m), 0.25 x 0.16 at 0.75 m
            float k = Mathf.InverseLerp(0.731f, 0.75f, y);
            var ps = sinkWater.parent ? sinkWater.parent.lossyScale : Vector3.one;
            sinkWater.localScale = new Vector3(Mathf.Lerp(0.17f, 0.25f, k) / ps.x, 1f / ps.y, Mathf.Lerp(0.105f, 0.16f, k) / ps.z);
        }

        void Tap(bool on)
        {
            if (!tapStream) return;
            if (tapStream.gameObject.activeSelf != on) tapStream.gameObject.SetActive(on);
            if (!on) return;
            var ps = tapStream.parent ? tapStream.parent.lossyScale : Vector3.one;
            tapStream.SetPositionAndRotation(tapTip, Quaternion.identity);
            tapStream.localScale = new Vector3(tapWidth / ps.x, Mathf.Max(0.01f, tapTip.y - WaterY) / ps.y, tapWidth / ps.z);
        }

        IEnumerator Pour()
        {
            busy = true; secDirty = true;
            Vector3 p0 = kettle.position; Quaternion r0 = kettle.rotation;
            Vector3 dir = mug.position - p0; dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : -Vector3.forward;
            Quaternion r1 = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up), Vector3.up) * Quaternion.Euler(0f, 0f, -55f);
            Vector3 spout = new Vector3(0.125f, 0.15f, 0f);                        // spout tip in kettle space
            Vector3 p1 = mug.position + Vector3.up * 0.15f - r1 * spout;
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.4f) { float e = Mathf.SmoothStep(0, 1, t); kettle.SetPositionAndRotation(Vector3.Lerp(p0, p1, e), Quaternion.Slerp(r0, r1, e)); yield return null; }
            kettleFx.transform.position = mug.position; kettleFx.PlayOneShot(clPour, 1f);
            for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.2f, pourSeconds)) { SetLiquid(t); yield return null; }
            SetLiquid(1f); sipsLeft = sips; drink = Drink.Tea;
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.4f) { float e = Mathf.SmoothStep(0, 1, t); kettle.SetPositionAndRotation(Vector3.Lerp(p1, p0, e), Quaternion.Slerp(r1, r0, e)); yield return null; }
            kettle.SetPositionAndRotation(p0, r0);
            kettleFx.PlayOneShot(clClink, 0.5f);
            busy = false; secDirty = true;
        }

        void Report(string what)
        {
            if (Progress != null) Progress(what);
            if (Done && Progress != null) Progress("done");
        }

        // ---------- timers, secondary button, hints ----------
        void Update()
        {
            float dt = Time.deltaTime;
            if (kettleState == KettleState.Boiling)
            {
                boilLeft -= dt;
                kettleSrc.volume = Mathf.Lerp(0.12f, 0.5f, 1f - boilLeft / Mathf.Max(0.01f, boilTotal));
                if (boilLeft <= 0f)
                {
                    boilLeft = 0f; kettleState = KettleState.Boiled; kettleSrc.Stop();
                    if (kettleLamp && lampOff) kettleLamp.sharedMaterial = lampOff;
                    kettleFx.PlayOneShot(clClick, 1f);
                }
            }
            if (brewing)
            {
                brewLeft -= dt;
                SetLiquid(1f - brewLeft / Mathf.Max(0.01f, brewTotal));
                if (coffeeStream && coffeeTip)
                {
                    float surface = mug.position.y + Mathf.Lerp(liquidLow, liquidHigh, level);
                    coffeeStream.position = coffeeTip.position;
                    coffeeStream.localScale = new Vector3(1f, Mathf.Max(0.01f, coffeeTip.position.y - surface), 1f);
                }
                if (brewLeft <= 0f)
                {
                    brewLeft = 0f; brewing = false; SetLiquid(1f); sipsLeft = sips;
                    if (coffeeStream) coffeeStream.gameObject.SetActive(false);
                    coffeeSrc.Stop(); coffeeFx.PlayOneShot(clClick, 1f);
                    if (inZone) Toast("Кофе готов", 2f);
                    secDirty = true;
                }
            }
            if (heatRunning)
            {
                if (MicrowaveOpen)
                {
                    heatRunning = false; mwSrc.Stop();
                    if (microwaveLight) microwaveLight.enabled = false;
                    Toast("Микроволновка на паузе · " + Sec(heatLeft), 2f);
                }
                else
                {
                    heatLeft -= dt;
                    plate.Rotate(0f, 40f * dt, 0f, Space.World);
                    if (heatLeft <= 0f)
                    {
                        heatLeft = 0f; heatRunning = false; heated = true; mwSrc.Stop();
                        if (microwaveLight) microwaveLight.enabled = false;
                        mwFx.PlayOneShot(clDing, 1f);
                    }
                }
            }

            if (Mode == PlayMode.Walking && player)
            {
                string want = null;
                if (!busy && held == Held.Mug && level > 0.001f && sipsLeft > 0 && !brewing) want = "Глоток";
                else if (!busy && held == Held.Plate && heated && !eaten) want = "Съесть";
                if (secDirty || want != secShown)
                {
                    if (MobileControls.I) MobileControls.I.SetSecondary(want, want == null ? null : (Action)OnSecondary);
                    secShown = want; secDirty = false;
                }

                bool now = kitchenZone.Contains(player.cam.transform.position);
                if (now && !inZone && !HintsMuted)
                {
                    if (!everEntered && !Started) Toast("Кухня · чай или кофе, сэндвич в холодильнике", 3.5f);
                    else if (Started && (!Done || !DishesClean)) { var h = NextHint; if (h != null) Toast(h, 4f); }
                    everEntered = true;
                }
                inZone = now;
            }
        }

        void OnMode(PlayMode old, PlayMode m)
        {
            secDirty = true; secShown = null;
            var t = HeldTransform; if (t) t.gameObject.SetActive(m == PlayMode.Walking);
            if (m == PlayMode.Walking && old != PlayMode.Walking && Started && (!Done || !DishesClean) && !HintsMuted)
            {
                var h = NextHint; if (h != null) Toast(h, 4f);
            }
        }

        Transform HeldTransform
        {
            get
            {
                if (held == Held.Mug) return mug;
                if (held == Held.Plate) return plate;
                if (held == Held.Sandwich && heldSandwich >= 0) return sandwiches[heldSandwich];
                return null;
            }
        }

        // Once step 5 (HouseGearUp) has started, its hints own the toast: the snack (now optional) stops nagging.
        // Feedback toasts (drink finished, coffee ready, sandwich eaten) are not affected.
        bool HintsMuted => HouseGearUp.I != null && HouseGearUp.I.Active;

        // What is left to do, for the toast when the player comes back to an unfinished snack.
        public string NextHint
        {
            get
            {
                string d = null, f = null;
                if (drinkDone && !mugWashed)
                    d = held == Held.Mug ? "помойте кружку в раковине" : "отнесите кружку в раковину";
                if (eaten && !washed)
                    f = held == Held.Plate ? "помойте тарелку в раковине" : "отнесите тарелку в раковину";
                if (!drinkDone)
                {
                    string n = drink == Drink.Tea ? "чай" : "кофе";
                    if (held == Held.Mug && level > 0.001f) d = "допейте " + n + " (кнопка «Глоток»)";
                    else if (brewing) d = "кофе варится";
                    else if (level > 0.001f) d = "заберите кружку";
                    else if (drink == Drink.Tea)
                        d = mugAt != MugAt.Tea ? "поставьте кружку к чайнику" : kettleState == KettleState.Cold ? "включите чайник" : kettleState == KettleState.Boiling ? "чайник закипает" : "налейте кипяток";
                    else if (mugAt == MugAt.Coffee) d = "включите кофеварку";
                    else d = held == Held.Mug ? "поставьте кружку к чайнику или под кофеварку" : "возьмите кружку";
                }
                if (!eaten)
                {
                    if (chosen < 0) f = "возьмите сэндвич из холодильника";
                    else if (held == Held.Sandwich && wrapped) f = FridgeOpen ? "закройте холодильник и разверните сэндвич" : "разверните сэндвич у разделочной доски";
                    else if (!onPlate) f = "положите сэндвич на тарелку";
                    else if (heated) f = held == Held.Plate ? "съешьте сэндвич" : "заберите тарелку";
                    else if (plateAt == PlateAt.Microwave) f = heatRunning ? "микроволновка греет" : MicrowaveOpen ? "закройте микроволновку" : (heatStarted ? "продолжите разогрев" : "включите микроволновку");
                    else f = held == Held.Plate ? "поставьте тарелку в микроволновку" : "возьмите тарелку";
                }
                if (d == null && f == null) return null;
                return "Перекус: " + (d != null && f != null ? d + " · " + f : (d ?? f));
            }
        }
    }

    // Small synthesized sounds (no audio assets needed; 22 kHz mono, generated once at load).
    static class SnackSfx
    {
        const int Rate = 22050;
        static readonly System.Random rng = new System.Random(7);
        static float N() { return (float)(rng.NextDouble() * 2.0 - 1.0); }
        const float TAU = Mathf.PI * 2f;

        static AudioClip Make(string name, float dur, Func<float, float> f)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        static float Fade(float t, float dur, float a, float r) { return Mathf.Clamp01(t / a) * Mathf.Clamp01((dur - t) / r); }

        public static AudioClip Hum()
        {
            return Make("mw_hum", 0.5f, t => 0.2f * Mathf.Sin(TAU * 120f * t) + 0.1f * Mathf.Sin(TAU * 240f * t) + 0.08f * Mathf.Sin(TAU * 60f * t) + 0.02f * N());
        }

        public static AudioClip Boil()
        {
            float lp = 0f, pop = 0f;
            return Make("kettle_boil", 2f, t =>
            {
                lp += 0.06f * (N() - lp);
                if (rng.NextDouble() < 0.0015) pop = 0.5f;
                pop *= 0.992f;
                return lp * 1.6f + 0.04f * N() + pop * Mathf.Sin(TAU * 420f * t);
            });
        }

        public static AudioClip Gurgle()
        {
            float lp = 0f;
            return Make("coffee_gurgle", 2f, t =>
            {
                lp += 0.15f * (N() - lp);
                float env = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(TAU * 1.5f * t)), 4f) + 0.6f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(TAU * 2.5f * t + 1f)), 6f);
                return env * (lp * 0.9f + 0.18f * Mathf.Sin(TAU * (170f + 70f * Mathf.Sin(TAU * 6f * t)) * t)) + 0.03f * lp;
            });
        }

        public static AudioClip Pour()
        {
            float lp = 0f; const float D = 1.5f;
            return Make("pour", D, t => { lp += 0.35f * (N() - lp); return lp * 0.7f * Fade(t, D, 0.12f, 0.3f) * (0.8f + 0.2f * Mathf.Sin(TAU * 9f * t)); });
        }

        public static AudioClip Click()
        {
            return Make("click", 0.07f, t => (N() * 0.6f + Mathf.Sin(TAU * 2200f * t) * 0.4f) * Mathf.Exp(-t * 90f));
        }

        public static AudioClip Ding()
        {
            return Make("ding", 1.4f, t => (Mathf.Sin(TAU * 1318f * t) + 0.35f * Mathf.Sin(TAU * 2636f * t) + 0.12f * Mathf.Sin(TAU * 3954f * t)) * 0.38f * Mathf.Exp(-t * 3.2f) * Mathf.Clamp01(t * 400f));
        }

        public static AudioClip Beep()
        {
            return Make("beep", 0.1f, t => Mathf.Sin(TAU * 1900f * t) * 0.3f * Fade(t, 0.1f, 0.005f, 0.01f));
        }

        public static AudioClip Sip()
        {
            float lp = 0f; const float D = 0.42f;
            return Make("sip", D, t => { lp += 0.22f * (N() - lp); return lp * 0.9f * Mathf.Sin(Mathf.PI * t / D) * (0.7f + 0.3f * Mathf.Sin(TAU * 23f * t)); });
        }

        public static AudioClip Chew()
        {
            const float D = 0.4f;
            return Make("chew", D, t => { float e = Mathf.Sin(Mathf.PI * t / D); return N() * 0.45f * e * e * (0.45f + 0.55f * Mathf.Max(0f, Mathf.Sin(TAU * 12f * t))); });
        }

        public static AudioClip Crinkle()
        {
            float e = 0f; const float D = 0.6f;
            return Make("crinkle", D, t =>
            {
                if (rng.NextDouble() < 0.004) e = 0.4f + 0.6f * (float)rng.NextDouble();
                e *= 0.985f;
                return N() * e * 0.6f * Fade(t, D, 0.01f, 0.1f);
            });
        }

        public static AudioClip Clink()
        {
            return Make("clink", 0.25f, t => (Mathf.Sin(TAU * 2650f * t) + 0.6f * Mathf.Sin(TAU * 3970f * t) + 0.3f * Mathf.Sin(TAU * 5300f * t)) * 0.22f * Mathf.Exp(-t * 22f));
        }
    }
}
