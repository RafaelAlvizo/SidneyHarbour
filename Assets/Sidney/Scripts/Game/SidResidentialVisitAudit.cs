using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    // Reproduce the sparse north block and the driver exit using the shipped scene and controllers.
    public sealed class SidResidentialVisitAudit : MonoBehaviour
    {
        string folder;
        int failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if ((SidSave.Arg("-sidneyResidentialVisit") != null || SidSave.Arg("-sidneyTownFlowAudit") != null) &&
                SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Residential visit").AddComponent<SidResidentialVisitAudit>();
        }

        void Note(bool passed,string observation)
        {
            File.AppendAllText(Path.Combine(folder,"visit.txt"),(passed?"PASS ":"FAIL ")+observation+Environment.NewLine);
            if(!passed) failures++;
        }

        IEnumerator Start()
        {
            string flow = SidSave.Arg("-sidneyTownFlowAudit");
            folder=Path.GetFullPath(flow ?? SidSave.Arg("-sidneyResidentialVisit"));Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"visit.txt"),"Sidney Harbour visit"+Environment.NewLine);
            var visit = flow != null ? TownFlow() : Visit();
            while(true)
            {
                object next;
                try { if(!visit.MoveNext()) break; next=visit.Current; }
                catch(Exception e) { Note(false,e.ToString());break; }
                yield return next;
            }
            File.AppendAllText(Path.Combine(folder,"visit.txt"),"Failures "+failures+Environment.NewLine);
            Application.Quit(failures==0?0:1);
        }

        static Button Choice(string title) => FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b=>
            b.GetComponentsInChildren<Text>().Any(t=>t.text==title));

        static IEnumerator WaitFor(Func<bool> condition, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < until) yield return null;
        }

        static Button DesignTile(string label) => FindObjectsByType<Button>(FindObjectsSortMode.None)
            .FirstOrDefault(b => b.GetComponentsInChildren<Text>().Any(t => t.text.StartsWith(label + "\n", StringComparison.Ordinal)));

        IEnumerator TownFlow()
        {
            yield return null;
            var game = SidGame.I;
            game.NewGame("Town visit", new SidLook());
            yield return WaitFor(() => game.Started && game.Mode == SidGame.GameMode.Play, 100);
            var housing = SidHousing.I;
            var player = SidPlayer.I;
            Note(housing && housing.Mine != null && housing.Owned.type == housing.Starter.id, "a new player arrives with the free home");
            if (!housing || housing.Mine == null) yield break;
            var lot = housing.Mine.plot.id;
            var design = housing.types.First(t => t.prefab && !housing.OwnsDesign(t) &&
                SidHouseOffers.ForSale(t.id) && housing.Mine.plot.types.Contains(t.id) && !housing.Mine.plot.Pairs(t));
            SidPhone.Open("house");
            yield return new WaitForSecondsRealtime(1.2f);
            Note(SidPhoneScreen.Element("House " + housing.Starter.id) != null && SidPhoneScreen.Element("House " + design.id) == null, "the phone's My House shows only owned houses");
            SidPhone.Close();
            yield return new WaitForSecondsRealtime(1f);
            SidWindows.Mailbox();
            yield return null;
            Note(game.Mode == SidGame.GameMode.Play && !SidWindows.HasOpen && !Choice("My houses"), "the mailbox has the day's mail and no list of houses");
            SidShops.Realty();
            Note(!SidWindows.HasOpen, "deeds can only be purchased inside Realty");

            var shop = SidStore.Get("realestate");
            var car = SidVehicle.Player;
            SidInteractable PointAt(Vector3 p) => player.Click.PickUse(new Ray(p + Vector3.up * 3, Vector3.down), 4.5f);
            var mailbox = housing.Mine.mailbox;
            player.Teleport(mailbox.transform.position + housing.Mine.plot.Forward * 1.6f, 0);
            Physics.SyncTransforms();
            Note(PointAt(mailbox.transform.position) == mailbox, "clicking the mailbox selects mail");
            Note(PointAt(mailbox.transform.position + housing.Mine.plot.Forward * .85f) != mailbox, "clicking beside the mailbox leaves mail closed");
            player.Teleport(car.transform.position + car.transform.right * 1.8f, 0);
            Physics.SyncTransforms();
            var hull = SidVehiclePlacement.Scaled(car.Footprint, car.transform);
            var middle = car.transform.position + car.transform.rotation * hull.center;
            var clicked = PointAt(middle);
            Note(clicked && clicked.kind == SidKind.Vehicle, "clicking the car selects a vehicle action");
            clicked = PointAt(middle + car.transform.right * (hull.extents.x + .7f));
            Note(!clicked || clicked.kind != SidKind.Vehicle, "clicking the pavement beside the car leaves it parked");
            car.Enter();
            yield return null;
            var freeDrive = Choice("Drive around");
            if (freeDrive) freeDrive.onClick.Invoke();
            yield return null;
            var stops = SidDriveMenu.Places().Where(p => Vector3.Distance(p.position, car.transform.position) > 35)
                .OrderByDescending(p => (p.position-car.transform.position).sqrMagnitude);
            Note(stops.Any(p => SidCarCall.DriveTo(car, p.position)), "the seated driver starts an auto-drive route");
            if (!SidCarCall.DrivingRoute(car)) yield break;
            yield return null; yield return null;
            var cinema = Choice("Cinematic");
            Note(cinema, "cinematic control is visible during the route");
            if (cinema) cinema.onClick.Invoke();
            yield return null; yield return null;
            var effect = SidCamera.I.GetComponent<SidDriveCinema>();
            Note(effect && effect.enabled, "the driving camera enters cinematic mode");
            Note(!GameObject.Find("Button Turn left") && !GameObject.Find("Button Turn right"), "cinematic hides both turn arrows");
            float lens = SidCamera.I.cam.fieldOfView;
            yield return new WaitForSecondsRealtime(5.1f);
            Note(effect && effect.enabled && Mathf.Abs(lens - SidCamera.I.cam.fieldOfView) > 1, "the cinematic drive cuts to a different lens");
            MenuPicture("cinematic");
            Note(SidTownOverview.Enter(), "Town view opens while auto-driving");
            yield return null; yield return null;
            Note(SidTownOverview.Active && !GameObject.Find("Minimap") && (!effect || !effect.enabled), "Town view hides the minimap and releases the cinematic camera");
            SidTownOverview.TestLook(shop.DoorPosition, 0, 60, 42);
            yield return null; yield return null;
            var pin = SidHUD.I.Root.Find("Town locations")?.Find(shop.label);
            Note(pin && pin.gameObject.activeInHierarchy, "the Realty pin is visible");
            if (!pin) yield break;
            SidTownOverview.TestPointer = RectTransformUtility.WorldToScreenPoint(null, pin.position);
            SidTownOverview.TestPress = true;
            yield return null; yield return null;
            SidTownOverview.TestPointer = null;
            Note(SidTownOverview.Card?.store == shop && SidTownOverview.TestButton(SidTownOverview.GoInside), "the driver selects the Realty interior");
            yield return WaitFor(() => player.InInterior && game.Mode == SidGame.GameMode.Play, 12);
            Note(player.InInterior && SidRoom.Current == shop.room && !player.InVehicle && !SidCarCall.Active, "arrived inside Realty on foot");
            Note(Vector3.Distance(car.transform.position, shop.DoorPosition) <= 45, "car parks by the selected entrance");
            if (SidRoom.Current != shop.room) yield break;

            var state = SidSave.State;
            state.coins = design.Cost + 150;
            SidShops.Realty();
            yield return null;
            Note(DesignTile(housing.Starter.label) && DesignTile(design.label), "Realty lists owned and purchasable houses");
            DesignTile(design.label)?.onClick.Invoke();
            var buy = Choice("Buy · " + design.Cost.ToString("N0"));
            Note(buy && buy.interactable, "the listed deed can be bought");
            if (buy) { buy.onClick.Invoke(); buy.onClick.Invoke(); }
            Note(housing.OwnsDesign(design) && state.coins == 150 && housing.Owned.type == housing.Starter.id, "buying a deed charges once and keeps the current house");
            MenuPicture("realty-catalogue");
            SidWindows.CloseTop();
            yield return null;
            var door = SidInteractable.All.First(d => d && d.kind == SidKind.Door && !d.interior && d.target && SidRoom.Of(d.transform) == shop.room);
            game.Interact(door);
            yield return WaitFor(() => !player.InInterior && game.Mode == SidGame.GameMode.Play, 12);
            yield return null; yield return null;
            var screen = SidCamera.I.cam.WorldToViewportPoint(player.transform.position + Vector3.up);
            Note(!player.InInterior && SidCamera.I.target == player.transform && screen.z > 0 &&
                screen.x > 0 && screen.x < 1 && screen.y > 0 && screen.y < 1, "building exit frames the pedestrian on the street");
            SidPhone.Open("house");
            yield return new WaitForSecondsRealtime(1.2f);
            Note(SidPhoneScreen.Press("house:pick:" + design.id), "the purchased house is available in the phone's My House");
            yield return new WaitForSecondsRealtime(.3f);
            SidPhoneScreen.Press("house:use");
            yield return WaitFor(() => housing.Owned.type == design.id && !housing.Building, 12);
            Note(housing.Owned.type == design.id && housing.Owned.plotId == lot && state.coins == 150, "switching houses preserves the lot and costs nothing");
        }

        void Picture(string name,Vector3 at,Vector3 look)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var cam=new GameObject("Visit camera").AddComponent<Camera>();cam.CopyFrom(SidCamera.I.cam);cam.enabled=false;
            cam.transform.position=at;cam.transform.LookAt(look);cam.fieldOfView=48;
            var target=RenderTexture.GetTemporary(1080,680,24);var previous=RenderTexture.active;cam.targetTexture=target;
            try
            {
                cam.Render();RenderTexture.active=target;
                var pixels=new Texture2D(1080,680,TextureFormat.RGB24,false);
                pixels.ReadPixels(new Rect(0,0,1080,680),0,0);pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());Destroy(pixels);
            }
            finally {RenderTexture.active=previous;cam.targetTexture=null;RenderTexture.ReleaseTemporary(target);Destroy(cam.gameObject);}
        }

        void MenuPicture(string name)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var camera=SidCamera.I.cam;
            var canvas=SidUI.RootRT.GetComponentInParent<Canvas>().rootCanvas;
            var mode=canvas.renderMode;var view=canvas.worldCamera;float distance=canvas.planeDistance;
            var target=RenderTexture.GetTemporary(1024,640,24);
            var previous=RenderTexture.active;var output=camera.targetTexture;
            try
            {
                camera.targetTexture=target; canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;canvas.planeDistance=camera.nearClipPlane+.12f;
                Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
                var pixels=new Texture2D(1024,640,TextureFormat.RGB24,false);
                pixels.ReadPixels(new Rect(0,0,1024,640),0,0);pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());Destroy(pixels);
            }
            finally
            {
                canvas.worldCamera=view;canvas.planeDistance=distance;canvas.renderMode=mode;
                camera.targetTexture=output;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);
            }
        }

        void CheckStreets()
        {
            Physics.SyncTransforms();
            var conflicts=new System.Collections.Generic.List<string>();
            int sections=0;
            bool OnRoad(Vector3 at,Vector3 half,Quaternion facing)
            {
                at.y=.14f;half.y=.45f;
                return Physics.OverlapBox(at,half,facing,~0,QueryTriggerInteraction.Ignore).Any(c=>
                    c.name.StartsWith("Surface_1_") || c.name.StartsWith("Surface_ResidentialCourt") ||
                    c.name=="Surface_ResidentialAlley" || c.name=="Roundabout_road" || c.name=="Surface_Roundabout_Approach_Seam");
            }
            bool roadDetected=SidCozyData.Edges.Any(e=>OnRoad((SidCozyData.Nodes[e.a]+SidCozyData.Nodes[e.b])*.5f,
                new Vector3(.3f,.4f,.3f),Quaternion.identity));
            Note(roadDetected,"street probe detects the centre of an open traffic lane");
            foreach(var h in SidNeighbourHome.All)
            {
                var front=h.transform.Find("Residential frontage"); if(!front)continue;
                var model=front.childCount>0 ? front.GetChild(0) : null;
                if(!model)continue;
                foreach(var part in new[]{model,front.Find("OpenGarage"),front.Find("ClosedGarage")})
                {
                    if(!part)continue;
                    var bounds=SidVehiclePlacement.Measure(part);
                    var half=Vector3.Scale(bounds.extents,part.lossyScale);sections++;
                    if(OnRoad(part.TransformPoint(bounds.center),half,part.rotation))
                        conflicts.Add(h.street+" "+h.lotCenter+" "+part.name+" under "+h.transform.parent.name);
                }
            }
            Note(sections>100 && conflicts.Count==0,$"{sections} house and garage footprints checked against street meshes, {conflicts.Count} overlaps "+string.Join(" | ",conflicts));
        }

        IEnumerator Visit()
        {
            yield return null;
            SidGame.I.NewGame("Harbour visit",new SidLook());
            var deadline=Time.realtimeSinceStartup+100;
            while((!SidGame.I.Started || SidGame.I.Mode!=SidGame.GameMode.Play) && Time.realtimeSinceStartup<deadline) yield return null;
            Note(SidGame.I.Started,"singleplayer started");
            if(!SidGame.I.Started) yield break;
            var housing=SidHousing.I; Note(housing && housing.Mine != null, "a first home is ready on arrival");
            for(int i=0;i<6;i++) yield return null;
            CheckStreets();
            SidWorld.I.SetClock(12*60);
            var player=SidPlayer.I; var block=new Vector3(-270,.2f,120);
            player.Teleport(block+Vector3.right*33,0);yield return new WaitForSeconds(1.6f);
            var life=FindAnyObjectByType<SidNeighbourLife>();
            float watch=Time.time+4;
            while(life && life.WalkingOnSidewalk==0 && Time.time<watch) yield return null;
            Note(life && life.WalkingOnSidewalk>0,$"{(life?life.WalkingOnSidewalk:0)} sidewalk neighbours walking within the character pool");
            var props=FindObjectsByType<Transform>(FindObjectsSortMode.None);
            int grills=props.Count(t=>t.name=="GardenGrill");
            Note(grills>0,$"{grills} backyard cookouts with a grill");
            var poles=props.Where(t=>t.name=="CedarCrossarm").ToArray();
            int grounded=poles.Count(t=>SidVehiclePlacement.Ground(t.position,out var y) && Mathf.Abs(t.GetComponentInChildren<MeshRenderer>().bounds.min.y-y)<.22f);
            Note(poles.Length>0 && poles.Length==grounded,$"{grounded}/{poles.Length} utility poles reach the ground");
            var homes=SidNeighbourHome.All.Where(h=>h && h.transform.Find("Residential frontage")).ToList();
            var compact=homes.Where(h=>SidResidentialBlocks.Compact(h.lotCenter)).ToList();
            int garages=compact.Count(h=>h.transform.Find("Residential frontage/OpenGarage") || h.transform.Find("Residential frontage/ClosedGarage"));
            Note(garages>=compact.Count*.89f && garages>120,$"{garages}/{compact.Count} compact-block frontages have coastal homes and garages");
            Note(SidResidentialBlocks.GardenHomes>0,$"{SidResidentialBlocks.GardenHomes} additional dwellings on shared walks across {SidResidentialBlocks.GardenBlocks} blocks");
            int local=homes.Count(h=>Mathf.Abs(h.lotCenter.x-block.x)<35 && Mathf.Abs(h.lotCenter.y-block.z)<40);
            Note(local>=8,$"{local} fitted coastal dwellings in the north block between Third and Fourth");
            Picture("north-block",block+new Vector3(47,61,-62),block);
            var street=compact.Where(h=>Mathf.Abs(h.lotCenter.x-block.x)<28 && Mathf.Abs(h.lotCenter.y-block.z)<40)
                .OrderBy(h=>h.lotCenter.y).First();
            var gate=street.gate;
            Picture("street-front",gate+street.transform.forward*21+street.transform.right*13+Vector3.up*8,gate+Vector3.up*2);
            var south=new Vector3(-200,.2f,-120);
            Picture("south-block",south+new Vector3(48,64,-60),south);
            var tip=SidCozyData.ResidentialPlan.L("courts")[0] as System.Collections.Generic.Dictionary<string,object>;
            var pair=tip.L("tip");var court=new Vector3(Convert.ToSingle(pair[0]),0,Convert.ToSingle(pair[1]));
            Picture("garden-court",court+new Vector3(24,24,-25),court);
            var pets=FindObjectsByType<SidYardPet>(FindObjectsSortMode.None);
            Note(pets.Length>0,$"{pets.Length} dogs and cats in yards");
            if(pets.Length>0)
            {
                var pet=pets.OrderBy(p=>(p.transform.position-block).sqrMagnitude).First();
                var pos=pet.transform.position;player.Teleport(pos+pet.transform.right*.91f,0);pet.Pet();
                yield return new WaitForSeconds(.55f);
                Note(GameObject.Find("Pet heart"),"pet stroke produces hearts");
                Picture("yard-pet",pos+pet.transform.forward*2.6f+pet.transform.right*2.2f+Vector3.up*1.35f,pos+Vector3.up*.65f);
                yield return new WaitForSeconds(1.35f);
                Note(!GameObject.Find("Pet heart"),"pet hearts disappear");
            }
            var car=SidVehicle.Player;Note(car,"personal vehicle available");
            if(!car) yield break;
            player.Teleport(car.transform.position+car.transform.right*1.8f,0);car.Enter();
            yield return null;
            var around=Choice("Drive around");Note(around && !SidCarCall.Active,"driver chooses a trip before the car moves");
            if(!around) yield break;
            MenuPicture("drive-menu");
            yield return null;around.onClick.Invoke();yield return null;
            var parked=car.transform.position;yield return new WaitForSeconds(.8f);
            Note(!SidCarCall.Active && Vector3.Distance(parked,car.transform.position)<.2f,"drive around waits for input");
            SidDriveMenu.Open(car);yield return null;var destinations=Choice("Choose a destination");
            if(destinations) destinations.onClick.Invoke();yield return null;
            var stops=SidDriveMenu.Places().ToList();
            Note(stops.Any(p=>p.label=="My home") && stops.Any(p=>p.label=="Grace's House") &&
                stops.All(p=>p.Available && (p.door ? p.door.target && SidRoom.Of(p.door.target) && !SidRoom.Of(p.door.transform)
                    : p.DriveStop == SidCozyData.Get("wharf").stand)),
                stops.Count+" driving destinations have usable entrances or a wharf stop: "+string.Join(", ",stops.Select(p=>p.label)));
            var nextPage=Choice("Next");
            if(nextPage) { nextPage.onClick.Invoke();yield return null; }
            var previousPage=Choice("Previous");
            Note(previousPage,"destination pages can be browsed"); if(previousPage) { previousPage.onClick.Invoke();yield return null; }
            var place=stops.First(p=>p.label!="My home" && Vector3.Distance(parked,p.position)>24);
            MenuPicture("destinations");
            var button=Choice(place.label);
            bool pressed=button!=null;
            if(pressed) button.onClick.Invoke();
            yield return null;
            var marker=GameObject.Find("Click marker");
            Note(pressed && SidCarCall.Active && marker && marker.GetComponent<Renderer>().enabled,
                "destination button starts a marked route to "+place.label+" ("+SidCarCall.Outcome+", "+SidCarCall.Debug+")");
            car.TestDrive(1,0,1.15f);
            yield return new WaitForSeconds(.8f);
            Note(!SidCarCall.Active,"manual throttle takes over the trip");
            float speed=Mathf.Abs(car.Speed);var at=car.transform.position;car.Exit();yield return null;yield return null;
            float distance=Vector3.Distance(player.transform.position,at);
            Note(speed>.2f && !player.InVehicle && distance<3.9f,$"exited at {speed:F1} m/s and stood {distance:F2} m from the car");
        }
    }
}
