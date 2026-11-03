using UnityEngine;
using UnityEngine.Rendering;
namespace SidneyHarbor
{
    /// <summary>Shared first/third-person controller with camera collision and an animated body.</summary>
    public class HarborAvatarView:MonoBehaviour
    {
        public bool ThirdPerson{get;private set;}
        public float CameraDistance{get;private set;}
        public Animator Animator{get;private set;}
        HarborGame game;Transform model;Renderer[] renderers;ShadowCastingMode[] originalShadows;bool? bodyVisible;float zoom=3.6f;int state=-1;
        static readonly RaycastHit[] cameraHits=new RaycastHit[16];
        static readonly Collider[] cameraOverlaps=new Collider[16];
        public string Emote{get;private set;}="";float emoteUntil;
        public bool Seated{get;private set;}
        public void Initialize(HarborGame owner)
        {
            game=owner;gameObject.layer=8;
            Rebuild();ThirdPerson=game.State.thirdPerson;RefreshVisibility();
        }
        public void Rebuild()
        {
            if(model)Destroy(model.gameObject);int preset=game.State.avatarPreset;string key=HarborAppearance.Keys[preset];
            var o=Instantiate(Resources.Load<GameObject>("Characters/Resident"+key),transform);o.name="Player visual";model=o.transform;
            foreach(var t in o.GetComponentsInChildren<Transform>())t.gameObject.layer=8;
            Animator=o.GetComponent<Animator>();if(!Animator)Animator=o.AddComponent<Animator>();Animator.runtimeAnimatorController=Resources.Load<RuntimeAnimatorController>("Residents"+key);Animator.applyRootMotion=false;Animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            HarborAppearance.Dress(o,preset,game.State.outfit,game.State.skinTone);renderers=o.GetComponentsInChildren<Renderer>();
            originalShadows=new ShadowCastingMode[renderers.Length];for(int i=0;i<renderers.Length;i++)originalShadows[i]=renderers[i].shadowCastingMode;
            bodyVisible=null;state=-1;RefreshVisibility();
        }
        public void PlayEmote(string name,float duration=4)
        {
            if(!Animator.HasState(0,Animator.StringToHash(name)))return;
            Emote=name;emoteUntil=Time.time+duration;ThirdPerson=true;game.State.thirdPerson=true;RefreshVisibility();Animator.speed=1;Animator.CrossFadeInFixedTime(name,.18f);state=-1;
        }
        public void SetSeat(bool value){Seated=value;if(value)PlayEmote("Sit",86400);else StopEmote();}
        public void Face(float yaw){if(model)model.rotation=Quaternion.Euler(0,yaw,0);}
        public void StopEmote(){Emote="";Seated=false;state=-1;}
        void RefreshVisibility(){SetBodyVisible(ThirdPerson);}
        void SetBodyVisible(bool visible)
        {
            if(bodyVisible==visible||renderers==null)return;
            bodyVisible=visible;
            for(int i=0;i<renderers.Length;i++)if(renderers[i])renderers[i].shadowCastingMode=visible?originalShadows[i]:originalShadows[i]==ShadowCastingMode.Off?ShadowCastingMode.Off:ShadowCastingMode.ShadowsOnly;
        }
        public void Toggle(){ThirdPerson=!ThirdPerson;game.State.thirdPerson=ThirdPerson;RefreshVisibility();game.ui.Toast(ThirdPerson?"Third-person view. Mouse to orbit, scroll to zoom. V switches view.":"First-person view. V switches view.");}
        public void FirstPerson(){ThirdPerson=false;game.State.thirdPerson=false;RefreshVisibility();}
        public void Tick(float yaw,float pitch,Vector3 velocity)
        {
            var speed=new Vector2(velocity.x,velocity.z).magnitude;int next=speed<.15f?0:speed>3.3f?2:1;
            if(Emote!=""&&(Time.time>emoteUntil||speed>.2f))StopEmote();
            if(Emote==""){if(next!=state){state=next;Animator.CrossFadeInFixedTime(next==0?"Idle":next==1?"Walk":"Run",.18f);}Animator.speed=next==1?Mathf.Clamp(speed/1.65f,.7f,1.55f):next==2?1.35f:1;}
            var facing=ThirdPerson&&speed>.1f?Quaternion.LookRotation(new Vector3(velocity.x,0,velocity.z)):Quaternion.Euler(0,yaw,0);
            if(!Seated)model.rotation=Quaternion.Slerp(model.rotation,facing,Time.deltaTime*12);
            var rotation=Quaternion.Euler(pitch,yaw,0);var pivot=transform.position+Vector3.up*1.63f;
            if(!ThirdPerson){game.view.nearClipPlane=.1f;game.view.transform.SetPositionAndRotation(pivot,rotation);CameraDistance=0;return;}
            zoom=Mathf.Clamp(zoom-Input.mouseScrollDelta.y*.4f,1.7f,5.5f);
            var direction=rotation*new Vector3(.10f,.06f,-1);direction.Normalize();float length=zoom;
            const int mask=~(1<<8);
            if(Physics.SphereCast(pivot,.22f,direction,out var hit,zoom,mask,QueryTriggerInteraction.Ignore))length=Mathf.Max(.12f,hit.distance-.07f);
            // A forward cast can miss a one-sided wall or start inside it. Cast back from
            // the proposed camera position, then retreat if the lens still overlaps geometry.
            if(length>.5f)
            {
                int n=Physics.SphereCastNonAlloc(pivot+direction*length,.18f,-direction,cameraHits,length-.5f,mask,QueryTriggerInteraction.Ignore);
                float limit=length;
                for(int i=0;i<n;i++)if(cameraHits[i].distance>0)limit=Mathf.Min(limit,length-cameraHits[i].distance-.2f);
                length=Mathf.Max(.12f,limit);
            }
            for(int k=0;k<16&&length>.12f;k++)
            {
                int n=Physics.OverlapSphereNonAlloc(pivot+direction*length,.12f,cameraOverlaps,mask,QueryTriggerInteraction.Ignore);
                if(n==0)break;
                length=Mathf.Max(.12f,length-.25f);
            }
            // Pull in immediately at a wall; ease back out when the path clears.
            if(CameraDistance>0&&length>CameraDistance)length=Mathf.Lerp(CameraDistance,length,1-Mathf.Exp(-8f*Time.deltaTime));
            CameraDistance=length;game.view.nearClipPlane=length<.5f?.1f:.15f;
            game.view.transform.SetPositionAndRotation(pivot+direction*length,rotation);
            SetBodyVisible(length>=.65f);
        }
    }
}
