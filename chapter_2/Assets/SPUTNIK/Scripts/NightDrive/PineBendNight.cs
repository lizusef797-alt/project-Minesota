using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;

namespace Sputnik
{
    // The approach is staged. Once parked, the crosshair and the existing interaction button control the nozzle.
    [RequireComponent(typeof(ChapterCut))]
    public sealed class PineBendNight : MonoBehaviour
    {
        public Transform site;
        public TextAsset routeData;
        public Camera view;
        public PlayerController player;
        public Interactor interactor;
        public GameClock clock;
        public enum Phase { Approach, Docked, Carrying, Pumping, Filled, Returning, Complete, Departing, RoadEnd, Exiting, Crashed }
        public Phase State { get; private set; }
        public float Gallons { get; private set; }

        [Serializable] class Point { public Vector3 pos,forward,up; public float time; }
        [Serializable] class Part { public string name; public Vector3 axis; public float radius; [NonSerialized]public Transform joint; }
        [Serializable] class Layout { public Point[] route,departure; public Vector3 eye,sight,dock,insert,port,stationClock,bridgeCentre,bridgeForward; public Part[] rig; }
        Layout layout;
        Point[] drivePath;
        float[] metres;
        Part fuelSender;
        VolvoNightCabin cabin;
        MillerStagCrossing crossing;
        struct StationCheckpoint
        {
            public float minutes;
            public bool radioOn;
        }
        static StationCheckpoint? pendingRetry;
        StationCheckpoint lastDeparture;
        bool reloading;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPendingRetry() { pendingRetry=null; }
        internal bool EncounterFocused => crossing != null && crossing.Focused;
        const float StartingFuel = .071f, ParkingFuel = .042f, FilledFuel = .56f;
        Transform car,nozzle;
        LineRenderer hose;
        Vector3 lastSafe;
        float driveTime;
        Vector2 cabinLook;
        int waypoint;
        readonly List<TextMesh> saleReadouts=new List<TextMesh>();
        readonly List<TextMesh> volumeReadouts=new List<TextMesh>();
        TextMesh wallTime;
        UnityEngine.UI.Text hudClock;
        Material displayInk,packageInk;
        const float Capacity=8f;
        const float Flow=.55f;
        public static float ArrivalClockMinutes=25f;

        void Awake()
        {
            layout=JsonUtility.FromJson<Layout>(routeData.text);
            SetTrack(layout.route);
            car=site.Find("Volvo");nozzle=site.Find("Nozzle");
            foreach(var part in layout.rig)
            {
                part.joint=car.Find("Movement "+part.name);
                if(part.name=="Fuel")fuelSender=part;
            }
            player.enabled=false;player.GetComponent<CharacterController>().enabled=false;interactor.enabled=false;
            clock.startMinutes=pendingRetry.HasValue ? pendingRetry.Value.minutes : ArrivalClockMinutes;
            SetPose(nozzle,layout.dock,Quaternion.identity);
            InstallLighting();InstallColliders();
            cabin=gameObject.AddComponent<VolvoNightCabin>();
            cabin.Install(this,car);
            var labels=site.Find("Market/Pine Bend | grocery lithography").GetComponent<MeshRenderer>();
            packageInk=labels.material;
            packageInk.EnableKeyword("_EMISSION");
            var cable=new GameObject("Pump 02 delivery hose");cable.transform.SetParent(site);
            hose=cable.AddComponent<LineRenderer>();hose.positionCount=17;hose.widthMultiplier=.044f;
            hose.numCornerVertices=4;hose.numCapVertices=3;hose.useWorldSpace=true;
            hose.sharedMaterial=nozzle.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            var rubber=site.Find("Market/Tread rubber • scuffed");
            if(rubber)hose.sharedMaterial=rubber.GetComponent<MeshRenderer>().sharedMaterial;
            AddSpot("Pump 02 holster",layout.dock,new Vector3(.21f,.31f,.20f),false);
            AddSpot("Volvo fuel neck",layout.port+Vector3.left*.06f,new Vector3(.22f,.30f,.29f),true);
            var door=new GameObject("Volvo driver door - return to Miller Road");
            door.transform.SetParent(car,false);door.transform.localPosition=new Vector3(-.91f,.95f,.48f);
            var handle=door.AddComponent<BoxCollider>();handle.isTrigger=true;handle.size=new Vector3(.20f,.62f,.70f);
            door.AddComponent<MillerDeparture>().chapter=this;
            foreach(int side in new[]{-1,1})
            {
                saleReadouts.Add(MeterRow("Pump 02 sale",side,1.714f));
                volumeReadouts.Add(MeterRow("Pump 02 US gallons",side,1.585f));
            }
            wallTime=Readout("Store clock digits",layout.stationClock+Vector3.left*.025f,Quaternion.LookRotation(Vector3.right),.02f);
            RefreshMeter();Drive(0);UpdateHose();
        }
        void SetTrack(Point[] path)
        {
            drivePath=path;metres=new float[path.Length];
            for(int i=1;i<path.Length;i++)metres[i]=metres[i-1]+Vector3.Distance(path[i-1].pos,path[i].pos);
        }
        void Start()
        {
            EnterDrivingView();
            clock.NotifyInput();
            // The archive link arrived at home. Opening chapter two directly restores the shared clue.
            clock.samMessageAt = float.PositiveInfinity;
            var chats = gameObject.AddComponent<ChatService>();
            var sam = chats.Get("sam");
            sam.messages.Add(new ChatMessage { text = "Ты же любишь такие места. Глянь, что мне попалось про какой-то старый бункер недалеко от нас.", time = "23:42" });
            sam.messages.Add(new ChatMessage { text = "Открыть публикацию в X", attachment = ChatService.PostAttachment, time = "23:42" });
            gameObject.AddComponent<PhoneUI>();
            gameObject.AddComponent<PineBendPhoneMap>();
            var hud = MobileControls.I;
            var radio=gameObject.AddComponent<PineBendRadio>();
            var stockClock = hud.transform.Find("MobileHUD/SafeArea/Clock").GetComponent<UnityEngine.UI.Text>();
            // Keep the chapter clock independent of the shared HUD's development timer.
            hudClock = Instantiate(stockClock, stockClock.transform.parent, false);
            hudClock.name = "Chapter clock";
            hudClock.text = clock.HouseTime;
            hudClock.rectTransform.pivot = new Vector2(0, .5f);
            hudClock.rectTransform.anchoredPosition = new Vector2(44, -60);
            hudClock.rectTransform.sizeDelta = new Vector2(160, 60);
            hudClock.color = new Color(1, 1, 1, .84f);
            Destroy(stockClock.gameObject);
            if(pendingRetry.HasValue)
            {
                radio.StartPowered=pendingRetry.Value.radioOn;
                pendingRetry=null;
                Gallons=Capacity;
                State=Phase.Complete;
                RefreshMeter();
                LeaveStation();
            }
        }

        bool Driving => State == Phase.Approach || State == Phase.Departing;
        internal float BridgeDeckMix
        {
            get
            {
                if(State!=Phase.Approach || layout.bridgeForward.sqrMagnitude<.9f)return 0;
                var offset=car.localPosition-layout.bridgeCentre;
                if(offset.sqrMagnitude>256)return 0;
                return Mathf.Clamp01((14.2f-Mathf.Abs(Vector3.Dot(offset,layout.bridgeForward)))/2.4f);
            }
        }
        bool phoneWasOpen;

        void RefreshAimControls()
        {
            phoneWasOpen = PhoneUI.IsOpen;
            var hud = MobileControls.I;
            bool canAim = !phoneWasOpen && State != Phase.Exiting && State != Phase.Crashed && !EncounterFocused;
            hud.ShowCrosshair(canAim);
            hud.ShowCrouch(!Driving && canAim);
        }

        void EnterDrivingView()
        {
            cabinLook = Vector2.zero;
            GameState.I.SetMode(PlayMode.Seated);
            var hud = MobileControls.I;
            hud.ShowStick(false);
            hud.ShowLook(true);
            RefreshAimControls();
            hud.ShowFire(false);
            hud.ShowScreenTouch(false);
            hud.SetAction(null,null);
            hud.SetSecondary(null,null);
        }

        void Update()
        {
            if(GameState.I.Paused)return;
            string time=clock.HouseTime;
            if(wallTime.text!=time)
            {
                wallTime.text=time;
                if(hudClock)hudClock.text=time;
            }
            if(Driving)
            {
                if (EncounterFocused)
                    cabinLook = Vector2.MoveTowards(cabinLook,Vector2.zero,160f*Time.deltaTime);
                else if (!PhoneUI.IsOpen)
                {
                    var look = MobileControls.I.LookDelta;
                    cabinLook.x = Mathf.Clamp(cabinLook.x + look.x, -player.carYawLimit, player.carYawLimit);
                    cabinLook.y = Mathf.Clamp(cabinLook.y - look.y, -player.carPitchUp, player.carPitchDown);
                }
                float rate = crossing == null ? 1f : crossing.TravelRate(driveTime);
                driveTime+=Time.deltaTime*rate;
                if(crossing!=null) crossing.Advance(driveTime);
                Drive(driveTime);
                if(crossing!=null && crossing.Hit)
                {
                    State=Phase.Crashed;
                    StartCoroutine(crossing.Crash(car));
                    return;
                }
                if(driveTime>=drivePath[drivePath.Length-1].time)
                {
                    StartCoroutine(ExitCar(State==Phase.Approach));
                }
            }
            else if(State==Phase.Pumping)
            {
                Gallons=Mathf.Min(Capacity,Gallons+Time.deltaTime*Flow);RefreshMeter();
                if(Gallons>=Capacity){State=Phase.Filled;MobileControls.I.Toast("Бак заправлен. Выньте пистолет.",3f);}
            }
        }
        void LateUpdate()
        {
            if (PhoneUI.IsOpen != phoneWasOpen) RefreshAimControls();
            if(State==Phase.Carrying||State==Phase.Returning)
            {
                var desired=view.transform.TransformPoint(new Vector3(.19f,-.21f,.42f));
                var direction=desired-view.transform.position;
                if(Physics.Raycast(view.transform.position,direction.normalized,out var hit,direction.magnitude,~(1<<2),QueryTriggerInteraction.Ignore))
                    desired=hit.point-direction.normalized*.09f;
                nozzle.SetPositionAndRotation(desired,view.transform.rotation*Quaternion.Euler(-16,-32,-12));
                var p=player.transform.position;var d=p-layout.dock;d.y=0;
                if(d.sqrMagnitude<=12.25f)lastSafe=p;
                else
                {
                    var capsule=player.GetComponent<CharacterController>();capsule.enabled=false;player.transform.position=lastSafe;capsule.enabled=true;
                    MobileControls.I.Toast("Шланг натянулся",1f);
                }
            }
            UpdateHose();
        }
        void Drive(float t)
        {
            var a=drivePath;
            while(waypoint+1<a.Length-1&&t>=a[waypoint+1].time)waypoint++;
            var p=a[waypoint];var q=a[waypoint+1];var u=Mathf.InverseLerp(p.time,q.time,t);
            var rot=Quaternion.Slerp(Quaternion.LookRotation(p.forward,p.up),Quaternion.LookRotation(q.forward,q.up),u);
            var position=Vector3.Lerp(p.pos,q.pos,u);
            float span=metres[waypoint+1]-metres[waypoint],distance=metres[waypoint]+span*u;
            float speed=span/Mathf.Max(.001f,q.time-p.time);
            float mph=speed*2.23694f*(crossing==null ? 1f : crossing.TravelRate(t));
            float yaw=Vector3.SignedAngle(p.forward,q.forward,p.up)*Mathf.Deg2Rad;
            float steer=Mathf.Atan2(2.64f*yaw,Mathf.Max(.01f,span))*Mathf.Rad2Deg;
            if(crossing!=null) crossing.Steer(t,speed,ref position,ref rot,ref steer);
            SetPose(car,position,rot);
            float remaining = State == Phase.Departing ? FilledFuel :
                Mathf.Lerp(StartingFuel,ParkingFuel,distance / Mathf.Max(1f,metres[metres.Length-1]));
            SetFuel(remaining);
            foreach(var part in layout.rig)
            {
                float angle;
                switch(part.name)
                {
                    case "Speed":angle=Mathf.Clamp(mph,0,120)*2.1f;break;
                    case "Fuel":
                    case "DriverDoor":continue;
                    case "Tach":angle=mph<.2f?0:252f*(780f+mph*42f)/8000f;break;
                    case "Steering":angle=-steer*14f;break;
                    default:
                        var roll=Quaternion.AngleAxis(-Mathf.Repeat(distance/part.radius*Mathf.Rad2Deg,360f),part.axis);
                        part.joint.localRotation=(part.name.EndsWith("F")?Quaternion.AngleAxis(steer,Vector3.up):Quaternion.identity)*roll;
                        continue;
                }
                part.joint.localRotation=Quaternion.AngleAxis(angle,part.axis);
            }
            view.transform.SetPositionAndRotation(car.TransformPoint(layout.eye),car.rotation*Quaternion.Euler(0, cabinLook.x, 0)*Quaternion.LookRotation(layout.sight)*Quaternion.Euler(cabinLook.y, 0, 0));
        }
        IEnumerator ExitCar(bool atPump)
        {
            State=Phase.Exiting;
            if(PhoneUI.I) PhoneUI.I.Close();
            GameState.I.SetMode(PlayMode.Interface);
            var hud=MobileControls.I;
            hud.SetAction(null,null);hud.SetSecondary(null,null);hud.ShowLook(false);RefreshAimControls();
            var feet=car.TransformPoint(new Vector3(-1.51f,.045f,-.64f));
            if(Physics.Raycast(feet+Vector3.up*.62f,Vector3.down,out var ground,1.3f,~(1<<2),QueryTriggerInteraction.Ignore))
                feet.y=ground.point.y+.025f;
            Vector3 direction=atPump ? layout.dock-feet : car.forward;
            float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            yield return cabin.StepOutside(feet,yaw);
            State=atPump ? Phase.Docked : Phase.RoadEnd;
            interactor.enabled=true;lastSafe=feet;
            hud.ShowStick(true);hud.ShowLook(true);RefreshAimControls();
            if(atPump) hud.Toast("Колонка 02. Возьмите заправочный пистолет.",4f);
        }
        void SetFuel(float fraction)
        {
            if(fuelSender!=null)fuelSender.joint.localRotation=Quaternion.AngleAxis(132f*fraction,fuelSender.axis);
            cabin.Fuel(fraction,State==Phase.Approach);
        }
        public string Prompt(bool tank)
        {
            if(tank)
            {
                if(State==Phase.Carrying)return "Вставить в бак";
                if(State==Phase.Filled)return "Вынуть пистолет";
            }
            else
            {
                if(State==Phase.Docked)return "Взять пистолет";
                if(State==Phase.Carrying||State==Phase.Returning)return "Вернуть пистолет";
            }
            return null;
        }
        public void Use(bool tank,PlayerController actor)
        {
            if(actor!=player||GameState.I.Paused||Prompt(tank)==null)return;
            var at=tank?layout.port:layout.dock;
            if((player.EyePosition-at).sqrMagnitude>2.3f*2.3f)return;
            if(tank&&State==Phase.Carrying)
            {
                State=Phase.Pumping;SetPose(nozzle,layout.insert,Quaternion.identity);
                MobileControls.I.Toast("Идёт заправка",2f);
            }
            else if(tank){State=Phase.Returning;lastSafe=player.transform.position;}
            else if(State==Phase.Docked){State=Phase.Carrying;lastSafe=player.transform.position;MobileControls.I.Toast("Поднесите пистолет к лючку Volvo",3f);}
            else
            {
                bool full=State==Phase.Returning;State=full?Phase.Complete:Phase.Docked;SetPose(nozzle,layout.dock,Quaternion.identity);
                if(full)MobileControls.I.Toast("Volvo заправлен. Можно вернуться за руль.",4f);
            }
        }
        TextMesh MeterRow(string name,int side,float height)
        {
            var position=new Vector3(12.34f+side*.428f,height,side*.138f);
            var text=Readout(name,position,Quaternion.LookRotation(Vector3.left*side),.024f);
            text.anchor=TextAnchor.MiddleRight;
            text.alignment=TextAlignment.Right;
            return text;
        }
        void RefreshMeter()
        {
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            string sale=(Gallons*3.79f).ToString("0.00",culture);
            string volume=Gallons.ToString("0.000",culture);
            foreach(var text in saleReadouts)text.text=sale;
            foreach(var text in volumeReadouts)text.text=volume;
            if(State==Phase.Pumping || State==Phase.Filled)
                SetFuel(Mathf.Lerp(ParkingFuel,FilledFuel,Gallons/Capacity));
        }
        void UpdateHose()
        {
            Vector3 a=new Vector3(12.60f,1.52f,-.61f),b=nozzle.TransformPoint(new Vector3(-.015f,-.092f,.002f));
            for(int i=0;i<hose.positionCount;i++)
            {
                float u=i/(float)(hose.positionCount-1);
                var p=Vector3.Lerp(a,b,u);float drop=4*u*(1-u);p.y=Mathf.Max(.24f,p.y-drop*.76f);
                p.x+=.12f*drop;p.z-=.16f*drop;hose.SetPosition(i,p);
            }
        }
        static void SetPose(Transform t,Vector3 p,Quaternion q){t.SetPositionAndRotation(p,q);}
        void AddSpot(string name,Vector3 p,Vector3 size,bool tank)
        {
            var go=new GameObject(name);go.transform.SetParent(site);go.transform.position=p;
            var c=go.AddComponent<BoxCollider>();c.isTrigger=true;c.size=size;
            var spot=go.AddComponent<PineBendFuelSpot>();spot.station=this;spot.tank=tank;spot.maxDistance=2.2f;
        }
        TextMesh Readout(string name,Vector3 pos,Quaternion rot,float size)
        {
            var go=new GameObject(name);go.transform.SetParent(site);go.transform.SetPositionAndRotation(pos,rot);
            var t=go.AddComponent<TextMesh>();t.anchor=TextAnchor.MiddleCenter;t.alignment=TextAlignment.Center;t.characterSize=size;t.fontSize=32;
            t.color=new Color(.8f,.86f,.57f);
            var renderer=go.GetComponent<MeshRenderer>();
            if(!displayInk)
            {
                displayInk=new Material(Resources.Load<Shader>("PineBendReadout"));
                displayInk.mainTexture=renderer.sharedMaterial.mainTexture;
            }
            renderer.sharedMaterial=displayInk;
            return t;
        }
        void OnDestroy()
        {
            if(crossing!=null) crossing.Dispose();
            if(displayInk)Destroy(displayInk);
            if(packageInk)Destroy(packageInk);
        }
        void Barrier(string name,Vector3 pos,Vector3 size,Transform parent=null)
        {
            var box=new GameObject(name);box.transform.SetParent(parent?parent:site,false);box.transform.localPosition=pos;box.AddComponent<BoxCollider>().size=size;
        }
        void InstallColliders()
        {
            Barrier("Forecourt floor",new Vector3(22,-.118f,-2),new Vector3(30,.24f,77));
            Barrier("Wagon body",new Vector3(0,.70f,-.08f),new Vector3(1.70f,1.17f,4.62f),car);
            foreach(float y in new[]{-10f,0f})Barrier("Dispenser housing",new Vector3(12.34f,1.05f,y),new Vector3(.72f,2.1f,1.0f));
            Barrier("East wall",new Vector3(35.80f,1.62f,1),new Vector3(.22f,3.2f,15));
            foreach(float z in new[]{-6.4f,8.4f})Barrier("End wall",new Vector3(30.4f,1.62f,z),new Vector3(11,3.2f,.22f));
            Barrier("South shop window",new Vector3(25,1.35f,-3.04f),new Vector3(.12f,2.7f,6.54f));
            Barrier("North shop window",new Vector3(25,1.35f,5.08f),new Vector3(.12f,2.7f,6.62f));
            Barrier("Checkout",new Vector3(31.6f,.49f,1.8f),new Vector3(1.14f,.98f,4.72f));
            foreach(var p in new[]{new Vector3(28.2f,.82f,-3.8f),new Vector3(32.6f,.82f,-4.8f),new Vector3(29,.82f,6.65f),new Vector3(34.8f,.82f,-1.8f)})
                Barrier("Pantry aisle",p,new Vector3(.72f,1.64f,p.x<28.5f?3.1f:2.55f));
            Barrier("Back wall fittings",new Vector3(35.15f,1.12f,.1f),new Vector3(.89f,2.24f,12.70f));
            Barrier("Travel display",new Vector3(32.23f,1.2f,7.99f),new Vector3(3.24f,2.4f,.55f));
        }
        public void LeaveStation()
        {
            if(State!=Phase.Complete||GameState.I.Paused)return;
            lastDeparture=new StationCheckpoint {minutes=clock.startMinutes+(float)clock.Elapsed/60,
                radioOn=GetComponent<PineBendRadio>().Powered};
            State=Phase.Departing;driveTime=0;waypoint=0;SetTrack(layout.departure);
            // Place the crossing on the same road interpolation the wagon follows.
            int after=Array.FindIndex(drivePath, point=>point.time>=MillerStagCrossing.CrossingTime);
            var p=drivePath[after-1];var q=drivePath[after];
            float u=Mathf.InverseLerp(p.time,q.time,MillerStagCrossing.CrossingTime);
            var facing=Quaternion.Slerp(Quaternion.LookRotation(p.forward,p.up),Quaternion.LookRotation(q.forward,q.up),u);
            crossing=new MillerStagCrossing(this,car,Vector3.Lerp(p.pos,q.pos,u),facing);
            interactor.enabled=false;player.enabled=false;player.GetComponent<CharacterController>().enabled=false;
            EnterDrivingView();
            Drive(0);
        }
        internal void RetryFromStation()
        {
            if(reloading || State!=Phase.Crashed || !Endings.I || !Endings.I.ButtonsReady) return;
            reloading=true;
            pendingRetry=lastDeparture;
            GameState.I.Restart();
        }
        void InstallLighting()
        {
            RenderSettings.fog=true;
            RenderSettings.fogMode=FogMode.ExponentialSquared;
            RenderSettings.fogColor=new Color(.018f,.026f,.042f);
            RenderSettings.fogDensity=.031f;
            RenderSettings.ambientLight=new Color(.14f,.155f,.18f);
            view.backgroundColor=RenderSettings.fogColor;
            view.farClipPlane=160;
            var moon=RenderSettings.sun;
            if (!moon)
                foreach(var light in FindObjectsByType<Light>())
                    if(light.type==LightType.Directional && light.gameObject.scene==gameObject.scene){moon=light;break;}
            if(moon)moon.intensity=.12f;
            foreach(float x in new[]{10.7f,16.0f})foreach(float z in new[]{-10f,-3f,3f})LightAt(site,new Vector3(x,3.85f,z),new Color(1,.86f,.65f),4.8f,10);
            foreach(float z in new[]{-4f,1f,6f})LightAt(site,new Vector3(30.1f,2.80f,z),new Color(1,.83f,.62f),5.2f,9);
            foreach(float x in new[]{-.61f,.61f})
            {
                var lamp=LightAt(car,new Vector3(x,.66f,1.98f),new Color(1,.92f,.77f),400f,55);
                lamp.type=LightType.Spot;lamp.spotAngle=47;lamp.innerSpotAngle=25;lamp.transform.localRotation=Quaternion.Euler(3.2f,x<0?-3f:4f,0);
            }
        }
        static Light LightAt(Transform parent,Vector3 local,Color c,float power,float range)
        {
            var go=new GameObject("Practical light");go.transform.SetParent(parent,false);go.transform.localPosition=local;
            var l=go.AddComponent<Light>();l.type=LightType.Point;l.color=c;l.intensity=power;l.range=range;l.shadows=LightShadows.None;return l;
        }
    }
}
