using System.Collections;
using UnityEngine;

namespace Sputnik
{
    public sealed class VolvoNightCabin : MonoBehaviour
    {
        public const float Reserve = .05f;
        Transform car, door;
        PineBendNight chapter;
        GameObject telltale;
        Material dialInk, canopyInk;
        AudioSource dashAudio, doorAudio;
        AudioClip chirp, release, shut;
        bool warned;

        public void Install(PineBendNight story, Transform vehicle)
        {
            car = vehicle; chapter = story;
            door = car.Find("Movement DriverDoor");
            dashAudio = Emitter(car,"Dashboard buzzer",new Vector3(-.5f,.85f,.42f));
            doorAudio = Emitter(door,"Door latch",new Vector3(0,.27f,-.87f));
            chirp=Resources.Load<AudioClip>("MillerNight/ReserveChime");
            release=Resources.Load<AudioClip>("MillerNight/DoorLatch");
            shut=Resources.Load<AudioClip>("MillerNight/DoorSeal");

            var shader=Resources.Load<Shader>("MillerNight/PineBendOptics");
            dialInk=new Material(shader);
            dialInk.mainTexture=Resources.Load<Texture2D>("MillerNight/ReserveFace");
            telltale=Panel(car,"LOW FUEL",new Vector3(-.52192f,.8310f,.4161f),
                Quaternion.Euler(15,0,0),new Vector2(.05661f,.0156f),dialInk);
            telltale.SetActive(false);
            // The station canopy's warm fascia can be recognized beyond the headlight throw.
            canopyInk=new Material(shader);
            var forecourt=story.site;
            foreach(float x in new[]{10.7f,16.0f})
                Panel(forecourt,"Canopy lamp lens",new Vector3(x,3.83f,-10.05f),Quaternion.identity,new Vector2(1.05f,.105f),canopyInk);
            UpdateCanopy();
            var rain=new GameObject("Drizzle at windscreen");
            rain.transform.SetParent(car,false);
            rain.AddComponent<MillerDrizzle>();
        }

        static AudioSource Emitter(Transform parent,string label,Vector3 position)
        {
            var obj=new GameObject(label);obj.transform.SetParent(parent,false);obj.transform.localPosition=position;
            var source=obj.AddComponent<AudioSource>();source.playOnAwake=false;
            source.spatialBlend=.82f;source.dopplerLevel=0;source.minDistance=1.5f;source.maxDistance=8f;
            return source;
        }

        static GameObject Panel(Transform parent,string label,Vector3 position,Quaternion rotation,Vector2 size,Material ink)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Quad);go.name=label;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent,false);go.transform.SetLocalPositionAndRotation(position,rotation);
            go.transform.localScale=new Vector3(size.x,size.y,1);
            var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterial=ink;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;return go;
        }

        void LateUpdate() { UpdateCanopy(); }
        void UpdateCanopy()
        {
            float d=Vector3.Distance(chapter.view.transform.position, chapter.site.TransformPoint(new Vector3(13,3.83f,-10)));
            float g=Mathf.SmoothStep(0,1,Mathf.InverseLerp(107,73,d));
            canopyInk.color=new Color(1,.79f,.50f,g*.84f);
        }

        public void Fuel(float fraction, bool drivingIn)
        {
            bool low=fraction<=Reserve;
            if(telltale.activeSelf!=low)telltale.SetActive(low);
            if(low && drivingIn && !warned)
            {
                warned=true;
                dashAudio.PlayOneShot(chirp,.79f);
            }
        }

        static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

        public IEnumerator StepOutside(Vector3 feet, float yaw)
        {
            var view=chapter.view.transform;
            Vector3 from=car.InverseTransformPoint(view.position);
            Quaternion initial=view.rotation;
            Vector3 lean=new Vector3(-.56f,1.15f,-.20f);
            Vector3 sill=new Vector3(-.94f,1.20f,-.38f);
            Vector3 outside=car.InverseTransformPoint(feet+Vector3.up*(chapter.player.eyeHeight-.09f));
            Quaternion towardDoor=car.rotation*Quaternion.Euler(12,-83,-3);
            Quaternion forward=Quaternion.Euler(5,yaw,0);
            bool released=false, sealing=false, walkingBlend=false;
            for(float t=0;t<3.36f;t+=Time.deltaTime)
            {
                if(t>=.29f && !released){doorAudio.PlayOneShot(release,.76f);released=true;}
                float swing=Ease(.30f,1.08f,t)*(1-Ease(2.40f,3.13f,t));
                door.localRotation=Quaternion.AngleAxis(69*swing,Vector3.up);
                if(!walkingBlend)
                {
                    Vector3 p=Vector3.Lerp(from,lean,Ease(0,.65f,t));
                    p=Vector3.Lerp(p,sill,Ease(.86f,1.55f,t));
                    p=Vector3.Lerp(p,outside,Ease(1.32f,2.18f,t));
                    Quaternion q=Quaternion.Slerp(initial,towardDoor,Ease(0,.84f,t));
                    q=Quaternion.Slerp(q,forward,Ease(1.44f,2.25f,t));
                    view.SetPositionAndRotation(car.TransformPoint(p),q);
                    if(t>=2.22f)
                    {
                        walkingBlend=true;
                        chapter.player.standFeet=feet;chapter.player.standYaw=yaw;
                        chapter.player.enabled=true;
                        chapter.player.StandUp();
                    }
                }
                if(t>=3.09f && !sealing){doorAudio.PlayOneShot(shut,.81f);sealing=true;}
                yield return null;
            }
            door.localRotation=Quaternion.identity;
            while(chapter.player.Busy)yield return null;
        }

        void OnDestroy()
        {
            if(dialInk)Destroy(dialInk);
            if(canopyInk)Destroy(canopyInk);
        }
    }
}
