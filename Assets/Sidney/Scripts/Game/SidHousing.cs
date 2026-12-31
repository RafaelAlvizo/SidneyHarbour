using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Update 2.0 housing: the lots you can build on, the house you build there (a kit cottage
    /// with real porch steps, simple box colliders and a carved navmesh), its front door into an interior
    /// below the town and back out, and its place in the save.  Lives on the Sidney Game root; the plot list,
    /// the measured cottages and one interior per plot are prepared by SidneyHarbor.EditorTools.SidneyHousing.
    /// One home at a time: a new life starts without one (the starter cottage was retired; its lot is plot P8),
    /// building on a plot makes it your home (respawn, map pin), and choosing another plot later moves the house
    /// there with everything in it.</summary>
    public class SidHousing : MonoBehaviour
    {
        public static SidHousing I;
        [Header("Prepared by SidneyHousing.Install")]
        public List<SidHousePlot> plots = new List<SidHousePlot>();
        public List<SidHouseType> types = new List<SidHouseType>();
        public List<SidStarterPiece> starter = new List<SidStarterPiece>();
        // Ordinary homes with constrained footprints still join the neighborhood after confirmation,
        // but never advertise a plot that the measured player cottages cannot safely occupy.
        public List<GameObject> neighborhoodBackdropHomes = new List<GameObject>();
        // lots whose id changed (sidney_plots.json "renamedPlots": a house moved, or two lots became one): saves follow them
        public List<SidPlotRename> renamed = new List<SidPlotRename>();
        // The Design Team's two NPC placeholder designs (sidney_plots.json "npcTypes", measured by SidneyHousing.InstallNpcHouses):
        // never buildable, no interior.  They stand on every lot that offers them (SidHousePlot.npcTypes) while no player lives there.
        [Header("NPC placeholder houses (SidneyHousing.InstallNpcHouses)")]
        public List<SidHouseType> npcTypes = new List<SidHouseType>();
        public Material highlight;          // Resources/Fx/M_PlotHighlight (Sidney/PlotHighlight)
        public Material toy;                // vertex-coloured Sidney/Toy, for the stepping stones and the stone skirt
        public GameObject mailboxPrefab;

        /// <summary>A house standing on a plot right now.</summary>
        public class House
        {
            public SidHouse save; public SidHousePlot plot; public SidHouseType type;
            public SidHousePlot site;           // the ground it stands on: the plot, or the plot and its partner (a two-lot house)
            public SidInteractable backDoor;    // a back door you can use (House 2's French doors), and the spot it lets you out at
            public Transform backOutside;
            public SidGarageDoor garage;        // a garage door that opens by itself as you come and go (House 2)
            public GameObject root; public Transform model, outside, furniture;
            public Transform originalPost;
            public SidInteractable door, mailbox; public SidStore store; public SidHomeContext ctx;
            public bool rising, resident;
        }
        readonly Dictionary<string, House> houses = new Dictionary<string, House>();
        readonly Dictionary<string, SidHousePlot> plotLookup = new Dictionary<string, SidHousePlot>();
        readonly Dictionary<string, List<SidHousePlot>> pairedWith = new Dictionary<string, List<SidHousePlot>>();   // lot id → the lots whose two-lot house would take it
        readonly List<SidHousePlotView> views = new List<SidHousePlotView>();
        static readonly List<(string text, Color color)> notes = new List<(string, Color)>();
        Transform runtime;
        Material ghostMat, depthMat, sparkleMat;
        /// <summary>The build cutscene is playing.</summary>
        public bool Building { get; private set; }
        /// <summary>The installer's data is here (plots and measured cottages); without it nothing in the save is touched.</summary>
        public bool Ready => plots.Count > 0 && types.Count > 0;
        public bool Neighborhood => SidSave.State != null && SidSave.State.neighborhoodVersion > 0;
        public enum PlotAvailability { Unavailable, Available, PlayerHome, ResidentHome }
        public PlotAvailability Availability(string plotId)
        {
            var p = Plot(plotId);
            if (session)
            {
                // An online town: your lot, another player's, a neighbour's house, or (only while you choose) a free lot.
                if (!OnlinePlot(p)) return PlotAvailability.Unavailable;
                if (p.id == sessionPlot) return PlotAvailability.PlayerHome;
                if (SidHouseSecurity.HasOtherHouse(p.id)) return PlotAvailability.ResidentHome;
                var taken = CoveredBy(p);       // part of a two-lot house next door (ours or another player's)
                if (taken != null) return taken.id == sessionPlot ? PlotAvailability.PlayerHome : PlotAvailability.ResidentHome;
                return PlotAvailability.ResidentHome;
            }
            if (p == null || !p.frame || !p.arrive || p.types.Count == 0 || (!Neighborhood && p.neighborhoodOnly)) return PlotAvailability.Unavailable;
            if (Owned != null && Owned.plotId == plotId) return PlotAvailability.PlayerHome;
            var cover = CoveredBy(p);
            if (cover != null) return Owned != null && Owned.plotId == cover.id ? PlotAvailability.PlayerHome : PlotAvailability.ResidentHome;
            if (SidHouseSecurity.HasOtherHouse(plotId)) return PlotAvailability.ResidentHome;
            if (Neighborhood) foreach (var n in SidSave.State.neighbors) if (n.plotId == plotId) return PlotAvailability.ResidentHome;
            if (Neighborhood && SidSave.State.neighborhoodPopulated) return PlotAvailability.Unavailable;
            return PlotAvailability.Available;
        }
        public int ResidentCount => Neighborhood ? SidSave.State.neighbors.Count : 0;

        // ------------------------------------------------------------ NPC placeholder houses
        // Which of the two NPC designs a lot shows is decided by the lot, not by who is in town: the same lot always shows the
        // same design, on every screen in an online town (the plan comes from the plot data every player's build carries, and
        // the host refuses a player whose plan differs, NpcSignature).  Whether it shows depends only on the lot being free of
        // players: a player's house (yours, a neighbour's in your own town's save, or another player's online) always wins.
        Dictionary<string, SidHouseType> npcPlan;
        string npcSignature;
        /// <summary>The NPC design this lot shows while no player lives on it, or null: the lot keeps its own town house (a
        /// Design Team showcase, House 1-3) or, a vacant lot, a resident's kit cottage.</summary>
        public SidHouseType NpcType(SidHousePlot p)
        {
            if (p == null) return null;
            if (npcPlan == null) PlanNpcHouses();
            return npcPlan.TryGetValue(p.id, out var t) ? t : null;
        }
        /// <summary>An NPC design by id (null for any other id: the NPC designs are never a player's house).</summary>
        public SidHouseType NpcDesign(string id) { foreach (var t in npcTypes) if (t != null && t.id == id) return t; return null; }
        /// <summary>The lots that show an NPC design while free, and which design each one shows.</summary>
        public IReadOnlyDictionary<string, SidHouseType> NpcPlan { get { if (npcPlan == null) PlanNpcHouses(); return npcPlan; } }
        /// <summary>A short digest of the NPC plan (lot ids and designs) and the designs' shape: the same on every build with the
        /// same plot data.  An online town's host lets in only players with the same digest (SidOnline.Approve).</summary>
        public string NpcSignature { get { if (npcPlan == null) PlanNpcHouses(); return npcSignature; } }

        /// <summary>The designs are spread systematically: lots are taken row by row (a row is the lots along one side of a
        /// street: the same street and facing, one behind the other no more than 4 m), in order along the street, and the
        /// designs alternate along each row; each row starts with the other design than the row before, so the rows facing
        /// each other differ too.  A lot that takes only one of the designs gets that one.  Lot data only (no positions are
        /// written anywhere), so a lot added or dropped by the installer changes the plan the same way for everybody.</summary>
        void PlanNpcHouses()
        {
            npcPlan = new Dictionary<string, SidHouseType>();
            // (-sidneyNoNpcHouses: the town as before the NPC designs, for comparisons: every lot keeps its town house)
            var designs = Environment.GetCommandLineArgs().Contains("-sidneyNoNpcHouses") ? new List<SidHouseType>()
                : npcTypes.Where(t => t != null && t.prefab && !string.IsNullOrEmpty(t.id)).ToList();
            var sb = new StringBuilder();
            foreach (var t in designs) sb.Append(t.id).Append(':').Append(t.prefab.name).Append(':').Append(t.Width.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            if (designs.Count > 0)
            {
                var lots = plots.Where(p => p != null && !string.IsNullOrEmpty(p.id) && p.frame && p.npcTypes != null && p.npcTypes.Any(id => designs.Any(t => t.id == id))).ToList();
                int start = 0;
                foreach (var side in lots.GroupBy(p => (p.street ?? "") + "|" + ((Mathf.RoundToInt(Mathf.Repeat(p.yaw, 360f) / 90f)) % 4)).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    var f = side.First().Forward; var r = side.First().Right;
                    float Depth(SidHousePlot p) => p.center.x * f.x + p.center.y * f.z;
                    float Along(SidHousePlot p) => p.center.x * r.x + p.center.y * r.z;
                    // one side of a street can have a second row of lots behind the first: split where the front lines jump
                    var byDepth = side.OrderBy(Depth).ThenBy(p => p.id, StringComparer.Ordinal).ToList();
                    var rows = new List<List<SidHousePlot>>();
                    float last = float.NegativeInfinity;
                    foreach (var p in byDepth) { if (Depth(p) - last > 4f) rows.Add(new List<SidHousePlot>()); rows[rows.Count - 1].Add(p); last = Depth(p); }
                    foreach (var row in rows)
                    {
                        var ordered = row.OrderBy(Along).ThenBy(p => p.id, StringComparer.Ordinal).ToList();
                        for (int i = 0; i < ordered.Count; i++)
                        {
                            var allowed = designs.Where(t => ordered[i].npcTypes.Contains(t.id)).ToList();
                            var want = designs[(start + i) % designs.Count];
                            npcPlan[ordered[i].id] = allowed.Contains(want) ? want : allowed[0];
                        }
                        start++;
                    }
                }
            }
            foreach (var kv in npcPlan.OrderBy(kv => kv.Key, StringComparer.Ordinal)) sb.Append(kv.Key).Append('=').Append(kv.Value.id).Append(';');
            npcSignature = npcPlan.Count + "-" + StableHash(sb.ToString()).ToString("x8");
        }

        /// <summary>A lot nobody plays on: its resident's house while on (the lot's NPC design; else, as before the NPC designs,
        /// the lot's own town house, or on a vacant lot a resident's kit cottage of the saved type), nothing while off.  A
        /// player's house standing on the lot is never touched, and the town house never shows beside it.  Idempotent: an
        /// unchanged lot is left as it is.  Returns whether anything changed.</summary>
        bool ShowResident(SidHousePlot p, bool on, string savedType = null)
        {
            bool changed = false;
            houses.TryGetValue(p.id, out var h);
            if (h != null && !h.resident) on = false;               // a player's house stands here
            var npc = NpcType(p);
            bool town = on && npc == null && p.existingHouse;
            if (p.existingHouse && p.existingHouse.activeSelf != town) { p.existingHouse.SetActive(town); changed = true; }
            if (town) SidStreetFrontage.DressResident(p.existingHouse.transform, p);
            foreach (var yard in p.existingYard) if (yard && yard.activeSelf != town) yard.SetActive(town);
            SidHouseType want = null;
            if (on && !town)
            {
                want = npc;
                if (want == null)
                {
                    var saved = Type(savedType);
                    var options = ResidentTypes(p);
                    want = saved != null && saved.lots < 2 && options.Contains(saved) ? saved : options.Count > 0 ? options[(int)(StableHash(p.id) % (uint)options.Count)] : null;
                }
            }
            if (h != null && h.resident && h.type != want) { Despawn(h); h = null; changed = true; }
            if (want != null && h == null && Spawn(new SidHouse { plotId = p.id, type = want.id, seeded = true }, false, true) != null) changed = true;
            return changed;
        }
        internal bool InDriveway(Vector3 at)
        {
            foreach (var house in houses.Values)
            {
                if (!house.root || !house.type.HasDrive || house.root.transform.Find("Coastal neighbour")) continue;
                var local = house.root.transform.InverseTransformPoint(at); var drive = house.type.drive;
                var site = house.site ?? house.plot;
                if (Mathf.Abs(local.y) < 1.2f && local.x >= drive.x && local.x <= drive.y && local.z >= drive.z
                    && site.Local(at).y <= site.size.y * .5f + .25f) return true;
            }
            return false;
        }

        public int StandingHouseCount => houses.Count + plots.Count(p => p.existingHouse && p.existingHouse.activeSelf && Neighborhood);
        public int OrdinaryHomesVisible => plots.Count(p => p.existingHouse && p.existingHouse.activeSelf) + neighborhoodBackdropHomes.Count(go => go && go.activeSelf);
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        const string PreviewName = "House preview";
        /// <summary>The start of an NPC placeholder house's name under "Housing (runtime)".</summary>
        public const string NpcHousePrefix = "NPC house (";

        // A visiting player receives a host-assigned lot. Their own town's home stays in the save.
        bool session;
        string sessionPlot, soloPlot, soloActive;
        bool personalVisit;
        Vector4 soloHousePose;
        const string WelcomeChoice = "choose_welcome_cottage";
        string soloType;
        internal SidHouseType Starter => types.Where(t => t != null && t.prefab && t.lots < 2).OrderBy(t => t.Cost).ThenBy(t => t.id, StringComparer.Ordinal).FirstOrDefault();
        internal bool OwnsDesign(SidHouseType t) => t != null && (t == Starter || Owned?.type == t.id || SidSave.State.ownedHouseDesigns.Contains(t.id));

        internal bool CanUseDesign(SidHouseType t) => CanRenovate &&
            !(SidPlayer.I && (SidPlayer.I.InVehicle || SidPlayer.I.RidingIn)) && OwnsDesign(t) && Mine.type != t && RenovationTypes(Mine.plot).Contains(t);

        HashSet<string> onlinePlots;
        /// <summary>Housing is following an online town (its lots, not the save's neighbourhood).</summary>
        public bool Online => session;
        /// <summary>Waiting for the host to assign the local player's lot.</summary>
        public bool Choosing => session && sessionPlot == null;
        /// <summary>A lot players can live on in an online town: every cottage fits there, so anyone's house can stand on it.</summary>
        public bool OnlinePlot(SidHousePlot p)
        {
            if (onlinePlots == null)
                onlinePlots = new HashSet<string>(plots.Where(x => x != null && x.frame && x.arrive && x.room && x.exitDoor
                    && types.Where(t => t.lots < 2).All(t => t.prefab && x.types.Contains(t.id) && x.Fits(t))).Select(x => x.id));     // (a two-lot house needs a free neighbour too)
            return p != null && onlinePlots.Contains(p.id);
        }
        /// <summary>How many players an online town has room for (one lot each).</summary>
        public int OnlinePlotCount { get { OnlinePlot(null); return onlinePlots.Count; } }

        void Awake()
        {
            I = this;
            SidHousePrices.ApplyGameData(types);     // prices come from sidney_plots.json, not the installed copy
            foreach (var p in plots) if (p != null && !string.IsNullOrEmpty(p.id)) plotLookup[p.id] = p;
            foreach (var p in plots)
                if (p != null && !string.IsNullOrEmpty(p.partner))
                {
                    if (!pairedWith.TryGetValue(p.partner, out var list)) pairedWith[p.partner] = list = new List<SidHousePlot>();
                    list.Add(p);
                }
            runtime = new GameObject("Housing (runtime)").transform; runtime.SetParent(transform, false);
            SidYardClear.Clear(plots, runtime);     // residential yards start empty, ready for the players' own decorating
            foreach (var p in plots)
            {
                if (p.exitDoor) p.exitDoor.target = null;     // no way out to a house that isn't built
                if (p.interiors != null) foreach (var i in p.interiors) { if (i != null && i.exitDoor) i.exitDoor.target = null; if (i != null && i.backExit) i.backExit.target = null; }
                // SH-068: the TV built into Houses 1-3 is furniture now (every home has a movable one)
                if (p.interiors != null) foreach (var i in p.interiors) if (i != null && i.frame) SidHomeEssentials.RetireFixtures(i.frame);
                if (p.frame) SidHomeEssentials.RetireFixtures(p.frame);
            }
        }
        void OnEnable()
        {
            SidGame.OnBegin += OnBegin;
            SidSave.OnMigrate += Migrate;
            SidHouseSecurity.Changed += TownChanged;
            SidGame.HomeSpawn = ActiveHomeSpawn;
        }
        void OnDisable()
        {
            if (I == this) SidGame.Handlers.Remove(SidKind.Plot);
            SidGame.OnBegin -= OnBegin;
            SidSave.OnMigrate -= Migrate;
            SidHouseSecurity.Changed -= TownChanged;
            if (SidGame.HomeSpawn == (Func<SidSpawn?>)ActiveHomeSpawn) SidGame.HomeSpawn = null;
        }
        void OnDestroy() { if (I == this) I = null; }

        // ------------------------------------------------------------ queries
        public SidHousePlot Plot(string id) { return id != null && plotLookup.TryGetValue(id, out var p) ? p : plots.Find(p => p.id == id); }
        /// <summary>Find the retained town mailbox belonging to this lot, including its sidewalk frontage.</summary>
        public Transform AuthoredMailbox(SidHousePlot plot)
        {
            if (plot == null) return null;
            var town = GameObject.Find("Sidney (town)");
            var props = town ? town.transform.Find("Props") : null;
            if (!props) return null;
            Transform nearest = null; float nearestDistance = float.PositiveInfinity;
            foreach (Transform post in props)
            {
                // Direct authored roots only: runtime house mailboxes and nested model parts cannot match.
                if (post.name != "mailbox_post" || !post.gameObject.activeInHierarchy || !MailboxFrontage(plot, post.position)) continue;
                float gateDistance = (post.position - plot.World(0, plot.size.y / 2)).sqrMagnitude;
                if (gateDistance >= nearestDistance) continue;
                bool belongsElsewhere = false;
                foreach (var other in plots)
                {
                    if (other == plot || !MailboxFrontage(other, post.position)) continue;
                    float otherDistance = (post.position - other.World(0, other.size.y / 2)).sqrMagnitude;
                    if (otherDistance < gateDistance - .01f || (Mathf.Abs(otherDistance - gateDistance) <= .01f && string.CompareOrdinal(other.id, plot.id) < 0))
                    { belongsElsewhere = true; break; }
                }
                if (!belongsElsewhere) { nearest = post; nearestDistance = gateDistance; }
            }
            return nearest;
        }
        static bool MailboxFrontage(SidHousePlot plot, Vector3 position)
        {
            var local = plot.Local(position);
            // Measured residential sidewalks extend up to 4.1 m beyond the validated lawn.
            // Stay within this property's width and front side so a neighbour's post cannot be borrowed.
            return Mathf.Abs(local.x) <= plot.size.x / 2 - .25f
                && local.y >= -plot.size.y / 2 && local.y <= plot.size.y / 2 + 5f
                && Mathf.Abs(position.y - plot.groundY) <= .6f;
        }
        public SidHousePlot NearestFreePlot(Vector3 at)
        {
            SidHousePlot nearest = null; float distance = float.PositiveInfinity;
            foreach (var p in plots) if (IsFree(p.id))
            {
                float d = (p.World(0, p.size.y / 2) - at).sqrMagnitude;
                if (d < distance) { nearest = p; distance = d; }
            }
            return nearest;
        }
        public SidHouseType Type(string id) { foreach (var t in types) if (t.id == id) return t; return null; }
        /// <summary>No house stands on this plot (and it has at least one house that fits).</summary>
        public bool IsFree(string plotId)
        {
            return Availability(plotId) == PlotAvailability.Available;
        }
        /// <summary>Your house's save entry (one home at a time), or null.</summary>
        public SidHouse Owned => SidSave.State != null && SidSave.State.houses != null && SidSave.State.houses.Count > 0 ? SidSave.State.houses[0] : null;
        /// <summary>Your house as it stands in town right now, or null.</summary>
        public House Mine { get { var o = Owned; return o != null && houses.TryGetValue(o.plotId ?? "", out var h) ? h : null; } }
        public GameObject StandingRoot(string plotId) => houses.TryGetValue(plotId, out var h) ? h.root : null;
        /// <summary>The NPC design standing (shown) on this lot right now, or null.</summary>
        public SidHouseType NpcStanding(string plotId)
            => houses.TryGetValue(plotId ?? "", out var h) && h.resident && h.root && h.root.activeInHierarchy && NpcDesign(h.type.id) != null ? h.type : null;
        /// <summary>Your house when it is your active home (where you respawn), or null.</summary>
        public House Active { get { var h = Mine; return h != null && SidSave.State.activeHome == h.plot.id ? h : null; } }
        /// <summary>Your house's door store, for map pins (null until it stands).</summary>
        public SidStore HouseStore { get { var h = Mine; return h != null && !h.rising ? h.store : null; } }
        /// <summary>The cottages you can build here, in the installer's order (best fit first).</summary>
        public List<SidHouseType> TypesFor(SidHousePlot plot)
        {
            var list = new List<SidHouseType>();
            foreach (var id in plot.types)
            {
                var t = Type(id);
                // a two-lot house only while the lot it also takes is free as well
                if (t != null && t.prefab && plot.Takes(t) && (!plot.Pairs(t) || PartnerFree(plot))) list.Add(t);
            }
            return list;
        }
        /// <summary>The houses the chooser lists on this free lot: the ones that fit (TypesFor) and the Harbour Office hasn't
        /// hidden (SidHouseOffers).  Your own house is always listed (in an online town it is the one that comes along).</summary>
        public List<SidHouseType> ChooserTypes(SidHousePlot plot)
        {
            var list = TypesFor(plot);
            list.RemoveAll(t => !OwnsDesign(t));
            return list;
        }

        // ------------------------------------------------------------ a new house on your own lot (renovating)
        // A player can switch between owned designs that fit their assigned lot. Furniture follows the house.
        public bool CanRenovate => !Building && Ready && Mine != null && !Mine.rising;
        /// <summary>The houses that can go up on your lot instead of the one standing there (yours is listed too, for
        /// comparison).  A two-lot house may take the lot next door when nobody plays on it: it is free, already part of
        /// your house, or a resident neighbour's, who sells up and moves away.</summary>
        public List<SidHouseType> RenovationTypes(SidHousePlot plot)
        {
            var list = new List<SidHouseType>();
            if (plot == null) return list;
            foreach (var id in plot.types)
            {
                var t = Type(id);
                if (t == null || !t.prefab || !plot.Takes(t) || list.Contains(t)) continue;
                if (!OwnsDesign(t)) continue;
                if (plot.Pairs(t) && !PartnerOpenForRenovation(plot)) continue;
                list.Add(t);
            }
            return list;
        }
        /// <summary>A two-lot house on your lot may take its partner lot too (see RenovationTypes).</summary>
        bool PartnerOpenForRenovation(SidHousePlot plot)
        {
            var q = plot != null ? Plot(plot.partner) : null;
            if (q == null) return false;
            if (session) return q.id != sessionPlot && !SidHouseSecurity.HasOtherHouse(q.id) &&
                (CoveredBy(q) == null || CoveredBy(q) == plot);
            switch (Availability(q.id))
            {
                case PlotAvailability.Available: return true;
                case PlotAvailability.PlayerHome: return CoveredBy(q) == plot;       // your two-lot house stands on it already
                case PlotAvailability.ResidentHome:
                    return Neighborhood && CoveredBy(q) == null && !SidHouseSecurity.HasOtherHouse(q.id) && SidSave.State.neighbors.Exists(n => n != null && n.plotId == q.id);
                default: return false;
            }
        }
        /// <summary>Online towns: the house you place on your lot there may be a different one you buy on the spot (the
        /// chooser's "Buy and build here").  It becomes your house everywhere, so it must also fit your home lot in your own
        /// town; a two-lot house buys out the neighbour next door there when you get back (LeaveTown runs Migrate).</summary>
        public bool FitsHomeLot(SidHouseType t)
        {
            if (t == null || !t.prefab) return false;
            if (Owned == null) return true;                      // a first home: it's built where you choose it
            var home = Plot(session ? soloPlot : Owned.plotId);
            return home != null && home.types.Contains(t.id) && home.Takes(t);
        }
        /// <summary>A house of type t bought in an online town would take a resident neighbour's lot next to your home lot.</summary>
        public bool NeighbourMovesAtHome(SidHouseType t)
        {
            var home = Owned != null ? Plot(session ? soloPlot : Owned.plotId) : null;
            return home != null && home.Pairs(t) && Neighborhood && SidSave.State.neighbors.Exists(n => n != null && n.plotId == home.partner);
        }
        /// <summary>Renovating: a house of type t on your lot would take a resident neighbour's lot next door (they move away).</summary>
        public bool NeighbourMovesFor(SidHousePlot plot, SidHouseType t)
            => plot != null && plot.Pairs(t) && Neighborhood && CoveredBy(Plot(plot.partner)) != plot && SidSave.State.neighbors.Exists(n => n != null && n.plotId == plot.partner);
        /// <summary>Have this house built on your lot instead of the one standing there (the chooser's Buy).</summary>
        public void Renovate(SidHouseType type, GameObject ghost)
        {
            var h = Mine;
            if (!CanUseDesign(type))
            {
                if (ghost) Destroy(ghost);
                EndPreview();
                return;
            }
            StartCoroutine(BuildRoutine(h.plot, type, ghost, true));
        }

        // While the chooser previews a house on your lot, what stands there now steps aside (your house, and for a two-lot
        // house the neighbour's next door), so the see-through preview isn't drawn inside it.  EndPreview puts it back.
        readonly List<GameObject> previewHidden = new List<GameObject>();
        public void PreviewClear(SidHousePlot plot, SidHouseType t)
        {
            EndPreview();
            if (plot == null || t == null) return;
            void Hide(GameObject go) { if (go && go.activeSelf) { go.SetActive(false); previewHidden.Add(go); } }
            if (houses.TryGetValue(plot.id, out var mine) && !mine.resident) Hide(mine.root);
            var q = plot.Pairs(t) ? Plot(plot.partner) : null;
            if (q == null) return;
            if (houses.TryGetValue(q.id, out var r) && r.resident) Hide(r.root);
            Hide(q.existingHouse);
            foreach (var y in q.existingYard) Hide(y);
            foreach (var y in plot.pairYard) Hide(y);
        }
        public void EndPreview()
        {
            foreach (var go in previewHidden) if (go) go.SetActive(true);
            previewHidden.Clear();
        }
        /// <summary>Walkers standing where a new house goes up step out onto its pavement (renovating: the town around is
        /// already built, so only this site is checked).</summary>
        void ClearSite(SidHousePlot plot, SidHouseType t)
        {
            var site = plot.Site(t);
            var pos = site.HousePosition(t, plot.groundY); var b = new Bounds(pos, Vector3.zero);
            for (int k = 0; k < 8; k++) b.Encapsulate(pos + plot.Rotation * new Vector3((k & 1) == 0 ? t.boundsMin.x : t.boundsMax.x, (k & 2) == 0 ? 0 : t.boundsMax.y, (k & 4) == 0 ? t.boundsMin.z : t.boundsMax.z));
            b.Expand(.8f);
            var at = SafeSpot(site.World(0, site.size.y / 2 + 1.1f), plot.Forward, plot.groundY);
            foreach (var agent in FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            {
                if (!agent.enabled || !agent.isOnNavMesh || agent.transform.position.y < -5 || !b.Contains(agent.transform.position + Vector3.up * .5f)) continue;
                bool hadPath = agent.hasPath; var destination = agent.destination;
                if (SidNavMesh.PlaceAgent(agent, at, 1.5f) && hadPath) agent.SetDestination(destination);
            }
        }

        /// <summary>The houses the town's own residents get here: one-lot houses only.</summary>
        List<SidHouseType> ResidentTypes(SidHousePlot plot) => TypesFor(plot).Where(t => t.lots < 2).OrderBy(t => t.id, StringComparer.Ordinal).ToList();
        SidHouseType DefaultType(SidHousePlot plot) { var l = TypesFor(plot).Where(t => t.lots < 2).ToList(); return l.Count > 0 ? l[0] : null; }

        // ------------------------------------------------------------ two-lot houses (House 2)
        /// <summary>The lot a two-lot house on this lot would take as well is free to take.</summary>
        public bool PartnerFree(SidHousePlot plot)
        {
            var q = plot != null ? Plot(plot.partner) : null;
            return q != null && Availability(q.id) == PlotAvailability.Available;
        }
        /// <summary>The type of the house standing on this lot right now: yours or a neighbour's, or another player's in an
        /// online town (null: none, or the town's own house).</summary>
        SidHouseType StandingType(SidHousePlot q)
        {
            if (q == null) return null;
            if (houses.TryGetValue(q.id, out var h)) return h.type;
            return session ? Type(SidHouseSecurity.OtherHouseType(q.id)) : null;
        }
        /// <summary>The lot whose two-lot house stands on (takes) this lot too, or null.</summary>
        public SidHousePlot CoveredBy(SidHousePlot p)
        {
            if (p == null || !pairedWith.TryGetValue(p.id, out var owners)) return null;
            foreach (var q in owners) if (q.Pairs(StandingType(q))) return q;
            return null;
        }
        /// <summary>A two-lot house stands on these lots: the lot it also takes shows no house, garden or neighbour of its own,
        /// and the yard pieces between the two lots make way.  Undone by RestoreNeighborhood / RestoreTown when it goes.</summary>
        void ApplyCover()
        {
            // (two lots may list the same piece between them, an old fence for example: it shows only while neither has a two-lot house)
            var hide = new HashSet<GameObject>();
            foreach (var q in plots) if (q != null && !string.IsNullOrEmpty(q.partner) && q.Pairs(StandingType(q))) foreach (var y in q.pairYard) if (y) hide.Add(y);
            foreach (var q in plots) if (q != null && q.pairYard != null) foreach (var y in q.pairYard) if (y && y.activeSelf == hide.Contains(y)) y.SetActive(!hide.Contains(y));
            foreach (var q in plots)
            {
                if (q == null || string.IsNullOrEmpty(q.partner)) continue;
                bool on = q.Pairs(StandingType(q));
                var p = on ? Plot(q.partner) : null;
                if (p == null) continue;
                if (p.existingHouse && p.existingHouse.activeSelf) p.existingHouse.SetActive(false);
                foreach (var y in p.existingYard) if (y && y.activeSelf) y.SetActive(false);
                if (houses.TryGetValue(p.id, out var r) && r.resident) Despawn(r);
            }
        }
        /// <summary>The deed price at Harbour Homes Realty. An owned design can be used for free.</summary>
        public int CostFor(SidHouseType t, SidHousePlot plot = null)
        {
            return OwnsDesign(t) ? 0 : t.Cost;
        }

        static readonly Collider[] overlaps = new Collider[16];
        const int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));
        static bool IsGround(Collider c)
        {
            return SidHouseGrounding.IsGround(c);
        }
        /// <summary>Height of the town's ground (lawn, pavement) under a point; the fallback where there is none.</summary>
        public static float GroundAt(Vector3 p, float fallback)
        {
            return SidHouseGrounding.Height(p, fallback);
        }

        /// <summary>The ground under a house of type t on this site (SidHouseGrounding.Measure): an NPC design's as the
        /// installer measured it, anything else measured once and kept (the town's ground never changes while it runs).</summary>
        readonly Dictionary<string, SidHouseGrounding.Support> grounds = new Dictionary<string, SidHouseGrounding.Support>();
        SidHouseGrounding.Support Ground(SidHousePlot site, SidHouseType t)
        {
            if (site.npcGround != null && NpcDesign(t.id) != null)
                foreach (var g in site.npcGround) if (g != null && g.type == t.id && g.support.foundations != null) return g.support;
            string key = site.id + "|" + t.id + "|" + site.center.x.ToString("F3") + "," + site.center.y.ToString("F3") + "|" + site.size.x.ToString("F3");
            if (!grounds.TryGetValue(key, out var s)) grounds[key] = s = SidHouseGrounding.Measure(site, t);
            return s;
        }

        /// <summary>One terrain pose shared with previews and visiting homes.</summary>
        float BaseHeight(SidHousePlot plot, SidHouseType t)
        {
            return SidHouseGrounding.Measure(plot, t).baseY;
        }

        // ------------------------------------------------------------ game flow
        void OnBegin(bool fresh)
        {
            StopAllCoroutines(); Building = false;
            // a new or freshly loaded save: it already holds your own town's home (Update joins a town again)
            session = false; sessionPlot = soloPlot = soloActive = null;
            if (fresh) notes.Clear();           // (notes about a save that was read before this new game)
            if (SidHousingClaim.IsOpen) SidHousingClaim.Current.Abort();
            for (int i = runtime.childCount - 1; i >= 0; i--) { var c = runtime.GetChild(i); if (c.name == PreviewName) Destroy(c.gameObject); }   // (a build cut short)
            DespawnAll();
            if (!Ready) { Debug.LogError("housing: no plot data on the Sidney Game root (run SidneyHarbor.EditorTools.SidneyHousing.Install); saved houses are kept but not shown"); return; }
            var s = SidSave.State;
            var deed = SidAccount.Profile?.stats;
            if (s.houses.Count == 0 && SidAccount.SignedIn && SidSave.AccountId == SidAccount.Uid && deed != null
                && Plot(deed.homePlot) is SidHousePlot site && site.types.Contains(deed.homeType) && Type(deed.homeType) != null)
            {
                s.houses.Add(new SidHouse { plotId = site.id, type = deed.homeType, claimedDay = s.day });
                s.activeHome = site.id;
            }
            Migrate(s);                 // loaded saves were already checked by SidSave.Load; this is cheap and idempotent
            // A launch player picks their first address before a personal deed exists.
            // The slide tour still borrows a house for its unsaved demonstration.
            if (Owned == null && SidOnline.PersonalTown && !SidSlideTour.Busy)
                s.SetFlag(WelcomeChoice);
            else if (Owned == null && Starter != null && (!SidOnline.InSession || SidOnline.PersonalTown))
            {
                var first = Type(SidSlideTourAudit.House) ?? Starter;          // (the tutorial's checks look at the other houses too)
                var home = plots.Where(p => OnlinePlot(p) && p.Takes(first) && (first == Starter || p.types.Contains(first.id)))
                    .OrderByDescending(p => p.types.Count).ThenBy(p => p.id, StringComparer.Ordinal).FirstOrDefault();
                if (home != null)
                {
                    var cottage = s.unplacedHome ?? new SidHouse();
                    cottage.plotId = home.id; cottage.type = first.id; cottage.claimedDay = s.day;
                    s.houses.Add(cottage);
                    s.unplacedHome = null;
                    s.SetFlag(WelcomeChoice);
                    s.activeHome = home.id;
                    s.SetFlag("house_built");
                    Populate(s);
                }
            }
            RestoreNeighborhood();
            foreach (var h in s.houses) if (Spawn(h, false) == null) Debug.LogWarning("housing: could not rebuild the house on '" + h.plotId + "'");
            ApplyCover();
            if (notes.Count > 0) StartCoroutine(ShowNotes());
        }

        static uint StableHash(string text)
        {
            uint hash = 2166136261;
            unchecked { foreach (char ch in text) hash = (hash ^ ch) * 16777619; }
            return hash;
        }

        // Run only after confirmation or while loading a populated neighborhood. The saved assignments
        // are authoritative; new lots added by a later build get a deterministic resident once.
        void Populate(SidState s)
        {
            if (s.neighborhoodVersion <= 0 || s.houses.Count == 0) return;
            s.neighborhoodPopulated = true;
            // the other half of your two-lot house, from the save (on load and coming home from a town it isn't standing yet)
            var taken = new HashSet<string>(s.houses.Select(h => (plot: Plot(h.plotId), type: Type(h.type))).Where(x => x.plot != null && x.plot.Pairs(x.type)).Select(x => x.plot.partner));
            foreach (var p in plots.OrderBy(p => p.id, StringComparer.Ordinal))
            {
                if (!p.frame || !p.arrive || p.types.Count == 0 || s.houses.Any(h => h.plotId == p.id) || s.neighbors.Any(n => n.plotId == p.id)) continue;
                if (CoveredBy(p) != null || taken.Contains(p.id)) continue;          // the other half of your two-lot house
                var options = ResidentTypes(p);
                if (options.Count == 0) continue;
                s.neighbors.Add(new SidNeighbor { plotId = p.id, ownerId = "resident:" + p.id,
                    type = p.existingHouse ? "existing" : options[(int)(StableHash(p.id) % (uint)options.Count)].id });
            }
        }

        void RestoreNeighborhood()
        {
            var s = SidSave.State;
            foreach (var go in neighborhoodBackdropHomes) if (go)
            {
                go.SetActive(!Neighborhood || s.neighborhoodPopulated);
                if (go.activeSelf) SidStreetFrontage.DressBackdrop(go);
            }
            foreach (var p in plots)
            {
                // a resident lives here: a neighbour of a populated neighbourhood, or (an older save without one) every lot
                // that has a town house of its own; what stands is the lot's NPC design where it has one (ShowResident)
                var n = Neighborhood ? s.neighbors.Find(x => x != null && x.plotId == p.id) : null;
                bool resident = Neighborhood ? n != null && CoveredBy(p) == null : (bool)p.existingHouse;
                ShowResident(p, resident, n?.type);
                SetBuildOnlyYard(p, houses.ContainsKey(p.id));
            }
            ApplyCover();
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------ online towns
        // The host reserves one address per player. A solo host keeps their deed across visits.
        void Update()
        {
            bool want = SidOnline.InSession && Ready && SidGame.I && SidGame.I.Started && SidSave.State != null;
            if (want == session || Building) return;
            if (want) EnterTown(); else LeaveTown();
        }

        // Keep the opening camera and character creation at the assigned house, even on a slow join.
        internal IEnumerator ArriveInTown()
        {
            if (!session && SidOnline.InSession) EnterTown();
            while (Choosing && SidOnline.InSession) yield return null;
        }

        void EnterTown()
        {
            if (SidHousingClaim.IsOpen) SidHousingClaim.Current.Abort();
            var s = SidSave.State; var own = Owned; var mine = Mine;
            soloPlot = own?.plotId; soloActive = s.activeHome;
            personalVisit = SidOnline.PersonalTown;
            soloType = own?.type;
            soloHousePose = own != null ? new Vector4(own.x, own.y, own.z, own.yaw) : Vector4.zero;
            session = true; sessionPlot = null;
            if (mine != null)
            {
                // Step outside before replacing the saved-town instance with the visiting instance.
                bool inside = InsideHouse;
                var front = mine.outside ? new SidSpawn { pos = mine.outside.position, yaw = mine.plot.yaw + 180 } : (SidSpawn?)null;
                if (SidDecor.Active && SidDecor.Ctx == mine.ctx) SidDecor.I.End(true);
                Despawn(mine);
                if (inside && front.HasValue) SidGame.I.PlaceAt(front.Value);
            }
            if (own != null) own.plotId = "";
            RestoreTown();
            StartCoroutine(AssignHome());
        }

        void LeaveTown()
        {
            if (SidHousingClaim.IsOpen) SidHousingClaim.Current.Abort();
            SidHouseSecurity.ClearSession();        // guest rooms go and our own interior returns to its usual place first
            var s = SidSave.State;
            bool inside = InsideHouse;
            DespawnAll();
            if (s != null) SoloSave(s);
            soloType = null;
            session = false; sessionPlot = soloPlot = soloActive = null;
            if (s == null) return;
            // a first house built in the town: its own neighbourhood moves in now
            if (s.neighborhoodVersion > 0 && s.houses.Count > 0 && !s.neighborhoodPopulated) Populate(s);
            // a house bought in the town is your house here now: the save checks settle it on your lot (a two-lot house buys
            // out the neighbour next door, a smaller one gives that lot a neighbour back)
            Migrate(s);
            RestoreNeighborhood();
            foreach (var h in s.houses) Spawn(h, false);
            ApplyCover();
            if (!SidGame.I || !SidGame.I.Started) return;
            if (inside && HouseContext != null) SidGame.I.PlaceAt(HouseContext.entrance);
            else StepOffLots();
        }

        /// <summary>Show a neighbour's house on every lot that has no player and isn't open for you to choose.</summary>
        void RestoreTown()
        {
            if (!session) return;
            bool changed = false;
            foreach (var go in neighborhoodBackdropHomes) if (go && !go.activeSelf) { go.SetActive(true); SidStreetFrontage.DressBackdrop(go); changed = true; }
            foreach (var p in plots)
            {
                // a player's house: ours is in houses, another player's is drawn by SidHouseSession (the lot's NPC house goes:
                // the player's house replaces it, and it comes back when they leave)
                bool other = SidHouseSecurity.HasOtherHouse(p.id);
                if (p.id == sessionPlot || CoveredBy(p) != null) { SetBuildOnlyYard(p, houses.ContainsKey(p.id) || other); continue; }
                if (other) { if (houses.TryGetValue(p.id, out var r) && r.resident) { Despawn(r); changed = true; } SetBuildOnlyYard(p, true); continue; }
                // Players see the same resident on each unassigned lot.
                changed |= ShowResident(p, true);
                SetBuildOnlyYard(p, houses.ContainsKey(p.id));
            }
            ApplyCover();
            if (changed) Physics.SyncTransforms();
        }

        /// <summary>Another player came, went or chose a lot.</summary>
        void TownChanged() { if (session && !Building) RestoreTown(); }

        /// <summary>A house stands where you are now (a town that just ended): out onto its front path.</summary>
        void StepOffLots()
        {
            var pl = SidPlayer.I;
            if (!pl || pl.InInterior || pl.InVehicle || pl.RidingIn) return;
            foreach (var p in plots)
            {
                if (!p.Contains(pl.transform.position, .3f) || !houses.ContainsKey(p.id) && !(p.existingHouse && p.existingHouse.activeSelf)) continue;
                pl.Teleport(SafeSpot(p.World(0, p.size.y / 2 + 1.1f), p.Forward, p.groundY), p.yaw + 180);
                return;
            }
        }

        IEnumerator AssignHome()
        {
            string preferredPlot = personalVisit ? soloPlot : "";
            var preferred = personalVisit ? null : Type(SidSave.State.visitingHouseDesign);
            string design = SidSlideTourAudit.House ?? (preferred != null && OwnsDesign(preferred) ? preferred.id : soloType ?? Starter?.id);
            // (the tutorial only looks at the town: a new life gets the starter home for the visit, unsaved, and chooses its
            // home when it really plays)
            if (personalVisit && SidSave.State.Flag(WelcomeChoice) && !SidSlideTour.Busy)
            {
                while (session && SidOnline.InSession && (SidTownLoading.Visible || SidTutorial.Active || SidWindows.HasOpen))
                    yield return null;
                if (!session || !SidOnline.InSession) yield break;
                var lots = plots.Where(OnlinePlot).OrderBy(p => p.label, StringComparer.Ordinal).ToList();
                var cottages = types.Where(t => t != null && t.prefab && t.lots < 2 &&
                    (t == Starter || SidHouseOffers.ForSale(t.id))).OrderBy(t => t.Cost).ToList();
                if (lots.Count > 0 && cottages.Count > 0)
                {
                    var window = SidWindows.ChooseWelcomeHome(lots, cottages, preferredPlot, design, (p, t) =>
                    { preferredPlot = p.id; design = t.id; });
                    SidSummer.GreetHomeChoice(window);          // the tour guide says hello on the first screen of a new life
                    while (window && session && SidOnline.InSession) yield return null;
                }
            }
            while (session && SidOnline.InSession && Choosing)
            {
                var me = SidNetPlayer.Local;
                if (!me || !me.IsSpawned) { yield return null; continue; }
                string assigned = null;
                bool replied = false;
                me.AssignHome(SidHouseSecurity.AskResult((ok, value) => { assigned = value; replied = true; }),
                    design, preferredPlot);
                while (!replied && session && SidOnline.InSession && me && me.IsSpawned) yield return null;
                if (!session || !SidOnline.InSession) yield break;
                var parts = (assigned ?? "").Split('|');
                var plot = Plot(parts[0]);
                var type = parts.Length == 2 ? Type(parts[1]) : null;
                if (plot == null || type == null) { yield return new WaitForSecondsRealtime(2); continue; }
                var own = Owned;
                if (own == null)
                {
                    own = SidSave.State.unplacedHome ?? new SidHouse { claimedDay = SidSave.State.day };
                    SidSave.State.unplacedHome = null;
                    SidSave.State.houses.Add(own);
                }
                own.type = type.id;
                own.plotId = sessionPlot = plot.id;
                SidSave.State.activeHome = plot.id;
                if (personalVisit)
                {
                    soloPlot = soloActive = plot.id;
                    SidSave.State.flags.Remove(WelcomeChoice);
                    SidSave.State.SetFlag("house_built");
                    if (!SidSave.State.ownedHouseDesigns.Contains(type.id)) SidSave.State.ownedHouseDesigns.Add(type.id);
                }
                ClearSite(plot, type);
                ShowResident(plot, false);
                var home = Spawn(own, false);
                RestoreTown();
                if (home != null && home.outside && !SidTutorial.Active && !SidSlideTour.Locked)
                    SidGame.I.PlaceAt(new SidSpawn { pos = home.outside.position, yaw = plot.yaw + 180 });
                SidVehicle.Player?.ParkAtHome();
                SidGame.I.SaveNow(false);
            }
        }

        /// <summary>SidHouseSecurity.SaveJson: the save keeps your own town's home, never an online town's lot.</summary>
        internal void SoloSave(SidState copy)
        {
            if (!session || copy == null) return;
            if (copy.houses.Count > 0)
            {
                var h = copy.houses[0];
                h.plotId = soloPlot ?? "";
                if (!personalVisit)
                {
                    h.x = soloHousePose.x; h.y = soloHousePose.y; h.z = soloHousePose.z; h.yaw = soloHousePose.w;
                    if (soloType != null) h.type = soloType;
                    if (soloPlot == null) { copy.unplacedHome = h; copy.houses.Clear(); }
                }
            }
            copy.activeHome = soloActive;
            if (!personalVisit)
            {
                copy.hasPosition = copy.hasCar = false;
                copy.position = copy.carPos = Vector3.zero;
                copy.yaw = copy.carYaw = 0;
            }
        }

        // A fresh neighborhood has walkable lawns. Move only agents caught in a soon-to-be solid
        // footprint onto its street approach, preserving their current route and daily schedule.
        void ClearBuildingFootprints(SidHousePlot selected, SidHouseType selectedType)
        {
            if (!session && (!Neighborhood || SidSave.State.neighborhoodPopulated)) return;   // an online town's open lots fill again too
            var footprints = new List<(Bounds bounds, Vector3 pavement, Vector3 forward, float ground)>();
            Bounds WorldBounds(GameObject go)
            {
                var bounds = new Bounds(go.transform.position, Vector3.zero);
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh || mf.name == SidHouseGrounding.ApproachName) continue; var b = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++) bounds.Encapsulate(mf.transform.TransformPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z)));
                }
                return bounds;
            }
            foreach (var p in plots)
            {
                Bounds b;
                var npc = p != selected ? NpcType(p) : null;
                if (p != selected && npc == null && p.existingHouse) b = WorldBounds(p.existingHouse);
                else
                {
                    var options = ResidentTypes(p);
                    var t = p == selected ? selectedType : npc ?? (options.Count > 0 ? options[(int)(StableHash(p.id) % (uint)options.Count)] : null);
                    if (t == null) continue;
                    var pos = p.Site(t).HousePosition(t, p.groundY); b = new Bounds(pos, Vector3.zero);
                    for (int k = 0; k < 8; k++) b.Encapsulate(pos + p.Rotation * new Vector3((k & 1) == 0 ? t.boundsMin.x : t.boundsMax.x, (k & 2) == 0 ? 0 : t.boundsMax.y, (k & 4) == 0 ? t.boundsMin.z : t.boundsMax.z));
                }
                b.Expand(.8f); footprints.Add((b, p.World(0, p.size.y / 2 + 1.1f), p.Forward, p.groundY));
            }
            foreach (var go in neighborhoodBackdropHomes) if (go)
            {
                var b = WorldBounds(go); var f = go.transform.forward;
                var at = go.transform.position + f * 5.2f; b.Expand(.8f);
                footprints.Add((b, at, f, go.transform.position.y));
            }
            // A constrained background property is not selectable but also returns at confirmation.
            var parked = SidVehicle.Player;
            if (parked && SidVehicle.Driving != parked && footprints.Any(f => f.bounds.Contains(parked.transform.position + Vector3.up * .5f)))
                parked.ParkAtHome();
            foreach (var agent in FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            {
                if (!agent.enabled || !agent.isOnNavMesh || agent.transform.position.y < -5) continue;
                foreach (var footprint in footprints)
                {
                    if (!footprint.bounds.Contains(agent.transform.position + Vector3.up * .5f)) continue;
                    var at = SafeSpot(footprint.pavement, footprint.forward, footprint.ground);
                    bool hadPath = agent.hasPath; var destination = agent.destination;
                    if (SidNavMesh.PlaceAgent(agent, at, 1.5f) && hadPath) agent.SetDestination(destination);
                    break;
                }
            }
        }

        public SidHousePlotView View(SidHousePlot plot) { foreach (var v in views) if (v && v.plot == plot) return v; return null; }

        SidSpawn? ActiveHomeSpawn()
        {
            var h = Active;
            if (h == null || !h.outside) return null;
            return new SidSpawn { pos = h.outside.position, yaw = h.plot.yaw + 180, room = null, interior = false };   // facing the house
        }

        // ------------------------------------------------------------ building
        /// <summary>Start the build cutscene (the claim window's Build / Move here).  The ghost preview hands
        /// over to the real house, which rises out of the lawn with a few sparkles.</summary>
        public void Build(SidHousePlot plot, SidHouseType type, GameObject ghost, int cost)
        {
            // in an online town your own house comes along as it is, unless you buy a different one for this lot (it then
            // becomes your house everywhere, so it has to fit your home lot too)
            var mine = session && Owned != null ? Type(Owned.type) : null;
            bool comesAlong = mine != null && (type == null || type == mine);
            if (comesAlong) type = mine;
            if (Building || plot == null || type == null || !IsFree(plot.id) || !plot.types.Contains(type.id) || !plot.Takes(type) || plot.Pairs(type) && !PartnerFree(plot)) { if (ghost) Destroy(ghost); EndPreview(); return; }
            if (!OwnsDesign(type)) { if (ghost) Destroy(ghost); EndPreview(); SidHUD.I?.Toast("You can buy the " + type.label + " at Harbour Homes Realty.", SidUI.Coral, 4); return; }
            if (mine != null && !comesAlong && !FitsHomeLot(type)) { if (ghost) Destroy(ghost); EndPreview(); SidHUD.I?.Toast("The " + type.label + " doesn't fit your home lot, so it can't be your house.", SidUI.Coral, 4); return; }
            StartCoroutine(BuildRoutine(plot, type, ghost, false));
        }

        /// <summary>The build cutscene: a first home or a move (renovating false), or a new house on your own lot.</summary>
        IEnumerator BuildRoutine(SidHousePlot plot, SidHouseType type, GameObject ghost, bool renovating)
        {
            var g = SidGame.I; var s = SidSave.State;
            var oldType = renovating ? Owned?.type : null;
            Building = true;
            g.SetMode(SidGame.GameMode.Cutscene);
            FramePlot(renovating ? plot.Site(type) : plot);     // the claim window's view of the lot stays while the house goes up
            if (session)
            {
                // the host hands out the town's lots, so two players never end up on the same one
                bool? answer = null;
                // (a two-lot house asks for both lots: "lot+partner")
                if (SidNetPlayer.Local) SidNetPlayer.Local.ClaimPlot(SidHouseSecurity.Ask(ok => answer = ok), ClaimId(plot, type)); else answer = false;
                while (answer == null) yield return null;
                if (answer != true || !session || (renovating ? !CanFinishRenovation() : !IsFree(plot.id) || plot.Pairs(type) && !PartnerFree(plot))) { Abort(answer == true); yield break; }   // (SidHouseSecurity already said why)
            }
            bool moving = Owned != null;
            // nobody stands where the walls go up: you step out onto the front path behind a short fade, a car parked on the lawn goes home
            var car = SidVehicle.Player;
            bool lotsFill = session || Neighborhood && !s.neighborhoodPopulated;     // the other free lots get their houses too
            if (car && SidVehicle.Driving != car && (plot.Site(type).Contains(car.transform.position, 1f)
                || lotsFill && plots.Any(p => p.Contains(car.transform.position, 1f)))) car.ParkAtHome();
            var pl = SidPlayer.I;
            // always bring you to the front path of the house you just chose (browsing lots leaves you far away)
            if (pl && SidHUD.I) yield return SidHUD.I.Fade(1, 0.2f);
            EndPreview();                       // (behind the fade: what stood here comes back for Claim to replace)
            if (renovating) ClearSite(plot, type); else ClearBuildingFootprints(plot, type);
            var h = Claim(plot, type, true, renovating);
            if (h == null)
            {
                Abort(true);
                // a new house on your lot that couldn't go up: the one you had stands again
                if (renovating && Owned != null && Mine == null) { if (!string.IsNullOrEmpty(oldType)) Owned.type = oldType; Spawn(Owned, false); RestoreNeighborhood(); }
                if (pl && SidHUD.I) yield return SidHUD.I.Fade(0, 0.3f);
                SidHUD.I?.Toast(renovating ? "The " + type.label + " can't go up on your lot right now." : "This lot isn't ready to build on yet.", SidUI.Coral, 5);
                yield break;
            }
            if (renovating && !session)
            {
                // a two-lot house: the resident next door sold up and moved away; a smaller house: its old second lot gets
                // a neighbour again.  Both happen behind the fade, before the new house rises.
                if (plot.Pairs(type)) s.neighbors.RemoveAll(n => n != null && n.plotId == plot.partner);
                Populate(s); RestoreNeighborhood();
            }
            if (pl) { pl.Teleport(h.outside.position, plot.yaw + 180); if (SidHUD.I) yield return SidHUD.I.Fade(0, 0.3f); }
            SidAudio.Play("chime_soft", 0.6f, true);
            Sparkle(h);
            const float rise = 1.1f;
            for (float t = 0; t < rise; t += Time.unscaledDeltaTime)
            {
                float k = t / rise;
                float up = 1 + 2.2f * Mathf.Pow(k - 1, 3) + 1.2f * Mathf.Pow(k - 1, 2);    // ease out, a 4 % overshoot
                float across = Mathf.Lerp(0.94f, 1f, Mathf.SmoothStep(0, 1, k));
                if (h.model) h.model.localScale = new Vector3(across, Mathf.Max(0.02f, up), across);
                if (ghost && ghostMat) ghostMat.SetFloat(FadeId, Mathf.Clamp01(1 - k * 1.8f));
                yield return null;
            }
            if (h.model) h.model.localScale = Vector3.one;
            if (ghost) Destroy(ghost);
            SidAudio.Play("place", 0.6f);
            Finish(h);
            ClearBuildingFootprints(plot, type); // residents may have walked into a lawn during the build animation
            if (session && renovating)
            {
                if (!personalVisit) s.visitingHouseDesign = type.id;
                SidNetPlayer.Local?.PublishDesign();
            }
            if (session) RestoreTown();          // an online town's neighbours never go into the save
            else { Populate(s); RestoreNeighborhood(); }
            if (SidVehicle.Player) SidVehicle.Player.ParkAtHome();
            yield return new WaitForSecondsRealtime(0.7f);
            if (SidHUD.I) yield return SidHUD.I.Fade(1, 0.25f);
            // back behind you, looking at your new front door
            if (SidCamera.I && pl) { SidCamera.I.yaw = Quaternion.LookRotation(Flat(h.door.transform.position - pl.transform.position, -plot.Forward)).eulerAngles.y; SidCamera.I.pitch = 14; SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap(); }
            Building = false;
            g.SetMode(SidGame.GameMode.Play);
            s.SetFlag("house_built");
            g.SaveNow(false);
            if (!session) SidAccount.SyncStats(true);
            if (SidHUD.I)
            {
                yield return SidHUD.I.Fade(0, 0.45f);
                SidHUD.I.Toast(renovating ? "Your " + type.label + " is ready! Your furniture came along too." + (SidHome.StarsUnpaid(type.id) ? " A new house pays for its cozy stars again: decorate it to earn them." : "")
                    : session && moving ?"Your house is on " + plot.label + " while you're in this town. Everything inside came along!"
                    : moving ? "You've moved to " + plot.label + ". Your furniture came along too!" : "Welcome home! " + plot.label + " is all yours. Step inside to make it cosy.", SidUI.Sage, 6);
            }

            bool CanFinishRenovation() => sessionPlot == plot.id && OwnsDesign(type) && RenovationTypes(plot).Contains(type);

            void Abort(bool release)
            {
                Building = false; if (ghost) Destroy(ghost);
                EndPreview();
                if (g.Started) g.SetMode(SidGame.GameMode.Play);
                if (SidCamera.I && SidCamera.I.mode == SidCamera.CamMode.Shot) SidCamera.I.mode = SidCamera.CamMode.Follow;
                // give the town's lot back to the host when we got it but couldn't build
                if (release && session && SidNetPlayer.Local) SidNetPlayer.Local.ClaimPlot(SidHouseSecurity.Ask(null), "");
            }
        }
        static Vector3 Flat(Vector3 v, Vector3 fallback) { v.y = 0; return v.sqrMagnitude > 0.01f ? v : fallback; }
        /// <summary>What an online claim asks the host for: the lot, or "lot+partner" for a two-lot house.</summary>
        public static string ClaimId(SidHousePlot plot, SidHouseType type) => plot.Pairs(type) ? plot.id + "+" + plot.partner : plot.id;

        /// <summary>Frame the lot from the street, three-quarters on, leaving the right side of the screen free
        /// for the claim card (used by the claim window and the build cutscene).</summary>
        public void FramePlot(SidHousePlot plot)
        {
            var cam = SidCamera.I; if (!cam) return;
            var c = plot.World(0, 0) + Vector3.up * 1.8f;
            float back = plot.size.y / 2 + 8.5f;
            Vector3 best = c; float bestScore = -1;
            foreach (var side in new[] { -1f, 1f })
                foreach (var up in new[] { 6.5f, 9.5f })
                {
                    var pos = plot.World(side * 6.5f, back, plot.groundY + up);
                    var d = pos - c;
                    float clear = Physics.SphereCast(c, 0.35f, d.normalized, out var hit, d.magnitude, GroundMask, QueryTriggerInteraction.Ignore) ? hit.distance / d.magnitude : 1;
                    float score = clear - (up > 7 ? 0.05f : 0) - (side > 0 ? 0.02f : 0);
                    if (score > bestScore) { bestScore = score; best = clear < 1 ? c + d * Mathf.Max(0.55f, clear - 0.05f) : pos; }
                }
            // aim to the right of the lot so the house sits in the open left part of the screen
            var right = Vector3.Cross(Vector3.up, (c - best).normalized).normalized;
            cam.Shot(best, c + right * 3.2f, 50);
        }

        /// <summary>Make the save say you live on this plot (a first house, or moving the one you have) and put
        /// the house there.  Furniture lives in the interior frame, so moving simply brings it along.  Renovating: a
        /// different house on the lot you already live on (see RenovationTypes).</summary>
        House Claim(SidHousePlot plot, SidHouseType type, bool rise, bool renovating = false)
        {
            if (!type.prefab || !plot.frame || !plot.arrive || !plot.Takes(type) || !plot.types.Contains(type.id)) return null;
            if (renovating)
            {
                if (Owned == null || Owned.plotId != plot.id) return null;
                if (plot.Pairs(type) && !PartnerOpenForRenovation(plot)) return null;
            }
            else
            {
                if (!IsFree(plot.id)) return null;
                if (plot.Pairs(type) && !PartnerFree(plot)) return null;          // a two-lot house needs the lot next door free too
                // the welcome deed is permanent for this adventure: no moving to another lot (a new house on your own lot
                // is renovating)
                if (Neighborhood && Owned != null && !session) return null;
            }
            var s = SidSave.State;
            var h = Owned;
            if (h != null) { if (houses.TryGetValue(h.plotId ?? "", out var old) && !old.resident) Despawn(old); }
            else { h = new SidHouse(); s.houses.Add(h); h.claimedDay = s.day; }
            if (!session && !renovating) h.claimedDay = s.day;
            h.plotId = plot.id; h.type = type.id;
            s.activeHome = plot.id;
            if (session)
            {
                sessionPlot = plot.id;
                if (personalVisit) soloPlot = soloActive = plot.id;
            }
            return Spawn(h, rise);
        }

        House Spawn(SidHouse save, bool rise, bool resident = false)
        {
            // (an NPC design only ever stands as a resident's house: it is no player's type)
            var plot = Plot(save.plotId); var type = Type(save.type) ?? (resident ? NpcDesign(save.type) : null);
            if (plot == null || type == null || !type.prefab || !plot.frame || !plot.arrive) return null;
            if (houses.TryGetValue(plot.id, out var existing)) Despawn(existing);
            // the lot's interior plan for this kind of house (House 1 has its own rooms; the kit cottages share one)
            plot.UseInterior(type.interior);
            if (!plot.frame || !plot.arrive) return null;
            // SH-088: a kit cottage with rooms of its own size (Primrose Cottage's smaller living room) reshapes the shared
            // plan while it stands here; any other cottage gets the plan as installed
            if (!resident) { try { SidCottageShape.Apply(plot.frame, type.id); } catch (Exception e) { Debug.LogException(e); } }
            // one room per view in every house: the kit cottages' shared plan gets the view Houses 1-3 were built with
            try { SidCottageRooms.Ensure(plot.frame); } catch (Exception e) { Debug.LogException(e); }
            SetBuildOnlyYard(plot, true);
            var site = plot.Site(type);          // a two-lot house stands on both lots together
            var h = new House { save = save, plot = plot, site = site, type = type, rising = rise, resident = resident };
            var support = Ground(site, type);
            var pos = site.HousePosition(type, support.baseY);
            // the plot decides the pose; the save's copy is kept honest for anything that reads it
            save.x = pos.x; save.y = pos.y; save.z = pos.z; save.yaw = plot.yaw;
            h.root = new GameObject((!resident ? "Your house (" : NpcDesign(type.id) != null ? NpcHousePrefix + type.label + ", " : "Neighbour's house (") + plot.label + ")");
            h.root.transform.SetParent(runtime, false);
            h.root.transform.SetPositionAndRotation(pos, plot.Rotation);
            if (resident && SidStreetFrontage.CanInfill(site))
            {
                h.model = SidStreetFrontage.Infill(h.root.transform, site);
                houses[plot.id] = h; return h;
            }
            var model = Instantiate(type.prefab, h.root.transform, false);
            model.name = type.prefab.name;
            model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true)) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off; }
            h.model = model.transform;
            SidHouseGrounding.BuildSupports(h.model, h.root.transform, support, toy);
            if (rise) h.model.localScale = new Vector3(0.94f, 0.02f, 0.94f);
            // solid straight away (even while it rises), so nobody walks into it
            var cols = new GameObject("Colliders"); cols.transform.SetParent(h.root.transform, false);
            foreach (var b in type.colliders) { var bc = cols.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size; }
            var ob = h.root.AddComponent<NavMeshObstacle>();
            var obstacle = SidHouseGrounding.Obstacle(type, support);
            ob.shape = NavMeshObstacleShape.Box; ob.center = obstacle.center; ob.size = obstacle.size; ob.carving = true; ob.carveOnlyStationary = true;
            // a garage (House 2), a room of its own off the driveway: shut on a neighbour's house; yours opens as you come
            // up to it on foot or in the car, and shuts again once you have gone
            if (type.HasGarage) h.garage = SidGarageDoor.Add(h.root.transform, h.model, type, !resident);
            Physics.SyncTransforms();
            Path(h, support.extraDepth);
            SidStreetFrontage.DressPlot(h.root.transform, site, type, resident);
            if (resident) { houses[plot.id] = h; return h; }
            h.outside = OutsideSpot(h);
            // A baked town post cannot be moved out of its static batch. Retire it
            // while the house stands and keep the replacement, hitbox and prompt together.
            h.originalPost = AuthoredMailbox(plot);
            if (mailboxPrefab || h.originalPost)
            {
                var post = h.originalPost;
                if (mailboxPrefab)
                {
                    if (h.originalPost) h.originalPost.gameObject.SetActive(false);
                    post = Instantiate(mailboxPrefab, h.root.transform, false).transform;
                    post.name = "Your mailbox";
                    // Beside the front door's axis, on the side opposite the driveway.
                    float side = type.HasDrive && type.drive.x + type.drive.y < 2 * type.doorLocal.x ? 1 : -1;
                    float x = type.doorLocal.x - type.BodyCentreX + side * 1.05f;
                    var at = site.World(x, site.size.y / 2 - .35f);
                    at.y = GroundAt(at, plot.groundY);
                    post.SetPositionAndRotation(at, plot.Rotation);
                    if (!post.GetComponentInChildren<Collider>())
                    {
                        var col = post.gameObject.AddComponent<CapsuleCollider>();
                        col.radius = .18f; col.height = 1.2f; col.center = new Vector3(0, .6f, 0);
                    }
                }
                var prompt = new GameObject("Check mailbox");
                prompt.transform.SetParent(h.root.transform, false);
                prompt.transform.position = post.position + Vector3.up;
                h.mailbox = prompt.AddComponent<SidInteractable>(); h.mailbox.kind = SidKind.Mailbox;
                // Keep the mailbox selectable beside its post without stealing the front-door prompt
                // when the player is walking up the now-clear porch path.
                h.mailbox.id = "house_mailbox"; h.mailbox.label = "Your mailbox"; h.mailbox.verb = "Check"; h.mailbox.radius = 1.25f;
                h.mailbox.pointerModel = post;
                h.mailbox.available = () => !h.rising;
            }
            // Owner nameplate: your own sign shows the name other players see in a session, your profile name otherwise.
            SidHouseNameplate.Attach(h.root.transform, type, () =>
                SidOnline.InSession && SidNetPlayer.Local ? SidNetPlayer.Local.PlayerName : SidSave.Settings.playerName);
            var dg = new GameObject("Front door"); dg.transform.SetParent(h.root.transform, false);
            dg.transform.localPosition = new Vector3(type.doorLocal.x, type.deckTop + 1.0f, type.doorLocal.y + 0.5f);
            var door = dg.AddComponent<SidInteractable>();
            door.kind = SidKind.Door; door.id = "house_door"; door.verb = "Enter house"; door.label = ""; door.key = "E";
            door.radius = 2.8f; door.target = plot.arrive; door.interior = true;     // the prompt shows from the foot of the porch steps
            door.available = () => !h.rising;
            h.door = door;
            if (plot.exitDoor)
            {
                plot.exitDoor.target = h.outside; plot.exitDoor.interior = false;
                plot.exitDoor.verb = "Exit house"; plot.exitDoor.label = ""; plot.exitDoor.key = "E";
            }
            // a back door you can use (House 2's French doors): in from the garden behind, out to it
            var plan = plot.InteriorFor(type.interior);
            if (type.hasBackDoor && plan != null && plan.backArrive && plan.backExit)
            {
                var root = h.root.transform;
                h.backOutside = new GameObject("Behind your house").transform; h.backOutside.SetParent(root, false);
                h.backOutside.position = SafeSpot(root.TransformPoint(new Vector3(type.backDoor.x, 0, type.backDoor.y - 1.3f)), -plot.Forward, plot.groundY);
                h.backOutside.rotation = Quaternion.Euler(0, plot.yaw + 180, 0);
                var bg = new GameObject("Back door"); bg.transform.SetParent(root, false);
                bg.transform.localPosition = new Vector3(type.backDoor.x, type.deckTop + 0.5f, type.backDoor.y - 0.5f);
                h.backDoor = bg.AddComponent<SidInteractable>();
                h.backDoor.kind = SidKind.Door; h.backDoor.id = "house_door_back"; h.backDoor.verb = "Enter house"; h.backDoor.label = ""; h.backDoor.key = "E";
                h.backDoor.radius = 2.0f; h.backDoor.target = plan.backArrive; h.backDoor.interior = true;
                h.backDoor.available = () => !h.rising;
                plan.backExit.target = h.backOutside; plan.backExit.interior = false;
                plan.backExit.verb = "Go out the back"; plan.backExit.label = ""; plan.backExit.key = "E";
            }
            var st = h.root.AddComponent<SidStore>();
            st.id = "house"; st.label = "Your house"; st.kind = SidStore.Kind.Home; st.outside = h.outside; st.room = plot.room;
            h.store = st;
            // the home inside: starter furniture once, then whatever you've made of it (rearranged once if it was laid
            // out in another kind of house's rooms: moving between a cottage and House 1)
            string kind = plot.InteriorKind;
            // SH-088: a kit cottage's own shape of the shared plan (Primrose Cottage's smaller living room) is a plan of its own
            // to the furniture: a house rebuilt between the two has its pieces checked against the new walls and doorways
            string shape = resident ? "" : SidCottageShape.ShapeOf(plot.frame);
            string planId = shape.Length == 0 ? kind : kind + "/" + shape;
            bool refit = save.seeded && SidPlotInterior.Kind(save.layout) != planId;
            if (!save.seeded) Seed(save, plot);
            else if (refit) Refit(save, plot, kind);
            if (!resident) { EnsureEssentials(save, plot, kind, refit); SidDoormat.Ensure(save, plot.frame, refit); }
            save.layout = planId == SidPlotInterior.Cottage ? "" : planId;
            foreach (var it in save.items) if (it != null && it.local) SyncWorld(it, plot.frame);
            h.furniture = new GameObject("Furniture").transform;
            h.furniture.SetParent(plot.frame, false);
            h.ctx = Context(h);
            houses[plot.id] = h;
            if (!rise) Finish(h);
            // its garden: the door inside (before the chore board picks its wall), the full garden behind it, the yard view
            try { SidHomeGarden.OwnSpawned(h); } catch (Exception e) { Debug.LogException(e); }
            if (!h.resident) SidHomeRooms.Install(h.ctx, plot.exitDoor);
            SidHomes.Register(h.ctx);           // SidHome spawns the furniture under h.furniture and applies the paint
            return h;
        }

        /// <summary>The finishing touches once it stands: the floating home badge, the map pin, an open door.</summary>
        void Finish(House h)
        {
            h.rising = false;
            var mat = Resources.Load<Material>("Fx/M_Marker_Home");
            if (mat)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Door marker";
                DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(h.root.transform, false);
                q.transform.localPosition = new Vector3(h.type.doorLocal.x, h.type.deckTop + 4.25f, h.type.doorLocal.y + 1.35f);   // over the porch roof
                var r = q.GetComponent<Renderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                var dm = q.AddComponent<SidDoorMarker>(); dm.size = 0.68f; q.transform.localScale = Vector3.one * dm.size;
            }
            if (SidHUD.I) SidHUD.I.StorePin(h.store);
        }

        void Despawn(House h)
        {
            if (!h.resident) { SidHomeGarden.OwnGone(h.plot.id); SidHomes.Unregister(h.plot.id); }
            if (h.originalPost) h.originalPost.gameObject.SetActive(true);
            if (h.store && SidHUD.I) SidHUD.I.UnpinStore(h.store);
            // switched off first, so its door, store and colliders leave the registries this frame, not at its end
            if (h.furniture) { h.furniture.gameObject.SetActive(false); Destroy(h.furniture.gameObject); }
            if (h.root) { h.root.SetActive(false); Destroy(h.root); }
            if (h.plot.exitDoor) h.plot.exitDoor.target = null;
            if (h.plot.interiors != null) foreach (var i in h.plot.interiors) { if (i != null && i.backExit) i.backExit.target = null; }
            houses.Remove(h.plot.id);
            SetBuildOnlyYard(h.plot, SidHouseSecurity.HasOtherHouse(h.plot.id));
        }
        static void SetBuildOnlyYard(SidHousePlot plot, bool built)
        {
            foreach (var prop in plot.buildOnlyYard) if (prop) prop.SetActive(!built);
        }
        void DespawnAll() { foreach (var h in new List<House>(houses.Values)) Despawn(h); }

        SidHomeContext Context(House h)
        {
            var plot = h.plot; var save = h.save;
            return new SidHomeContext
            {
                id = plot.id, label = "Your house on " + plot.street, frame = plot.frame,
                layout = plot.frame.GetComponent<SidInteriorLayout>(), furnitureRoot = h.furniture, room = plot.room, items = save.items,
                // paint lives in the save; SidHome.ApplyPaint tints the interior's M_Interior* walls and M_Floor* boards
                getWallTint = () => save.wallTint, setWallTint = c => save.wallTint = c,
                getFloorTint = () => save.floorTint, setFloorTint = c => save.floorTint = c,
                getPaints = () => save.paints ??= new List<SidPaint>(), setPaints = l => save.paints = l, ownMat = () => save.mat,
                front = () => h.root ? h.model : null, design = () => h.type.id,
                entrance = new SidSpawn { pos = plot.arrive.position, yaw = plot.arrive.eulerAngles.y, room = plot.room, interior = true },
                outside = new SidSpawn { pos = h.outside.position, yaw = h.outside.eulerAngles.y },
            };
        }

        /// <summary>SH-088: a new house comes with nothing but its bed and its wardrobe (EnsureEssentials adds the TV, and
        /// SidChoreBoardSpot hangs the chore board), in every house model and in the tutorial's visit too: everything else is
        /// bought at the Department Store.  A starter place that is not in the piece's own room in this plan is left out
        /// (EnsureEssentials finds one that is).</summary>
        void Seed(SidHouse save, SidHousePlot plot)
        {
            save.items.Clear();
            string kind = plot.InteriorKind;
            var layout = plot.frame ? plot.frame.GetComponent<SidInteriorLayout>() : null;
            foreach (var p in starter)
            {
                if (p == null || p.spotOnly || SidCatalog.Get(p.item) == null || SidPlotInterior.Kind(p.interior) != kind) continue;
                string role = SidHomeEssentials.Role(p.item);
                if (string.IsNullOrEmpty(role) || save.items.Any(o => SidHomeEssentials.Role(o.item) == role)) continue;
                var at = new SidHomeEssentials.Spot { pos = new Vector3(p.x, p.y, p.z), yaw = p.yaw };
                if (!SidHomeEssentials.InRoom(layout, SidHomeEssentials.RoomFor(layout, role), SidHome.ModelBounds(p.item), at)) continue;
                var pl = new SidPlaced
                {
                    uid = Guid.NewGuid().ToString("N"), item = p.item, local = true, lx = p.x, ly = p.y, lz = p.z, lyaw = p.yaw,
                    mount = string.IsNullOrEmpty(p.mount) ? "floor" : p.mount,
                };
                SyncWorld(pl, plot.frame);
                save.items.Add(pl);
            }
            save.seeded = true; save.interior = SidHouseInterior.Version;
        }
        /// <summary>SH-068: a home always has a bed, a wardrobe and a TV.  One that has none of a kind (a new house has no TV
        /// yet; Houses 1-3 had theirs built into the wall; an old save may have put its dresser away) gets one: from the bag
        /// when one waits there, else the plain one.
        /// SH-088: each stands in the room it belongs in, in every house model (SidHomeEssentials.RoomFor: the bed and the
        /// wardrobe in the Bedroom, the TV in the Living room, by the plan's own room names): at the place this kind of house
        /// keeps for it (the starter list, the spot of the retired built-in TV) when that is in the room and free, else
        /// against a free stretch of that room's walls, else on any free floor of it.  A home whose only bed, wardrobe or
        /// TV stands in another room (furniture that came along from a house with its rooms elsewhere used to keep its
        /// place: a bed in the kitchen) has it moved to its room.  With no room anywhere a new one waits in the bag.
        /// SH-099: that is for a home's first time, and for furniture that came along to other rooms (<paramref name="refit"/>).
        /// Otherwise they stand where the player put them, and a wardrobe that was put away stays away.
        /// Returns what was brought in or moved.</summary>
        internal List<string> EnsureEssentials(SidHouse save, SidHousePlot plot, string kind, bool refit = false)
        {
            var added = new List<string>();
            if (save == null || save.items == null || plot == null || !plot.frame) return added;
            var s = SidSave.State; var layout = plot.frame.GetComponent<SidInteriorLayout>();
            var arrive3 = plot.arrive ? plot.frame.InverseTransformPoint(plot.arrive.position) : Vector3.zero;
            var arrive = new Vector2(arrive3.x, arrive3.z);
            int bagged = 0;
            // the place for a piece of this role in its room; the room is made free for it when it is full
            SidHomeEssentials.Spot? Place(string role, string id, int room, SidPlaced moving)
            {
                SidHomeEssentials.Spot? prefer = null;
                if (role == SidHomeEssentials.Tv) prefer = SidHomeEssentials.RetireFixtures(plot.frame);
                else
                {
                    var st = starter.FirstOrDefault(p => p != null && SidPlotInterior.Kind(p.interior) == kind && p.item == id)
                        ?? starter.FirstOrDefault(p => p != null && SidPlotInterior.Kind(p.interior) == kind && SidHomeEssentials.Role(p.item) == role);
                    if (st != null) prefer = new SidHomeEssentials.Spot { pos = new Vector3(st.x, st.y, st.z), yaw = st.yaw };
                }
                var others = save.items.Where(p => p != null && p != moving).ToList();
                var at = SidHomeEssentials.RoomSpot(layout, room, id, others, prefer, arrive);
                if (at.HasValue || room < 0) return at;
                // the room is full of other furniture: the essentials stay, what stands where this one goes waits in the bag
                var keep = others.Where(p => !string.IsNullOrEmpty(SidHomeEssentials.Role(p.item))).ToList();
                at = SidHomeEssentials.RoomSpot(layout, room, id, keep, prefer, arrive);
                if (!at.HasValue) return null;
                var inWay = others.Where(p => !keep.Contains(p) && !SidHomeEssentials.Clear(id, at.Value, new List<SidPlaced> { p })).ToList();
                foreach (var p in inWay) bagged += ToBag(save, p);
                return at;
            }
            foreach (var role in SidHomeEssentials.Roles)
            {
                int room = SidHomeEssentials.RoomFor(layout, role);
                var have = save.items.Where(p => p != null && SidHomeEssentials.Role(p.item) == role).ToList();
                if (have.Count == 0 && save.furnished && !SidHomeEssentials.Keeps(role)) continue;
                if (have.Count > 0)
                {
                    if (save.furnished && !refit) continue;
                    if (room < 0 || have.Any(p => !p.local || SidHomeEssentials.CentreInRoom(layout, room, p))) continue;
                    // none of them is in its room: the first one moves there (what stood on it waits in the bag)
                    var move = have[0];
                    var to = Place(role, move.item, room, move);
                    if (!to.HasValue && !SidHomeEssentials.Keeps(role)) { bagged += ToBag(save, move); continue; }
                    if (!to.HasValue) { Debug.LogWarning("housing: no place in its room for the " + SidHomeEssentials.Noun(role) + " of the house on " + plot.id); continue; }
                    foreach (var p in save.items.Where(p => p != null && p != move && OnTop(move, p)).ToList()) bagged += ToBag(save, p);
                    move.lx = to.Value.pos.x; move.ly = 0; move.lz = to.Value.pos.z; move.lyaw = to.Value.yaw; move.mount = "floor";
                    SyncWorld(move, plot.frame);
                    added.Add(SidHomeEssentials.Noun(role));
                    Debug.Log("housing: the " + SidHomeEssentials.Noun(role) + " of the house on " + plot.id + " moved to the " + SidHomeRoomName(layout, room));
                    continue;
                }
                string id = s?.inventory?.FirstOrDefault(st => st != null && st.count > 0 && SidHomeEssentials.Role(st.id) == role)?.id;
                bool fromBag = id != null;
                if (id == null) id = SidHomeEssentials.DefaultItem(role);
                var it = SidCatalog.Get(id); if (it == null) continue;
                var at = Place(role, id, room, null);
                if (!at.HasValue)
                {
                    if (!fromBag) s?.Add(id, 1);
                    Debug.LogWarning("housing: no room for a " + SidHomeEssentials.Noun(role) + " in the house on " + plot.id + "; it waits in the bag");
                    continue;
                }
                if (fromBag) s.Add(id, -1);
                var pl = new SidPlaced
                {
                    uid = Guid.NewGuid().ToString("N"), item = id, local = true, lx = at.Value.pos.x, ly = 0, lz = at.Value.pos.z, lyaw = at.Value.yaw,
                    mount = it.mount == "wall" ? "wall" : "floor",
                };
                SyncWorld(pl, plot.frame);
                save.items.Add(pl);
                added.Add(SidHomeEssentials.Noun(role));
                Debug.Log("housing: the house on " + plot.id + " gets its " + SidHomeEssentials.Noun(role) + " (" + id + ") in the " + SidHomeRoomName(layout, room));
            }
            save.furnished = true;
            if (bagged > 0) Note((bagged == 1 ? "One piece of furniture" : bagged + " pieces of furniture") + " made way for your bed, wardrobe or TV and " + (bagged == 1 ? "waits" : "wait") + " in your bag.", SidUI.Sea);
            return added;
        }
        static string SidHomeRoomName(SidInteriorLayout layout, int room)
            => layout && room >= 0 && room < layout.roomNames.Count ? layout.roomNames[room] : "house";
        /// <summary>A placed piece goes back to the bag (and whatever stood on it with it).  Returns how many went.</summary>
        static int ToBag(SidHouse save, SidPlaced p)
        {
            if (p == null || !save.items.Remove(p)) return 0;
            int n = 1; SidSave.State?.Add(p.item, 1);
            foreach (var on in save.items.Where(o => o != null && OnTop(p, o)).ToList()) n += ToBag(save, on);
            return n;
        }
        /// <summary>A piece standing on another's top (a lamp on a dresser; not the rug under it).</summary>
        static bool OnTop(SidPlaced host, SidPlaced p) => p.local && (p.mount == "surface" || p.ly > 0.05f) && StandsOn(host, p);

        /// <summary>Furniture arranged in another kind of house's rooms (moving between a kit cottage and House 1, whose
        /// walls and doors are elsewhere): a piece that would now stand in a wall, a doorway or outside the rooms goes
        /// back to the bag, except the home's essentials (bed, stove, sink, fridge, sewing table), which move to where
        /// this house's starter set (or its spot-only list, for a house that starts without them) keeps them.  Whatever
        /// stood on a piece that went goes with it.</summary>
        void Refit(SidHouse save, SidHousePlot plot, string kind)
        {
            var layout = plot.frame ? plot.frame.GetComponent<SidInteriorLayout>() : null;
            if (!layout || save.items == null) return;
            var spots = starter.Where(p => p != null && SidPlotInterior.Kind(p.interior) == kind).ToList();
            var placedFloor = new List<SidPlaced>();
            int bagged = 0, moved = 0;
            // floor pieces, rugs and wall pieces first (they hold the rest)
            for (int i = 0; i < save.items.Count; i++)
            {
                var p = save.items[i]; var it = p != null ? SidCatalog.Get(p.item) : null;
                if (it == null || !p.local || p.mount == "surface" || p.item == SidDoormat.Item) continue;      // (the doormat goes to the new front door: SidDoormat)
                if (FitsLayout(layout, p, it)) { if (p.mount != "wall") placedFloor.Add(p); continue; }
                var spot = string.IsNullOrEmpty(it.essential) ? null
                    : spots.FirstOrDefault(s => s.item == p.item) ?? spots.FirstOrDefault(s => SidCatalog.Get(s.item)?.essential == it.essential);
                if (spot != null && !save.items.Any(o => o != p && o != null && o.local && Mathf.Abs(o.lx - spot.x) < 0.05f && Mathf.Abs(o.lz - spot.z) < 0.05f))
                {
                    p.lx = spot.x; p.ly = spot.y; p.lz = spot.z; p.lyaw = spot.yaw; p.mount = string.IsNullOrEmpty(spot.mount) ? "floor" : spot.mount;
                    placedFloor.Add(p); moved++; continue;
                }
                if (!string.IsNullOrEmpty(it.essential)) continue;          // never lose a home function
                SidSave.State?.Add(p.item, 1); save.items.RemoveAt(i--); bagged++;
            }
            // pieces on table tops stay only while what they stand on stays
            for (int i = 0; i < save.items.Count; i++)
            {
                var p = save.items[i];
                if (p == null || !p.local || (p.mount != "surface" && !(p.mount == "any" && p.ly > 0.05f))) continue;
                if (placedFloor.Any(host => StandsOn(host, p))) continue;
                SidSave.State?.Add(p.item, 1); save.items.RemoveAt(i--); bagged++;
            }
            if (bagged + moved == 0) return;
            string text = "Your new house has its rooms in other places: " + (bagged > 0 ? bagged + (bagged == 1 ? " piece of furniture went" : " pieces of furniture went") + " back to your bag" : "")
                + (bagged > 0 && moved > 0 ? " and " : "") + (moved > 0 ? (moved == 1 ? "one essential moved" : moved + " essentials moved") + " to its new room" : "") + ".";
            if (SidHUD.I && SidGame.I && SidGame.I.Started) SidHUD.I.Toast(text, SidUI.Sea, 8); else Note(text, SidUI.Sea);
        }
        /// <summary>A floor, rug or wall piece's place in an interior plan: inside the rooms, through no wall, clear of the
        /// doorways (rugs may lie in a doorway); a wall piece hangs on a wall face, beside its openings.</summary>
        static bool FitsLayout(SidInteriorLayout layout, SidPlaced p, SidItem it)
        {
            var c = new Vector2(p.lx, p.lz);
            if (p.mount == "wall")
            {
                foreach (var w in layout.walls)
                {
                    float len = w.Length; if (len < 0.01f) continue;
                    var u = (w.b - w.a) / len; float along = Vector2.Dot(c - w.a, u), off = Vector2.Dot(c - w.a, w.inward);
                    if (along < 0.2f || along > len - 0.2f || off < -0.05f || off > 0.25f) continue;
                    bool inOpening = w.openings != null && w.openings.Any(o => along > o.from - 0.3f && along < o.to + 0.3f && p.ly + 0.3f > o.bottom && p.ly - 0.3f < o.top);
                    if (!inOpening) return true;
                }
                return false;
            }
            if (!layout.InsideRooms(c, -0.02f)) return false;
            // the footprint (the model's box turned by its yaw), as corners in the frame
            var b = it.box; var q = Quaternion.Euler(0, p.lyaw, 0);
            var corners = new List<Vector2>();
            foreach (var x in new[] { b.min.x, b.max.x }) foreach (var z in new[] { b.min.z, b.max.z }) { var w3 = q * new Vector3(x, 0, z); corners.Add(c + new Vector2(w3.x, w3.z)); }
            var rect = Rect.MinMaxRect(corners.Min(v => v.x), corners.Min(v => v.y), corners.Max(v => v.x), corners.Max(v => v.y));
            foreach (var w in layout.walls)
            {
                float len = w.Length; if (len < 0.01f) continue;
                var u = (w.b - w.a) / len;
                float d0 = float.MaxValue, d1 = float.MinValue, s0 = float.MaxValue, s1 = float.MinValue;
                foreach (var v in corners) { float d = Vector2.Dot(v - w.a, w.inward), s = Vector2.Dot(v - w.a, u); d0 = Mathf.Min(d0, d); d1 = Mathf.Max(d1, d); s0 = Mathf.Min(s0, s); s1 = Mathf.Max(s1, s); }
                if (d0 < -0.03f && d1 > 0.03f && s1 > 0.03f && s0 < len - 0.03f) return false;      // straddles this wall face
            }
            return p.mount == "rug" || !layout.InKeepClear(rect);
        }
        static bool StandsOn(SidPlaced host, SidPlaced p)
        {
            var it = SidCatalog.Get(host.item);
            if (it == null || !SidDecorPlacement.Holds(it)) return false;       // (SH-099: dressers, shelves... hold things too)
            var l = Quaternion.Euler(0, -host.lyaw, 0) * new Vector3(p.lx - host.lx, 0, p.lz - host.lz);
            return l.x >= it.box.min.x && l.x <= it.box.max.x && l.z >= it.box.min.z && l.z <= it.box.max.z;
        }
        /// <summary>Keep the world copy of a piece's pose (version-2 readers) in step with the interior frame.</summary>
        static void SyncWorld(SidPlaced pl, Transform frame)
        {
            var w = frame.TransformPoint(pl.LocalPos);
            pl.x = w.x; pl.y = w.y; pl.z = w.z; pl.yaw = Mathf.Repeat(frame.eulerAngles.y + pl.lyaw, 360f);
        }

        // ------------------------------------------------------------ dressing
        /// <summary>The spot on the front path, just past the bottom step, facing the street (where the
        /// interior's door lets you out).  Checked with the player's capsule; a small ring search finds a
        /// free spot if something is in the way, so you never come out inside a wall.</summary>
        Transform OutsideSpot(House h)
        {
            var t = h.type; var root = h.root.transform;
            var want = root.TransformPoint(new Vector3(t.StepsCentreX, 0, t.stepsFront + 1.0f));
            var spot = new GameObject("Outside your house").transform; spot.SetParent(root, false);
            spot.position = SafeSpot(want, h.plot.Forward, h.plot.groundY);
            spot.rotation = Quaternion.Euler(0, h.plot.yaw, 0);
            return spot;
        }
        public static Vector3 SafeSpot(Vector3 want, Vector3 prefer, float groundFallback)
        {
            bool Clear(Vector3 p)
            {
                int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.35f, p + Vector3.up * 1.4f, 0.3f, overlaps, GroundMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var c = overlaps[i];
                    if (IsGround(c) || c is CharacterController || c.GetComponentInParent<SidNPC>() || c.GetComponentInParent<SidWalker>()) continue;
                    return false;
                }
                return true;
            }
            want.y = GroundAt(want, groundFallback) + 0.05f;
            if (Clear(want)) return want;
            float baseYaw = Quaternion.LookRotation(prefer).eulerAngles.y;
            for (float r = 0.4f; r <= 2.41f; r += 0.4f)
                for (int k = 0; k < 12; k++)
                {
                    // alternate either side of the preferred direction, nearest first
                    float a = baseYaw + ((k & 1) == 0 ? 1 : -1) * ((k + 1) / 2) * 30f;
                    var p = want + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    p.y = GroundAt(p, groundFallback) + 0.05f;
                    if (Clear(p)) return p;
                }
            return want;
        }

        /// <summary>Stepping stones from the bottom step to the pavement, each settled on the lawn.</summary>
        /// <summary>...and a driveway of pavers from the garage door to the pavement, for a house with a garage (House 2).</summary>
        void Path(House h, float extraDepth) => GardenPath(h.root.transform, h.site ?? h.plot, h.type, extraDepth, toy);
        /// <summary>The front path (and driveway) of a house of type t standing at root on this site; also drawn for a visiting
        /// player's house with a garage (SidHouseSession).</summary>
        public static GameObject GardenPath(Transform root, SidHousePlot site, SidHouseType t, float extraDepth, Material toy)
        {
            if (!toy) return null;
            float lotEdge = site.size.y / 2 + 0.2f - site.FrontZ(t);      // model-space z of the pavement edge
            int seed = 17; foreach (var ch in site.id) seed = seed * 31 + ch;      // the same stones every visit
            var kit = new SidHousingMesh();
            Stones(kit, root, t.StepsCentreX, t.stepsFront + extraDepth + 0.15f, AcrossVerge(root, t.StepsCentreX, lotEdge), site.groundY, seed);
            if (t.HasDrive) SidDriveway.Add(root, (t.drive.x+t.drive.y)*.5f,t.drive.z,lotEdge,t.drive.y-t.drive.x);
            if (t.HasDrive) Pavers(kit, root, t.drive.x - 0.15f, t.drive.y + 0.15f, t.drive.z,
                Mathf.Min(AcrossVerge(root, t.drive.x + 0.2f, lotEdge), AcrossVerge(root, t.drive.y - 0.2f, lotEdge)), site.groundY, seed);
            var go = new GameObject("Garden path"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = kit.Build("Garden path");
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = toy;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            go.AddComponent<SidHousingMeshOwner>();
            return go;
        }
        /// <summary>Where a path that reaches the lot's front edge at model-space z meets the pavement: past the grass verge
        /// between the lot and the pavement, where there is one (the narrower streets of Nov 2026 moved every pavement in
        /// towards the street; SidneySurface names the verge's ground "Surface_5_*", as the road's is "Surface_1_*").</summary>
        public static float AcrossVerge(Transform root, float x, float z)
        {
            float to = z;
            for (int k = 0; k < 40; k++)
            {
                var w = root.TransformPoint(new Vector3(x, 0, z + k * 0.1f + 0.05f));
                bool verge = false;
                foreach (var hit in Physics.RaycastAll(new Vector3(w.x, w.y + 3f, w.z), Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
                    if (hit.collider.name.StartsWith("Surface_5_", System.StringComparison.Ordinal)) { verge = true; break; }
                if (!verge) { if (k > 1) break; continue; }      // the lot edge may sit a little short of the verge
                to = z + (k + 1) * 0.1f;
            }
            return to;
        }
        /// <summary>Stepping stones along model-space z from z0 to z1 at x, each settled on the ground (the house's front path;
        /// SidneyRebuild lays the same in front of a named town house).</summary>
        public static void Stones(SidHousingMesh kit, Transform root, float x, float z0, float z1, float groundFallback, int seed)
        {
            float len = z1 - z0;
            if (len < 0.3f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 0.62f));
            var rng = new System.Random(seed);
            for (int i = 0; i < n; i++)
            {
                float z = z0 + (i + 0.5f) * len / n;
                float sx = x + (float)(rng.NextDouble() - 0.5) * 0.14f;
                var world = root.TransformPoint(new Vector3(sx, 0, z));
                float y = GroundAt(world, groundFallback) - root.position.y + 0.012f;
                var c = Color.Lerp(new Color(0.84f, 0.79f, 0.71f), new Color(0.76f, 0.71f, 0.63f), (float)rng.NextDouble());
                kit.Box(new Vector3(sx, y, z), new Vector3(0.64f, 0.05f, 0.44f), c, Quaternion.Euler(0, (float)(rng.NextDouble() - 0.5) * 16f, 0));
            }
        }
        /// <summary>A driveway: warm rose-grey pavers in a running bond between model-space x0..x1 from z0 to z1 (the drive in
        /// House2/front.png), each settled on the ground.</summary>
        public static void Pavers(SidHousingMesh kit, Transform root, float x0, float x1, float z0, float z1, float groundFallback, int seed)
        {
            if (z1 - z0 < 0.3f || x1 - x0 < 0.5f) return;
            var rng = new System.Random(seed * 7 + 3);
            const float pw = 0.6f, pd = 0.4f, gap = 0.025f;
            int rows = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / pd)); float rd = (z1 - z0) / rows;
            for (int r = 0; r < rows; r++)
            {
                float z = z0 + (r + 0.5f) * rd, off = (r & 1) == 0 ? 0 : pw / 2;
                for (float a = x0 - off; a < x1 - 0.05f; a += pw)
                {
                    float s0 = Mathf.Max(x0, a), s1 = Mathf.Min(x1, a + pw);
                    if (s1 - s0 < 0.08f) continue;
                    float cx = (s0 + s1) / 2;
                    var world = root.TransformPoint(new Vector3(cx, 0, z));
                    float y = GroundAt(world, groundFallback) - root.position.y + 0.014f;
                    var c = Color.Lerp(new Color(0.80f, 0.70f, 0.66f), new Color(0.72f, 0.64f, 0.61f), (float)rng.NextDouble());
                    kit.Box(new Vector3(cx, y, z), new Vector3(s1 - s0 - gap, 0.05f, rd - gap), c);
                }
            }
        }


        /// <summary>A light, restrained shimmer of warm sparkles drifting up from the lot as the house rises.</summary>
        void Sparkle(House h)
        {
            if (!sparkleMat)
            {
                var sh = Shader.Find("Sprites/Default"); if (!sh) return;
                sparkleMat = new Material(sh) { name = "Build sparkles", mainTexture = SidUI.Soft ? SidUI.Soft.texture : null };
            }
            var t = h.type;
            var go = new GameObject("Build sparkles"); go.transform.SetParent(h.root.transform, false);
            go.transform.localPosition = new Vector3(t.BodyCentreX, 0.4f, (t.bodyMin.z + t.stepsFront) / 2);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.duration = 1.2f; main.loop = false; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.7f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f); main.gravityModifier = -0.12f; main.maxParticles = 90;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.62f, 1f), new Color(1f, 1f, 0.95f, 1f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 34), new ParticleSystem.Burst(0.35f, 24), new ParticleSystem.Burst(0.7f, 14) });
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(t.bodyMax.x - t.bodyMin.x, 0.6f, t.stepsFront - t.bodyMin.z);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.9f, 0.18f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = sparkleMat; r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            Destroy(go, 3.5f);
        }

        // ------------------------------------------------------------ preview
        /// <summary>A see-through copy of the house standing exactly where it would be built (no colliders,
        /// no shadows).  Two copies: depth first, then the glow, so only the front-most surface shows.</summary>
        public GameObject MakeGhost(SidHousePlot plot, SidHouseType t)
        {
            EnsureGhostMaterials();
            var root = new GameObject(PreviewName);
            root.transform.SetParent(runtime, false);
            var site = plot.Site(t);
            var support = SidHouseGrounding.Measure(site, t);
            root.transform.SetPositionAndRotation(site.HousePosition(t, support.baseY), plot.Rotation);
            foreach (var m in new[] { depthMat, ghostMat })
            {
                if (!m || (m == depthMat && depthMat == ghostMat && root.transform.childCount > 0)) continue;
                var copy = Instantiate(t.prefab, root.transform, false);
                copy.name = m == depthMat ? "Depth" : "Glow";
                copy.transform.localPosition = Vector3.zero; copy.transform.localRotation = Quaternion.identity;
                SidHouseGrounding.BuildSupports(copy.transform, root.transform, support, toy, false);
                foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                {
                    var arr = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                    for (int i = 0; i < arr.Length; i++) arr[i] = m;
                    r.sharedMaterials = arr;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                    r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                }
            }
            if (ghostMat) ghostMat.SetFloat(FadeId, 1);
            return root;
        }
        void EnsureGhostMaterials()
        {
            if (ghostMat) return;
            if (highlight && highlight.shader && highlight.shader.isSupported)
            {
                ghostMat = new Material(highlight) { name = "House preview" };
                ghostMat.SetFloat("_Mode", 1); ghostMat.SetFloat("_Cull", 2); ghostMat.SetFloat("_ZWrite", 0); ghostMat.SetFloat("_ColorMask", 15);
                ghostMat.SetFloat("_OffsetFactor", 0); ghostMat.SetFloat("_OffsetUnits", 0);
                ghostMat.SetColor("_Color", new Color(0.6f, 0.9f, 0.72f, 0.28f)); ghostMat.SetColor("_EdgeColor", new Color(0.86f, 1f, 0.9f, 1f));
                ghostMat.renderQueue = 3001;
                depthMat = new Material(ghostMat) { name = "House preview depth" };
                depthMat.SetFloat("_ColorMask", 0); depthMat.SetFloat("_ZWrite", 1);
                depthMat.renderQueue = 2999;
            }
            else
            {
                var sh = Shader.Find("Sprites/Default");
                ghostMat = depthMat = new Material(sh) { name = "House preview", color = new Color(0.6f, 0.92f, 0.72f, 0.3f) };
            }
        }

        // ------------------------------------------------------------ save checks
        /// <summary>SidSave.OnMigrate: a saved house must stand on a plot that still exists, be a house that
        /// fits there, appear once, and be the only one.  Nothing is ever lost: furniture from a house that
        /// can't come back goes to your bag and the house's price is refunded.</summary>
        void Migrate(SidState s)
        {
            if (s == null) return;
            if (s.houses == null) s.houses = new List<SidHouse>();
            if (s.ownedHouseDesigns == null) s.ownedHouseDesigns = new List<string>();
            foreach (var h in s.houses)
                if (!string.IsNullOrEmpty(h?.type) && !s.ownedHouseDesigns.Contains(h.type)) s.ownedHouseDesigns.Add(h.type);
            if (s.neighbors == null) s.neighbors = new List<SidNeighbor>();
            if (s.expenses != null)
                foreach (var expense in s.expenses)
                {
                    if (expense == null || expense.where != "Harbour Homes Realty") continue;
                    var design = types.Find(t => t != null && t.label == expense.what);
                    if (design != null && !s.ownedHouseDesigns.Contains(design.id)) s.ownedHouseDesigns.Add(design.id);
                }
            if (!Ready) return;             // a scene without the installer's data must not judge (and refund) saved houses
            // lots that changed id (a house moved, two lots became one: House 2 on the Oakville Avenue corner): the save follows
            foreach (var r in renamed)
            {
                if (r == null || string.IsNullOrEmpty(r.from) || Plot(r.from) != null || Plot(r.to) == null) continue;
                foreach (var h in s.houses) if (h != null && h.plotId == r.from) { h.plotId = r.to; Debug.Log("housing: your house's lot " + r.from + " is now " + r.to); }
                if (s.activeHome == r.from) s.activeHome = r.to;
                foreach (var n in s.neighbors) if (n != null && n.plotId == r.from) n.plotId = r.to;
            }
            var seen = new HashSet<string>();
            for (int i = 0; i < s.houses.Count; i++)
            {
                var h = s.houses[i];
                if (h == null) { s.houses.RemoveAt(i--); continue; }
                if (h.items == null) h.items = new List<SidPlaced>();
                var plot = Plot(h.plotId);
                if (plot == null || plot.types.Count == 0)
                {
                    Evict(s, h, true);
                    Note("The lot your house stood on isn't available any more. Your coins were refunded and your furniture is safe in your bag.", SidUI.Coral);
                    s.houses.RemoveAt(i--); continue;
                }
                if (!seen.Add(plot.id)) { Evict(s, h, false); s.houses.RemoveAt(i--); continue; }
                var t = Type(h.type);
                if (t == null || !t.prefab || !plot.Takes(t) || !plot.types.Contains(t.id))
                {
                    var d = DefaultType(plot);
                    if (d == null) { Evict(s, h, true); s.houses.RemoveAt(i--); continue; }
                    if (!string.IsNullOrEmpty(h.type)) Note("Your house on " + plot.street + " is now a " + d.label + ".", SidUI.Sea);
                    h.type = d.id;
                }
                if (float.IsNaN(h.x) || float.IsNaN(h.y) || float.IsNaN(h.z) || float.IsNaN(h.yaw)) { h.x = h.y = h.z = h.yaw = 0; }   // recomputed from the plot on spawn
                if (h.items.Count > 0) h.seeded = true;
                if (h.interior < SidHouseInterior.Version) { SidHouseInterior.Widen(h.items); h.interior = SidHouseInterior.Version; }
            }
            // one home at a time: keep the one you live in
            if (s.houses.Count > 1)
            {
                var keep = s.houses.Find(x => x.plotId == s.activeHome) ?? s.houses[0];
                foreach (var h in s.houses) if (h != keep) Evict(s, h, true);
                s.houses.RemoveAll(x => x != keep);
            }
            if (string.IsNullOrEmpty(s.activeHome) || (s.activeHome != "cottage" && !s.houses.Exists(x => x.plotId == s.activeHome)))
                s.activeHome = s.houses.Count > 0 ? s.houses[0].plotId : "cottage";
            if (s.neighborhoodVersion > 0)
            {
                var residentPlots = new HashSet<string>();
                // (and nobody lives on the other half of your two-lot house)
                var taken = new HashSet<string>(s.houses.Select(h => (plot: Plot(h.plotId), type: Type(h.type))).Where(x => x.plot != null && x.plot.Pairs(x.type)).Select(x => x.plot.partner));
                s.neighbors.RemoveAll(n => n == null || Plot(n.plotId) == null || !residentPlots.Add(n.plotId) || s.houses.Any(h => h.plotId == n.plotId) || taken.Contains(n.plotId));
                foreach (var n in s.neighbors)
                {
                    var p = Plot(n.plotId);
                    if (p.existingHouse) n.type = "existing";
                    else if (!p.types.Contains(n.type) || Type(n.type)?.lots > 1) n.type = DefaultType(p)?.id ?? "";
                    if (string.IsNullOrEmpty(n.ownerId)) n.ownerId = "resident:" + p.id;
                }
                if (s.houses.Count > 0) Populate(s);
                else { s.neighborhoodPopulated = false; s.neighbors.Clear(); }
            }
        }
        void Evict(SidState s, SidHouse h, bool refund)
        {
            if (h.items != null) foreach (var p in h.items) if (p != null && SidCatalog.Get(p.item) != null) s.Add(p.item, 1);
            if (refund) { var t = Type(h.type); if (t != null) s.coins += t.Cost; }
            Debug.LogWarning("housing: removed saved house on '" + h.plotId + "' (" + (h.items?.Count ?? 0) + " pieces to the bag" + (refund ? ", refunded" : "") + ")");
        }
        /// <summary>A toast for the next Begin (save checks run before the HUD exists).</summary>
        public static void Note(string text, Color c) { if (!notes.Exists(n => n.text == text)) notes.Add((text, c)); }
        IEnumerator ShowNotes()
        {
            var g = SidGame.I;
            while (!g || !g.Started || g.Mode != SidGame.GameMode.Play || !SidHUD.I) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            foreach (var n in notes) SidHUD.I.Toast(n.text, n.color, 7);
            notes.Clear();
        }

        // ------------------------------------------------------------ automated tests (-sidneyUpdate2Test)
        /// <summary>Claim (or move to) a plot straight away: no window, no cutscene, no coins.  Type may be null
        /// or "" for the plot's first fitting house.</summary>
        public bool TestClaim(string plotId, string type)
        {
            var plot = Plot(plotId);
            var t = string.IsNullOrEmpty(type) ? (plot != null ? DefaultType(plot) : null) : Type(type);
            if (session && Owned != null) t = Type(Owned.type);
            if (plot == null || t == null || Building || !IsFree(plotId) || !plot.Takes(t) || !plot.types.Contains(t.id) || plot.Pairs(t) && !PartnerFree(plot)) return false;
            if (SidHousingClaim.IsOpen) SidHousingClaim.Current.Abort();
            // an online town's lot needs the host's yes first: the usual build (poll Mine / SidHouseSecurity.Own)
            if (session) { Build(plot, t, null, 0); return true; }
            ClearBuildingFootprints(plot, t);
            var h = Claim(plot, t, false);
            if (h == null) return false;
            Populate(SidSave.State);
            RestoreNeighborhood();
            if (SidVehicle.Player) SidVehicle.Player.ParkAtHome();
            var pl = SidPlayer.I;
            if (pl && plot.Contains(pl.transform.position, 0.8f)) pl.Teleport(h.outside.position, plot.yaw + 180);
            SidGame.I?.SaveNow(false);
            return true;
        }
        /// <summary>Checks (SH-088): the player's house rebuilt as another model on a lot that takes it, straight away and
        /// whatever the neighbourhood's rules (no window, no coins).  Its furniture comes along exactly as when a house is
        /// rebuilt: Refit for a plan with its rooms elsewhere, then EnsureEssentials.</summary>
        internal House TestModel(string plotId, string typeId)
        {
            var plot = Plot(plotId); var t = Type(typeId); var own = Owned; var s = SidSave.State;
            if (plot == null || t == null || own == null || Building || session || !plot.frame || !plot.Takes(t) || !plot.types.Contains(t.id)) return null;
            if (houses.TryGetValue(own.plotId ?? "", out var old) && !old.resident) Despawn(old);
            var lots = new List<SidHousePlot> { plot };
            if (plot.Pairs(t) && Plot(plot.partner) != null) lots.Add(Plot(plot.partner));
            foreach (var p in lots) { s.neighbors.RemoveAll(n => n != null && n.plotId == p.id); ShowResident(p, false); }
            ClearBuildingFootprints(plot, t);
            own.plotId = plot.id; own.type = t.id; s.activeHome = plot.id;
            return Spawn(own, false);
        }
        /// <summary>Walk in through the front door of your house (the real door: fade, room, camera).
        /// (Both start SidGame's door transition, which takes about a second; poll InsideHouse.)</summary>
        public bool TestEnter() { var h = Mine; if (h == null || !h.door || h.rising || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Play) return false; SidGame.I.Interact(h.door); return true; }
        /// <summary>Leave through the interior's front door.</summary>
        public bool TestExit() { var h = Mine; if (h == null || !h.plot.exitDoor || !h.plot.exitDoor.target || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Play) return false; SidGame.I.Interact(h.plot.exitDoor); return true; }
        /// <summary>In through the back door (House 2), and out through it.</summary>
        public bool TestEnterBack() { var h = Mine; if (h == null || !h.backDoor || h.rising || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Play) return false; SidGame.I.Interact(h.backDoor); return true; }
        public bool TestExitBack() { var h = Mine; var plan = h?.plot.InteriorFor(h.type.interior); if (plan == null || !plan.backExit || !plan.backExit.target || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Play) return false; SidGame.I.Interact(plan.backExit); return true; }
        public IEnumerable<string> PlotIds { get { foreach (var p in plots) if (session ? OnlinePlot(p) : Neighborhood || !p.neighborhoodOnly) yield return p.id; } }
        /// <summary>A house stands on this lot right now: yours, a neighbour's, or (in an online town) another player's.</summary>
        public bool HouseStands(string plotId)
        {
            var p = Plot(plotId);
            return p != null && (houses.ContainsKey(p.id) || p.existingHouse && p.existingHouse.activeSelf || SidHouseSecurity.HasOtherHouse(p.id) || CoveredBy(p) != null);
        }
        /// <summary>You are standing in your house's interior (its room is loaded and you're inside its walls).</summary>
        public bool InsideHouse { get { var h = Mine; return h != null && SidRoom.Current == h.plot.room && h.ctx != null && SidPlayer.I && h.ctx.Contains(SidPlayer.I.transform.position); } }
        public Transform HouseDoor { get { var h = Mine; return h != null && h.door ? h.door.transform : null; } }
        public Transform HouseOutside => Mine?.outside;
        public Transform HouseMailbox => Mine != null && Mine.mailbox ? Mine.mailbox.transform : null;
        public SidHomeContext HouseContext => Mine?.ctx;
        /// <summary>The front doors of the standing houses no player lives in (the NPC houses and the residents' houses), with
        /// their lots: where the delivery job leaves parcels (SidJobDelivery).</summary>
        public List<(SidHousePlot plot, Transform door)> ResidentDoors()
        {
            var list = new List<(SidHousePlot, Transform)>();
            foreach (var h in houses.Values)
                if (h != null && h.resident && !h.rising && h.door && h.plot != null && h.root && h.root.activeInHierarchy) list.Add((h.plot, h.door.transform));
            return list;
        }
        /// <summary>One line per plot plus the active home, for the test log.</summary>
        public string TestState()
        {
            var sb = new StringBuilder();
            foreach (var p in plots)
            {
                houses.TryGetValue(p.id, out var h);
                sb.Append(p.id).Append(' ').Append(p.label).Append(h != null ? " house=" + h.type.id + " items=" + h.save.items.Count : " " + Availability(p.id))
                  .Append(" types=").Append(string.Join("/", p.types)).Append(" room=").Append(p.room ? p.room.transform.position.y.ToString("0.0") : "-").Append('\n');
            }
            var s = SidSave.State;
            sb.Append("active=").Append(s != null ? s.activeHome : "-").Append(" saved=").Append(s != null ? s.houses.Count : 0).Append(" residents=").Append(ResidentCount).Append(" standing=").Append(StandingHouseCount).Append(" inside=").Append(InsideHouse);
            return sb.ToString();
        }
    }
}
