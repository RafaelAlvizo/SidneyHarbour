using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Presentation only. Server snapshots select the house/owner (one per lot: the host hands the town's
    /// lots out); each connected owner's interior has a separate, deterministic room slot.
    /// Temporary guest rooms/exteriors never replace saved houses or modify scene assets.</summary>
    public static class SidHouseSession
    {
        sealed class View
        {
            public SidSharedHouse data;
            public SidHomeContext ctx;
            public SidRoom copy;
            public SidInteractable exit, backExit;
            public SidHouse backing;
        }
        sealed class Front
        {
            public GameObject root; public Transform model;
            public readonly List<GameObject> hidden = new List<GameObject>();
        }
        static readonly Dictionary<string, View> views = new Dictionary<string, View>();
        static readonly Dictionary<string, Front> fronts = new Dictionary<string, Front>();
        static readonly Dictionary<string, Vector3> originalRooms = new Dictionary<string, Vector3>();
        const float RoomSpacing = 500;

        internal static void PendingOwn()
        {
            var local = SidNetPlayer.Local; var housing = SidHousing.I;
            if (!local || !housing || housing.Owned == null || housing.HouseContext == null || SidHouseSecurity.Own != null) return;
            // Account verification can be offline/slow. The owner's local house remains usable, isolated
            // from published guest rooms, until the authority can make it available to visitors.
            int place = SidNetPlayer.All.Where(p => p && p.IsSpawned).OrderBy(p => p.OwnerClientId).ToList().IndexOf(local);
            MoveOwnRoom(housing.Plot(housing.Owned.plotId), 20 + Mathf.Max(0, place));
        }

        public static SidHomeContext Context(string id) => id != null && views.TryGetValue(id, out var v) ? v.ctx : null;
        public static SidInteractable Exit(string id) => id != null && views.TryGetValue(id, out var v) ? v.exit : null;
        /// <summary>A guest copy's back door out (House 2), or null.</summary>
        public static SidInteractable BackExit(string id) => id != null && views.TryGetValue(id, out var v) ? v.backExit : null;
        public static Vector3 ExitPosition(string id) => Exit(id) ? Exit(id).transform.position : new Vector3(0, 10000, 0);
        public static Transform ExteriorRoot(string plotId)
        {
            if (fronts.TryGetValue(plotId, out var front) && front.root) return front.root.transform;
            var root = SidHousing.I ? SidHousing.I.StandingRoot(plotId) : null;
            return root ? root.transform : null;
        }
        public static Vector3 DoorPosition(string id)
        {
            if (!views.TryGetValue(id ?? "", out var v)) return new Vector3(0, 10000, 0);
            var p = SidHousing.I.Plot(v.data.house.plotId); var t = SidHousing.I.Type(v.data.house.type);
            var root = ExteriorRoot(p.id); var site = p.Site(t);
            var at = root ? root.position : site.HousePosition(t, SidHouseGrounding.Measure(site, t).baseY);
            return at + p.Rotation * new Vector3(t.doorLocal.x, t.deckTop + 1, t.doorLocal.y + .5f);
        }

        static Vector3 Original(SidHousePlot p)
        {
            if (!originalRooms.TryGetValue(p.id, out var pos)) originalRooms[p.id] = pos = p.room.transform.position;
            return pos;
        }

        public static void Apply(SidSharedHouse data)
        {
            var housing = SidHousing.I; if (!housing || !SidHome.I) return;
            var p = housing.Plot(data.house.plotId); if (p == null || !p.room || !p.frame) return;
            bool own = SidNetPlayer.Local && data.client == SidNetPlayer.Local.OwnerClientId;
            if (!views.TryGetValue(data.Id, out var v))
            {
                v = new View { data = data, backing = data.Copy().house };
                if (own)
                {
                    v.ctx = housing.HouseContext;
                    if (v.ctx == null || v.ctx.id != p.id) return;
                    v.backing = housing.Owned; v.exit = p.exitDoor;
                    MoveOwnRoom(p, data.slot);
                }
                else
                {
                    Original(p);
                    var room = Object.Instantiate(p.room.gameObject);
                    room.name = data.name + "'s house interior (online)";
                    room.SetActive(false);
                    room.transform.position = Original(p) - Vector3.up * (data.slot * RoomSpacing);
                    v.copy = room.GetComponent<SidRoom>();
                    // The room template can be the local owner's live room. Its furniture is not part of the template.
                    foreach (var f in room.GetComponentsInChildren<SidFurniture>(true))
                    { f.gameObject.SetActive(false); Object.Destroy(f.gameObject); }
                    // the interior plan of their kind of house (House 1 or a kit cottage), whichever this lot shows here
                    var type = housing.Type(data.house.type);
                    var plan = p.InteriorFor(type != null ? type.interior : null);
                    Transform pFrame = plan != null ? plan.frame : p.frame, pArrive = plan != null ? plan.arrive : p.arrive;
                    var pExit = plan != null && plan.exitDoor ? plan.exitDoor : p.exitDoor;
                    if (p.interiors != null)
                        foreach (var i in p.interiors)
                        {
                            if (i == null || !i.frame) continue;
                            var copyFrame = room.transform.Find(Path(p.room.transform, i.frame));
                            if (copyFrame) copyFrame.gameObject.SetActive(i.frame == pFrame);
                        }
                    var frame = room.transform.Find(Path(p.room.transform, pFrame));
                    // (SH-088: their cottage's own shape of the plan, whatever shape the lot's own frame was copied in)
                    try { SidCottageShape.Apply(frame, type != null ? type.id : null); } catch (System.Exception e) { Debug.LogException(e); }
                    // (a kit cottage copied before its plan was first used here: one room per view, as in the owner's game)
                    try { SidCottageRooms.Ensure(frame); } catch (System.Exception e) { Debug.LogException(e); }
                    var arrive = room.transform.Find(Path(p.room.transform, pArrive));
                    v.exit = room.transform.Find(Path(p.room.transform, pExit.transform)).GetComponent<SidInteractable>();
                    var furniture = new GameObject("Guest furniture").transform; furniture.SetParent(frame, false);
                    var outside = new GameObject("Outside " + data.name).transform;
                    var houseType = housing.Type(data.house.type); var site = p.Site(houseType);
                    var baseY = SidHouseGrounding.Measure(site, houseType).baseY;
                    var at = site.HousePosition(houseType, baseY) + p.Rotation * new Vector3(houseType.StepsCentreX, 0, houseType.stepsFront + 1f);
                    at = SidHousing.SafeSpot(at, p.Forward, p.groundY);
                    outside.SetPositionAndRotation(at, p.Rotation);
                    v.exit.target = outside; v.exit.interior = false; v.exit.verb = "Exit house"; v.exit.label = ""; v.exit.key = "E";
                    // the back door (House 2 and 3): out into their garden (SidHomeGarden.AddGuest points it there)
                    Transform copyArrive = null;
                    if (houseType.hasBackDoor && plan != null && plan.backExit)
                    {
                        var copyBack = room.transform.Find(Path(p.room.transform, plan.backExit.transform));
                        v.backExit = copyBack ? copyBack.GetComponent<SidInteractable>() : null;
                        if (plan.backArrive) copyArrive = room.transform.Find(Path(p.room.transform, plan.backArrive));
                    }
                    v.ctx = new SidHomeContext { id = "online:" + data.Id, sharedId = data.Id, guest = true,
                        label = data.name + "'s house", room = v.copy, frame = frame,
                        layout = frame.GetComponent<SidInteriorLayout>(), furnitureRoot = furniture, items = v.backing.items,
                        getWallTint = () => v.backing.wallTint, setWallTint = c => v.backing.wallTint = c,
                        getFloorTint = () => v.backing.floorTint, setFloorTint = c => v.backing.floorTint = c,
                        getPaints = () => v.backing.paints ??= new List<SidPaint>(), setPaints = l => v.backing.paints = l, ownMat = () => v.backing.mat,
                        front = () => v.data != null && fronts.TryGetValue(v.data.house.plotId, out var f) ? f.model : null, design = () => v.data?.house.type,
                        entrance = new SidSpawn { pos = arrive.position, yaw = arrive.eulerAngles.y, room = v.copy, interior = true },
                        outside = new SidSpawn { pos = outside.position, yaw = p.yaw } };
                    // Register without invoking the local-save furniture migration/refund handler.
                    SidHomes.All.Add(v.ctx);
                    // their garden, behind this copy's back door
                    try { SidHomeGarden.AddGuest(data, v.ctx, v.backing, p, houseType, v.backExit, copyArrive); } catch (System.Exception e) { Debug.LogException(e); }
                }
                v.ctx.sharedId = data.Id;
                views[data.Id] = v;
            }
            v.data = data;
            v.backing.security = data.house.security;
            // the rooms being decorated here right now keep what you're doing to them until Done sends it to the host
            bool arranging = SidHouseSecurity.Decorating(v.ctx);
            if (!arranging) SidHome.SyncShared(v.ctx, data.house);
            SidHomeGarden.Sync(data, own);              // the same garden record, both of its views
            if (!arranging) { v.backing.wallTint = data.house.wallTint; v.backing.floorTint = data.house.floorTint; v.backing.paints = SidHomePaint.Copy(data.house.paints); v.backing.mat = data.house.mat; SidHome.ApplyPaint(v.ctx); }
            RebuildFront(p.id);
            SidHouseFront.Apply(v.ctx);                 // (the house on the street may only stand since now)
        }

        static string Path(Transform root, Transform child)
        {
            var parts = new List<string>();
            while (child && child != root) { parts.Add(child.name); child = child.parent; }
            parts.Reverse(); return string.Join("/", parts);
        }

        static void MoveOwnRoom(SidHousePlot p, int slot)
        {
            var ctx = SidHomes.Get(p.id);
            bool inside = ctx != null && ctx.Contains(SidPlayer.I ? SidPlayer.I.transform.position : Vector3.zero);
            var at = Original(p) - Vector3.up * (slot * RoomSpacing);
            var delta = at - p.room.transform.position;
            p.room.transform.position = at;
            SidHomeGarden.MoveOwn(slot);                // the garden takes the same online slot
            if (ctx != null) ctx.entrance = new SidSpawn { pos = p.arrive.position, yaw = p.arrive.eulerAngles.y, room = p.room, interior = true };
            if (inside && delta.sqrMagnitude > .001f && SidPlayer.I && SidGame.I && SidGame.I.Started)
            {
                SidGame.I.PlaceAt(new SidSpawn { pos = SidPlayer.I.transform.position + delta,
                    yaw = SidPlayer.I.transform.eulerAngles.y, room = p.room, interior = true });
            }
        }

        static void RebuildFront(string plotId)
        {
            // One exterior per plot (the host never gives a lot to two players).
            if (fronts.ContainsKey(plotId)) return;
            var housing = SidHousing.I;
            if (housing.Owned != null && housing.Owned.plotId == plotId) return;
            var v = views.Values.FirstOrDefault(x => x.data.house.plotId == plotId); if (v == null) return;
            var p = housing.Plot(plotId); var t = housing.Type(v.data.house.type);
            var front = new Front();
            // a two-lot house (House 2) stands on the lot next door too: that lot's house goes as well
            var partner = p.Pairs(t) ? housing.Plot(p.partner) : null;
            foreach (var hide in new[] { p.existingHouse, housing.StandingRoot(plotId), partner?.existingHouse, partner != null ? housing.StandingRoot(partner.id) : null })
                if (hide && hide.activeSelf) { front.hidden.Add(hide); hide.SetActive(false); }
            front.root = new GameObject("Visiting homes on " + p.label);
            var site = p.Site(t);
            var support = SidHouseGrounding.Measure(site, t);
            front.root.transform.SetPositionAndRotation(site.HousePosition(t, support.baseY), p.Rotation);
            var model = Object.Instantiate(t.prefab, front.root.transform, false);
            front.model = model.transform;
            foreach (var c in front.root.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            SidHouseGrounding.BuildSupports(model.transform, front.root.transform, support, housing.toy);
            if (t.HasDrive) SidHousing.GardenPath(front.root.transform, site, t, support.extraDepth, housing.toy);   // a garage needs its driveway
            if (t.HasGarage) SidGarageDoor.Add(front.root.transform, model.transform, t, false);         // shut, theirs to open
            foreach (var b in t.colliders) { var c = front.root.AddComponent<BoxCollider>(); c.center = b.center; c.size = b.size; }
            var obstacle = front.root.AddComponent<NavMeshObstacle>();
            var bounds = SidHouseGrounding.Obstacle(t, support);
            obstacle.shape = NavMeshObstacleShape.Box; obstacle.center = bounds.center; obstacle.size = bounds.size;
            obstacle.carving = true; obstacle.carveOnlyStationary = true;
            // The sign reads the host-synchronized house record, so it follows renames and ownership changes.
            string houseId = v.data.Id;
            SidHouseNameplate.Attach(front.root.transform, t, () =>
            {
                var shared = SidHouseSecurity.Get(houseId);
                if (shared != null) return shared.name;
                foreach (var other in views.Values) if (other.data.house.plotId == plotId) return other.data.name;
                return "";
            });
            var dg = new GameObject("Visit house"); dg.transform.SetParent(front.root.transform, false);
            dg.transform.localPosition = new Vector3(t.doorLocal.x, t.deckTop + 1, t.doorLocal.y + .5f);
            var door = dg.AddComponent<SidInteractable>(); door.kind = SidKind.Door; door.id = "online_house:" + plotId;
            door.label = ""; door.verb = "Visit house"; door.radius = 2.8f;
            if (t.hasBackDoor)
            {   // their back door lets visitors in too (through the same welcome as the front door)
                var bg = new GameObject("Visit house (back)"); bg.transform.SetParent(front.root.transform, false);
                bg.transform.localPosition = new Vector3(t.backDoor.x, t.deckTop + 0.5f, t.backDoor.y - 0.5f);
                var back = bg.AddComponent<SidInteractable>(); back.kind = SidKind.Door; back.id = "online_house:" + plotId;
                back.label = ""; back.verb = "Visit house"; back.radius = 2.0f;
            }
            fronts[plotId] = front;
        }

        public static void Remove(string id)
        {
            if (!views.TryGetValue(id, out var v)) return;
            var p = SidHousing.I ? SidHousing.I.Plot(v.data.house.plotId) : null;
            var here = SidHomes.Current;
            if (here != null && (here == v.ctx || here == SidHomeGarden.Context(id))) SidHouseSecurity.Evict("This home is no longer available.");
            if (v.copy)
            {
                SidHomeGarden.RemoveGuest(id);
                if (v.exit && v.exit.target) Object.Destroy(v.exit.target.gameObject);
                if (v.backExit && v.backExit.target) Object.Destroy(v.backExit.target.gameObject);
                SidHome.ClearShared(v.ctx); SidHomes.All.Remove(v.ctx);
                v.copy.gameObject.SetActive(false); Object.Destroy(v.copy.gameObject);
            }
            else
            {
                if (p != null) MoveOwnRoom(p, 0);
                if (v.ctx != null) v.ctx.sharedId = null;
                SidHomeGarden.Unshare();
            }
            views.Remove(id);
            if (fronts.TryGetValue(v.data.house.plotId, out var front))
            {
                front.root.SetActive(false); Object.Destroy(front.root);
                foreach (var hidden in front.hidden) if (hidden) hidden.SetActive(true);
                fronts.Remove(v.data.house.plotId);
            }
            if (p != null && views.Values.Any(x => x.data.house.plotId == p.id)) { RebuildFront(p.id); foreach (var x in views.Values) if (x.data.house.plotId == p.id) SidHouseFront.Apply(x.ctx); }
        }

        public static void Clear()
        {
            foreach (var id in views.Keys.ToArray()) Remove(id);
            foreach (var id in originalRooms.Keys.ToArray())
            {
                var plot = SidHousing.I ? SidHousing.I.Plot(id) : null;
                if (plot != null && plot.room) MoveOwnRoom(plot, 0);
            }
            originalRooms.Clear();
        }
    }
}
