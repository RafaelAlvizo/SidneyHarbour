using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Door UI, persistence and client presentation of server decisions. Authority lives in
    /// SidNetPlayerHouse; these local checks improve feedback but never grant a network action themselves.</summary>
    public sealed class SidHouseSecurity : MonoBehaviour
    {
        sealed class Request { public Action<bool> done; public Action<bool, string> result; public float until; }
        static readonly Dictionary<string, SidSharedHouse> homes = new Dictionary<string, SidSharedHouse>();
        static readonly Dictionary<int, Request> requests = new Dictionary<int, Request>();
        static int serial, authorized;
        static SidHouseSecurity instance;
        static GameObject panel;
        static string draftId;
        static int draftRevision;
        static SidHouse draft;
        // your own home decorated online before the host had your house (a signed-in player's house is shared once the
        // account check is done, which can take a while): what you change is kept here and sent to the host on Done
        static SidHomeContext unshared;
        static readonly Dictionary<string, int> bagChanges = new Dictionary<string, int>();
        static bool cancelDraft, committing, clearing;
        static bool savePending;
        static float saveAt, reconcileAt;
        static SidHouseAction? currentAction;
        public static event Action Changed;
        public static IEnumerable<SidSharedHouse> Houses => homes.Values;
        public static SidSharedHouse Own => SidNetPlayer.Local ? homes.Values.FirstOrDefault(h => h.client == SidNetPlayer.Local.OwnerClientId) : null;
        public static bool IsOpen => panel;
        public static bool Busy => committing || requests.Count > 0;
        internal static string LastRefusal { get; private set; }
        public static SidHousePolicy Policy => SidHousing.I?.Owned?.security;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance) return;
            var go = new GameObject("House access"); DontDestroyOnLoad(go);
            instance = go.AddComponent<SidHouseSecurity>();
        }
        void OnEnable() => SidFriends.Changed += FriendsChanged;
        void OnDisable() => SidFriends.Changed -= FriendsChanged;
        static void FriendsChanged() { if (SidNetPlayer.Local && Own != null) SidNetPlayer.Local.RefreshHouseFriends(); Changed?.Invoke(); }

        void Update()
        {
            if (!SidOnline.InSession && homes.Count > 0) ClearSession();
            if (SidOnline.InSession && SidGame.I && SidGame.I.Started && Time.unscaledTime >= reconcileAt)
            {
                reconcileAt = Time.unscaledTime + 1;
                SidHouseSession.PendingOwn();
                foreach (var h in homes.Values.ToArray()) if (SidHouseSession.Context(h.Id) == null) SidHouseSession.Apply(h);
            }
            if (savePending && Time.unscaledTime >= saveAt && draftId == null && SidGame.I && SidGame.I.Started)
            { savePending = false; SidGame.I.SaveNow(false); }
            if (currentAction.HasValue && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play && SidPlayer.I && !SidPlayer.I.IsSeated) currentAction = null;
            foreach (var id in requests.Where(p => Time.unscaledTime >= p.Value.until).Select(p => p.Key).ToArray())
                Answer(id, false, "The server did not answer. Please try again.");
        }

        public static bool HasOtherHouse(string plot) => SidOnline.InSession && homes.Values.Any(h => h.house.plotId == plot && (!SidNetPlayer.Local || h.client != SidNetPlayer.Local.OwnerClientId));
        /// <summary>The type of another player's house standing on this lot, or null.</summary>
        public static string OtherHouseType(string plot) => SidOnline.InSession
            ? homes.Values.FirstOrDefault(h => h.house.plotId == plot && (!SidNetPlayer.Local || h.client != SidNetPlayer.Local.OwnerClientId))?.house.type : null;
        /// <summary>The name of the other player whose house stands on this lot (Town Overview's card), or null.</summary>
        public static string OtherHouseOwner(string plot) => SidOnline.InSession
            ? homes.Values.FirstOrDefault(h => h.house.plotId == plot && (!SidNetPlayer.Local || h.client != SidNetPlayer.Local.OwnerClientId))?.name : null;
        public static SidSharedHouse Get(string id) => id != null && homes.TryGetValue(id, out var h) ? h : null;
        public static bool IsOwner(SidHomeContext ctx) => ctx != null && !ctx.guest && SidHousing.I
            && (ctx == SidHousing.I.HouseContext || ctx.garden && SidHomeGarden.Own != null && SidHomeGarden.Own.ctx == ctx);      // (your garden is yours too)
        /// <summary>This screen's view of whether you may do this in that shared house (feedback only: the host decides).</summary>
        public static bool Allows(string houseId, SidHouseAction action) { var h = Get(houseId); return h != null && LocalAllowed(h, action); }
        internal static SidInteractable CurrentExit
        {
            get
            {
                var pl = SidPlayer.I;
                if (!pl || !pl.InInterior) return null;
                var ctx = SidHomes.Current;
                if (ctx == null || ctx.garden) return null;
                return ctx.guest ? SidHouseSession.Exit(ctx.sharedId) : IsOwner(ctx) ? SidHousing.I.Mine?.plot.exitDoor : null;
            }
        }

        public static SidInteractable ExitNear
        {
            get
            {
                var door = CurrentExit;
                return door && (SidPlayer.I.transform.position - door.transform.position).sqrMagnitude <= door.radius * door.radius ? door : null;
            }
        }

        internal static bool OwnerAtDoor
        {
            get
            {
                var g = SidGame.I; var pl = SidPlayer.I;
                return g && g.CanUseGameplayInput && pl && !pl.IsSeated && !pl.InVehicle && !pl.RidingIn
                    && ExitNear && IsOwner(SidHomes.Current);
            }
        }

        public static void Open()
        {
            if (!OwnerAtDoor || panel || Policy == null) return;
            var body = SidUI.Modal("House security", out panel, 1120, 940,
                "Your home, your rules. Choose who can visit and what they can do.", SidWindows.CloseTop);
            SidWindows.Track(panel); panel.AddComponent<SidHouseSecurityView>().Build(body);
            SidAudio.Play("ui_open", .5f, true);
        }

        public static void ChangePolicy(SidHousePolicy policy)
        {
            if (Policy == null || !IsOwner(SidHomes.Current) || Busy) return;
            policy.Normalize();
            if (policy.allowed.Count > 256) { SidHUD.I?.Toast("Your welcome list is full. Remove someone before adding another player.", SidUI.Coral); return; }
            if (SidOnline.InSession && Own != null)
            {
                if (!SidNetPlayer.Local || Own == null) { SidHUD.I?.Toast("Your house is still connecting. Please try again.", SidUI.Coral); return; }
                SidNetPlayer.Local.ChangeHousePolicy(Ask(ok => Changed?.Invoke()), policy);
            }
            else
            {
                SidHousing.I.Owned.security = policy;
                SidGame.I.SaveNow(false); Changed?.Invoke();
            }
        }

        public static List<SidPlayerRef> PlayerList()
        {
            var people = new Dictionary<string, SidPlayerRef>();
            foreach (var p in Policy?.allowed ?? new List<SidPlayerRef>()) if (p != null && !string.IsNullOrEmpty(p.id)) people[p.id] = new SidPlayerRef { id = p.id, name = p.name };
            foreach (var p in SidFriends.Friends) people["account:" + p.uid] = new SidPlayerRef { id = "account:" + p.uid, name = p.name };
            foreach (var p in SidNetPlayer.All) if (p && p.IsSpawned && !p.IsOwner && !string.IsNullOrEmpty(p.HouseIdentity)) people[p.HouseIdentity] = new SidPlayerRef { id = p.HouseIdentity, name = p.PlayerName };
            return people.Values.OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static void Receive(string json)
        {
            var h = JsonUtility.FromJson<SidSharedHouse>(json);
            if (h?.house == null) return;
            if (homes.TryGetValue(h.Id, out var previous) && previous.revision >= h.revision) return;
            homes[h.Id] = h;
            if (draftId == h.Id)
            {
                if (!LocalAllowed(h, SidHouseAction.Decorate)) AbortDecor();
            }
            else SidHouseSession.Apply(h);
            if (SidNetPlayer.Local && h.client == SidNetPlayer.Local.OwnerClientId && SidHousing.I?.Owned?.plotId == h.house.plotId)
            {
                SidHousing.I.Owned.security = h.house.security;
                if (draftId != h.Id && previous != null && JsonUtility.ToJson(previous.house) != JsonUtility.ToJson(h.house))
                {
                    SidHome.RewardCozy(SidHousing.I.HouseContext);
                    savePending = true; saveAt = Time.unscaledTime + .3f;
                }
            }
            if (currentAction.HasValue && SidHomes.Current?.sharedId == h.Id && !LocalAllowed(h, currentAction.Value))
            { CloseActivity(); SidHUD.I?.Toast("The owner changed this house's visitor permissions.", SidUI.Coral); }
            Changed?.Invoke();
        }

        static bool LocalAllowed(SidSharedHouse h, SidHouseAction action)
        {
            var me = SidNetPlayer.Local;
            return me && (h.client == me.OwnerClientId || h.house.security.Allows(h.owner, me.HouseIdentity,
                h.friends.Contains(me.HouseIdentity), action));
        }

        internal static void Remove(string id)
        {
            SidHouseSession.Remove(id); homes.Remove(id); Changed?.Invoke();
        }
        public static void ClearSession()
        {
            if (clearing) return;
            clearing = true;
            try
            {
                if (savePending && SidGame.I && SidGame.I.Started) SidGame.I.SaveNow(false);
                savePending = false;
                AbortDecor();
                foreach (var id in requests.Keys.ToArray()) Answer(id, false, "The online session ended.");
                SidHouseSession.Clear(); homes.Clear(); currentAction = null;
                if (panel) SidWindows.CloseTop();
                Changed?.Invoke();
            }
            finally { clearing = false; }
        }

        internal static int Ask(Action<bool> done)
        {
            int id = ++serial;
            requests[id] = new Request { done = done, until = Time.unscaledTime + 10 };
            return id;
        }
        /// <summary>Like Ask, for a request whose yes carries a result (a gardening action: what it gave you).</summary>
        internal static int AskResult(Action<bool, string> result)
        {
            int id = ++serial;
            requests[id] = new Request { result = result, until = Time.unscaledTime + 10 };
            return id;
        }
        internal static void Answer(int id, bool ok, string why)
        {
            if (!requests.TryGetValue(id, out var r)) return;
            requests.Remove(id);
            if (!ok) { LastRefusal = why; Debug.Log("house: request " + id + " refused: " + why); }
            if (!ok && !string.IsNullOrEmpty(why)) SidHUD.I?.Toast(why, SidUI.Coral, 5);
            r.done?.Invoke(ok);
            r.result?.Invoke(ok, ok ? why : null);
        }

        /// <summary>Returns true when this call has been handled asynchronously (or refused). Re-entry of the
        /// approved continuation is scoped to this stack only, not a persistent client-side permission token.</summary>
        public static bool Gate(SidHouseAction action, Action continuation, SidHomeContext home = null)
        {
            if (authorized > 0) return false;
            home = home ?? SidHomes.Current;
            if (home == null || !SidOnline.InSession) return false;
            if (action == SidHouseAction.Sit && IsOwner(home)) return false;
            if (IsOwner(home) && string.IsNullOrEmpty(home.sharedId)) return false;
            if (string.IsNullOrEmpty(home.sharedId) || !SidNetPlayer.Local || Get(home.sharedId) == null)
            { SidHUD.I?.Toast("This house is still connecting. Please try again.", SidUI.Coral); return true; }
            if (Busy) return true;
            var id = home.sharedId;
            SidNetPlayer.Local.RequestHouse(Ask(ok =>
            {
                if (!ok || SidHomes.Current != home) return;
                currentAction = action;
                authorized++;
                try { continuation(); } finally { authorized--; }
            }), id, action);
            return true;
        }

        public static void Run(SidHouseAction action, Action continuation)
        { if (!Gate(action, continuation)) continuation(); }

        public static bool Intercept(SidInteractable t)
        {
            if (!t || authorized > 0 || !SidOnline.InSession) return false;
            var ctx = SidHomes.Current;
            if (t.kind == SidKind.HomeGarden) return false;     // gardening asks the host itself, per action (SidHomeGarden.Act)
            if (t.kind == SidKind.Door)
            {
                var mine = SidHousing.I?.Mine;
                bool ownDoor = mine != null && (mine.door == t || mine.backDoor == t);      // (House 2 has a back door)
                if (ownDoor && Own == null) return false;
                if (ctx != null && (t == SidHouseSession.Exit(ctx.sharedId) || t == SidHouseSession.BackExit(ctx.sharedId)
                    || IsOwner(ctx) && (t == mine.plot.exitDoor || t == mine.plot.InteriorFor(mine.type.interior)?.backExit)))
                { currentAction = null; return false; }
                string plot = t.id != null && t.id.StartsWith("online_house:") ? t.id.Substring("online_house:".Length)
                    : ownDoor ? SidHousing.I.Owned.plotId : null;
                if (plot == null) return false;
                VisitDoor(plot); return true;
            }
            if (ctx == null) return false;
            // Sitting is included in the right to visit; other furniture actions keep their own permissions.
            var action = t.kind == SidKind.Seat ? SidHouseAction.Sit
                : t.kind == SidKind.Wardrobe ? SidHouseAction.Closet : t.kind == SidKind.Sink || t.kind == SidKind.Chores ? SidHouseAction.Chores
                : t.kind == SidKind.Decorate ? SidHouseAction.Decorate : SidHouseAction.Other;
            return Gate(action, () => SidGame.I.Interact(t), ctx);
        }

        static void VisitDoor(string plot)
        {
            // The host gives each lot to one player at a time, so an address has a single home.
            var home = homes.Values.FirstOrDefault(h => h.house.plotId == plot);
            if (home == null) { SidHUD.I?.Toast("This house is still connecting. Please try again.", SidUI.Coral); return; }
            Enter(home);
        }

        public static void Enter(SidSharedHouse h)
        {
            // An explicit chooser click closes its window in this frame. The hotkey frame guard must not
            // discard that deliberate continuation; gameplay still has to be in Play mode.
            if (h == null || Busy || !SidNetPlayer.Local || !SidGame.I || !SidGame.I.Started || SidGame.I.Mode != SidGame.GameMode.Play) return;
            SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            SidNetPlayer.Local.RequestHouse(Ask(ok =>
            {
                if (!SidGame.I || !SidGame.I.Started) return;
                SidGame.I.SetMode(SidGame.GameMode.Play);
                var ctx = SidHouseSession.Context(h.Id);
                if (ok && ctx != null) SidGame.I.EnterSharedHouse(ctx.entrance);
            }), h.Id, SidHouseAction.Enter);
        }

        static void CloseActivity()
        {
            currentAction = null;
            if (SidMini.Active) SidMini.Active.Quit();
            if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Window) SidWindows.CloseAll();
            if (SidPlayer.I && SidPlayer.I.IsSeated) SidPlayer.I.Stand();
        }
        public static void Evict(string why)
        {
            var ctx = SidHomes.Current;
            if (ctx == null || string.IsNullOrEmpty(ctx.sharedId)) return;
            var outside = ctx.outside;
            AbortDecor(); CloseActivity();
            if (SidGame.I && SidGame.I.Started) { SidGame.I.PlaceAt(outside); SidGame.I.SetMode(SidGame.GameMode.Play); }
            SidHUD.I?.Toast(why, SidUI.Coral, 5);
        }

        internal static void EvictTo(string why, Vector3 position, float yaw)
        {
            AbortDecor(); CloseActivity();
            if (SidGame.I && SidGame.I.Started)
            { SidGame.I.PlaceAt(new SidSpawn { pos = position, yaw = yaw }); SidGame.I.SetMode(SidGame.GameMode.Play); }
            SidHUD.I?.Toast(why, SidUI.Coral, 5);
        }

        internal static void DecorBegin(SidHomeContext ctx)
        {
            unshared = null;
            if (!SidOnline.InSession || string.IsNullOrEmpty(ctx.sharedId) || Get(ctx.sharedId) == null)
            {
                Debug.Log("decor: decorating " + ctx.id + " locally (" + (!SidOnline.InSession ? "solo" : string.IsNullOrEmpty(ctx.sharedId) ? "not shared yet" : "no host record for " + ctx.sharedId + " yet") + ")");
                if (SidOnline.InSession && IsOwner(ctx)) { unshared = ctx; bagChanges.Clear(); }
                return;
            }
            var h = Get(ctx.sharedId);
            Debug.Log("decor: draft of " + ctx.id + " (" + h.Id + ", edits " + h.edits + ", " + ctx.items.Count + " pieces)");
            draftId = h.Id; draftRevision = h.edits; draft = h.Copy().house;      // (the furniture's own count: watering a bed meanwhile doesn't spoil it)
            bagChanges.Clear();
            cancelDraft = false;
        }

        static void AbortDecor()
        {
            if (draftId == null) return;
            cancelDraft = true;
            if (SidDecor.Active) SidDecor.I.End(true);
            else FinishDecor(false);
        }
        internal static bool DecorEnd(SidHomeContext ctx)
        {
            // decorated before the host had our house, and it has it now (the host's copy is how the house was when it was
            // shared, halfway through): what we made goes to the host like any decorating, or the host's copy would undo it
            if (unshared == ctx && draftId == null)
            {
                unshared = null;
                var shared = SidOnline.InSession && !string.IsNullOrEmpty(ctx.sharedId) ? Get(ctx.sharedId) : null;
                if (shared == null) { bagChanges.Clear(); return false; }      // still ours alone: kept and saved here, the host gets it with the house
                Debug.Log("decor: " + ctx.id + " was shared while we decorated: sending it to the host");
                draftId = shared.Id; draftRevision = shared.edits; draft = shared.Copy().house; cancelDraft = false;
            }
            if (draftId == null || ctx.sharedId != draftId) return false;
            if (cancelDraft || !SidOnline.InSession || !SidNetPlayer.Local) { FinishDecor(false); return true; }
            var proposal = JsonUtility.FromJson<SidHouse>(JsonUtility.ToJson(draft));
            if (ctx.garden) { if (proposal.garden == null) proposal.garden = new SidGardenData(); proposal.garden.decor = ctx.items; }     // a garden's ornaments
            else { proposal.items = ctx.items; proposal.wallTint = ctx.getWallTint(); proposal.floorTint = ctx.getFloorTint(); }
            committing = true;
            SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            Debug.Log("decor: sending " + ctx.id + " to the host (" + ctx.items.Count + " pieces, edits " + draftRevision + ")");
            SidNetPlayer.Local.CommitHouse(Ask(FinishDecor), draftId, draftRevision, proposal, ctx.garden);
            return true;
        }
        static void FinishDecor(bool ok)
        {
            var id = draftId; if (id == null) return;
            Debug.Log("decor: the host " + (ok ? "kept" : "refused") + " the decorating of " + id + (ok ? "" : " (" + LastRefusal + ")"));
            draftId = null; committing = false;
            if (!ok) foreach (var change in bagChanges) SidSave.State.Add(change.Key, -change.Value);
            bagChanges.Clear();
            var h = Get(id);
            if (h != null) SidHouseSession.Apply(h);
            else if (draft != null && SidHousing.I?.Owned?.plotId == draft.plotId)
            {
                SidHome.SyncShared(SidHousing.I.HouseContext, draft);
                if (draft.garden != null && SidHomeGarden.Own != null) SidHome.SyncItems(SidHomeGarden.Own.ctx, draft.garden.decor);
            }
            draft = null;
            if (ok && h != null && IsOwner(SidHouseSession.Context(id))) SidHome.RewardCozy(SidHouseSession.Context(id));
            if (SidGame.I && SidGame.I.Started)
            {
                if (SidGame.I.Mode == SidGame.GameMode.Cutscene) SidGame.I.SetMode(SidGame.GameMode.Play);
                SidGame.I.SaveNow(false);
            }
        }

        internal static bool IsDraft(SidHomeContext ctx) => ctx != null && draftId != null && ctx.sharedId == draftId;
        /// <summary>Is this home being decorated on this screen right now (a host snapshot must leave its pieces alone until Done)?</summary>
        internal static bool Decorating(SidHomeContext ctx) => ctx != null && SidDecor.Active && SidDecor.Ctx == ctx;
        internal static void BagChange(SidHomeContext ctx, string item, int count)
        {
            if (!IsDraft(ctx) && (ctx == null || ctx != unshared)) return;
            bagChanges.TryGetValue(item, out var old); bagChanges[item] = old + count;
        }
        internal static string SaveJson(SidState state)
        {
            bool town = SidHousing.I && SidHousing.I.Online;
            if (draftId == null && !town) return JsonUtility.ToJson(state, true);
            var copy = JsonUtility.FromJson<SidState>(JsonUtility.ToJson(state));
            if (draftId != null)
            {
                if (Own != null && Own.Id == draftId)
                {
                    var original = copy.houses.FindIndex(h => h.plotId == Own.house.plotId);
                    if (original >= 0) copy.houses[original] = Own.Copy().house;
                }
                // Bags use the same transaction boundary as the house. Purchases made during decorating are retained.
                foreach (var change in bagChanges) copy.Add(change.Key, -change.Value);
            }
            // An online town's lot lasts only while you're there: the save keeps your own town's address.
            if (town) SidHousing.I.SoloSave(copy);
            return JsonUtility.ToJson(copy, true);
        }

        /// <summary>The placement rules decorate mode used, for every piece that changed, with the home already laid out as
        /// <paramref name="after"/> (on the host for the check of a decorating, here before Done).  What stands on a piece
        /// rides with it, as when you move it: a table with a lantern on it doesn't "bump into" its own lantern.</summary>
        internal static string CheckChanged(SidHomeContext ctx, List<SidPlaced> old, List<SidPlaced> after, out SidPlaced bad)
        {
            bad = null;
            foreach (var p in after)
            {
                var previous = old.Find(o => o.uid == p.uid);
                if (previous != null && previous.LocalPos == p.LocalPos && previous.lyaw == p.lyaw && previous.mount == p.mount && previous.variant == p.variant) continue;
                var f = SidHome.Pieces.FirstOrDefault(x => x && x.home == ctx && x.placed.uid == p.uid);
                if (!f) { bad = p; return "That piece is unavailable."; }
                var pose = new SidPose { pos = p.LocalPos, yaw = p.lyaw, mount = p.mount, wall = -1 };
                if (p.mount == "surface") pose.host = SidHome.Pieces.FirstOrDefault(x => x && x.home == ctx && SidDecorPlacement.IsOn(f, x));
                if (p.mount == "wall")
                {
                    float best = float.MaxValue;
                    for (int i = 0; i < ctx.layout.walls.Count; i++)
                    {
                        var w = ctx.layout.walls[i]; var point = new Vector2(p.lx, p.lz);
                        var d = w.b - w.a; float t = Mathf.Clamp01(Vector2.Dot(point - w.a, d) / Mathf.Max(.001f, d.sqrMagnitude));
                        float dist = (point - w.a - d * t).sqrMagnitude;
                        if (dist < best) { best = dist; pose.wall = i; }
                    }
                }
                var riding = SidHome.Pieces.Where(o => o && o != f && o.home == ctx && SidDecorPlacement.IsOn(o, f)).ToList();
                var error = SidDecorPlacement.Check(ctx, SidCatalog.Get(p.item), SidHome.ModelBounds(p.item), pose, f, riding);
                if (error != null) { bad = p; return error; }
            }
            return null;
        }

        /// <summary>Done, online: would the host keep this?  The same check it will make, run here first, so a piece that
        /// can't stay is named while you can still move it, instead of the whole decorating being sent back.</summary>
        internal static string Precheck(SidHomeContext ctx)
        {
            if (ctx == null || !SidOnline.InSession || string.IsNullOrEmpty(ctx.sharedId)) return null;
            var basis = draftId != null && draftId == ctx.sharedId ? draft : unshared == ctx ? Get(ctx.sharedId)?.house : null;
            if (basis == null) return null;
            var old = ctx.garden ? basis.garden?.decor ?? new List<SidPlaced>() : basis.items;
            string error;
            SidPlaced bad;
            SidRoomView.Suspended++;
            try { Physics.SyncTransforms(); error = CheckChanged(ctx, old, ctx.items, out bad); }
            finally { SidRoomView.Suspended--; }
            if (error == null) return null;
            Debug.Log("decor: Done held back in " + ctx.id + ": " + bad?.item + ": " + error);
            string name = SidDecorPlacement.Lower(SidCatalog.Get(bad?.item ?? "")?.name ?? "piece");
            return "The " + name + " can't stay where it is (" + SidDecorPlacement.Lower(error) + "). Move it a little, then click Done.";
        }

        /// <summary>The host's check of a garden's ornaments after a visitor (or the owner) decorated it: the same placement
        /// rules as indoors, against the garden's own plan, only pieces that changed are tested, only garden pieces allowed.</summary>
        internal static string ValidateGardenDecor(SidHomeContext ctx, List<SidPlaced> old, List<SidPlaced> after)
        {
            if (ctx == null || !ctx.layout) return "The garden isn't available.";
            foreach (var p in after)
            {
                if (old.Any(o => o.uid == p.uid && o.item != p.item)) return "Furniture types cannot be replaced through a move.";
                if (!SidGardenRules.Outdoor(SidCatalog.Get(p.item))) return "That belongs indoors.";
            }
            string error = null;
            bool active = ctx.room && ctx.room.gameObject.activeSelf;
            try
            {
                if (ctx.room && !active) ctx.room.gameObject.SetActive(true);
                SidHome.SyncItems(ctx, after);
                error = CheckChanged(ctx, old, after, out _);
            }
            finally
            {
                try { SidHome.SyncItems(ctx, old); }
                finally { if (ctx.room && !active) ctx.room.gameObject.SetActive(false); }
            }
            return error;
        }

        /// <summary>Validate a complete decorating transaction on the host using the existing placement rules.
        /// The trial is synchronous and rolled back before a rejection is sent; no invalid state is broadcast.</summary>
        internal static string ValidateDecor(SidHomeContext ctx, SidHouse before, SidHouse after)
        {
            var old = before.items;
            foreach (var p in after.items)
                if (old.Any(o => o.uid == p.uid && o.item != p.item)) return "Furniture types cannot be replaced through a move.";
            foreach (var role in old.Select(p => SidCatalog.Get(p.item)?.essential).Where(s => !string.IsNullOrEmpty(s)).Distinct())
                if (!after.items.Any(p => SidCatalog.Get(p.item)?.essential == role)) return "The home's essential furniture must stay.";
            bool color(Color c) => !float.IsNaN(c.r + c.g + c.b + c.a) && c.r >= 0 && c.r <= 1 && c.g >= 0 && c.g <= 1 && c.b >= 0 && c.b <= 1 && c.a == 1;
            if (!color(after.wallTint) || !color(after.floorTint)) return "Choose a valid paint colour.";
            string error = null;
            bool active = ctx.room && ctx.room.gameObject.activeSelf;
            SidRoomView.Suspended++;         // the decorator's room, not the one the host happens to stand in
            try
            {
                // A visitor may decorate while the host is outdoors. Physics rules still need the room's colliders.
                if (ctx.room && !active) ctx.room.gameObject.SetActive(true);
                SidHome.SyncShared(ctx, after);
                error = CheckChanged(ctx, old, after.items, out _);
            }
            finally
            {
                SidRoomView.Suspended--;
                try { SidHome.SyncShared(ctx, before); }
                finally { if (ctx.room && !active) ctx.room.gameObject.SetActive(false); }
            }
            return error;
        }
    }
}
