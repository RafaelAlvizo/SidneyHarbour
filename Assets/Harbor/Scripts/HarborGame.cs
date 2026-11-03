using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor
{
    [RequireComponent(typeof(CharacterController))]
    public class HarborGame:MonoBehaviour
    {
        public Camera view; public HarborWorld world; public HarborUI ui;
        public HarborState State{get;private set;}
        public bool Started{get;private set;}
        public bool IsModal=>ui&&ui.Modal;
        public bool AtHome=>HarborWorld.HomeArea.Contains(new Vector2(transform.position.x,transform.position.z));
        public HarborLife Life=>GetComponent<HarborLife>();
        public string Location=>Life&&Life.CurrentVenue?Life.CurrentVenue.title.ToUpperInvariant():transform.position.z<-175?"SOUTH TERRACES":transform.position.x<-74&&transform.position.z<-30&&transform.position.z>-86?"BEACON GREEN":transform.position.x>74&&transform.position.z<-95?"MARINER GARDENS":transform.position.x>74&&transform.position.z<-20?"BEACON SHOPS":transform.position.x>75?"BLUE WHARF":transform.position.z<-30?"THE TERRACES":transform.position.z<-17?"BEACON AVENUE":AtHome?"16 WILLOW LANE":transform.position.z>19?"THE OLD PIER":transform.position.z>8?"SIDNEY QUAY":"WILLOW LANE";
        public HarborInteractable Focus{get;private set;}
        public HarborPlaced FocusFurniture{get;private set;}
        public float ChoreProgress{get;private set;}
        public bool Decorating=>preview!=null;
        public bool PlacementValid{get;private set;}
        public int[] Quilt=new int[25]; public int SelectedFabric;public int Stitches,PerfectStitches;public bool SewingPhase;
        public float Needle=>Mathf.PingPong(Time.unscaledTime*.82f,1);
        public HarborAvatarView Avatar{get;private set;}
        Vector3 previousCameraVelocity;
        CharacterController body; Vector3 velocity;float pitch,yaw,footstep,saveTimer,focusTimer;
        AudioSource fx,ambient;AudioClip step,click,reward,stitch;
        string placementId;GameObject preview;float placementYaw;Vector3 placementPoint;
        Renderer[] previewRenderers;Material[][] previewMaterials;bool? previewColor;
        readonly Dictionary<string,GameObject> placed=new Dictionary<string,GameObject>();
        readonly Collider[] overlaps=new Collider[32];
        Material ghostGood,ghostBad;
        HarborInteractable working;bool saveHealthy=true;
        void Awake()
        {
            string status="";State=HarborSmoke.Enabled?new HarborState():HarborSave.Read(out status);Application.runInBackground=HarborSmoke.Enabled;body=GetComponent<CharacterController>();
            body.height=1.8f;body.radius=.28f;body.center=new Vector3(0,.9f,0);body.stepOffset=.25f;body.slopeLimit=45;body.skinWidth=.035f;
            if(!view)view=Camera.main;
            view.nearClipPlane=Mathf.Max(.15f,view.nearClipPlane);
            // Existing scenes contain single-level LODs that drop small props too soon.
            // Adjust only those groups, once; full-size buildings keep their authored range.
            foreach(var group in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if(group.size>=1.25f)continue;
                var lods=group.GetLODs();
                if(lods.Length!=1||Mathf.Abs(lods[0].screenRelativeTransitionHeight-.009f)>.0005f)continue;
                lods[0].screenRelativeTransitionHeight=.005f;
                group.SetLODs(lods);
            }
            fx=gameObject.AddComponent<AudioSource>();fx.spatialBlend=0;
            ambient=gameObject.AddComponent<AudioSource>();ambient.clip=Resources.Load<AudioClip>("Audio/harbor_air");ambient.loop=true;ambient.volume=.42f;ambient.Play();gameObject.AddComponent<HarborSoundscape>().Initialize(this,ambient);
            step=Resources.Load<AudioClip>("Audio/step");click=Resources.Load<AudioClip>("Audio/click");reward=Resources.Load<AudioClip>("Audio/reward");stitch=Resources.Load<AudioClip>("Audio/stitch");
            ApplySettings();
            ghostGood=Ghost(new Color(.35f,.84f,.62f,.55f));ghostBad=Ghost(new Color(.95f,.28f,.2f,.55f));
            foreach(var f in State.furniture)SpawnFurniture(f);
            RefreshChores();
            if(!ui)ui=gameObject.AddComponent<HarborUI>();ui.Initialize(this);
            Avatar=gameObject.AddComponent<HarborAvatarView>();Avatar.Initialize(this);
            if(status!="")ui.Toast(status);
        }
        void Start(){ui.MainMenu();SetMenuCamera();if(Array.IndexOf(Environment.GetCommandLineArgs(),"-harborCozyTest")>=0)StartCoroutine(HarborCozyAudit.Run(this));else if(Array.IndexOf(Environment.GetCommandLineArgs(),"-harborCityTest")>=0)StartCoroutine(HarborCityAudit.Run(this));else if(Array.IndexOf(Environment.GetCommandLineArgs(),"-harborSmoke")>=0)StartCoroutine(HarborSmoke.Run(this));else if(Array.IndexOf(Environment.GetCommandLineArgs(),"-harborInputTest")>=0)StartCoroutine(HarborInputAudit.Run(this));}
        public void Begin()
        {
            Started=true;Vector3 p=State.position;
            if(p.x<-176||p.x>176||p.z<-199||p.z>48||p.y<-2||p.y>4||p==new Vector3(0,.2f,6))p=HarborWorld.Spawn;
            Teleport(p,State.yaw);pitch=Mathf.Clamp(State.pitch,-75,75);ui.Close();
            ui.Toast("Welcome to Sidney Harbor. WASD to walk, E to interact. C for style, B for emotes, M for the map.");
        }
        public void Teleport(Vector3 p,float angle){body.enabled=false;transform.position=p;body.enabled=true;yaw=angle;pitch=0;velocity=Vector3.zero;Physics.SyncTransforms();UpdateCamera();}
        public void RefreshActivityView(){previousCameraVelocity=Vector3.zero;Avatar.Face(yaw);UpdateCamera();}
        public void ReturnHome(){Avatar.StopEmote();CancelPlacement();Teleport(HarborWorld.Spawn,180);ui.Close();Save();}
        void SetMenuCamera(){view.transform.position=new Vector3(27,8.3f,25);view.transform.LookAt(new Vector3(-6,2.6f,-3));}
        void Update()
        {
            if(Input.GetKeyDown(KeyCode.F11))Screen.fullScreen=!Screen.fullScreen;
            if(!Started)return;
            if(Input.GetKeyDown(KeyCode.Escape))
            {
                if(Decorating)CancelPlacement();else if(IsModal)ui.Close();else ui.Pause();
            }
            if(IsModal){ChoreProgress=0;working=null;return;}
            if(Cursor.lockState!=CursorLockMode.Locked){Cursor.lockState=CursorLockMode.Locked;Cursor.visible=false;}
            if(Input.GetKeyDown(KeyCode.Tab)){ui.Journal();return;}
            if(Input.GetKeyDown(KeyCode.I)){ui.Inventory();return;}
            if(Input.GetKeyDown(KeyCode.M)){ui.Map();return;}
            if(Input.GetKeyDown(KeyCode.V)){Avatar.Toggle();UpdateCamera();}
            if(Input.GetKeyDown(KeyCode.C)){ui.Wardrobe();return;}
            if(Input.GetKeyDown(KeyCode.B)){ui.EmoteMenu();return;}
            if(Input.GetKeyDown(KeyCode.J)){ui.TownJournal();return;}
            if(Avatar.Seated&&(Input.GetKeyDown(KeyCode.E)||Mathf.Abs(Input.GetAxisRaw("Horizontal"))+Mathf.Abs(Input.GetAxisRaw("Vertical"))>.1f)){Life.Stand();return;}
            if(Input.GetKeyDown(KeyCode.H)){if(AtHome)ui.Catalogue(false);else ui.Toast("Decorate inside your cottage. Press M for the map.");return;}
            Move();
            if(Decorating){UpdatePlacement();return;}
            UpdateFocus();
            if(Focus&&Focus.kind==InteractionKind.Chore&&!State.chores.Contains(Focus.id))
            {
                if(Input.GetKey(KeyCode.E))
                {
                    if(working!=Focus){working=Focus;ChoreProgress=0;}
                    ChoreProgress+=Time.deltaTime/Focus.seconds;
                    if(ChoreProgress>=1){State.Chore(Focus.id);RefreshChores();ui.Toast("A little better than before. +25 coins");Sound("reward");Save();ChoreProgress=0;working=null;}
                }else{ChoreProgress=0;working=null;}
            }
            else
            {
                ChoreProgress=0;working=null;
                if(Input.GetKeyDown(KeyCode.E)){if(Focus)Interact(Focus);else if(FocusFurniture)ui.FurnitureActions(FocusFurniture);}
            }
            saveTimer+=Time.deltaTime;if(saveTimer>30){saveTimer=0;Save();}
            if(transform.position.y<-4)ReturnHome();
        }
        void Move()
        {
            yaw+=Input.GetAxisRaw("Mouse X")*State.sensitivity;pitch=Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*State.sensitivity,-78,78);
            Vector2 input=new Vector2(Input.GetAxisRaw("Horizontal"),Input.GetAxisRaw("Vertical"));input=Vector2.ClampMagnitude(input,1);
            if(Avatar.Seated){previousCameraVelocity=Vector3.zero;UpdateCamera();return;}
            var direction=Quaternion.Euler(0,yaw,0)*new Vector3(input.x,0,input.y);
            float speed=Input.GetKey(KeyCode.LeftShift)?5.5f:2.5f;if(Decorating)speed=2;
            velocity.x=Mathf.MoveTowards(velocity.x,direction.x*speed,18*Time.deltaTime);velocity.z=Mathf.MoveTowards(velocity.z,direction.z*speed,18*Time.deltaTime);
            velocity.y=body.isGrounded?-2:Mathf.Max(-25,velocity.y-20*Time.deltaTime);
            body.Move(velocity*Time.deltaTime);previousCameraVelocity=velocity;UpdateCamera();
            if(body.isGrounded&&input.sqrMagnitude>.1f){footstep+=Time.deltaTime*speed;if(footstep>.95f){footstep=0;fx.pitch=UnityEngine.Random.Range(.9f,1.1f);fx.PlayOneShot(step,.35f);}}
        }
        void UpdateCamera(){if(Avatar)Avatar.Tick(yaw,pitch,previousCameraVelocity);else{view.transform.position=transform.position+Vector3.up*1.63f;view.transform.rotation=Quaternion.Euler(pitch,yaw,0);}}
        public void LookAt(Vector3 target){var d=target-view.transform.position;yaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;pitch=-Mathf.Atan2(d.y,new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg;UpdateCamera();}
        public void UpdateFocus()
        {
            Focus=null;FocusFurniture=null;
            if(Physics.Raycast(view.ViewportPointToRay(new Vector3(.5f,.5f,0)),out var hit,3.5f+(Avatar?Avatar.CameraDistance:0),~(1<<8),QueryTriggerInteraction.Ignore) && Vector3.Distance(transform.position+Vector3.up,hit.point)<3.7f)
            {
                Focus=hit.collider.GetComponentInParent<HarborInteractable>();FocusFurniture=hit.collider.GetComponentInParent<HarborPlaced>();
            }
        }
        public void Interact(HarborInteractable target)
        {
            Sound("click");
            switch(target.kind)
            {
                case InteractionKind.Neighbor:Life.Talk(target.id);break;
                case InteractionKind.Venue:Life.OpenVenue(target.id);break;
                case InteractionKind.Activity:Life.BeginActivity(target.id);break;
                case InteractionKind.Wardrobe:ui.Wardrobe();break;
                case InteractionKind.Seat:Life.Sit(target.transform);break;
                case InteractionKind.Discovery:Life.Collect(target.id);break;
                case InteractionKind.Market:ui.Market();break;
                case InteractionKind.Kitchen:ui.Kitchen();break;
                case InteractionKind.Mail:ui.Letter();break;
                case InteractionKind.Board:ui.Commissions();break;
                case InteractionKind.Supplies:ui.Supplies();break;
                case InteractionKind.Furniture:ui.Catalogue(true);break;
                case InteractionKind.Sewing:
                    if(State.CanCraft)StartQuilt();else ui.CraftUnavailable();break;
                case InteractionKind.Sleep:ui.Rest();break;
                case InteractionKind.Home:ui.Info(target.id,"The doors are closed for the afternoon. Needle & Thread and Woods & Co. are open along Willow Lane.");break;
            }
        }
        public void Welcome(){if(!State.welcomeRead){State.welcomeRead=true;State.coins+=40;Sound("reward");Save();ui.Toast("A welcome gift: 40 coins. Find the harbor noticeboard.");}ui.Close();}
        public void Accept(){if(State.Accept()){Save();ui.Toast("Commission accepted. Your journal has the supply list.");}ui.Commissions();}
        public void Deliver(){int value=State.Deliver();if(value>0){Sound("reward");Save();ui.Toast("Quilt delivered. +"+value+" coins. Thank you for making this place feel like home.");}ui.Commissions();}
        public bool Purchase(string id,int price,int amount=1)
        {
            if(!State.Buy(id,price,amount)){ui.Toast("You need more coins, or your inventory is full.");return false;}
            Save();Sound("click");ui.Toast("Added to your inventory.");return true;
        }
        public void RestDay(){State.NextDay();RefreshChores();Save();ui.Close();ui.Toast("Day "+State.day+". A fresh start. Neighborhood chores are available again.");}
        void RefreshChores(){foreach(var target in FindObjectsByType<HarborInteractable>())if(target.kind==InteractionKind.Chore)foreach(Transform child in target.transform)if(child.name=="Loose leaves")child.gameObject.SetActive(!State.chores.Contains(target.id));}
        public void StartQuilt(){for(int i=0;i<25;i++)Quilt[i]=-1;SelectedFabric=0;Stitches=0;PerfectStitches=0;SewingPhase=false;ui.QuiltStudio();}
        public void PaintTile(int index){if(index<0||index>=25||SewingPhase)return;Quilt[index]=SelectedFabric;Sound("stitch");ui.RefreshQuilt();}
        public bool BeginSewing(){if(!QuiltRules.Complete(Quilt,State.commissions)){ui.Toast("A few patches differ from the reference. Check the colors before sewing.");return false;}SewingPhase=true;ui.ClearToast();ui.QuiltStudio();return true;}
        public void Sew()
        {
            if(!SewingPhase||Stitches>=12)return;
            float n=Needle;if(n<.32f||n>.68f){ui.Toast("Wait until the needle reaches the marked band.");return;}
            Stitches++;if(n>.43f&&n<.57f)PerfectStitches++;Sound("stitch");
            if(Stitches>=12){if(State.Craft()){Save();Sound("reward");ui.QuiltResult(PerfectStitches);}else ui.CraftUnavailable();SewingPhase=false;}
            else ui.RefreshSewing();
        }
        public void StartPlacement(string id)
        {
            if(!AtHome||State.Count(id)<1){ui.Toast("Place owned furniture inside your cottage.");return;}
            CancelPlacement();Avatar.FirstPerson();UpdateCamera();placementId=id;placementYaw=Mathf.Round(yaw/45)*45;
            var item=HarborCatalog.Find(id);preview=CreateFurnitureModel(item,Vector3.zero,placementYaw);if(!preview)return;
            foreach(var c in preview.GetComponentsInChildren<Collider>())c.enabled=false;
            previewRenderers=preview.GetComponentsInChildren<Renderer>();previewMaterials=new Material[previewRenderers.Length][];for(int i=0;i<previewRenderers.Length;i++)previewMaterials[i]=previewRenderers[i].sharedMaterials;previewColor=null;
            ui.Close();ui.Toast("Aim at the floor. Left click to place, Q / R to rotate, Esc to cancel.");
        }
        void UpdatePlacement()
        {
            if(Input.GetKeyDown(KeyCode.Q))placementYaw-=45;if(Input.GetKeyDown(KeyCode.R))placementYaw+=45;
            var ray=view.ViewportPointToRay(new Vector3(.5f,.5f));var plane=new Plane(Vector3.up,new Vector3(0,.18f,0));
            PlacementValid=false;
            if(plane.Raycast(ray,out float enter)&&enter<7)
            {
                var p=ray.GetPoint(enter);p.x=Mathf.Round(p.x*4)/4;p.z=Mathf.Round(p.z*4)/4;p.y=.185f;
                placementPoint=p;preview.transform.SetPositionAndRotation(p,Quaternion.Euler(0,placementYaw,0));
                PlacementValid=CanPlace(HarborCatalog.Find(placementId),p,placementYaw);
            }
            if(previewColor!=PlacementValid){for(int i=0;i<previewRenderers.Length;i++){var mats=previewMaterials[i];for(int j=0;j<mats.Length;j++)mats[j]=PlacementValid?ghostGood:ghostBad;previewRenderers[i].sharedMaterials=mats;}previewColor=PlacementValid;}
            if(Input.GetMouseButtonDown(0)){if(PlacementValid)CommitPlacement();else ui.Toast("Leave room around the furniture and keep the doorway clear.");}
        }
        public bool CanPlace(CatalogItem item,Vector3 p,float angle)
        {
            if(item==null||!AtHome)return false;
            var rot=Quaternion.Euler(0,angle,0);var half=item.size*.5f;
            for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2){var corner=p+rot*new Vector3(x*half.x,0,z*half.z);if(!HarborWorld.HomeArea.Contains(new Vector2(corner.x,corner.z)))return false;}
            // Keep a clear arrival path regardless of furniture size.
            if(p.z+half.z>-6.1f&&Mathf.Abs(p.x+16)<half.x+1.05f)return false;
            // Rugs lie beneath other furnishings, but may not intersect walls.
            var center=p+Vector3.up*(half.y+.035f);
            int n=Physics.OverlapBoxNonAlloc(center,half*.94f,overlaps,rot,~0,QueryTriggerInteraction.Ignore);
            if(n==overlaps.Length)return false;
            for(int i=0;i<n;i++)
            {
                var c=overlaps[i];if(!c||(preview&&c.transform.IsChildOf(preview.transform)))continue;
                if(c==body||c.transform.IsChildOf(transform)){if(item.id=="rug")continue;return false;}
                if(c.GetComponentInParent<HarborInteractable>())return false;
                var furniture=c.GetComponentInParent<HarborPlaced>();if(item.id=="rug"&&furniture)continue;if(furniture&&furniture.item=="rug")continue;
                return false;
            }
            return true;
        }
        public bool CommitPlacement()
        {
            var item=HarborCatalog.Find(placementId);
            if(!PlacementValid||!CanPlace(item,placementPoint,placementYaw)||!State.Place(placementId,placementPoint,placementYaw,out var saved))return false;
            SpawnFurniture(saved);CancelPlacement();Save();Sound("reward");ui.Toast("Placed. Your cottage is becoming your own.");return true;
        }
        public void CancelPlacement(){if(preview)Destroy(preview);preview=null;placementId=null;PlacementValid=false;}
        public void StoreFurniture(string guid)
        {
            if(State.Store(guid)){if(placed.TryGetValue(guid,out var o)){Destroy(o);placed.Remove(guid);}Save();Sound("click");ui.Toast("Returned to your catalogue.");}ui.Close();
        }
        GameObject CreateFurnitureModel(CatalogItem item,Vector3 p,float angle)
        {
            var prefab=Resources.Load<GameObject>((item.model.StartsWith("cozy_")||item.model.StartsWith("sidney_"))?"City/"+item.model:"Models/"+item.model);if(!prefab)return null;
            var root=new GameObject(item.name);root.transform.SetPositionAndRotation(p,Quaternion.Euler(0,angle,0));
            var o=Instantiate(prefab,root.transform);o.transform.localPosition=Vector3.zero;o.transform.localRotation=Quaternion.identity;
            var renderers=o.GetComponentsInChildren<Renderer>();if(renderers.Length==0)return root;
            var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
            if(item.id=="sofa"||item.id=="chair")
            {
                float scale=item.size.y/Mathf.Max(.01f,bounds.size.y);o.transform.localScale*=scale;
                bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
            }
            var bottom=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);o.transform.position+=p-bottom;
            return root;
        }
        public void SpawnFurniture(PlacedItem saved)
        {
            var item=HarborCatalog.Find(saved.item);var o=CreateFurnitureModel(item,saved.position,saved.yaw);if(!o)return;
            var f=o.AddComponent<HarborPlaced>();f.guid=saved.guid;f.item=saved.item;
            var box=o.AddComponent<BoxCollider>();box.center=Vector3.up*item.size.y*.5f;box.size=item.size;
            placed[saved.guid]=o;
            if(saved.item=="lamp"){var light=new GameObject("Lamp glow");light.transform.SetParent(o.transform,false);light.transform.localPosition=Vector3.up*1.5f;var l=light.AddComponent<Light>();l.range=4;l.intensity=1.2f;l.color=new Color(1,.78f,.52f);}
        }
        public void ApplySettings(){AudioListener.volume=State.volume;QualitySettings.SetQualityLevel(State.quality,false);QualitySettings.vSyncCount=1;Application.targetFrameRate=60;QualitySettings.pixelLightCount=State.quality==0?2:4;QualitySettings.shadowDistance=State.quality==0?35:80;QualitySettings.shadowCascades=State.quality==0?2:4;QualitySettings.shadowResolution=State.quality==0?ShadowResolution.Medium:ShadowResolution.High;QualitySettings.shadows=State.quality==0?ShadowQuality.HardOnly:ShadowQuality.All;QualitySettings.antiAliasing=0;var volume=FindAnyObjectByType<UnityEngine.Rendering.PostProcessing.PostProcessVolume>();if(volume&&volume.profile.TryGetSettings<UnityEngine.Rendering.PostProcessing.AmbientOcclusion>(out var ao))ao.enabled.value=State.quality==1;}
        public void Save()
        {
            if(State==null)return;
            if(Started){State.position=transform.position;State.yaw=yaw;State.pitch=pitch;}
            try{HarborSave.Write(State,HarborSmoke.Enabled?System.IO.Path.Combine(HarborSmoke.ReportDir,"playtest-save.json"):null);saveHealthy=true;}catch(Exception e){Debug.LogError("Save failed: "+e);if(saveHealthy)ui.Toast("Could not save progress. Check available disk space.");saveHealthy=false;}
        }
        public void Sound(string name){fx.pitch=1;fx.PlayOneShot(name=="reward"?reward:name=="stitch"?stitch:click,.5f);}
        public void Quit(){Save();Application.Quit();}
        void OnApplicationPause(bool paused){if(paused)Save();}
        void OnApplicationFocus(bool focus){if(!focus&&Started&&!IsModal&&!HarborSmoke.Enabled)ui.Pause();}
        void OnApplicationQuit(){Save();}
        static Material Ghost(Color c)
        {
            var m=new Material(Shader.Find("Standard"));m.color=c;m.SetFloat("_Mode",3);m.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);m.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);m.SetInt("_ZWrite",0);m.EnableKeyword("_ALPHABLEND_ON");m.renderQueue=3000;return m;
        }
    }
}
