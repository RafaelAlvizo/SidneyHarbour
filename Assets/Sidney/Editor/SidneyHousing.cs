using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Update 2.0 housing installer (idempotent; run after SidneyMeshyExpansion.Install, before
    /// PlayerOnly).  Opens the saved scene and rebuilds the "Update 2.0 Housing" root:
    /// · measures each kit cottage from its mesh (door from its little arched door window, porch deck and steps
    ///   from the upward faces in front of the wall) and turns that into simple box colliders;
    /// · checks every plot of Resources/sidney_plots.json against the real scene: ground under it and its slope,
    ///   roads, NPC home doors, shop/home doors, walker spots, Hazel's cottage, the car, neighbours' walls and roofs;
    ///   soft props (benches, planters, picnic tables, shrubs, tufts) where a house or its path would stand are
    ///   removed, walker spots moved to the pavement; a plot that fails is left out and reported;
    /// · builds one interior per plot below it (y ≈ −46, clear of every other room) from the cottage template:
    ///   9.6 × 8.4 m, 2.8 m ceiling, a living room with a hearth wall, a sewing nook, a kitchen-diner and a bedroom
    ///   through a doorway, framed windows with soft daylight panels and curtains, wainscoting, skirting, beams,
    ///   warm pendants, and a SidInteriorLayout describing it for decorate mode;
    /// · fills the SidHousing component on the Sidney Game root, writes Reports/Sidney/Update2/housing-install.txt
    ///   and housing-inspect.txt (SidneyInspect shots of every lot and one interior).
    /// Never touches the heroes, the navmesh bake or the town build.</summary>
    public static partial class SidneyHousing
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";
        const string RootName = "Update 2.0 Housing";
        const string GenDir = "Assets/Sidney/Town/Generated/Housing";
        const string PlotsPath = "Assets/Sidney/Resources/sidney_plots.json";
        const string MatPath = "Assets/Sidney/Resources/Fx/M_PlotHighlight.mat";
        const string PropDir = "Assets/Sidney/Props/";
        const string ReportDir = "Reports/Sidney/Update2";
        const int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));
        static readonly List<string> Report = new List<string>(), Shots = new List<string>();
        static Material toy, plaster, boards, glow, sky;

        [MenuItem("Sidney Harbor/Update 2.0/Install housing")]
        public static void Install()
        {
            Report.Clear(); Shots.Clear();
            Report.Add("SidneyHousing.Install " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(PlotsPath));
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var game = GameObject.Find("Sidney Game");
            if (!game) throw new Exception("SidneyHousing: no 'Sidney Game' root in " + ScenePath + " (build the scene first).");
            var old = GameObject.Find(RootName); if (old) Object.DestroyImmediate(old);
            if (AssetDatabase.IsValidFolder(GenDir)) AssetDatabase.DeleteAsset(GenDir);
            Directory.CreateDirectory(GenDir); AssetDatabase.Refresh();
            Materials();
            var highlight = HighlightMaterial();
            Physics.SyncTransforms();

            var types = data.L("types").Cast<Dictionary<string, object>>().Select(MeasureType).ToList();
            var starter = Starter(data);
            var cottage = Template.Build();
            var template = new List<Plan> { Template.ToPlan(cottage), HouseOne.ToPlan(HouseOne.Build()) };
            var root = new GameObject(RootName).transform;
            var world = new Surroundings();
            var plots = new List<SidHousePlot>();
            var builtRooms = new List<Bounds>();
            var adjustments = BoundaryAdjustments(data);
            var residential = ResidentialHouses().ToList();
            foreach (var house in residential) AlignResidentialBuilding(house.transform);
            var originalPlots = data.L("plots").Cast<Dictionary<string, object>>().Select(pd => new SidHousePlot
            {
                id = pd.S("id"), center = SidneyJson.ToV2(pd.L("center")),
                size = SidneyJson.ToV2(pd.L("size")), yaw = pd.F("yaw")
            }).Concat(residential.Select(ResidentialPlot)).ToDictionary(p => p.id);
            CutApprovedDividers(data, originalPlots);
            foreach (var pd in data.L("plots").Cast<Dictionary<string, object>>())
            {
                var plot = new SidHousePlot
                {
                    id = pd.S("id"), label = pd.S("label"), street = pd.S("street"), blurb = pd.S("blurb"),
                    center = SidneyJson.ToV2(pd.L("center")), size = SidneyJson.ToV2(pd.L("size")), yaw = pd.F("yaw"),
                };
                var original = new SidHousePlot { id = plot.id, center = plot.center, size = plot.size, yaw = plot.yaw };
                ApplyBoundaryAdjustment(plot, adjustments);
                AssignBuildOnlyYard(plot, types, data);
                if (!CheckPlot(plot, types, world)) continue;
                original.groundY = plot.groundY; original.types = plot.types;
                CutGate(original, types);
                float y = RoomY(plot, world.rooms, builtRooms);
                if (float.IsNaN(y)) { Report.Add("  " + plot.id + " DROPPED: no free height for its interior between -38 and -58"); continue; }
                BuildInterior(root, plot, y, template);
                builtRooms.Add(RoomVolume(plot, y));
                plots.Add(plot);
            }
            // Every eligible authored residential house is a candidate, including the Storybook
            // replacements of the original merged houses. Beacon commercial buildings are excluded.
            foreach (var source in residential)
            {
                var plot = ResidentialPlot(source);
                var original = ResidentialPlot(source);
                ApplyBoundaryAdjustment(plot, adjustments);
                AssignBuildOnlyYard(plot, types, data);
                if (plots.Any(p => PlotBounds(p).Overlaps(PlotBounds(plot))))
                { Report.Add("  " + plot.id + " reserved: overlaps another residential boundary"); continue; }
                source.SetActive(false);
                Physics.SyncTransforms();
                bool valid = CheckPlot(plot, types, world);
                source.SetActive(true);
                foreach (var yard in plot.existingYard) if (yard) yard.SetActive(true);
                Physics.SyncTransforms();
                if (!valid) continue;
                float y = RoomY(plot, world.rooms, builtRooms);
                if (float.IsNaN(y)) { Report.Add("  " + plot.id + " reserved: no separate interior space"); continue; }
                original.groundY = plot.groundY; original.types = plot.types;
                CutGate(original, types);
                BuildInterior(root, plot, y, template);
                builtRooms.Add(RoomVolume(plot, y));
                plots.Add(plot);
            }
            // two-lot houses (House 2): neighbouring lots paired, and House 2's rooms under the lots that offer it
            TwoLotHouses(plots, types, world, HouseTwo.ToPlan(HouseTwo.Build()));
            // Authored properties already have their own perimeter. Only the original vacant
            // lawns need a new boundary; an inset second fence would cut through retained gardens.
            // ("fence": false marks a vacant lot that already has the town's own boundary, like P8)
            var unfenced = new HashSet<string>(data.L("plots").Cast<Dictionary<string, object>>().Where(pd => !pd.B("fence", true)).Select(pd => pd.S("id")));
            foreach (var plot in plots.Where(p => !p.existingHouse && !unfenced.Contains(p.id)))
            {
                var fenceFrame = originalPlots[plot.id];
                fenceFrame.groundY = plot.groundY;
                WhiteFence(root, fenceFrame);
            }
            var backdrops = residential.Where(go => !plots.Any(p => p.existingHouse == go) && !NamedResidence(go)).ToList();
            foreach (var go in plots.Where(p => p.existingHouse).Select(p => p.existingHouse).Concat(backdrops))
            {
                var extent = SidneyRebuild.LocalExtent(go.transform);
                var groundedType = AuthoredType(go.transform);
                if (groundedType != null)
                {
                    var grounded = AuthoredSupport(go.transform, groundedType);
                    var max = extent.max; max.z = Mathf.Max(max.z, groundedType.stepsFront + grounded.extraDepth);
                    extent.SetMinMax(extent.min, max);
                }
                var ob = go.GetComponent<UnityEngine.AI.NavMeshObstacle>();
                if (!ob) ob = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                ob.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
                ob.center = new Vector3(extent.center.x, 1, extent.center.z);
                ob.size = new Vector3(extent.size.x, 2, extent.size.z);
                ob.carving = true; ob.carveOnlyStationary = true;
            }
            if (plots.Count == 0) throw new Exception("SidneyHousing: no plot passed validation (see " + ReportDir + "/housing-install.txt)");

            var housing = game.GetComponent<SidHousing>();
            if (!housing) housing = game.AddComponent<SidHousing>();
            housing.plots = plots; housing.types = types; housing.starter = starter;
            housing.neighborhoodBackdropHomes = backdrops;
            housing.renamed = (data.L("renamedPlots") ?? new List<object>()).OfType<Dictionary<string, object>>().Select(r => new SidPlotRename { from = r.S("from"), to = r.S("to") }).ToList();
            housing.highlight = highlight; housing.toy = toy;
            housing.mailboxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + "mailbox_post.fbx");
            EditorUtility.SetDirty(housing);
            int accessEdits = SidneyResidentialAccessFix.ApplyOpenScene();
            Report.Add("residential access: " + accessEdits + " fence and entrance prop edits");
            Report.Add("installed " + plots.Count + " plots (" + string.Join(", ", plots.Select(p => p.id)) + "), " + types.Count + " house types, " + starter.Count + " starter pieces");
            Report.Add("ordinary homes with constrained footprints: " + backdrops.Count + "; hidden until confirmation, then restored in their authored positions; named residences remain available");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/housing-install.txt", Report);
            File.WriteAllLines(ReportDir + "/housing-inspect.txt", Shots);
            foreach (var l in Report) Debug.Log("SIDNEY_HOUSING " + l);
        }

        /// <summary>Add (or rebuild) one vacant lot of Resources/sidney_plots.json in the saved scene without touching
        /// the other plots: the same checks, garden gate, interior and white fence ("fence": false skips it) as Install, with the interior made
        /// from the template meshes an earlier install already generated.  The caller opens and saves the scene.</summary>
        public static SidHousePlot AddVacantPlot(string id)
        {
            Report.Clear(); Shots.Clear();
            Report.Add("SidneyHousing.AddVacantPlot " + id + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(PlotsPath));
            var pd = data.L("plots").Cast<Dictionary<string, object>>().FirstOrDefault(p => p.S("id") == id);
            if (pd == null) throw new Exception("SidneyHousing: no plot '" + id + "' in " + PlotsPath);
            var housing = Object.FindAnyObjectByType<SidHousing>(); var root = GameObject.Find(RootName);
            if (!housing || !root || housing.types.Count == 0) throw new Exception("SidneyHousing: install housing before adding a plot.");
            var old = housing.plots.FirstOrDefault(p => p.id == id);
            if (old != null) { if (old.room) Object.DestroyImmediate(old.room.gameObject); housing.plots.Remove(old); }
            var oldFence = root.transform.Find("White garden fence " + id); if (oldFence) Object.DestroyImmediate(oldFence.gameObject);
            toy = housing.toy;
            var source = housing.plots.FirstOrDefault(p => !p.existingHouse && p.frame && p.interiors != null && p.interiors.Count == Plans.Count)
                ?? housing.plots.FirstOrDefault(p => !p.existingHouse && p.frame);
            if (source == null) throw new Exception("SidneyHousing: no installed interior to copy the template from.");
            var template = source.interiors != null && source.interiors.Count > 0
                ? source.interiors.Where(i => i != null && i.frame).Select(i => MakePlan(SidPlotInterior.Kind(i.kind), TemplateFrom(i.frame))).ToList()
                : new List<Plan> { Template.ToPlan(TemplateFrom(source.frame)) };
            Physics.SyncTransforms();
            var plot = new SidHousePlot
            {
                id = pd.S("id"), label = pd.S("label"), street = pd.S("street"), blurb = pd.S("blurb"),
                center = SidneyJson.ToV2(pd.L("center")), size = SidneyJson.ToV2(pd.L("size")), yaw = pd.F("yaw"),
            };
            var original = new SidHousePlot { id = plot.id, center = plot.center, size = plot.size,
                yaw = plot.yaw, groundY = plot.groundY };
            ApplyBoundaryAdjustment(plot, BoundaryAdjustments(data));
            AssignBuildOnlyYard(plot, housing.types, data);
            var world = new Surroundings();
            bool ok = CheckPlot(plot, housing.types, world);
            float y = float.NaN;
            if (ok)
            {
                original.groundY = plot.groundY; original.types = plot.types;
                CutGate(original, housing.types);
                y = RoomY(plot, world.rooms, housing.plots.Where(p => p.room).Select(p => RoomVolume(p, p.room.transform.position.y)).ToList());
                if (float.IsNaN(y)) Report.Add("  " + plot.id + " DROPPED: no free height for its interior between -38 and -58");
            }
            Directory.CreateDirectory(ReportDir);
            if (!ok || float.IsNaN(y))
            {
                File.WriteAllLines(ReportDir + "/housing-add-" + id + ".txt", Report);
                throw new Exception("SidneyHousing: plot " + id + " did not pass validation (see " + ReportDir + "/housing-add-" + id + ".txt)");
            }
            BuildInterior(root.transform, plot, y, template);
            if (pd.B("fence", true)) WhiteFence(root.transform, original);
            else
            {
                string fenceAsset = GenDir + "/Fence_" + id + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(fenceAsset)) AssetDatabase.DeleteAsset(fenceAsset);
            }
            housing.plots.Add(plot);
            EditorUtility.SetDirty(housing);
            Report.Add("added " + plot.id + "; " + housing.plots.Count + " plots installed");
            File.WriteAllLines(ReportDir + "/housing-add-" + id + ".txt", Report);
            foreach (var l in Report) Debug.Log("SIDNEY_HOUSING " + l);
            return plot;
        }

        /// <summary>The interior template's materials.</summary>
        static void Materials()
        {
            // the shop rooms' vertex-coloured Sidney/Toy look, as three materials so decorate mode's paint
            // (SidHome.ApplyPaint tints M_Interior* as walls and M_Floor* as floors) reaches only the plaster and the boards
            toy = SidneyCozyTown.ToyMat("M_HouseTrim", Color.white);
            plaster = SidneyCozyTown.ToyMat("M_InteriorHousePlaster", Color.white);
            boards = SidneyCozyTown.ToyMat("M_FloorHouseBoards", Color.white);
            glow = SidneyCozyTown.StdMat("M_InteriorGlow", SidUI.Hex("#FFF3D6"), new Color(2.4f, 1.9f, 1.2f));      // (shared with the shop rooms)
            sky = SidneyCozyTown.StdMat("M_WindowDaylight", SidUI.Hex("#CFE8F6"), new Color(0.75f, 0.92f, 1.1f));
        }

        /// <summary>Rebuild every installed interior from the current template where it stands (same plot, same height
        /// below the town) and refresh the starter furniture, without redoing the plot checks, garden gates and fences
        /// of a full install.  Saved houses catch up through SidHouseInterior on load.</summary>
        [MenuItem("Sidney Harbor/Update 2.0/Rebuild house interiors")]
        public static void RebuildInteriors()
        {
            Report.Clear(); Shots.Clear();
            Report.Add("SidneyHousing.RebuildInteriors " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(PlotsPath));
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>(); var root = GameObject.Find(RootName);
            if (!housing || !root || housing.plots.Count == 0) throw new Exception("SidneyHousing: install housing before rebuilding its interiors.");
            Materials();
            var cottage = Template.Build();
            var template = new List<Plan> { Template.ToPlan(cottage), HouseOne.ToPlan(HouseOne.Build()) };
            var withTwo = template.Concat(new[] { HouseTwo.ToPlan(HouseTwo.Build()) }).ToList();
            var twoLot = new HashSet<string>(housing.types.Where(t => t.lots > 1).Select(t => t.id));
            housing.starter = Starter(data);
            foreach (var plot in housing.plots)
            {
                if (!plot.room) { Report.Add("  " + plot.id + ": no interior to rebuild"); continue; }
                var old = plot.room.gameObject;
                float y = old.transform.position.y; int index = old.transform.GetSiblingIndex(); bool active = old.activeSelf;
                if (old.transform.parent != root.transform) throw new Exception("SidneyHousing: " + old.name + " is not under " + RootName);
                Object.DestroyImmediate(old);
                BuildInterior(root.transform, plot, y, plot.types.Any(twoLot.Contains) ? withTwo : template);     // House 2's rooms only where it is offered
                plot.room.transform.SetSiblingIndex(index); plot.room.gameObject.SetActive(active);
            }
            EditorUtility.SetDirty(housing);
            Report.Add("rebuilt " + housing.plots.Count(p => p.room) + " interiors (" + 2 * Template.HW + " x " + 2 * Template.HD + " m; plans " + string.Join(", ", template.Select(t => t.kind)) + "), " + housing.starter.Count + " starter pieces");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/housing-rebuild-interiors.txt", Report);
            foreach (var l in Report) Debug.Log("SIDNEY_HOUSING " + l);
        }

        /// <summary>House 1 on the saved scene (Bevan Avenue 270, the Town Planner proposal town-plan): the named kit on
        /// its storybook lot with the planner's removals (SidneyRebuild.InstallNamedKits), then the house types with
        /// House 1 buildable and its rooms under every lot (InstallHouseTypes).  Then PlayerOnly.</summary>
        [MenuItem("Sidney Harbor/Install House 1 (saved scene)")]
        public static void InstallHouse1()
        {
            SidneyRebuild.InstallNamedKits();
            InstallHouseTypes();
        }

        /// <summary>House types and per-type interiors on the saved scene, without redoing a full install (the plot
        /// checks, gates, fences and soft-prop clearing stay as they are): every type of Resources/sidney_plots.json is
        /// measured again; every lot keeps its cottage interior and furniture frame and gets the other interior plans
        /// (House 1's rooms) beside it, switched off; a new type joins a lot's list when the lot fits it and its house
        /// and front path stand wholly inside those of a type the lot already offers (they passed the full scene checks,
        /// so the smaller one would too).  Anything else is reported for a full Install.  Idempotent.</summary>
        [MenuItem("Sidney Harbor/Update 2.0/Install house types and their interiors")]
        public static void InstallHouseTypes()
        {
            Report.Clear(); Shots.Clear();
            Report.Add("SidneyHousing.InstallHouseTypes " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(PlotsPath));
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>(); var root = GameObject.Find(RootName);
            if (!housing || !root || housing.plots.Count == 0) throw new Exception("SidneyHousing: install housing before adding house types.");
            Materials();
            Physics.SyncTransforms();
            var types = data.L("types").Cast<Dictionary<string, object>>().Select(MeasureType).ToList();
            // the cottage plan stays as the lots already have it; the other plans are built fresh
            Transform CottageFrame(SidHousePlot p) => p.room ? p.room.transform.Find(Plans[SidPlotInterior.Cottage]) : null;
            var source = housing.plots.FirstOrDefault(p => CottageFrame(p));
            if (source == null) throw new Exception("SidneyHousing: no installed cottage interior to copy the template from.");
            if (AssetDatabase.IsValidFolder(GenDir + "/House1")) AssetDatabase.DeleteAsset(GenDir + "/House1");
            var others = new List<Plan> { HouseOne.ToPlan(HouseOne.Build()) };
            var twoPlan = HouseTwo.ToPlan(HouseTwo.Build());
            var world = new Surroundings();
            // lots whose house moved or went (House 2 across two old lots) are made again from the house standing there
            ReplotMovedHouses(housing, root.transform, data, types, world, MakePlan(SidPlotInterior.Cottage, TemplateFrom(CottageFrame(source))));
            ApplyApprovedCuts(data, housing);          // (the old divider between two lots made one)
            int added = 0, frames = 0;
            foreach (var plot in housing.plots)
            {
                var frame = CottageFrame(plot);
                if (!frame) { Report.Add("  " + plot.id + ": no interior (skipped)"); continue; }
                var roomT = plot.room.transform;
                foreach (var old in roomT.Cast<Transform>().Where(c => c != frame && c.name.StartsWith("Frame", StringComparison.Ordinal)).ToList()) Object.DestroyImmediate(old.gameObject);
                frame.gameObject.SetActive(true);
                var exit = frame.Find("Exit House");
                plot.frame = frame; plot.arrive = frame.Find("Arrive"); plot.exitDoor = exit ? exit.GetComponent<SidInteractable>() : plot.exitDoor;
                plot.interiors = new List<SidPlotInterior> { new SidPlotInterior { kind = SidPlotInterior.Cottage, frame = plot.frame, arrive = plot.arrive, exitDoor = plot.exitDoor } };
                foreach (var plan in others) { plot.interiors.Add(BuildFrame(roomT, plot, plan, false)); frames++; }
                // new types: offered where they fit inside a house type the lot already passed the scene checks with
                foreach (var t in types.Where(t => !plot.types.Contains(t.id) && t.lots < 2))     // (two-lot houses: TwoLotHouses)
                {
                    var host = plot.types.Select(id => types.FirstOrDefault(u => u.id == id)).FirstOrDefault(u => u != null && Inside(plot, t, u));
                    if (plot.Fits(t) && host != null) { plot.types.Add(t.id); added++; Report.Add("  " + plot.id + ": offers " + t.id + " (stands inside " + host.id + ")"); }
                    else Report.Add("  " + plot.id + ": " + t.id + " not offered (" + (!plot.Fits(t) ? "does not fit the lot" : "no offered house holds it") + "; a full Install checks it against the scene)");
                }
                plot.types.RemoveAll(id => types.All(t => t.id != id));
            }
            Physics.SyncTransforms();
            TwoLotHouses(housing.plots, types, world, twoPlan);
            housing.types = types; housing.starter = Starter(data);
            EditorUtility.SetDirty(housing);
            int online = housing.plots.Count(x => x.frame && x.arrive && x.room && x.exitDoor && types.Where(t => t.lots < 2).All(t => t.prefab && x.types.Contains(t.id) && x.Fits(t)));
            Report.Add("house types " + string.Join(", ", types.Select(t => t.id + " (" + t.interior + ")")) + "; " + frames + " interior plans added under " + housing.plots.Count + " lots; "
                + added + " lot offers added; " + online + " lots take every type (online lots)");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory(ReportDir);
            File.WriteAllLines(ReportDir + "/housing-house-types.txt", Report);
            foreach (var l in Report) Debug.Log("SIDNEY_HOUSING " + l);
        }

        /// <summary>House type t's house and front path on this lot stand wholly inside the ground type u was checked on:
        /// its house box, and its path box in front of it (2 cm tolerance).  On a shallow lot a house that is a little
        /// shorter at the back sits a little further back, so its path starts a few centimetres earlier, over u's porch.</summary>
        static bool Inside(SidHousePlot plot, SidHouseType t, SidHouseType u)
        {
            const float tol = 0.02f;
            // plot-local extents (x across, z towards the street, y up) of an oriented box that turns with the lot
            (Vector3 min, Vector3 max) Local((Vector3 c, Vector3 half, Quaternion q) b)
            {
                var l = Quaternion.Inverse(plot.Rotation) * (b.c - plot.World(0, 0, b.c.y)); l.y = b.c.y;
                return (l - b.half, l + b.half);
            }
            bool Within((Vector3 min, Vector3 max) a, (Vector3 min, Vector3 max) b)
                => a.min.x >= b.min.x - tol && a.max.x <= b.max.x + tol && a.min.z >= b.min.z - tol && a.max.z <= b.max.z + tol && a.max.y <= b.max.y + tol;
            var th = Local(HouseBox(plot, t, plot.groundY, 0)); var uh = Local(HouseBox(plot, u, plot.groundY, 0));
            var tp = Local(PathBox(plot, t, plot.groundY)); var up = Local(PathBox(plot, u, plot.groundY));
            if (!Within(th, uh)) return false;
            // the path: the part in front of u's path start must lie on u's path, the rest inside u's house box
            var front = (min: new Vector3(tp.min.x, tp.min.y, Mathf.Max(tp.min.z, up.min.z)), max: tp.max);
            var back = (min: tp.min, max: new Vector3(tp.max.x, tp.max.y, Mathf.Min(tp.max.z, up.min.z)));
            return Within(front, up) && (back.max.z <= back.min.z + tol || Within(back, uh));
        }

        /// <summary>The template pieces as an installed interior holds them (the shared meshes under its frame).</summary>
        static List<Piece> TemplateFrom(Transform frame)
        {
            var layout = frame.GetComponent<SidInteriorLayout>(); var view = frame.GetComponent<SidRoomView>();
            var pieces = new List<Piece>();
            foreach (Transform c in frame)
            {
                var mf = c.GetComponent<MeshFilter>(); var mr = c.GetComponent<MeshRenderer>();
                if (!mf || !mr || !mf.sharedMesh || !AssetDatabase.GetAssetPath(mf.sharedMesh).StartsWith(GenDir + "/", StringComparison.Ordinal)) continue;
                int wall = layout ? layout.wallRenderers.IndexOf(mr) : -1;
                int shown = view ? view.renderers.IndexOf(mr) : -1;
                pieces.Add(new Piece
                {
                    name = c.name, mesh = mf.sharedMesh, mat = mr.sharedMaterial, shadows = mr.shadowCastingMode == ShadowCastingMode.On,
                    ceiling = layout && layout.ceilingRenderers.Contains(mr), wall = wall >= 0, inward = wall >= 0 ? layout.wallRendererInward[wall] : Vector3.zero,
                    rooms = shown >= 0 && shown < view.masks.Count ? view.masks[shown] : ~0,
                });
            }
            if (pieces.Count == 0) throw new Exception("SidneyHousing: " + frame.parent.name + " holds no template meshes.");
            return pieces;
        }

        static IEnumerable<GameObject> ResidentialHouses()
        {
            return Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings")
                    && (t.name.StartsWith("cozy_house_", StringComparison.Ordinal) || t.name.StartsWith("cozy_cottage_", StringComparison.Ordinal))
                    && Mathf.Abs(t.position.z) > 85 && t.position.x < -35)
                .OrderBy(t => t.position.z).ThenBy(t => t.position.x).Select(t => t.gameObject).ToList();
        }

        static readonly Dictionary<GameObject, SidHouseType> AuthoredTypes = new Dictionary<GameObject, SidHouseType>();
        public static SidHouseType AuthoredType(Transform house)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(house.gameObject);
            string path = source ? AssetDatabase.GetAssetPath(source) : "";
            var prefab = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab || !(prefab.name.StartsWith("cozy_house_", StringComparison.Ordinal) || prefab.name.StartsWith("cozy_cottage_", StringComparison.Ordinal))) return null;
            if (AuthoredTypes.TryGetValue(prefab, out var type)) return type;
            var data = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(PlotsPath));
            // the house type built from this model, when there is one (House 2: its wall boxes and porch), else the first
            var all = data.L("types").Cast<Dictionary<string, object>>().ToList();
            var prototype = new Dictionary<string, object>(all.FirstOrDefault(d => d.S("prefab") == prefab.name && d.Has("bodyParts")) ?? all[0]);
            prototype["id"] = prefab.name; prototype["prefab"] = prefab.name; prototype["label"] = prefab.name;
            type = MeasureType(prototype, prefab); AuthoredTypes[prefab] = type;
            return type;
        }

        public static SidHouseGrounding.Support AuthoredSupport(Transform house, SidHouseType type, SidHousePlot plot = null)
        {
            float approach = plot == null ? 1f : Mathf.Max(0,
                Vector3.Dot(plot.World(0, plot.size.y / 2) - house.position, house.forward) - type.stepsFront * house.lossyScale.z - .05f);
            return SidHouseGrounding.Measure(type, house.position, house.rotation, house.lossyScale, house.position.y, approach);
        }

        public static bool AlignResidentialBuilding(Transform house, SidHousePlot plot = null)
        {
            var type = AuthoredType(house); if (type == null) return false;
            var support = AuthoredSupport(house, type, plot);
            if (!support.fits) throw new InvalidOperationException("Residential entrance support exceeds its approved plot: " + house.name);
            string shape = type.id + "/" + support.baseY.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + "/" +
                support.minY.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + "/" + support.approachY.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) +
                "/" + support.extraDepth.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + "/" + house.lossyScale.ToString("F4");
            int hash = 17; unchecked { foreach (char c in shape) hash = hash * 31 + c; }
            string name = SidHouseGrounding.SupportName + " " + hash.ToString("X8");
            var old = house.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(SidHouseGrounding.SupportName, StringComparison.Ordinal));
            if (old && old.name == name && Mathf.Abs(house.position.y - support.baseY) < .0001f) return false;
            if (old) Object.DestroyImmediate(old.gameObject);
            var position = house.position; position.y = support.baseY; house.position = position;
            var root = new GameObject(name).transform; root.SetParent(house, false);
            var stone = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_Stone.mat");
            void Box(Bounds box, string label, bool visible)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = label; go.transform.SetParent(root, false);
                go.transform.localPosition = box.center; go.transform.localScale = box.size;
                if (visible) go.GetComponent<MeshRenderer>().sharedMaterial = stone;
                else { Object.DestroyImmediate(go.GetComponent<MeshRenderer>()); Object.DestroyImmediate(go.GetComponent<MeshFilter>()); }
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            }
            foreach (var box in support.foundations) Box(box, "Foundation", true);
            foreach (var box in support.steps) Box(box, "Entrance step", true);
            foreach (var box in type.colliders.Skip(1)) Box(box, "Porch collision", false);
            var obstacle = house.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obstacle)
            {
                var bounds = obstacle.center; var size = obstacle.size;
                float back = bounds.z - size.z / 2, front = Mathf.Max(bounds.z + size.z / 2, type.stepsFront + support.extraDepth + .05f);
                bounds.z = (back + front) / 2; size.z = front - back; obstacle.center = bounds; obstacle.size = size;
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(house);
            return true;
        }

        public static void RefreshResidentialElevation()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var houses = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings") &&
                    (t.name.StartsWith("cozy_house_", StringComparison.Ordinal) || t.name.StartsWith("cozy_cottage_", StringComparison.Ordinal))).ToArray();
            int changed = 0;
            foreach (var house in houses) if (AlignResidentialBuilding(house, housing.plots.FirstOrDefault(p => p.existingHouse == house.gameObject))) changed++;
            Physics.SyncTransforms(); int repeated = 0;
            foreach (var house in houses) if (AlignResidentialBuilding(house, housing.plots.FirstOrDefault(p => p.existingHouse == house.gameObject))) repeated++;
            if (repeated != 0) throw new InvalidOperationException("Residential terrain alignment is not idempotent.");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("SIDNEY_ELEVATION_APPLY houses=" + houses.Length + " changed=" + changed + " repeated=" + repeated + " plots=" + housing.plots.Count);
        }

        static bool NamedResidence(GameObject source)
        {
            // Hazel's relocated home has an NPC door on its porch, inside the building footprint.
            // Other townsfolk keep their street-side home destinations when the neighborhood fills.
            return Object.FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Any(n => n.homeDoor != Vector3.zero && (n.homeDoor - source.transform.position).sqrMagnitude < 9);
        }

        /// <summary>Remove only this installer's duplicate inset fences from converted properties.
        /// The town's authored boundary meshes and their corrected white geometry are untouched.</summary>
        public static int RemoveDuplicateResidentialFences()
        {
            var housing = Object.FindAnyObjectByType<SidHousing>();
            var root = GameObject.Find(RootName);
            if (!housing || !root) return 0;
            int removed = 0;
            foreach (var plot in housing.plots.Where(p => p.existingHouse))
            {
                var fence = root.transform.Find("White garden fence " + plot.id);
                if (fence) { Object.DestroyImmediate(fence.gameObject); removed++; }
                string asset = GenDir + "/Fence_" + plot.id + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(asset)) AssetDatabase.DeleteAsset(asset);
            }
            Physics.SyncTransforms();
            Debug.Log("SIDNEY_HOUSING removed " + removed + " duplicate residential fences; authored boundaries preserved.");
            return removed;
        }

        // Bake lawns while homes are hidden; occupied originals carve their actual footprint at runtime.
        public static List<GameObject> PrepareNavBake()
        {
            var changed = new List<GameObject>(); var hs = Object.FindAnyObjectByType<SidHousing>();
            if (!hs) return changed;
            foreach (var p in hs.plots)
                foreach (var go in p.existingYard.Concat(new[] { p.existingHouse }))
                    if (go && go.activeSelf) { go.SetActive(false); changed.Add(go); }
            foreach (var go in hs.neighborhoodBackdropHomes) if (go && go.activeSelf) { go.SetActive(false); changed.Add(go); }
            Physics.SyncTransforms(); return changed;
        }
        public static void RestoreNavBake(List<GameObject> changed)
        {
            foreach (var go in changed) if (go) go.SetActive(true);
            Physics.SyncTransforms();
        }

        const string RemnantDir = "Assets/Sidney/Town/Generated/LotCleanup";
        /// <summary>The merged Buildings_ chunks still hold the eaves and flat roof skins of the original houses the
        /// Storybook and cozy models now cover.  While a new life hides a lot's house they hang in the air over the lawn
        /// (and later cut through the house built there), so every triangle that lies wholly in the air over a lot and
        /// inside the lot's own house is removed; with the house shown it was hidden by it anyway.  Idempotent.</summary>
        public static int ClearFloatingRemnants(List<string> log)
        {
            var hs = Object.FindAnyObjectByType<SidHousing>();
            var chunks = GameObject.Find("Sidney (town)")?.transform.Find("Town chunks");
            if (!hs || !chunks) return 0;
            var houses = hs.plots.Where(p => p.existingHouse).Select(p => (plot: p, box: MeshBounds(p.existingHouse))).ToList();
            int total = 0;
            foreach (var mf in chunks.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
                if (!mf.name.StartsWith("Buildings_", StringComparison.Ordinal) || !mr || !mesh || !mesh.isReadable) continue;
                var near = houses.Where(h => mr.bounds.Intersects(h.box)).ToList();
                if (near.Count == 0) continue;
                var v = mesh.vertices; var m = mf.transform.localToWorldMatrix;
                var subs = new List<List<int>>(); int removed = 0;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var tri = mesh.GetTriangles(s); var keep = new List<int>(tri.Length);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(v[tri[t]]), b = m.MultiplyPoint3x4(v[tri[t + 1]]), c = m.MultiplyPoint3x4(v[tri[t + 2]]);
                        var mid = (a + b + c) / 3; float low = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                        bool drop = near.Any(h => low >= h.plot.groundY + 1.2f && h.plot.Contains(mid, 0.5f)
                            && mid.x > h.box.min.x - .75f && mid.x < h.box.max.x + .75f && mid.z > h.box.min.z - .75f && mid.z < h.box.max.z + .75f && mid.y < h.box.max.y);
                        if (drop) { removed++; continue; }
                        keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                    }
                    subs.Add(keep);
                }
                if (removed == 0) continue;
                string path = AssetDatabase.GetAssetPath(mesh);
                var dst = path.StartsWith("Assets/Sidney/Town/Generated/", StringComparison.Ordinal) ? mesh : Object.Instantiate(mesh);
                for (int s = 0; s < subs.Count; s++) dst.SetTriangles(subs[s], s);
                if (dst != mesh)
                {
                    dst.name = mesh.name + "_lots";
                    Directory.CreateDirectory(RemnantDir);
                    string to = RemnantDir + "/" + mf.name + "_lots.asset";
                    if (AssetDatabase.LoadAssetAtPath<Mesh>(to)) AssetDatabase.DeleteAsset(to);
                    AssetDatabase.CreateAsset(dst, to);
                }
                else EditorUtility.SetDirty(dst);
                foreach (var mc in mf.GetComponents<MeshCollider>()) if (mc.sharedMesh == mesh) { mc.sharedMesh = null; mc.sharedMesh = dst; }
                mf.sharedMesh = dst;
                total += removed;
                log?.Add("floating remnants: " + removed + " triangles out of " + mf.name + " (" + string.Join(", ", near.Select(h => h.plot.id)) + ")");
            }
            Physics.SyncTransforms();
            return total;
        }
        static Bounds MeshBounds(GameObject go)
        {
            var bounds = new Bounds(go.transform.position, Vector3.zero);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue; var b = mf.sharedMesh.bounds;
                for (int k = 0; k < 8; k++) bounds.Encapsulate(mf.transform.TransformPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z)));
            }
            return bounds;
        }

        internal static Dictionary<string, Dictionary<string, object>> BoundaryAdjustments(Dictionary<string, object> data)
            => (data.L("boundaryAdjustments") ?? new List<object>()).Cast<Dictionary<string, object>>()
                .ToDictionary(entry => entry.S("id"));

        internal static void ApplyBoundaryAdjustment(SidHousePlot plot, Dictionary<string, Dictionary<string, object>> adjustments)
        {
            if (!adjustments.TryGetValue(plot.id, out var entry)) return;
            plot.center = SidneyJson.ToV2(entry.L("center"));
            plot.size = SidneyJson.ToV2(entry.L("size"));
            if (plot.size.x <= 0 || plot.size.y <= 0)
                throw new InvalidOperationException("Invalid physical placement rectangle for " + plot.id);
        }

        internal static void AssignBuildOnlyYard(SidHousePlot plot, List<SidHouseType> types,
            Dictionary<string, object> data)
        {
            var entries = (data.L("buildOnlyYard") ?? new List<object>()).Cast<Dictionary<string, object>>()
                .Where(entry => entry.S("plot") == plot.id).ToList();
            if (entries.Count == 0) return;
            plot.buildOnlyYard.Clear();
            foreach (var entry in entries)
            {
                string name = entry.S("name");
                var found = new HashSet<GameObject>();
                foreach (var type in types.Where(t => plot.Fits(t) &&
                    (plot.types.Count == 0 || plot.types.Contains(t.id))))
                {
                    var box = HouseBox(plot, type, plot.groundY, 0f);
                    foreach (var col in Physics.OverlapBox(box.c, box.half, box.q, ~0,
                                 QueryTriggerInteraction.Ignore))
                    {
                        var root = PrefabUtility.GetOutermostPrefabInstanceRoot(col.gameObject) ?? col.gameObject;
                        if (root.name == name) found.Add(root);
                    }
                }
                if (found.Count != 1)
                    throw new InvalidOperationException("Expected exactly one " + name + " to hide on " + plot.id +
                        ", found " + found.Count);
                plot.buildOnlyYard.Add(found.Single());
            }
        }

        /// <summary>Cut only the approved, data-declared obsolete dividers. The source mesh,
        /// scene mesh and collider remain identical outside each narrow cut volume.</summary>
        internal static int CutApprovedDividers(Dictionary<string, object> data, Dictionary<string, SidHousePlot> originalPlots)
        {
            var cuts = data.L("approvedBoundaryCuts") ?? new List<object>();
            if (cuts.Count == 0) return 0;
            var town = GameObject.Find("Sidney (town)");
            if (!town) throw new InvalidOperationException("The town root is missing during boundary correction.");
            Directory.CreateDirectory(GateDir);
            int total = 0;
            foreach (var group in cuts.Cast<Dictionary<string, object>>().GroupBy(entry => entry.S("mesh")))
            {
                string sourceName = group.Key;
                var matches = town.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name == sourceName).ToArray();
                if (matches.Length != 1) throw new InvalidOperationException("Approved divider mesh is not unique: " + sourceName);
                var mf = matches[0]; var src = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                if (!src || !src.isReadable || !mr) throw new InvalidOperationException("Approved divider mesh is unreadable: " + sourceName);
                if (src.name.Contains("_boundary_corrected") || src.name.Contains("_access_corrected")) continue;
                var current = src;
                foreach (var entry in group)
                {
                    string id = entry.S("plot"), material = entry.S("material");
                    if (!originalPlots.TryGetValue(id, out var plot)) throw new InvalidOperationException("Missing approved cut plot " + id);
                    var lower = SidneyJson.ToV2(entry.L("min")); var upper = SidneyJson.ToV2(entry.L("max"));
                    var cut = new GateBox
                    {
                        origin = new Vector3(plot.center.x, 0, plot.center.y), rot = plot.Rotation,
                        min = new Vector3(lower.x, entry.F("minY"), lower.y),
                        max = new Vector3(upper.x, entry.F("maxY"), upper.y)
                    };
                    var materials = mr.sharedMaterials;
                    var next = cut.Cut(current, mf.transform.localToWorldMatrix, out int removed, out _,
                        sub => sub < materials.Length && materials[sub] && materials[sub].name.StartsWith(material, StringComparison.Ordinal));
                    if (current != src) Object.DestroyImmediate(current);
                    if (removed == 0) { Object.DestroyImmediate(next); throw new InvalidOperationException("Approved divider cut found no triangles for " + id); }
                    current = next;
                    total += removed;
                    Report.Add("  approved divider " + id + ": " + removed + " triangles removed from " + sourceName);
                }
                var dst = current;
                dst.name = src.name + "_boundary_corrected";
                string path = GateDir + "/" + dst.name + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(dst, saved); Object.DestroyImmediate(dst); dst = saved; }
                else AssetDatabase.CreateAsset(dst, path);
                mf.sharedMesh = dst;
                foreach (var mc in mf.GetComponents<MeshCollider>()) mc.sharedMesh = dst;
                EditorUtility.SetDirty(mf);
            }
            Physics.SyncTransforms();
            return total;
        }

        static SidHousePlot ResidentialPlot(GameObject source)
        {
            var tr = source.transform;
            var extent = SidneyRebuild.LocalExtent(tr);
            var front = tr.forward; front.y = 0; front.Normalize();
            const float depth = 13.2f;
            float porch = Mathf.Max(2.92f, extent.max.z * tr.lossyScale.z);
            var c = tr.position - front * (depth / 2 - SidHousePlot.Setback - porch);
            string id = "R_" + Mathf.RoundToInt(tr.position.x * 100) + "_" + Mathf.RoundToInt(tr.position.z * 100);
            string street;
            if (Mathf.Abs(front.x) > .5f)
            {
                var streets = new[] { (-380f, "Fifth Street"), (-305f, "Fourth Street"), (-235f, "Third Street"), (-165f, "Second Street"), (-95f, "First Street"), (-26f, "Seaport Place") };
                street = streets.OrderBy(s => Mathf.Abs(s.Item1 - (tr.position.x + front.x * 10))).First().Item2;
            }
            else street = tr.position.z > 170 ? "Mount Baker Avenue" : tr.position.z > 85 ? "Sidney Avenue" : tr.position.z < -170 ? "Oakville Avenue" : "Bevan Avenue";
            return new SidHousePlot { id = id, label = street + " · " + Mathf.Abs(Mathf.RoundToInt(Mathf.Abs(front.x) > .5f ? tr.position.z : tr.position.x)),
                street = street, blurb = "A sheltered residential garden with a path to " + street + ".",
                center = new Vector2(c.x, c.z), size = new Vector2(Mathf.Max(11.4f, extent.size.x * tr.lossyScale.x + .8f), depth), yaw = tr.eulerAngles.y,
                existingHouse = source, neighborhoodOnly = true };
        }

        static Rect PlotBounds(SidHousePlot p)
        {
            var a = p.World(-p.size.x / 2, -p.size.y / 2); var b = p.World(p.size.x / 2, p.size.y / 2);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
        }

        static void WhiteFence(Transform parent, SidHousePlot plot)
        {
            var go = new GameObject("White garden fence " + plot.id); go.transform.SetParent(parent, false);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            go.transform.SetPositionAndRotation(plot.World(0, 0), plot.Rotation);
            var mesh = new SidHousingMesh(); var white = SidUI.Hex("#F8F4E9");
            float hx = plot.size.x / 2, hz = plot.size.y / 2;
            void Run(Vector3 a, Vector3 b)
            {
                var delta = b - a; float length = delta.magnitude; var q = Quaternion.LookRotation(delta);
                int n = Mathf.Max(1, Mathf.CeilToInt(length / .38f));
                for (int i = 0; i <= n; i++) mesh.Box(Vector3.Lerp(a, b, i / (float)n) + Vector3.up * .38f, new Vector3(.09f, .76f, .075f), white, q);
                foreach (float y in new[] { .22f, .57f }) mesh.Box((a + b) / 2 + Vector3.up * y, new Vector3(.065f, .065f, length), white, q);
                var bc = go.AddComponent<BoxCollider>();
                bc.center = (a + b) / 2 + Vector3.up * .38f;
                bc.size = new Vector3(Mathf.Abs(delta.x) + .09f, .76f, Mathf.Abs(delta.z) + .09f);
            }
            // A wide, permanent gate accommodates every offered porch alignment and the player capsule.
            Run(new Vector3(-hx, 0, hz), new Vector3(-1.7f, 0, hz));
            Run(new Vector3(1.7f, 0, hz), new Vector3(hx, 0, hz));
            Run(new Vector3(-hx, 0, -hz), new Vector3(-hx, 0, hz));
            Run(new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz));
            var m = mesh.Build(go.name); string path = GenDir + "/Fence_" + plot.id + ".asset";
            AssetDatabase.CreateAsset(m, path);
            go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterial = toy;
        }

        // =====================================================================================================
        // materials
        // =====================================================================================================
        static Material HighlightMaterial()
        {
            var sh = Shader.Find("Sidney/PlotHighlight");
            if (!sh) throw new Exception("SidneyHousing: shader Sidney/PlotHighlight is missing (Assets/Sidney/Shaders/SidneyPlotHighlight.shader)");
            Directory.CreateDirectory(Path.GetDirectoryName(MatPath));
            var m = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, MatPath); }
            m.shader = sh;
            // a cool mint-emerald that still reads on a sunlit green lawn (the first pale green at 13% vanished into the grass)
            m.SetColor("_Color", new Color(0.30f, 0.92f, 0.70f, 0.30f)); m.SetColor("_EdgeColor", new Color(0.86f, 1f, 0.93f, 1f));
            m.SetFloat("_EdgeWidth", 0.35f); m.SetFloat("_Fade", 1); m.SetFloat("_Mode", 0); m.SetFloat("_Cull", 0); m.SetFloat("_ZWrite", 0);
            m.SetFloat("_ColorMask", 15); m.SetFloat("_OffsetFactor", -1); m.SetFloat("_OffsetUnits", -1);
            m.renderQueue = -1;
            EditorUtility.SetDirty(m);
            return m;
        }

        // =====================================================================================================
        // kit cottages: measured from the mesh
        // =====================================================================================================
        static float[] F(List<object> l) => l == null ? null : l.Select(o => (float)(double)o).ToArray();

        static SidHouseType MeasureType(Dictionary<string, object> d) => MeasureType(d, null);
        static SidHouseType MeasureType(Dictionary<string, object> d, GameObject model)
        {
            var t = new SidHouseType { id = d.S("id"), label = d.S("label"), desc = d.S("desc"), dims = d.S("dims"), price = d.I("price"), swatch = SidUI.Hex(d.S("swatch", "#EFE3CF")),
                interior = SidPlotInterior.Kind(d.S("interior", SidPlotInterior.Cottage)), lots = d.Has("lots") ? Mathf.Max(1, d.I("lots")) : 1 };
            var drive = F(d.L("drive"));                                          // a garage door the driveway runs from (House 2)
            if (drive != null && drive.Length >= 3) t.drive = new Vector3(drive[0], drive[1], drive[2]);
            // walls as several boxes, the garage door that opens, the back door you can use (House 2)
            foreach (var part in (d.L("bodyParts") ?? new List<object>()).OfType<List<object>>().Select(F))
                if (part.Length >= 4) { t.parts.Add(new Vector4(part[0], part[1], part[2], part[3])); t.partSolid.Add(part.Length < 5 || part[4] > 0.5f); }
            var garage = F(d.L("garageDoor"));
            if (garage != null && garage.Length >= 4) t.garageDoor = new Vector4(garage[0], garage[1], garage[2], garage[3]);
            var houseDoor = F(d.L("garageHouseDoor"));
            if (houseDoor != null && houseDoor.Length >= 2) { t.garageHouseDoor = new Vector2(houseDoor[0], houseDoor[1]); t.hasGarageHouseDoor = true; }
            var back = F(d.L("backDoor"));
            if (back != null && back.Length >= 2) { t.backDoor = new Vector2(back[0], back[1]); t.hasBackDoor = true; }
            if (!Plans.ContainsKey(t.interior)) throw new Exception("SidneyHousing: house type " + t.id + " asks for an unknown interior plan '" + t.interior + "' (known: " + string.Join(", ", Plans.Keys) + ")");
            string path = "Assets/Sidney/Town/Cozy/" + d.S("prefab") + ".fbx";
            t.prefab = model ? model : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!t.prefab) throw new Exception("SidneyHousing: kit model missing: " + path);
            // the json's offline measurement (Tools: FBX read), used wherever the mesh can't be read
            var porch = d.D("porch");
            var deck = F(porch.L("deck"));                                        // x0 x1 z0 z1 top
            var steps = porch.L("steps").Cast<List<object>>().Select(F).ToList();
            var body = F(d.L("body")); var all = F(d.L("bounds"));                // x0 x1 z0 z1 top
            t.bodyMin = new Vector3(body[0], 0, body[2]); t.bodyMax = new Vector3(body[1], body[4], body[3]);
            t.boundsMin = new Vector3(all[0], 0, all[2]); t.boundsMax = new Vector3(all[1], all[4], all[3]);
            var door = SidneyJson.ToV2(d.L("doorLocal"));
            string how = "json";
            try
            {
                var mf = t.prefab.GetComponentInChildren<MeshFilter>(); var mr = mf ? mf.GetComponent<MeshRenderer>() : null; var mesh = mf ? mf.sharedMesh : null;
                if (!mesh || !mr) throw new Exception("no mesh");
                var toModel = t.prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var b = Xform(mesh.bounds, toModel);
                t.boundsMin = new Vector3(b.min.x, 0, b.min.z); t.boundsMax = new Vector3(b.max.x, b.max.y, b.max.z);
                var mats = mr.sharedMaterials;
                int Find(string n) { for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++) if (mats[i] && mats[i].name.StartsWith(n)) return i; return -1; }
                int plaster = Find("M_Plaster"), glass = Find("M_ShopWindow");
                if (plaster >= 0)
                {
                    var pb = Xform(mesh.GetSubMesh(plaster).bounds, toModel);
                    t.bodyMin = new Vector3(pb.min.x, 0, pb.min.z); t.bodyMax = new Vector3(pb.max.x, Mathf.Min(pb.max.y, 4.2f), pb.max.z);
                }
                // the front door: its little arched window is the only M_ShopWindow on a kit cottage
                if (glass >= 0) { var gb = Xform(mesh.GetSubMesh(glass).bounds, toModel); door = new Vector2(gb.center.x, gb.max.z); how = "mesh(door)"; }
                // porch deck and steps: upward faces in front of the wall
                var v = mesh.vertices;
                if (v != null && v.Length > 0)
                {
                    var groups = new Dictionary<int, (Bounds b, float area)>();
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        var tri = mesh.GetTriangles(s);
                        for (int k = 0; k + 2 < tri.Length; k += 3)
                        {
                            Vector3 p0 = toModel.MultiplyPoint3x4(v[tri[k]]), p1 = toModel.MultiplyPoint3x4(v[tri[k + 1]]), p2 = toModel.MultiplyPoint3x4(v[tri[k + 2]]);
                            var n = Vector3.Cross(p1 - p0, p2 - p0); float area = n.magnitude * 0.5f;
                            if (area < 1e-4f || n.y / (2 * area) < 0.95f) continue;
                            var c = (p0 + p1 + p2) / 3f;
                            if (c.z < 0.02f || c.y < 0.05f || c.y > 0.75f) continue;
                            int key = Mathf.RoundToInt(c.y * 100);
                            var bb = new Bounds(p0, Vector3.zero); bb.Encapsulate(p1); bb.Encapsulate(p2);
                            if (groups.TryGetValue(key, out var g)) { g.b.Encapsulate(bb); g.area += area; groups[key] = g; } else groups[key] = (bb, area);
                        }
                    }
                    var deckG = groups.Where(kv => kv.Key >= 40 && kv.Key <= 62 && kv.Value.area > 1.5f).OrderByDescending(kv => kv.Value.area).Select(kv => kv.Value).FirstOrDefault();
                    if (deckG.area > 0)
                    {
                        float top = deckG.b.max.y;
                        var stepsG = groups.Where(kv => kv.Key > 5 && kv.Key < top * 100 - 5 && kv.Value.area > 0.2f && kv.Value.b.min.z >= deckG.b.max.z - 0.1f)
                                           .OrderByDescending(kv => kv.Key).Select(kv => kv.Value).ToList();
                        deck = new[] { deckG.b.min.x, deckG.b.max.x, deckG.b.min.z, deckG.b.max.z, top };
                        if (stepsG.Count > 0) steps = stepsG.Select(sg => new[] { sg.b.min.x, sg.b.max.x, sg.b.min.z, sg.b.max.z, sg.b.max.y }).ToList();
                        how += "+mesh(porch, " + stepsG.Count + " steps)";
                        t.measured = true;
                    }
                }
            }
            catch (Exception e) { how += " (mesh not read: " + e.Message + ")"; }
            // the door must open onto the porch
            bool onPorch = door.x > deck[0] + 0.3f && door.x < deck[1] - 0.3f && Mathf.Abs(door.y) < 0.35f;
            if (!onPorch)
            {
                var j = SidneyJson.ToV2(d.L("doorLocal"));
                Report.Add("  WARNING " + t.id + ": measured door " + door.ToString("F2") + " is not on the porch " + deck[0].ToString("F2") + ".." + deck[1].ToString("F2") + "; using " + j.ToString("F2"));
                door = j;
            }
            t.doorLocal = door;
            Colliders(t, deck, steps, (d.L("extra") ?? new List<object>()).Cast<List<object>>().Select(F).ToList());
            Report.Add("type " + t.id + " (" + d.S("prefab") + ", " + t.price + " coins) from " + how + ": door " + t.doorLocal.ToString("F2") + ", body " + t.bodyMin.ToString("F2") + ".." + t.bodyMax.ToString("F2")
                + ", whole " + t.boundsMin.ToString("F2") + ".." + t.boundsMax.ToString("F2") + ", deck " + string.Join("/", deck.Select(x => x.ToString("F2"))) + ", steps " + steps.Count + ", front " + t.stepsFront.ToString("F2"));
            return t;
        }

        static Bounds Xform(Bounds b, Matrix4x4 m)
        {
            var r = new Bounds(m.MultiplyPoint3x4(b.min), Vector3.zero);
            for (int i = 0; i < 8; i++) r.Encapsulate(m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z)));
            return r;
        }

        /// <summary>Walls, porch deck, each step and the two porch posts as plain boxes (the render mesh would
        /// snag on every timber), and the navmesh obstacle over walls, porch and steps.  "extra" boxes in the type's
        /// data (x0 x1 z0 z1 top: a back deck or a step behind the walls) are solid too and join the obstacle.</summary>
        static void Colliders(SidHouseType t, float[] deck, List<float[]> steps, List<float[]> extra)
        {
            t.colliders.Clear();
            var bm = t.bodyMin; var bx = t.bodyMax;
            if (t.parts.Count == 0) t.colliders.Add(new Bounds(new Vector3((bm.x + bx.x) / 2, 2.05f, (bm.z + bx.z) / 2), new Vector3(bx.x - bm.x + 0.12f, 4.1f, bx.z - bm.z + 0.12f)));
            for (int i = 0; i < t.parts.Count; i++)
            {
                if (!t.partSolid[i]) continue;              // (a hollow part, the garage: its walls come as "extra" boxes)
                var p = t.parts[i];
                t.colliders.Add(new Bounds(new Vector3((p.x + p.y) / 2, 2.05f, (p.z + p.w) / 2), new Vector3(p.y - p.x + 0.12f, 4.1f, p.w - p.z + 0.12f)));
            }
            float top = deck[4], dz1 = deck[3];
            t.deckTop = top; t.deckX = new Vector2(deck[0], deck[1]);
            t.colliders.Add(new Bounds(new Vector3((deck[0] + deck[1]) / 2, top / 2, dz1 / 2), new Vector3(deck[1] - deck[0], top, dz1)));
            float prev = dz1, sx0 = deck[0], sx1 = deck[1];
            var ordered = steps.OrderByDescending(s => s[4]).ToList();
            if (ordered.Count > 0) { sx0 = ordered.Min(s => s[0]); sx1 = ordered.Max(s => s[1]); }
            foreach (var s in ordered)
            {
                if (s[3] <= prev) continue;
                t.colliders.Add(new Bounds(new Vector3((s[0] + s[1]) / 2, s[4] / 2, (prev + s[3]) / 2), new Vector3(s[1] - s[0], s[4], s[3] - prev)));
                prev = s[3];
            }
            t.stepsX = new Vector2(sx0, sx1); t.stepsFront = prev;
            foreach (var px in new[] { deck[0] + 0.17f, deck[1] - 0.17f })
                t.colliders.Add(new Bounds(new Vector3(px, top + 1.3f, dz1 - 0.2f), new Vector3(0.3f, 2.6f, 0.3f)));
            t.obstacle = new Bounds(new Vector3((bm.x + bx.x) / 2, 1f, (bm.z + prev) / 2), new Vector3(bx.x - bm.x + 0.2f, 2f, prev - bm.z + 0.2f));
            foreach (var e in extra)
            {
                if (e == null || e.Length < 5) continue;
                var b = new Bounds(new Vector3((e[0] + e[1]) / 2, e[4] / 2, (e[2] + e[3]) / 2), new Vector3(e[1] - e[0], e[4], e[3] - e[2]));
                t.colliders.Add(b);
                var ob = t.obstacle; ob.Encapsulate(new Vector3(b.min.x - 0.1f, ob.min.y, b.min.z - 0.1f)); ob.Encapsulate(new Vector3(b.max.x + 0.1f, ob.max.y, b.max.z + 0.1f)); t.obstacle = ob;
            }
        }

        /// <summary>Every interior plan's starter furniture: "starter" for the shared cottage plan, and each entry of
        /// "interiors" (id = the plan's kind) for its own plan, checked against that plan's rooms and doorways.</summary>
        static List<SidStarterPiece> Starter(Dictionary<string, object> data)
        {
            var list = Starter(data.L("starter"), "", Template.Rooms, Template.KeepClear);
            foreach (var plan in (data.L("interiors") ?? new List<object>()).Cast<Dictionary<string, object>>())
            {
                string kind = plan.S("id");
                if (kind == HouseOne.Kind)
                {
                    list.AddRange(Starter(plan.L("starter"), kind, HouseOne.Rooms, HouseOne.KeepClear));
                    // where essentials brought from another house go (House 1 itself starts without them)
                    list.AddRange(Starter(plan.L("spots"), kind, HouseOne.Rooms, HouseOne.KeepClear, true));
                }
                else if (kind == HouseTwo.Kind)
                {
                    list.AddRange(Starter(plan.L("starter"), kind, HouseTwo.Rooms, HouseTwo.KeepClear));
                    list.AddRange(Starter(plan.L("spots"), kind, HouseTwo.Rooms, HouseTwo.KeepClear, true));
                }
                else Report.Add("  starter: no interior plan '" + kind + "' (skipped)");
            }
            return list;
        }

        static List<SidStarterPiece> Starter(List<object> source, string interior, Rect[] rooms, Rect[] keepClear, bool spotOnly = false)
        {
            var list = new List<SidStarterPiece>();
            var catalog = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Resources/sidney_catalog.json"));
            var ids = new HashSet<string>(catalog.L("items").Cast<Dictionary<string, object>>().Select(i => i.S("id")));
            var boxes = new List<(SidStarterPiece p, Bounds b)>();
            string tag = string.IsNullOrEmpty(interior) ? "" : " (" + interior + ")";
            foreach (var o in (source ?? new List<object>()).Cast<Dictionary<string, object>>())
            {
                var p = new SidStarterPiece { item = o.S("item"), mount = o.S("mount", "floor"), x = o.F("x"), y = o.F("y"), z = o.F("z"), yaw = o.F("yaw"), interior = interior, spotOnly = spotOnly };
                if (!ids.Contains(p.item)) { Report.Add("  starter: skipped unknown item " + p.item); continue; }
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(PropDir + p.item + ".fbx");
                if (!pf) { Report.Add("  starter: no model for " + p.item); continue; }
                list.Add(p);
                // footprint in the interior frame, checked against the template's rooms and keep-clear areas
                var lb = new Bounds(Vector3.zero, Vector3.zero); bool any = false;
                foreach (var mf in pf.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue;
                    var b = Xform(mf.sharedMesh.bounds, pf.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix);
                    if (!any) { lb = b; any = true; } else lb.Encapsulate(b);
                }
                var fb = Xform(lb, Matrix4x4.TRS(new Vector3(p.x, p.y, p.z), Quaternion.Euler(0, p.yaw, 0), Vector3.one));
                var r = new Rect(fb.min.x, fb.min.z, fb.size.x, fb.size.z);
                if (p.mount != "wall" && !rooms.Any(rm => rm.xMin - 0.06f <= r.xMin && rm.xMax + 0.06f >= r.xMax && rm.yMin - 0.06f <= r.yMin && rm.yMax + 0.06f >= r.yMax))
                    Report.Add("  starter WARNING" + tag + ": " + p.item + " at " + p.x + "," + p.z + " is not inside a room");
                if (p.mount != "rug" && p.mount != "wall" && keepClear.Any(k => k.Overlaps(r)))
                    Report.Add("  starter WARNING" + tag + ": " + p.item + " at " + p.x + "," + p.z + " blocks a doorway or the hall");
                if (p.mount != "rug" && p.mount != "wall") boxes.Add((p, fb));
            }
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    var a = boxes[i].b; var b = boxes[j].b;
                    if (Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x) > 0.02f && Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z) > 0.02f)
                        Report.Add("  starter WARNING" + tag + ": " + boxes[i].p.item + " overlaps " + boxes[j].p.item);
                }
            Report.Add("starter layout" + tag + ": " + list.Count + " pieces checked against the template");
            return list;
        }

        // =====================================================================================================
        // plot validation against the real scene
        // =====================================================================================================
        class Surroundings
        {
            public readonly List<Bounds> rooms = new List<Bounds>();
            public readonly List<(Vector3 p, string what)> points = new List<(Vector3, string)>();
            public readonly List<Renderer> renderers = new List<Renderer>();
            public readonly List<(Bounds b, string name, Transform root)> buildings = new List<(Bounds, string, Transform)>();
            public readonly List<SidWalkerSpots> walkerSpots = new List<SidWalkerSpots>();
            public Surroundings()
            {
                foreach (var r in Object.FindObjectsByType<SidRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var b = new Bounds(r.transform.position, Vector3.zero); bool any = false;
                    foreach (var rr in r.GetComponentsInChildren<Renderer>(true)) { if (rr.bounds.size.sqrMagnitude < 1e-6f || rr.bounds.size.x > 60) continue; if (!any) { b = rr.bounds; any = true; } else b.Encapsulate(rr.bounds); }
                    rooms.Add(b);
                }
                foreach (var n in Object.FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (n.homeDoor != Vector3.zero) points.Add((n.homeDoor, "home door of " + n.name));
                foreach (var s in Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None)) points.Add((s.DoorPosition, "door of " + s.label));
                foreach (var it in Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (it.kind == SidKind.Door || it.kind == SidKind.Shop || it.kind == SidKind.Mailbox || it.kind == SidKind.Board || it.kind == SidKind.Taxi || it.kind == SidKind.Landmark)
                        if (it.transform.position.y > -5) points.Add((it.transform.position, it.kind + " " + it.label));
                foreach (var v in Object.FindObjectsByType<SidVehicle>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (v.playerCar) points.Add((v.transform.position, "your car"));
                var home = (SidneyTownBuilder.Layout ?? SidneyTownBuilder.LoadLayout())?.L("pois")?.Cast<Dictionary<string, object>>().FirstOrDefault(p => p.S("kind") == "home");
                // (the starter cottage was retired: SidneyCottageLot made its lot a plot)
                if (home != null && GameObject.Find("Sidney_Home")) { points.Add((home.V3("center"), "your cottage")); points.Add((home.V3("pos"), "your cottage door")); }
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (t.name != "Hazel's seaside cottage" && !t.name.StartsWith("cozy_")) continue;
                    var b = new Bounds(t.position, Vector3.zero); bool any = false;
                    foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                    if (any && b.min.y > -5) buildings.Add((b, t.name, t));
                }
                walkerSpots.AddRange(Object.FindObjectsByType<SidWalkerSpots>(FindObjectsInactive.Include, FindObjectsSortMode.None));
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (r.bounds.min.y > -5) renderers.Add(r);
            }
        }

        static bool IsGround(Collider c) => SidHouseGrounding.IsGround(c);
        static float Ground(Vector3 p, out bool found)
        {
            found = SidHouseGrounding.TryHeight(p, out float y);
            return found ? y : .15f;
        }

        // ------------------------------------------------------------------------------- garden gate
        const string GateDir = "Assets/Sidney/Town/Generated/HousingGates";
        /// <summary>The old town's garden fences are part of the merged Ground_/Buildings_ chunk meshes (and their mesh
        /// colliders), so an empty lot was sealed off from the pavement.  Cut a real opening where the plot's path meets the
        /// street: triangles are clipped exactly against an upright box over the front edge (everything outside it is kept,
        /// with interpolated vertices), from 6 cm above the (flat, measured) lawn to 2.6 m, so the lawn itself is never cut,
        /// and the chunk's collider follows the new mesh.
        /// Idempotent: a second run clips the already opened mesh again and changes nothing.</summary>
        static void CutGate(SidHousePlot plot, List<SidHouseType> types)
        {
            var fit = types.Where(t => plot.types.Contains(t.id)).ToList();
            if (fit.Count == 0) return;
            float px0 = fit.Min(t => -t.BodyCentreX + t.StepsCentreX) - 0.95f, px1 = fit.Max(t => -t.BodyCentreX + t.StepsCentreX) + 0.95f;
            var gate = new GateBox
            {
                origin = new Vector3(plot.center.x, 0, plot.center.y), rot = plot.Rotation,
                min = new Vector3(px0, plot.groundY + 0.06f, plot.size.y / 2 - 1.6f), max = new Vector3(px1, plot.groundY + 2.6f, plot.size.y / 2 + 0.9f),
            };
            var town = GameObject.Find("Sidney (town)");
            var chunks = town ? town.transform.Find("Town chunks") : null;
            if (!chunks) { Report.Add("  " + plot.id + ": WARNING no town chunks found, garden gate not cut"); return; }
            Directory.CreateDirectory(GateDir);
            int removedTris = 0, meshes = 0; Material fenceMat = null; float fenceZ = 0, fenceTop = 0; int fenceN = 0;
            var whiteBoundaries = town.transform.Find("White residential boundaries");
            var gateMeshes = chunks.GetComponentsInChildren<MeshFilter>(true).Concat(whiteBoundaries ? whiteBoundaries.GetComponentsInChildren<MeshFilter>(true) : new MeshFilter[0]);
            foreach (var mf in gateMeshes)
            {
                // garden fences and walls live in the Ground_ chunks (with the lawns), some in Buildings_/Details_
                if (!mf.name.StartsWith("Buildings_") && !mf.name.StartsWith("Details_") && !mf.name.StartsWith("Ground_")) continue;
                var src = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                if (!src || !src.isReadable || !mr || !gate.Touches(mr.bounds)) continue;
                var dst = gate.Cut(src, mf.transform.localToWorldMatrix, out int gone, out var cutStats);
                if (gone == 0) { Object.DestroyImmediate(dst); continue; }
                if (cutStats.n > 0)
                {
                    fenceZ += cutStats.zSum; fenceN += cutStats.n; fenceTop = Mathf.Max(fenceTop, cutStats.top);
                    if (!fenceMat && cutStats.sub >= 0 && cutStats.sub < mr.sharedMaterials.Length) fenceMat = mr.sharedMaterials[cutStats.sub];
                }
                string baseName = src.name.EndsWith("_gate") ? src.name : src.name + "_gate";
                dst.name = baseName;
                string path = GateDir + "/" + baseName + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(dst, path);
                var mc = mf.GetComponent<MeshCollider>();
                if (mc) mc.sharedMesh = dst;          // the chunk collider may still hold the pre-repair mesh: it gets the opening too
                mf.sharedMesh = dst;
                removedTris += gone; meshes++;
            }
            // low layout boxes (garden walls, fence runs) across the opening are split either side of it
            int split = 0; var colliders = town.transform.Find("Colliders");
            if (colliders)
                foreach (var bc in colliders.GetComponentsInChildren<BoxCollider>(true).ToList())
                {
                    var b = bc.bounds; if (b.size.y > 3.5f || !gate.Touches(b)) continue;
                    int k = Mathf.Abs(bc.size.x * bc.transform.lossyScale.x) >= Mathf.Abs(bc.size.z * bc.transform.lossyScale.z) ? 0 : 2;
                    float g0 = float.MaxValue, g1 = float.MinValue;
                    foreach (var w in gate.Corners()) { var l = bc.transform.InverseTransformPoint(w); g0 = Mathf.Min(g0, l[k]); g1 = Mathf.Max(g1, l[k]); }
                    float b0 = bc.center[k] - bc.size[k] / 2, b1 = bc.center[k] + bc.size[k] / 2;
                    if (g1 <= b0 || g0 >= b1) continue;
                    foreach (var (a0, a1) in new[] { (b0, Mathf.Min(g0, b1)), (Mathf.Max(g1, b0), b1) })
                    {
                        if (a1 - a0 < 0.05f) continue;
                        var piece = bc.gameObject.AddComponent<BoxCollider>();
                        var c = bc.center; c[k] = (a0 + a1) / 2; var s = bc.size; s[k] = a1 - a0;
                        piece.center = c; piece.size = s; piece.isTrigger = bc.isTrigger; piece.sharedMaterial = bc.sharedMaterial;
                    }
                    Object.DestroyImmediate(bc); split++;
                }
            // remember the fence line: a later install finds the opening already cut and must still put the posts back
            string note = GateDir + "/" + plot.id + "-gate.txt";
            if (fenceN > 0) File.WriteAllText(note, (fenceZ / fenceN).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " " + fenceTop.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " " + (fenceMat ? AssetDatabase.GetAssetPath(fenceMat) : ""));
            else if (File.Exists(note))
            {
                var parts = File.ReadAllText(note).Trim().Split(new[] { ' ' }, 3);
                fenceZ = float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture); fenceTop = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture); fenceN = 1;
                if (parts.Length > 2 && parts[2].Length > 0) fenceMat = AssetDatabase.LoadAssetAtPath<Material>(parts[2]);
            }
            Report.Add("  " + plot.id + " " + plot.label + ": garden gate " + (px1 - px0).ToString("F1") + " m wide cut in " + meshes + " chunk meshes (" + removedTris + " triangles), " + split + " fence boxes split; low white boundary installed separately");
        }

        /// <summary>An upright box in a plot's frame (x right, z towards the street, y absolute) and the exact clipping
        /// of meshes against it (keep what lies outside).</summary>
        internal sealed class GateBox
        {
            public Vector3 origin, min, max; public Quaternion rot;
            Vector3 Local(Vector3 w) { var l = Quaternion.Inverse(rot) * (w - origin); l.y = w.y; return l; }
            public IEnumerable<Vector3> Corners()
            {
                for (int i = 0; i < 8; i++)
                {
                    var l = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                    var w = origin + rot * new Vector3(l.x, 0, l.z); w.y = l.y; yield return w;
                }
            }
            public bool Touches(Bounds b)
            {
                var g = new Bounds(Corners().First(), Vector3.zero); foreach (var c in Corners()) g.Encapsulate(c);
                return g.Intersects(b);
            }
            // signed distance outside plane k of the box (> 0 = outside): 0 -x, 1 +x, 2 -y, 3 +y, 4 -z, 5 +z
            float D(Vector3 l, int k)
            {
                switch (k) { case 0: return min.x - l.x; case 1: return l.x - max.x; case 2: return min.y - l.y; case 3: return l.y - max.y; case 4: return min.z - l.z; default: return l.z - max.z; }
            }
            struct V { public Vector3 p, w, n; public Vector4 t; public Color c; public Vector4[] u; }
            static V Lerp(V a, V b, float f)
            {
                var v = new V { p = Vector3.Lerp(a.p, b.p, f), w = Vector3.Lerp(a.w, b.w, f), n = Vector3.Lerp(a.n, b.n, f).normalized, t = Vector4.Lerp(a.t, b.t, f), c = Color.Lerp(a.c, b.c, f), u = new Vector4[4] };
                for (int k = 0; k < 4; k++) v.u[k] = Vector4.Lerp(a.u[k], b.u[k], f);
                return v;
            }
            public struct Stats { public float zSum, top; public int n, sub; }
            public Mesh Cut(Mesh src, Matrix4x4 l2w, out int removed, out Stats stats, Func<int, bool> includeSubmesh = null)
            {
                removed = 0; stats = new Stats { sub = -1 }; var perSub = new Dictionary<int, int>();
                var pos = src.vertices; var nrm = src.normals; var tan = src.tangents; var col = src.colors;
                int n0 = pos.Length; bool hn = nrm.Length == n0, ht = tan.Length == n0, hc = col.Length == n0;
                var uvs = new List<Vector4>[4];
                for (int k = 0; k < 4; k++) { var l = new List<Vector4>(); src.GetUVs(k, l); uvs[k] = l.Count == n0 ? l : null; }
                var outP = new List<Vector3>(pos); var outN = hn ? new List<Vector3>(nrm) : null; var outT = ht ? new List<Vector4>(tan) : null;
                var outC = hc ? new List<Color>(col) : null; var outU = uvs.Select(l => l != null ? new List<Vector4>(l) : null).ToArray();
                V Get(int i)
                {
                    var v = new V { p = pos[i], w = Local(l2w.MultiplyPoint3x4(pos[i])), n = hn ? nrm[i] : Vector3.up, t = ht ? tan[i] : new Vector4(1, 0, 0, 1), c = hc ? col[i] : Color.white, u = new Vector4[4] };
                    for (int k = 0; k < 4; k++) if (uvs[k] != null) v.u[k] = uvs[k][i];
                    return v;
                }
                int Add(V v)
                {
                    outP.Add(v.p); outN?.Add(v.n); outT?.Add(v.t); outC?.Add(v.c);
                    for (int k = 0; k < 4; k++) outU[k]?.Add(v.u[k]);
                    return outP.Count - 1;
                }
                var subs = new List<List<int>>();
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var tri = src.GetTriangles(s); var keep = new List<int>(tri.Length);
                    if (includeSubmesh != null && !includeSubmesh(s)) { subs.Add(tri.ToList()); continue; }
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var poly = new List<V> { Get(tri[t]), Get(tri[t + 1]), Get(tri[t + 2]) };
                        // entirely beyond one face of the box: untouched
                        bool outside = false;
                        for (int k = 0; k < 6 && !outside; k++) if (D(poly[0].w, k) >= 0 && D(poly[1].w, k) >= 0 && D(poly[2].w, k) >= 0) outside = true;
                        if (outside) { keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]); continue; }
                        removed++;
                        foreach (var v in poly) { stats.zSum += v.w.z; stats.n++; stats.top = Mathf.Max(stats.top, Mathf.Min(v.w.y, max.y)); }
                        perSub[s] = perSub.TryGetValue(s, out int ps) ? ps + 1 : 1;
                        // peel off the parts outside each face in turn; what is left inside the box is dropped
                        var inside = poly;
                        for (int k = 0; k < 6 && inside.Count >= 3; k++)
                        {
                            var keepIn = new List<V>(); var outPart = new List<V>();
                            for (int i = 0; i < inside.Count; i++)
                            {
                                var a = inside[i]; var b = inside[(i + 1) % inside.Count];
                                float da = D(a.w, k), db = D(b.w, k);
                                if (da <= 0) keepIn.Add(a); else outPart.Add(a);
                                if ((da <= 0) != (db <= 0)) { var x = Lerp(a, b, da / (da - db)); keepIn.Add(x); outPart.Add(x); }
                            }
                            if (outPart.Count >= 3)
                                for (int i = 1; i + 1 < outPart.Count; i++)
                                {
                                    if (Vector3.Cross(outPart[i].p - outPart[0].p, outPart[i + 1].p - outPart[0].p).sqrMagnitude < 1e-12f) continue;
                                    keep.Add(Add(outPart[0])); keep.Add(Add(outPart[i])); keep.Add(Add(outPart[i + 1]));
                                }
                            inside = keepIn;
                        }
                    }
                    subs.Add(keep);
                }
                var dst = Object.Instantiate(src);
                dst.Clear();
                if (outP.Count > 65535) dst.indexFormat = IndexFormat.UInt32;
                dst.SetVertices(outP); if (outN != null) dst.SetNormals(outN); if (outT != null) dst.SetTangents(outT); if (outC != null) dst.SetColors(outC);
                for (int k = 0; k < 4; k++) if (outU[k] != null) dst.SetUVs(k, outU[k]);
                dst.subMeshCount = subs.Count;
                for (int s = 0; s < subs.Count; s++) dst.SetTriangles(subs[s], s);
                dst.RecalculateBounds();
                if (perSub.Count > 0) stats.sub = perSub.OrderByDescending(kv => kv.Value).First().Key;
                return dst;
            }
        }

        static readonly string[] SoftWords = { "picnic", "bench", "planter", "shrub", "bush", "flower", "hedge", "birdbath", "bin", "crate", "barrel", "tuft", "grass", "clump", "rock", "boulder", "pebble", "mushroom", "fern", "stump", "a_board", "pot" };
        static readonly string[] HardWords = { "tree", "lamp", "light", "sign", "mailbox", "car", "fence", "wall", "house", "cottage", "shop", "apartment", "ground", "surface", "land", "boat" };
        /// <summary>The prop a collider or renderer belongs to, if it is a small soft prop we may clear away.</summary>
        static GameObject SoftProp(GameObject go, SidHousePlot plot)
        {
            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(go) ?? go;
            var n = root.name.ToLowerInvariant();
            // a yard tree planted by the garden dressing on an empty lot is decoration, not structure:
            // it may make way for the house (street trees and park trees stay)
            bool yardTree = n.Contains("tree") && (root.GetComponentsInParent<Transform>(true).Any(p => p.name == "Garden dressing") || n.StartsWith("garden_tree", StringComparison.Ordinal));
            if (HardWords.Any(n.Contains) && !yardTree) return null;
            bool soft = yardTree || SoftWords.Any(n.Contains) || root.layer == SidPerf.DetailLayer;
            if (!soft || root.GetComponentInParent<SidRoom>(true) || root.GetComponent<SidHousing>() || root.GetComponentInChildren<SidNPC>(true)) return null;
            var b = new Bounds(root.transform.position, Vector3.zero); bool any = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            if (!any) return null;
            if (plot != null && plot.Contains(root.transform.position, .5f) && (yardTree || n.StartsWith("flowerbed", StringComparison.Ordinal)))
                return b.size.x < 18 && b.size.z < 18 && b.size.y < 16 ? root : null;
            return yardTree ? (b.size.x < 10 && b.size.z < 10 && b.size.y < 14 ? root : null)
                            : (b.size.x < 6 && b.size.z < 6 && b.size.y < 4 ? root : null);
        }

        /// <summary>Oriented box of a house (or its path) in world space, for overlap queries.</summary>
        static (Vector3 c, Vector3 half, Quaternion q) HouseBox(SidHousePlot plot, SidHouseType t, float y, float grow)
        {
            var o = plot.HousePosition(t, y); var q = plot.Rotation;
            var lc = new Vector3((t.boundsMin.x + t.boundsMax.x) / 2, 0, (t.boundsMin.z + t.boundsMax.z) / 2);
            float h0 = 0.15f, h1 = Mathf.Min(6f, t.boundsMax.y);
            return (o + q * lc + Vector3.up * (h0 + h1) / 2, new Vector3((t.boundsMax.x - t.boundsMin.x) / 2 + grow, (h1 - h0) / 2, (t.boundsMax.z - t.boundsMin.z) / 2 + grow), q);
        }
        static (Vector3 c, Vector3 half, Quaternion q) PathBox(SidHousePlot plot, SidHouseType t, float y)
        {
            float z0 = plot.FrontZ(t) + t.stepsFront, z1 = plot.size.y / 2 + 0.2f;
            float mid = (z0 + z1) / 2;
            var c = plot.World(-t.BodyCentreX + t.StepsCentreX, mid, y + 1.1f);
            return (c, new Vector3(0.7f, 0.95f, Mathf.Max(0.1f, (z1 - z0) / 2)), plot.Rotation);
        }

        static bool CheckPlot(SidHousePlot plot, List<SidHouseType> types, Surroundings world)
        {
            string tag = "  " + plot.id + " " + plot.label + ": ";
            // ground under the lot, and how flat it is
            var hs = new List<float>();
            for (int i = 0; i <= 6; i++)
                for (int j = 0; j <= 6; j++)
                {
                    var p = plot.World((i / 6f - 0.5f) * plot.size.x, (j / 6f - 0.5f) * plot.size.y);
                    float g = Ground(p, out bool found);
                    if (!found) { Report.Add(tag + "DROPPED: no ground at " + p.ToString("F1")); return false; }
                    hs.Add(g);
                }
            hs.Sort();
            plot.groundY = hs[hs.Count / 2];
            float slope = hs[hs.Count - 1] - hs[0];
            if (slope > 0.45f) { Report.Add(tag + "DROPPED: the lawn rises " + slope.ToString("F2") + " m across the lot"); return false; }
            // roads and pavement
            if (!SidneySurface.Load()) Report.Add(tag + "(surface plan missing: road check skipped)");
            else
            {
                int pave = 0;
                for (float x = -plot.size.x / 2; x <= plot.size.x / 2 + 0.01f; x += 0.5f)
                    for (float z = -plot.size.y / 2; z <= plot.size.y / 2 + 0.01f; z += 0.5f)
                    {
                        var p = plot.World(x, z);
                        if (SidneySurface.IsRoad(p)) { Report.Add(tag + "DROPPED: road at " + p.ToString("F1")); return false; }
                        if (SidneySurface.ClassAt(p) == SidneySurface.Pave) pave++;
                    }
                if (pave > 0) Report.Add(tag + "note: " + pave + " pavement cells inside the lot edge");
            }
            // things that must stay reachable: home doors, shop doors, the cottage, the car...
            foreach (var (p, what) in world.points)
                if (plot.Contains(p, 1.2f)) { Report.Add(tag + "DROPPED: " + what + " is on the lot (" + p.ToString("F1") + ")"); return false; }
            // which cottages fit, and is anything solid in the way?
            var softFound = new HashSet<GameObject>();
            foreach (var t in types)
            {
                if (!plot.Fits(t)) { Report.Add(tag + t.id + " does not fit (" + t.Width.ToString("F1") + " m wide, " + (t.PorchDepth + t.BackDepth).ToString("F1") + " m deep)"); continue; }
                string why = null;
                foreach (var (c, half, q) in new[] { HouseBox(plot, t, plot.groundY, 0.1f), PathBox(plot, t, plot.groundY) })
                    foreach (var col in Physics.OverlapBox(c, half, q, ~(1 << 4), QueryTriggerInteraction.Ignore))
                    {
                        if (IsGround(col) || col is CharacterController || col.GetComponentInParent<SidNPC>() || col.GetComponentInParent<SidWalker>() || col.GetComponentInParent<SidExtra>() || col.GetComponentInParent<SidVehicle>() && !col.GetComponentInParent<SidVehicle>().playerCar) continue;
                        var soft = SoftProp(col.gameObject, plot);
                        if (soft) { softFound.Add(soft); continue; }
                        why = col.name + (col.transform.parent ? " (" + col.transform.parent.name + ")" : "");
                        break;
                    }
                // neighbours' roofs overhang their walls: the eaves must not touch
                if (why == null)
                {
                    var hb = HouseBox(plot, t, plot.groundY, 0f);
                    var mine = new Bounds(hb.c, Vector3.zero);
                    foreach (var sx in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f }) mine.Encapsulate(hb.c + hb.q * new Vector3(sx * hb.half.x, 0, sz * hb.half.z));
                    mine.size = new Vector3(mine.size.x, 10, mine.size.z);
                    foreach (var (b, name, building) in world.buildings)
                    {
                        if (plot.existingHouse && (building == plot.existingHouse.transform || building.IsChildOf(plot.existingHouse.transform))) continue;
                        float ox = Mathf.Min(mine.max.x, b.max.x) - Mathf.Max(mine.min.x, b.min.x), oz = Mathf.Min(mine.max.z, b.max.z) - Mathf.Max(mine.min.z, b.min.z);
                        if (ox > 0.05f && oz > 0.05f) { why = "the roof would touch " + name; break; }
                    }
                }
                if (why != null) { Report.Add(tag + t.id + " blocked by " + why); continue; }
                plot.types.Add(t.id);
            }
            if (plot.types.Count == 0) { Report.Add(tag + "DROPPED: no house fits"); return false; }
            // offer a cottage that differs from the next-door houses first
            var near = world.buildings.Where(b => Vector2.Distance(new Vector2(b.b.center.x, b.b.center.z), plot.center) < 20).Select(b => b.name).ToList();
            plot.types = plot.types.OrderBy(id => near.Any(n => n.StartsWith(types.First(t => t.id == id).prefab.name)) ? 1 : 0).ToList();
            // clear soft props where a house or its path would stand, plus tufts and flowers poking through the porch
            var zone = types.Where(t => plot.types.Contains(t.id)).SelectMany(t => new[] { HouseBox(plot, t, plot.groundY, 0.4f), PathBox(plot, t, plot.groundY) }).ToList();
            bool InZone(Vector3 p) => zone.Any(z => { var l = Quaternion.Inverse(z.q) * (p - z.c); return Mathf.Abs(l.x) <= z.half.x && Mathf.Abs(l.z) <= z.half.z; });
            foreach (var r in world.renderers)
            {
                if (!r || !plot.Contains(r.bounds.center, 0.5f) || !InZone(r.bounds.center)) continue;
                var soft = SoftProp(r.gameObject, plot); if (soft) softFound.Add(soft);
            }
            int removed = 0;
            foreach (var go in softFound)
            {
                if (!go) continue;
                if (plot.buildOnlyYard.Contains(go)) continue;
                var b = new Bounds(go.transform.position, Vector3.zero); foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                if (!InZone(b.center) && !InZone(go.transform.position)) continue;
                Report.Add(tag + "cleared " + go.name + " at " + go.transform.position.ToString("F1"));
                if (plot.existingHouse) { plot.existingYard.Add(go); go.SetActive(false); }
                else Object.DestroyImmediate(go);
                removed++;
            }
            // strollers' favourite spots on the lot move to the pavement in front of it
            foreach (var ws in world.walkerSpots)
            {
                if (ws.spots == null) continue;
                for (int i = 0; i < ws.spots.Length; i++)
                    if (plot.Contains(ws.spots[i], 0.5f))
                    {
                        var to = plot.World(0, plot.size.y / 2 + 1.2f); to.y = Ground(to, out _);
                        Report.Add(tag + "walker spot " + ws.spots[i].ToString("F1") + " moved to " + to.ToString("F1"));
                        ws.spots[i] = to; EditorUtility.SetDirty(ws);
                    }
            }
            Physics.SyncTransforms();
            Report.Add(tag + "OK ground " + plot.groundY.ToString("F2") + " (±" + (slope / 2).ToString("F2") + "), houses " + string.Join("/", plot.types) + (removed > 0 ? ", " + removed + " props cleared" : ""));
            Shots.Add("housing_" + plot.id + "_lot 11 " + V(plot.World(-7f, plot.size.y / 2 + 10f, plot.groundY + 6f)) + " " + V(plot.World(0, 0, plot.groundY + 1.5f)) + " 50");
            Shots.Add("dump housing_" + plot.id + " " + V(plot.World(0, 0, plot.groundY + 1f)) + " " + (Mathf.Max(plot.size.x, plot.size.y) * 0.75f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            return true;
        }
        static string V(Vector3 p) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F2} {1:F2} {2:F2}", p.x, p.y, p.z);

        static Bounds RoomVolume(SidHousePlot plot, float y)
        {
            var b = new Bounds(new Vector3(plot.center.x, y + Template.H / 2, plot.center.y), Vector3.zero);
            var q = Quaternion.Euler(0, plot.yaw + 180, 0);
            foreach (var sx in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
                    b.Encapsulate(new Vector3(plot.center.x, y, plot.center.y) + q * new Vector3(sx * (Template.HW + Template.Garden + 0.2f), 0, sz * (Template.HD + Template.Garden + 0.2f)));
            b.size = new Vector3(b.size.x, Template.H + 1.2f, b.size.z);
            return b;
        }
        /// <summary>The interior's floor height below the town: −46 if that is clear of every other room.</summary>
        static float RoomY(SidHousePlot plot, List<Bounds> rooms, List<Bounds> mine)
        {
            foreach (var y in new[] { -46f, -50f, -42f, -54f, -38f, -58f + Template.H })
            {
                var v = RoomVolume(plot, y);
                if (!rooms.Concat(mine).Any(r => r.Intersects(v))) return y;
            }
            return float.NaN;
        }

        // =====================================================================================================
        // the interior: one template, built once as shared meshes, placed under every plot
        // =====================================================================================================
        /// <summary>One mesh of an interior plan.  rooms: the rooms it belongs to in a plan shown room by room (bit i =
        /// the plan's room i; all bits = always drawn).</summary>
        class Piece { public string name; public Mesh mesh; public Material mat; public bool shadows, ceiling, wall; public Vector3 inward; public int rooms = ~0; }

        static class Template
        {
            // v1 (SidHouseInterior): 0.6 m wider on every side than the first 9.6 x 8.4 m template, so a body fits
            // between the bedroom's dresser and bed; the garden shrinks to match and the room volume below the
            // lot (RoomY) stays the same
            public const float HW = 5.4f, HD = 4.8f, H = 2.8f, T = 0.15f, PT = 0.12f;
            public const float Garden = 5.4f;     // lawn round the walls: what the dollhouse camera sees past the cut-away walls
            public const float PAz = 0.8f, PBx = 1.4f;                    // partition A (bedroom front) z, partition B (bedroom side) x
            public const float ArchX0 = 2.75f, ArchX1 = 3.65f;            // the open doorway in partition A, living room to bedroom
            public static readonly Rect[] Rooms = { new Rect(-HW, -HD, 2 * HW, PAz - PT / 2 + HD), new Rect(-HW, PAz - PT / 2, PBx - PT / 2 + HW, HD - PAz + PT / 2), new Rect(PBx + PT / 2, PAz + PT / 2, HW - PBx - PT / 2, HD - PAz - PT / 2) };
            public static readonly string[] RoomNames = { "Living room", "Kitchen", "Bedroom" };
            // nothing stands in front of the doors or in the hall from the front door to the kitchen and the bedroom
            public static readonly Rect[] KeepClear = { new Rect(-0.9f, -HD, 1.8f, 1.4f), new Rect(-0.45f, -HD + 1.4f, 0.9f, HD + 0.1f), new Rect(-0.45f, -1.35f, ArchX1 + 0.45f, 0.9f),
                new Rect(ArchX0 - 0.15f, -0.45f, 1.2f, 1.19f), new Rect(ArchX0 - 0.1f, 0.86f, 1.1f, 1.15f) };
            public static readonly Vector3 Arrive = new Vector3(0, 0.05f, -HD + 1.45f);       // a step in from the door, facing the room
            public static readonly Vector3 ExitDoor = new Vector3(0, 1.0f, -HD + 0.45f);
            public static readonly Vector3[] Lamps = { new Vector3(-3.15f, 0, -1.4f), new Vector3(-2.5f, 0, 1.9f), new Vector3(3.7f, 0, -3.0f), new Vector3(3.75f, 0, 2.0f) };
            public static readonly float[] Beams = { -3.2f, PAz, 3.2f };

            public static readonly Color Plaster = H("#F4E7D3"), PlasterBed = H("#F3E0DA"), Wainscot = H("#A9C2A4"), WainscotBed = H("#B9C8DC"),
                Trim = H("#FFF8EE"), Ceiling = H("#FBF6EE"), Beam = H("#C49A6C"), Floor = H("#C99A68"), FloorLine = H("#B08154"),
                Door = H("#9A6440"), Iron = H("#3B3B44"), Brass = H("#D9B45A"), Rod = H("#6B5440");

            // windows: (wall, centre along the wall from its start, width); all 1.05 to 2.25 m high
            public const float WinBottom = 1.05f, WinTop = 2.25f, DoorTop = 2.2f, ArchTop = 2.15f;

            /// <summary>A straight wall: inner face from a along u, the room on the side of n; the slab runs back
            /// from the face by thick (outer walls) or is centred on the line (partitions, trimmed on both faces).</summary>
            public class Wall
            {
                public string name; public Vector2 a, u, n; public float len, thick; public bool partition;
                public List<(float s0, float s1, float y0, float y1, int kind)> gaps = new List<(float, float, float, float, int)>();   // kind 0 door, 1 window, 2 open doorway
                public List<Color> curtains = new List<Color>();
                public Vector3 P(float s, float y, float w) { var p = a + u * s - n * w; return new Vector3(p.x, y, p.y); }
                public Vector3 Size(float ds, float dy, float dw) => new Vector3(Mathf.Abs(u.x) * ds + Mathf.Abs(n.x) * dw, dy, Mathf.Abs(u.y) * ds + Mathf.Abs(n.y) * dw);
                public void Box(SidneyPolish.MB mb, float s0, float s1, float y0, float y1, float w0, float w1, Color c)
                {
                    if (s1 - s0 < 0.001f || y1 - y0 < 0.001f || Mathf.Abs(w1 - w0) < 0.0005f) return;
                    mb.Box(P((s0 + s1) / 2, (y0 + y1) / 2, (w0 + w1) / 2), Size(s1 - s0, y1 - y0, Mathf.Abs(w1 - w0)), c);
                }
            }

            static bool Bedroom(Vector2 p) => p.x > PBx && p.y > PAz;
            static Vector2 Face(Wall w, float s, int side) => w.a + w.u * s + w.n * (side == 0 ? 0.05f : -(w.thick + 0.05f));

            public static List<Wall> Walls()
            {
                var front = new Wall { name = "Front", a = new Vector2(-HW, -HD), u = Vector2.right, n = Vector2.up, len = 2 * HW, thick = T };
                front.gaps.Add((HW - 0.6f, HW + 0.6f, 0, DoorTop, 0));
                front.gaps.Add((HW - 3.5f - 0.6f, HW - 3.5f + 0.6f, WinBottom, WinTop, 1)); front.curtains.Add(H("#EBB59F"));
                front.gaps.Add((HW + 3.5f - 0.6f, HW + 3.5f + 0.6f, WinBottom, WinTop, 1)); front.curtains.Add(H("#A9C49B"));
                var back = new Wall { name = "Back", a = new Vector2(-HW, HD), u = Vector2.right, n = Vector2.down, len = 2 * HW, thick = T };
                back.gaps.Add((HW - 0.2f - 0.6f, HW - 0.2f + 0.6f, WinBottom, WinTop, 1)); back.curtains.Add(H("#F2DC9A"));
                var left = new Wall { name = "Left", a = new Vector2(-HW, -HD), u = Vector2.up, n = Vector2.right, len = 2 * HD, thick = T };
                left.gaps.Add((HD + 2.9f - 0.6f, HD + 2.9f + 0.6f, WinBottom, WinTop, 1)); left.curtains.Add(H("#F2DC9A"));
                var right = new Wall { name = "Right", a = new Vector2(HW, -HD), u = Vector2.up, n = Vector2.left, len = 2 * HD, thick = T };
                right.gaps.Add((HD - 2.8f - 0.6f, HD - 2.8f + 0.6f, WinBottom, WinTop, 1)); right.curtains.Add(H("#A9C49B"));
                right.gaps.Add((HD + 3.2f - 0.6f, HD + 3.2f + 0.6f, WinBottom, WinTop, 1)); right.curtains.Add(H("#B9CFE6"));
                // partitions: the slab's living/kitchen face is the "inner" face; the other face is trimmed too
                var pa = new Wall { name = "Partition A", a = new Vector2(PBx - PT / 2, PAz - PT / 2), u = Vector2.right, n = Vector2.down, len = HW - PBx + PT / 2, thick = PT, partition = true };
                pa.gaps.Add((ArchX0 - (PBx - PT / 2), ArchX1 - (PBx - PT / 2), 0, ArchTop, 2));
                var pb = new Wall { name = "Partition B", a = new Vector2(PBx - PT / 2, PAz + PT / 2), u = Vector2.up, n = Vector2.left, len = HD - PAz - PT / 2, thick = PT, partition = true };
                return new List<Wall> { front, back, left, right, pa, pb };
            }

            static Color PlasterAt(Vector2 p) => Bedroom(p) ? PlasterBed : Plaster;
            static Color WainscotAt(Vector2 p) => Bedroom(p) ? WainscotBed : Wainscot;

            /// <summary>The cottage plan around these meshes: rooms, doorways, walls, collision, pendants, review shots.</summary>
            public static Plan ToPlan(List<Piece> pieces)
            {
                var p = new Plan { kind = SidPlotInterior.Cottage, houseType = "cottage", pieces = pieces, hw = HW, hd = HD, h = H,
                    rooms = Rooms, roomNames = RoomNames, keepClear = KeepClear, arrive = Arrive, exitDoor = ExitDoor, walls = Walls() };
                p.overhead.AddRange(Lamps.Select(l => new Bounds(new Vector3(l.x, H - 0.44f, l.z), new Vector3(0.56f, 0.88f, 0.56f))));
                p.overhead.AddRange(Beams.Select(z => new Bounds(new Vector3(0, H - 0.065f, z), new Vector3(2 * HW, 0.13f, 0.15f))));
                foreach (var l in Lamps) p.lights.Add((new Vector3(l.x, H - 0.85f, l.z), l.x > PBx && l.z > PAz ? 5f : 6f));
                p.solids.Add((new Vector3(0, H / 2, -HD - T / 2), new Vector3(2 * HW + 2 * T, H, T), "Wall"));
                p.solids.Add((new Vector3(0, H / 2, HD + T / 2), new Vector3(2 * HW + 2 * T, H, T), "Wall"));
                p.solids.Add((new Vector3(-HW - T / 2, H / 2, 0), new Vector3(T, H, 2 * HD), "Wall"));
                p.solids.Add((new Vector3(HW + T / 2, H / 2, 0), new Vector3(T, H, 2 * HD), "Wall"));
                float a0 = PBx - PT / 2, x0 = ArchX0, x1 = ArchX1;
                p.solids.Add((new Vector3((a0 + x0) / 2, H / 2, PAz), new Vector3(x0 - a0, H, PT), "Wall"));
                p.solids.Add((new Vector3((x1 + HW) / 2, H / 2, PAz), new Vector3(HW - x1, H, PT), "Wall"));
                p.solids.Add((new Vector3((x0 + x1) / 2, (ArchTop + H) / 2, PAz), new Vector3(x1 - x0, H - ArchTop, PT), "Wall"));
                p.solids.Add((new Vector3(PBx, H / 2, (PAz + HD) / 2), new Vector3(PT, H, HD - PAz), "Wall"));
                p.solids.Add((new Vector3(0, -0.06f, 0), new Vector3(2 * HW + 2 * T, 0.12f, 2 * HD + 2 * T), "Floor"));
                p.solids.Add((new Vector3(0, H + 0.06f, 0), new Vector3(2 * HW + 2 * T, 0.12f, 2 * HD + 2 * T), "Ceiling"));
                p.shots.Add(("living", new Vector3(3.9f, 1.6f, -3.8f), new Vector3(-2.6f, 0.8f, 0.6f)));
                p.shots.Add(("kitchen", new Vector3(0.3f, 1.6f, -1.0f), new Vector3(-2.6f, 1.0f, 3.6f)));
                p.shots.Add(("bedroom", new Vector3(3.2f, 1.6f, -0.6f), new Vector3(3.9f, 0.7f, 3.9f)));
                p.shots.Add(("door", new Vector3(-1.5f, 1.6f, 2.5f), new Vector3(0.3f, 1.1f, -4.2f)));
                return p;
            }

            /// <summary>Every shared mesh of the template (built once per install).</summary>
            public static List<Piece> Build()
            {
                var pieces = new List<Piece>();
                Piece Add(string name, SidneyPolish.MB mb, Material mat, bool shadows = true)
                {
                    if (mb.Count == 0) return null;
                    var m = mb.Build("Housing " + name); string path = GenDir + "/" + San(name) + ".asset";
                    AssetDatabase.CreateAsset(m, path);
                    var p = new Piece { name = name, mesh = m, mat = mat, shadows = shadows }; pieces.Add(p); return p;
                }
                foreach (var w in Walls())
                {
                    var body = new SidneyPolish.MB(); var trim = new SidneyPolish.MB(); var day = new SidneyPolish.MB();
                    // breakpoints: every gap edge, and the partitions' meeting points (the colour changes there)
                    var cuts = new List<float> { 0, w.len };
                    foreach (var g in w.gaps) { cuts.Add(g.s0); cuts.Add(g.s1); }
                    if (w.name == "Back" || w.name == "Right") cuts.Add(w.name == "Back" ? HW + PBx : HD + PAz);
                    cuts = cuts.Where(c => c >= 0 && c <= w.len).Distinct().OrderBy(c => c).ToList();
                    for (int i = 0; i + 1 < cuts.Count; i++)
                    {
                        float s0 = cuts[i], s1 = cuts[i + 1], mid = (s0 + s1) / 2;
                        var gap = w.gaps.FirstOrDefault(g => mid > g.s0 && mid < g.s1);
                        bool inGap = w.gaps.Any(g => mid > g.s0 && mid < g.s1);
                        for (int side = 0; side < (w.partition ? 2 : 1); side++)
                        {
                            float w0 = w.partition ? side * w.thick / 2 : 0, w1 = w.partition ? (side + 1) * w.thick / 2 : w.thick;
                            var col = PlasterAt(Face(w, mid, side));
                            float sa = s0, sb = s1;
                            if (!w.partition && (s0 == 0 || s1 == w.len) && (w.name == "Front" || w.name == "Back"))
                            {   // the front and back walls run past the corners to close them
                                if (s0 == 0) sa -= T; if (s1 == w.len) sb += T;
                            }
                            if (!inGap) w.Box(body, sa, sb, 0, H, w0, w1, col);
                            else
                            {
                                if (gap.y0 > 0) w.Box(body, sa, sb, 0, gap.y0, w0, w1, col);
                                w.Box(body, sa, sb, gap.y1, H, w0, w1, col);
                            }
                        }
                    }
                    for (int side = 0; side < (w.partition ? 2 : 1); side++) Mouldings(w, side, trim, day);
                    var inward = new Vector3(w.n.x, 0, w.n.y);
                    var pb = Add("Wall " + w.name, body, plaster); if (pb != null) { pb.wall = true; pb.inward = inward; }
                    var pt = Add("Wall " + w.name + " trim", trim, toy); if (pt != null) { pt.wall = true; pt.inward = inward; }
                    var pd = Add("Wall " + w.name + " daylight", day, sky, false); if (pd != null) { pd.wall = true; pd.inward = inward; }
                }
                // floor: warm oak boards (painted with the floor colour), a doormat inside the door
                var floor = new SidneyPolish.MB(); var mat = new SidneyPolish.MB();
                floor.Box(new Vector3(0, -0.06f, 0), new Vector3(2 * HW + 2 * T, 0.12f, 2 * HD + 2 * T), Floor);
                int plank = 0;
                for (float x = -HW + 0.2f; x < HW - 0.05f; x += 0.2f, plank++)
                {
                    floor.Box(new Vector3(x, 0.0015f, 0), new Vector3(0.01f, 0.003f, 2 * HD), FloorLine);
                    for (float z = -HD + Mathf.Repeat(plank * 1.37f, 2.4f) + 0.3f; z < HD - 0.2f; z += 2.4f)
                        floor.Box(new Vector3(x + 0.1f, 0.0015f, z), new Vector3(0.2f, 0.003f, 0.01f), FloorLine);
                }
                mat.Box(new Vector3(0, 0.006f, -HD + 0.72f), new Vector3(1.1f, 0.012f, 0.62f), H("#B5784A"));
                mat.Box(new Vector3(0, 0.01f, -HD + 0.72f), new Vector3(0.9f, 0.012f, 0.44f), H("#D9A066"));
                Add("Floor", floor, boards);
                Add("Floor mat", mat, toy, false);
                // ceiling with oak beams, and the pendants (all hidden together by the cut-away)
                var ceil = new SidneyPolish.MB(); var beams = new SidneyPolish.MB(); var pend = new SidneyPolish.MB(); var bulbs = new SidneyPolish.MB();
                ceil.Box(new Vector3(0, H + 0.06f, 0), new Vector3(2 * HW + 2 * T, 0.12f, 2 * HD + 2 * T), Ceiling);
                foreach (var z in Beams) beams.Box(new Vector3(0, H - 0.065f, z), new Vector3(2 * HW, 0.13f, 0.15f), Beam);
                foreach (var l in Lamps)
                {
                    pend.Cyl(new Vector3(l.x, H - 0.55f, l.z), 0.008f, 0.55f, Iron, 6);
                    pend.Cyl(new Vector3(l.x, H - 0.76f, l.z), 0.23f, 0.21f, H("#E8D9BE"), 14, null, 0.075f);
                    bulbs.Sphere(new Vector3(l.x, H - 0.77f, l.z), 0.065f, Color.white, 8);
                }
                foreach (var p in new[] { Add("Ceiling", ceil, toy), Add("Ceiling beams", beams, toy), Add("Pendants", pend, toy, false), Add("Pendant bulbs", bulbs, glow, false) }) if (p != null) p.ceiling = true;
                // the garden round the house (the dollhouse camera looks past the cut-away walls, in play and while
                // decorating): a lawn, a paler strip along the walls, a path from the door and a low clipped hedge
                // closing it all in, with a gap where the path leaves
                var lawn = new SidneyPolish.MB();
                float gx = HW + Garden, gz = HD + Garden;
                lawn.Box(new Vector3(0, -0.145f, 0), new Vector3(2 * gx, 0.02f, 2 * gz), H("#8DB86F"));
                lawn.Box(new Vector3(0, -0.14f, 0), new Vector3(2 * HW + 2.4f, 0.02f, 2 * HD + 2.4f), H("#A1C887"));
                lawn.Box(new Vector3(0, -0.135f, -HD - T - (Garden - T) / 2), new Vector3(1.2f, 0.02f, Garden - T), H("#D9CBB2"));
                var hedge = H("#6E9A5A"); float hh = 0.75f, ht = 0.5f, hy = -0.135f + hh / 2;
                lawn.Box(new Vector3(0, hy, gz - ht / 2), new Vector3(2 * gx, hh, ht), hedge);
                lawn.Box(new Vector3(-gx + ht / 2, hy, 0), new Vector3(ht, hh, 2 * gz - 2 * ht), hedge);
                lawn.Box(new Vector3(gx - ht / 2, hy, 0), new Vector3(ht, hh, 2 * gz - 2 * ht), hedge);
                foreach (var sx in new[] { -1f, 1f })
                    lawn.Box(new Vector3(sx * (gx + 0.9f) / 2, hy, -gz + ht / 2), new Vector3(gx - 0.9f, hh, ht), hedge);
                var pl = Add("Garden", lawn, toy, false); if (pl != null) pl.name = "Garden";
                return pieces;
            }

            /// <summary>Skirting, wainscot with panel stiles, chair rail and crown moulding on one face of a wall,
            /// broken around doorways; casings, sills, glazing bars and curtains at windows; the front door.</summary>
            static void Mouldings(Wall w, int side, SidneyPolish.MB trim, SidneyPolish.MB day)
            {
                // wall-local depth: negative = in front of this face, into the room
                float face = side == 0 ? 0 : w.thick;
                float F(float d) => side == 0 ? -d : w.thick + d;               // d metres out from this face
                // the mouldings stop at door casings and where a partition meets the wall (each room keeps its colours)
                var stops = w.gaps.Where(g => g.kind != 1).Select(g => (a: g.s0 - 0.08f, b: g.s1 + 0.08f)).ToList();
                if (w.name == "Back") stops.Add((HW + PBx - PT / 2, HW + PBx + PT / 2));
                if (w.name == "Right") stops.Add((HD + PAz - PT / 2, HD + PAz + PT / 2));
                var runs = new List<(float a, float b)> { (0, w.len) };
                foreach (var d in stops)
                {
                    var next = new List<(float, float)>();
                    foreach (var r in runs)
                    {
                        if (d.b <= r.a || d.a >= r.b) { next.Add(r); continue; }
                        if (d.a > r.a) next.Add((r.a, d.a));
                        if (d.b < r.b) next.Add((d.b, r.b));
                    }
                    runs = next;
                }
                foreach (var (ra, rb) in runs)
                {
                    float mid = (ra + rb) / 2;
                    var wc = WainscotAt(Face(w, mid, side));
                    w.Box(trim, ra, rb, 0, 0.12f, face, F(0.025f), Trim);                    // skirting
                    w.Box(trim, ra, rb, 0.12f, 0.94f, face, F(0.012f), wc);                   // wainscot
                    for (float s = ra + 0.3f; s < rb - 0.15f; s += 0.6f) w.Box(trim, s - 0.025f, s + 0.025f, 0.17f, 0.89f, face, F(0.02f), wc * 0.94f);
                    w.Box(trim, ra, rb, 0.94f, 1.0f, face, F(0.035f), Trim);                  // chair rail (just under the window sills)
                    w.Box(trim, ra, rb, H - 0.1f, H, face, F(0.05f), Trim);                   // crown
                }
                int curtain = 0;
                foreach (var g in w.gaps)
                {
                    if (g.kind == 1)
                    {
                        float c = 0.07f;
                        w.Box(trim, g.s0 - c, g.s0, g.y0, g.y1 + c, face, F(0.03f), Trim);
                        w.Box(trim, g.s1, g.s1 + c, g.y0, g.y1 + c, face, F(0.03f), Trim);
                        w.Box(trim, g.s0 - c, g.s1 + c, g.y1, g.y1 + c, face, F(0.03f), Trim);
                        w.Box(trim, g.s0 - 0.1f, g.s1 + 0.1f, g.y0 - 0.05f, g.y0, F(-w.thick * 0.6f), F(0.06f), Trim);           // deep sill
                        w.Box(trim, g.s0 - 0.03f, g.s1 + 0.03f, g.y0 - 0.15f, g.y0 - 0.05f, face, F(0.02f), Trim);           // apron
                        // sash and glazing bars just inside the daylight panel
                        float gw = w.thick * 0.55f, sm = (g.s0 + g.s1) / 2, ym = (g.y0 + g.y1) / 2;
                        w.Box(trim, g.s0, g.s1, g.y0, g.y0 + 0.05f, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s0, g.s1, g.y1 - 0.05f, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s0, g.s0 + 0.05f, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s1 - 0.05f, g.s1, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, sm - 0.02f, sm + 0.02f, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s0, g.s1, ym - 0.02f, ym + 0.02f, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(day, g.s0, g.s1, g.y0, g.y1, w.thick - 0.02f, w.thick - 0.01f, Color.white);
                        // curtains either side, gathered in soft folds, on a rod above the window (just outside the
                        // opening, so a table or a bed pushed under the window never pokes through them)
                        var fabric = curtain < w.curtains.Count ? w.curtains[curtain] : H("#EBB59F"); curtain++;
                        foreach (var (c0, c1) in new[] { (g.s0 - 0.3f, g.s0), (g.s1, g.s1 + 0.3f) })
                        {
                            w.Box(trim, c0, c1, 0.82f, g.y1 + 0.24f, F(0.08f), F(0.12f), fabric);
                            for (int k = 0; k < 3; k++) { float fs = c0 + 0.05f + k * 0.1f; w.Box(trim, fs, fs + 0.04f, 0.84f, g.y1 + 0.22f, F(0.12f), F(0.135f), fabric * 0.92f); }
                        }
                        w.Box(trim, g.s0 - 0.38f, g.s1 + 0.38f, g.y1 + 0.27f, g.y1 + 0.3f, F(0.085f), F(0.115f), Rod);
                    }
                    else
                    {
                        // door casing on this face, and linings across the opening's reveals
                        float c = 0.08f;
                        w.Box(trim, g.s0 - c, g.s0, 0, g.y1 + c, face, F(0.03f), Trim);
                        w.Box(trim, g.s1, g.s1 + c, 0, g.y1 + c, face, F(0.03f), Trim);
                        w.Box(trim, g.s0 - c, g.s1 + c, g.y1, g.y1 + c, face, F(0.03f), Trim);
                        if (side == 0)
                        {
                            w.Box(trim, g.s0, g.s0 + 0.02f, 0, g.y1, 0, w.thick, Trim);
                            w.Box(trim, g.s1 - 0.02f, g.s1, 0, g.y1, 0, w.thick, Trim);
                            w.Box(trim, g.s0, g.s1, g.y1 - 0.02f, g.y1, 0, w.thick, Trim);
                            w.Box(trim, g.s0, g.s1, 0, 0.015f, 0, w.thick, H("#B08154"));      // threshold
                        }
                        if (g.kind == 0 && side == 0)
                        {
                            // the front door itself: oak planks, iron straps, a brass knob and a little window
                            float dm = w.thick / 2, sm = (g.s0 + g.s1) / 2;
                            w.Box(trim, g.s0 + 0.02f, g.s1 - 0.02f, 0.015f, g.y1 - 0.02f, dm - 0.025f, dm + 0.025f, Door);
                            for (int k = 1; k < 4; k++) { float ps = g.s0 + k * (g.s1 - g.s0) / 4; w.Box(trim, ps - 0.006f, ps + 0.006f, 0.05f, g.y1 - 0.06f, dm - 0.032f, dm - 0.025f, Door * 0.8f); }
                            foreach (var sy in new[] { 0.45f, 1.55f }) w.Box(trim, g.s0 + 0.12f, g.s1 - 0.3f, sy, sy + 0.05f, dm - 0.034f, dm - 0.025f, Iron);
                            w.Box(trim, sm - 0.25f, sm + 0.25f, 1.6f, 1.98f, dm - 0.035f, dm - 0.025f, Trim);
                            w.Box(day, sm - 0.2f, sm + 0.2f, 1.64f, 1.94f, dm - 0.04f, dm - 0.034f, Color.white);
                            trim.Sphere(w.P(g.s1 - 0.14f, 1.0f, dm - 0.06f), 0.04f, Brass, 8);
                        }
                    }
                }
            }
        }

        /// <summary>House 1's rooms (the Design Team's "overview layout", lv / k / B views), the same 10.8 × 9.6 m shell as
        /// the cottage plan so the room slot below every lot stays the same.  Walking in: the living room fills the front
        /// with the front door in the middle of its wall between two double windows; a partition across the house holds
        /// two doors, left into the kitchen (its arched window on the back wall) and right into the bedroom (its double
        /// window on the back wall, B.png).  There is no back door.  Peach walls, white skirting, crown moulding and
        /// casings, warm orange-brown boards running across the rooms, flush round ceiling lights, light switches by the
        /// front door, and the TV on a low console against the living room's right wall (House1/tv.png).  The openings
        /// sit where the exterior has them (make_buildings.py H1_*; frame x = −house x × 10.8 / 9.4), WIN-3.
        /// Shown room by room (SidRoomView): the two inner doors stay shut, E at one takes you into the room behind it,
        /// and only the room you are in is drawn, on a dark backdrop.  Every mesh is split by room for that.</summary>
        static class HouseOne
        {
            public const string Kind = "house1";
            const float HW = Template.HW, HD = Template.HD, H = Template.H, T = Template.T, PT = Template.PT;
            const float PAz = 0.9f, PBx = -1.6f;                                // partition A (across the house) z, partition B (kitchen | bedroom) x
            const float KitX0 = -3.1f, KitX1 = -2.2f, BedX0 = -0.95f, BedX1 = -0.05f, InnerDoorTop = 2.1f;
            const float FrontWinX = 3.4f, FrontWinW = 1.7f, WinBottom = 0.95f, WinTop = 2.2f, DoorTop = 2.2f;
            const float ArchX = -3.6f, ArchW = 1.4f, ArchSpring = 1.9f;          // the kitchen window: straight sides to the springline, then a half circle
            const float BedWinX = 1.95f;                                       // the bedroom's double window (B.png), as wide as the front ones
            const float TvZ = -2.0f;                                           // the TV console's centre along the right wall
            const int Living = 0, Kitchen = 1, Bedroom = 2;
            static float ArchTop => ArchSpring + ArchW / 2;
            public static readonly Rect[] Rooms = { new Rect(-HW, -HD, 2 * HW, PAz - PT / 2 + HD), new Rect(-HW, PAz + PT / 2, PBx - PT / 2 + HW, HD - PAz - PT / 2),
                new Rect(PBx + PT / 2, PAz + PT / 2, HW - PBx - PT / 2, HD - PAz - PT / 2) };
            public static readonly string[] RoomNames = { "Living room", "Kitchen", "Bedroom" };
            public static readonly Rect[] KeepClear = {
                new Rect(-0.9f, -HD, 1.8f, 1.4f), new Rect(-0.45f, -HD + 1.4f, 0.9f, PAz - PT / 2 + HD - 1.4f),            // in from the front door, the hall to the doors
                new Rect(KitX0 - 0.15f, PAz - PT / 2 - 0.95f, BedX1 + 0.15f - (KitX0 - 0.15f), 0.95f),                      // along the partition in front of both doors
                new Rect(KitX0 - 0.1f, PAz + PT / 2, KitX1 - KitX0 + 0.2f, 1.0f), new Rect(BedX0 - 0.1f, PAz + PT / 2, BedX1 - BedX0 + 0.2f, 1.0f),   // inside each door
                new Rect(HW - 0.5f, TvZ - 0.85f, 0.5f, 1.7f) };                                                               // the TV console
            static readonly Vector3 Arrive = new Vector3(0, 0.05f, -HD + 1.45f), ExitDoor = new Vector3(0, 1.0f, -HD + 0.45f);
            static readonly Vector3[] Lights = { new Vector3(-2.7f, 0, -1.95f), new Vector3(2.7f, 0, -1.95f), new Vector3(-3.5f, 0, 2.9f), new Vector3(1.9f, 0, 2.9f) };

            static readonly Color Peach = H("#F2C6A0"), Ceiling = H("#F7DDC6"), Trim = H("#FFF8EF"), Floor = H("#B9662F"), FloorLine = H("#9A5226"),
                Door = H("#9A5A2E"), DoorDark = H("#7E4824"), Brass = H("#D9B45A"), Tv = H("#3A2F2B"), Screen = H("#121214"), Console = H("#7A5034");

            // gap kinds: 0 front door, 1 window, 2 inner door (shut; E takes you through), 4 arched window
            public static List<Template.Wall> Walls()
            {
                var front = new Template.Wall { name = "Front", a = new Vector2(-HW, -HD), u = Vector2.right, n = Vector2.up, len = 2 * HW, thick = T };
                front.gaps.Add((HW - 0.6f, HW + 0.6f, 0, DoorTop, 0));
                foreach (var s in new[] { -1f, 1f }) front.gaps.Add((HW + s * FrontWinX - FrontWinW / 2, HW + s * FrontWinX + FrontWinW / 2, WinBottom, WinTop, 1));
                front.gaps.Sort((p, q) => p.s0.CompareTo(q.s0));
                var back = new Template.Wall { name = "Back", a = new Vector2(-HW, HD), u = Vector2.right, n = Vector2.down, len = 2 * HW, thick = T };
                back.gaps.Add((HW + ArchX - ArchW / 2, HW + ArchX + ArchW / 2, WinBottom, ArchTop, 4));
                back.gaps.Add((HW + BedWinX - FrontWinW / 2, HW + BedWinX + FrontWinW / 2, WinBottom, WinTop, 1));
                var left = new Template.Wall { name = "Left", a = new Vector2(-HW, -HD), u = Vector2.up, n = Vector2.right, len = 2 * HD, thick = T };
                var right = new Template.Wall { name = "Right", a = new Vector2(HW, -HD), u = Vector2.up, n = Vector2.left, len = 2 * HD, thick = T };
                // partition A across the house (its living-room face is the inner face), partition B between the kitchen and the bedroom
                var pa = new Template.Wall { name = "Partition A", a = new Vector2(-HW, PAz - PT / 2), u = Vector2.right, n = Vector2.down, len = 2 * HW, thick = PT, partition = true };
                pa.gaps.Add((KitX0 + HW, KitX1 + HW, 0, InnerDoorTop, 2));
                pa.gaps.Add((BedX0 + HW, BedX1 + HW, 0, InnerDoorTop, 2));
                var pb = new Template.Wall { name = "Partition B", a = new Vector2(PBx - PT / 2, PAz + PT / 2), u = Vector2.up, n = Vector2.left, len = HD - PAz - PT / 2, thick = PT, partition = true };
                return new List<Template.Wall> { front, back, left, right, pa, pb };
            }

            /// <summary>The two inner doors, each from both sides: where its E prompt stands, where it lets you in (a step
            /// into the room behind, facing away from the door) and the two rooms.</summary>
            static IEnumerable<(Vector3 at, Vector3 to, float yaw, int from, int into)> InnerDoors()
            {
                foreach (var (x, room) in new[] { ((KitX0 + KitX1) / 2, Kitchen), ((BedX0 + BedX1) / 2, Bedroom) })
                {
                    float living = PAz - PT / 2, inner = PAz + PT / 2;
                    yield return (new Vector3(x, 1.0f, living - 0.35f), new Vector3(x, 0.05f, inner + 0.75f), 0f, Living, room);
                    yield return (new Vector3(x, 1.0f, inner + 0.35f), new Vector3(x, 0.05f, living - 0.75f), 180f, room, Living);
                }
            }

            public static Plan ToPlan(List<Piece> pieces)
            {
                var p = new Plan { kind = Kind, houseType = Kind, pieces = pieces, hw = HW, hd = HD, h = H, roomView = true,
                    rooms = Rooms, roomNames = RoomNames, keepClear = KeepClear, arrive = Arrive, exitDoor = ExitDoor, walls = Walls() };
                for (int i = 0; i < Lights.Length; i++) p.lights.Add((new Vector3(Lights[i].x, H - 0.6f, Lights[i].z), i < 2 ? 6f : 5f));
                p.innerDoors.AddRange(InnerDoors());
                p.solids.Add((new Vector3(0, H / 2, -HD - T / 2), new Vector3(2 * HW + 2 * T, H, T), "Wall"));
                p.solids.Add((new Vector3(0, H / 2, HD + T / 2), new Vector3(2 * HW + 2 * T, H, T), "Wall"));
                p.solids.Add((new Vector3(-HW - T / 2, H / 2, 0), new Vector3(T, H, 2 * HD), "Wall"));
                p.solids.Add((new Vector3(HW + T / 2, H / 2, 0), new Vector3(T, H, 2 * HD), "Wall"));
                foreach (var (x0, x1) in new[] { (-HW, KitX0), (KitX1, BedX0), (BedX1, HW) })
                    p.solids.Add((new Vector3((x0 + x1) / 2, H / 2, PAz), new Vector3(x1 - x0, H, PT), "Wall"));
                foreach (var (x0, x1) in new[] { (KitX0, KitX1), (BedX0, BedX1) })
                {
                    p.solids.Add((new Vector3((x0 + x1) / 2, (InnerDoorTop + H) / 2, PAz), new Vector3(x1 - x0, H - InnerDoorTop, PT), "Wall"));
                    p.solids.Add((new Vector3((x0 + x1) / 2, InnerDoorTop / 2, PAz), new Vector3(x1 - x0, InnerDoorTop, PT), "Door"));     // shut
                }
                p.solids.Add((new Vector3(PBx, H / 2, (PAz + PT / 2 + HD) / 2), new Vector3(PT, H, HD - PAz - PT / 2), "Wall"));
                p.solids.Add((new Vector3(HW - 0.25f, 0.7f, TvZ), new Vector3(0.5f, 1.4f, 1.6f), "TV console"));
                p.solids.Add((new Vector3(0, -0.06f, 0), new Vector3(2 * HW + 2 * T, 0.12f, 2 * HD + 2 * T), "Floor"));
                p.solids.Add((new Vector3(0, H + 0.06f, 0), new Vector3(2 * HW + 2 * T, 0.12f, 2 * HD + 2 * T), "Ceiling"));
                p.shots.Add(("living", new Vector3(-4.6f, 1.6f, -4.2f), new Vector3(3.0f, 0.9f, -1.6f)));
                p.shots.Add(("door", new Vector3(0.3f, 1.6f, 0.2f), new Vector3(0.0f, 1.2f, -4.6f)));
                p.shots.Add(("kitchen", new Vector3(-1.9f, 1.6f, 1.2f), new Vector3(-4.0f, 1.2f, 4.6f)));
                p.shots.Add(("bedroom", new Vector3(-1.2f, 1.6f, 1.3f), new Vector3(2.4f, 1.0f, 4.6f)));
                return p;
            }

            /// <summary>The room a frame-local point belongs to (rooms rect it lies in, or the nearest).</summary>
            public static int RoomAt(Vector3 l)
            {
                int best = 0; float bestD = float.MaxValue;
                for (int i = 0; i < Rooms.Length; i++) { float d = Dist(Rooms[i], l.x, l.z); if (d < bestD) { bestD = d; best = i; } }
                return best;
            }
            static float Dist(Rect r, float x, float z)
            {
                float dx = Mathf.Max(0, Mathf.Max(r.xMin - x, x - r.xMax)), dz = Mathf.Max(0, Mathf.Max(r.yMin - z, z - r.yMax));
                return Mathf.Sqrt(dx * dx + dz * dz);
            }
            /// <summary>The rooms a triangle belongs to: the room its centre is in or nearest to, and any other room as near
            /// (within 3 cm: the middle of a partition, a shut door's edges).</summary>
            static int TriRooms(Vector3 a, Vector3 b, Vector3 c)
            {
                var m = (a + b + c) / 3;
                var d = Rooms.Select(r => Dist(r, m.x, m.z)).ToArray();
                float min = d.Min(); int mask = 0;
                for (int i = 0; i < d.Length; i++) if (d[i] <= min + 0.03f) mask |= 1 << i;
                return mask;
            }
            /// <summary>A room's floor (or ceiling) slab: its rectangle out to the middle of each partition and under the
            /// outer walls.</summary>
            static Rect Cell(Rect r)
            {
                float E(float edge, float outer, float sign) => Mathf.Abs(edge - outer) < 0.01f ? edge + sign * T : edge + sign * PT / 2;
                return Rect.MinMaxRect(E(r.xMin, -HW, -1), E(r.yMin, -HD, -1), E(r.xMax, HW, 1), E(r.yMax, HD, 1));
            }

            /// <summary>Every shared mesh of House 1's rooms (built once per install, under GenDir/House1), each split into
            /// one mesh per room (or set of rooms) for SidRoomView, and the dark backdrop the room you are in stands on.</summary>
            public static List<Piece> Build()
            {
                string dir = GenDir + "/House1";
                Directory.CreateDirectory(dir); AssetDatabase.Refresh();
                var pieces = new List<Piece>();
                void AddMesh(string name, Mesh whole, Material mat, int rooms) => Save(name, whole, mat, false, false, default, false, rooms);
                void Add(string name, SidneyPolish.MB mb, Material mat, bool shadows = true, bool wall = false, Vector3 inward = default, bool ceiling = false, int rooms = 0)
                {
                    if (mb.Count == 0) return;
                    Save(name, mb.Build("Housing House1 " + name), mat, shadows, wall, inward, ceiling, rooms);
                }
                void Save(string name, Mesh whole, Material mat, bool shadows, bool wall, Vector3 inward, bool ceiling, int rooms)
                {
                    var parts = rooms != 0 ? new List<(int, Mesh)> { (rooms, whole) } : SplitByRoom(whole);
                    foreach (var (mask, mesh) in parts)
                    {
                        string label = parts.Count == 1 && rooms != 0 ? name : name + " · " + string.Join("+", Enumerable.Range(0, Rooms.Length).Where(i => (mask & (1 << i)) != 0).Select(i => RoomNames[i]));
                        mesh.name = "Housing House1 " + label;
                        string path = dir + "/" + San(label.Replace("·", " ").Replace("+", " ")) + ".asset";
                        if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
                        AssetDatabase.CreateAsset(mesh, path);
                        pieces.Add(new Piece { name = label, mesh = mesh, mat = mat, shadows = shadows, wall = wall, inward = inward, ceiling = ceiling, rooms = mask });
                    }
                }
                foreach (var w in Walls())
                {
                    var body = new SidneyPolish.MB(); var trim = new SidneyPolish.MB(); var day = new SidneyPolish.MB();
                    var cuts = new List<float> { 0, w.len };
                    foreach (var g in w.gaps) { cuts.Add(g.s0); cuts.Add(g.s1); }
                    // break each wall where a partition meets it, so every piece of wall faces one room
                    if (w.name == "Back" || w.name == "Partition A") { cuts.Add(HW + PBx - PT / 2); cuts.Add(HW + PBx + PT / 2); }
                    if (w.name == "Left" || w.name == "Right") { cuts.Add(HD + PAz - PT / 2); cuts.Add(HD + PAz + PT / 2); }
                    cuts = cuts.Where(c => c >= 0 && c <= w.len).Distinct().OrderBy(c => c).ToList();
                    for (int i = 0; i + 1 < cuts.Count; i++)
                    {
                        float s0 = cuts[i], s1 = cuts[i + 1], mid = (s0 + s1) / 2;
                        bool inGap = w.gaps.Any(g => mid > g.s0 && mid < g.s1);
                        var gap = w.gaps.FirstOrDefault(g => mid > g.s0 && mid < g.s1);
                        for (int side = 0; side < (w.partition ? 2 : 1); side++)
                        {
                            float w0 = w.partition ? side * w.thick / 2 : 0, w1 = w.partition ? (side + 1) * w.thick / 2 : w.thick;
                            float sa = s0, sb = s1;
                            if (!w.partition && (w.name == "Front" || w.name == "Back")) { if (s0 == 0) sa -= T; if (s1 == w.len) sb += T; }
                            if (!inGap) { w.Box(body, sa, sb, 0, H, w0, w1, Peach); continue; }
                            if (gap.y0 > 0) w.Box(body, sa, sb, 0, gap.y0, w0, w1, Peach);
                            w.Box(body, sa, sb, gap.y1, H, w0, w1, Peach);
                            if (gap.kind == 4)
                            {   // the wall round the arch: strips from the arch up to its top
                                int n = 10; float r = ArchW / 2, cx = (gap.s0 + gap.s1) / 2;
                                for (int k = 0; k < n; k++)
                                {
                                    float a = gap.s0 + k * ArchW / n, b = a + ArchW / n, m = (a + b) / 2 - cx;
                                    float top = ArchSpring + Mathf.Sqrt(Mathf.Max(0, r * r - m * m));
                                    if (top < ArchTop - 0.005f) w.Box(body, a, b, top, ArchTop, w0, w1, Peach);
                                }
                            }
                        }
                    }
                    for (int side = 0; side < (w.partition ? 2 : 1); side++) Mouldings(w, side, trim, day);
                    var inward = new Vector3(w.n.x, 0, w.n.y);
                    Add("Wall " + w.name, body, plaster, wall: true, inward: inward);
                    Add("Wall " + w.name + " trim", trim, toy, wall: true, inward: inward);
                    Add("Wall " + w.name + " daylight", day, sky, false, wall: true, inward: inward);
                }
                // the kitchen and bedroom doors, shut in their doorways: panelled leaves with a brass knob on both faces
                var leaves = new SidneyPolish.MB();
                foreach (var (x0, x1, hingeLeft) in new[] { (KitX0, KitX1, true), (BedX0, BedX1, false) })
                {
                    float cx = (x0 + x1) / 2, lw = x1 - x0 - 0.02f, top = InnerDoorTop - 0.02f;
                    leaves.Box(new Vector3(cx, (top + 0.015f) / 2, PAz), new Vector3(lw, top - 0.015f, 0.05f), Door);
                    foreach (var s in new[] { -1f, 1f })
                    {
                        float face = PAz + s * 0.025f;
                        foreach (var y in new[] { 0.55f, 1.45f }) leaves.Box(new Vector3(cx, y, face + s * 0.004f), new Vector3(lw - 0.26f, 0.62f, 0.008f), Door * 1.08f);
                        float knob = hingeLeft ? x1 - 0.1f : x0 + 0.1f;
                        leaves.Box(new Vector3(knob, 1.0f, face + s * 0.012f), new Vector3(0.05f, 0.14f, 0.02f), Brass);
                        leaves.Sphere(new Vector3(knob, 1.0f, face + s * 0.05f), 0.035f, Brass, 8);
                    }
                    float hx = hingeLeft ? x0 + 0.02f : x1 - 0.02f;
                    for (int k = 0; k < 2; k++) leaves.Box(new Vector3(hx, 0.4f + k * 1.2f, PAz + 0.03f), new Vector3(0.03f, 0.12f, 0.02f), Brass);
                }
                // part of partition A for the dollhouse cut-away: hidden with it, or the shut doors would float in the air
                Add("Door leaves", leaves, toy, wall: true, inward: new Vector3(0, 0, -1));
                // floor: warm boards running across each room (left to right as you walk in), with staggered joints
                var floor = new SidneyPolish.MB(); var mat = new SidneyPolish.MB();
                foreach (var r in Rooms)
                {
                    var c = Cell(r);
                    floor.Box(new Vector3(c.center.x, -0.06f, c.center.y), new Vector3(c.width, 0.12f, c.height), Floor);
                    int plank = 0;
                    for (float z = -HD + 0.19f; z < HD - 0.05f; z += 0.19f, plank++)
                    {
                        if (z < r.yMin + 0.02f || z > r.yMax - 0.02f) continue;
                        floor.Box(new Vector3(r.center.x, 0.0015f, z), new Vector3(r.width, 0.003f, 0.01f), FloorLine);
                        if (z + 0.19f > r.yMax) continue;
                        for (float x = -HW + Mathf.Repeat(plank * 1.31f, 2.6f) + 0.3f; x < HW - 0.2f; x += 2.6f)
                            if (x > r.xMin + 0.1f && x < r.xMax - 0.1f) floor.Box(new Vector3(x, 0.0015f, z + 0.095f), new Vector3(0.01f, 0.003f, 0.19f), FloorLine);
                    }
                }
                mat.Box(new Vector3(0, 0.006f, -HD + 0.72f), new Vector3(1.1f, 0.012f, 0.62f), H("#8E6A4C"));
                mat.Box(new Vector3(0, 0.01f, -HD + 0.72f), new Vector3(0.9f, 0.012f, 0.44f), H("#C9A27A"));
                Add("Floor", floor, boards);
                Add("Floor mat", mat, toy, false);
                // ceiling, and the flush round lights (glowing discs in white rims)
                var ceil = new SidneyPolish.MB(); var rims = new SidneyPolish.MB(); var bulbs = new SidneyPolish.MB();
                foreach (var r in Rooms) { var c = Cell(r); ceil.Box(new Vector3(c.center.x, H + 0.06f, c.center.y), new Vector3(c.width, 0.12f, c.height), Ceiling); }
                foreach (var l in Lights)
                {
                    rims.Cyl(new Vector3(l.x, H - 0.03f, l.z), 0.2f, 0.03f, Trim, 18);
                    bulbs.Cyl(new Vector3(l.x, H - 0.04f, l.z), 0.15f, 0.012f, Color.white, 18);
                }
                Add("Ceiling", ceil, toy, ceiling: true);
                Add("Ceiling lights", rims, toy, false, ceiling: true);
                Add("Ceiling light glow", bulbs, glow, false, ceiling: true);
                // the TV on its low console against the living room's right wall, facing into the room (House1/tv.png:
                // a dark brown frame, a black glossy screen, a little cream badge, two splayed feet)
                var fx = new SidneyPolish.MB();
                float cxw = HW - 0.25f;
                fx.Box(new Vector3(cxw, 0.29f, TvZ), new Vector3(0.46f, 0.5f, 1.6f), Console);
                fx.Box(new Vector3(cxw, 0.55f, TvZ), new Vector3(0.5f, 0.04f, 1.66f), Console * 1.08f);
                foreach (var dz in new[] { -0.4f, 0.4f }) fx.Box(new Vector3(HW - 0.475f, 0.29f, TvZ + dz), new Vector3(0.012f, 0.36f, 0.7f), Console * 0.85f);
                foreach (var dz in new[] { -0.74f, 0.74f }) foreach (var dx in new[] { -0.18f, 0.18f }) fx.Box(new Vector3(cxw + dx, 0.02f, TvZ + dz), new Vector3(0.05f, 0.04f, 0.05f), Console * 0.7f);
                float tvW = 1.3f, tvH = 0.76f, tvY = 0.62f + 0.1f;
                foreach (var s in new[] { -1f, 1f })
                    fx.Box(new Vector3(cxw - 0.02f, 0.62f, TvZ + s * (tvW / 2 - 0.12f)), new Vector3(0.22f, 0.03f, 0.05f), Tv, Quaternion.Euler(0, s * 25f, 0));
                fx.Box(new Vector3(cxw - 0.02f, tvY + tvH / 2, TvZ), new Vector3(0.06f, tvH, tvW), Tv);
                fx.Box(new Vector3(cxw - 0.055f, tvY + tvH / 2 + 0.02f, TvZ), new Vector3(0.012f, tvH - 0.09f, tvW - 0.07f), Screen);
                fx.Box(new Vector3(cxw - 0.055f, tvY + 0.025f, TvZ), new Vector3(0.012f, 0.018f, 0.08f), H("#F1E2C2"));
                Add("Fixtures", fx, toy);
                // light switches either side of the front door: part of the front wall, so the dollhouse cut-away hides
                // them with it (left in the fixtures they stayed behind, floating over the floor by the door mat)
                var switches = new SidneyPolish.MB();
                foreach (var s in new[] { -1f, 1f }) switches.Box(new Vector3(s * 0.85f, 1.2f, -HD + 0.012f), new Vector3(0.08f, 0.12f, 0.024f), Trim);
                Add("Light switches", switches, toy, wall: true, inward: new Vector3(0, 0, 1));
                // what lies round the room you are in (the rest of the house and the garden aren't drawn): the room stands
                // on a cream plinth, like a diorama, over a soft pastel ground of its own colour that is lightest under it
                // and deepens away from it, with a soft shadow at the plinth's foot.  The dollhouse camera looks down on
                // it, never up to its edge.
                var plinth = new SidneyPolish.MB();
                foreach (var r in Rooms)
                {
                    var c = Cell(r);
                    plinth.Box(new Vector3(c.center.x, -0.12f - PlinthH / 2, c.center.y), new Vector3(c.width, PlinthH, c.height), Plinth);
                    plinth.Box(new Vector3(c.center.x, -0.12f - PlinthH + 0.03f, c.center.y), new Vector3(c.width + 0.04f, 0.06f, c.height + 0.04f), Plinth * 0.86f);
                }
                Add("Plinth", plinth, toy, false);
                for (int i = 0; i < Rooms.Length; i++)
                {
                    var (inner, outer) = Grounds[i];
                    AddMesh("Backdrop " + RoomNames[i], Ground(Cell(Rooms[i]), inner, outer), toy, 1 << i);
                }
                return pieces;
            }

            const float PlinthH = 0.34f;
            static readonly Color Plinth = H("#F1E4D2");
            // each room's ground: lightest under the room, deeper further out (sage living room, sky-blue kitchen,
            // lavender bedroom: soft pastels that set off the orange boards and the peach walls)
            static readonly (Color inner, Color outer)[] Grounds = { (H("#C9DDBE"), H("#8FAE92")), (H("#C4DDEC"), H("#86A8C2")), (H("#D6CDEA"), H("#9890C0")) };

            /// <summary>A room's ground below its plinth: a big disc round the room's middle shading from inner to outer,
            /// and a soft shadow (three steps) just round the plinth's foot.</summary>
            static Mesh Ground(Rect cell, Color inner, Color outer)
            {
                var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
                float y = -0.12f - PlinthH - 0.005f; var c = cell.center;
                float[] radii = { 0, 2.5f, 5, 8, 12, 17, 24, 45 };
                const int seg = 48;
                Color At(float r) => Color.Lerp(inner, outer, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Mathf.Max(cell.width, cell.height) * 0.4f, 17, r)));
                for (int k = 0; k < radii.Length; k++)
                    for (int s = 0; s < seg; s++)
                    {
                        float a = s * Mathf.PI * 2 / seg;
                        v.Add(new Vector3(c.x + Mathf.Cos(a) * radii[k], y, c.y + Mathf.Sin(a) * radii[k])); col.Add(At(radii[k]));
                    }
                for (int k = 0; k + 1 < radii.Length; k++)
                    for (int s = 0; s < seg; s++)
                    {
                        int a = k * seg + s, b = k * seg + (s + 1) % seg, a2 = a + seg, b2 = b + seg;
                        tri.AddRange(new[] { a, b, a2, b, b2, a2 });      // clockwise seen from above
                    }
                // the shadow: rectangles a little larger than the plinth, darker towards it
                var shade = At(0);
                foreach (var (grow, dark, lift) in new[] { (0.55f, 0.95f, 0.002f), (0.32f, 0.9f, 0.004f), (0.12f, 0.84f, 0.006f) })
                {
                    int o = v.Count; var cc = shade * dark; cc.a = 1;
                    foreach (var (x, z) in new[] { (cell.xMin - grow, cell.yMin - grow), (cell.xMax + grow, cell.yMin - grow), (cell.xMax + grow, cell.yMax + grow), (cell.xMin - grow, cell.yMax + grow) })
                    { v.Add(new Vector3(x, y + lift, z)); col.Add(cc); }
                    tri.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2 });
                }
                var m = new Mesh { indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetColors(col); m.SetNormals(v.Select(_ => Vector3.up).ToList()); m.SetUVs(0, v.Select(p => new Vector2(p.x, p.z)).ToList());
                m.SetTriangles(tri, 0); m.RecalculateBounds();
                return m;
            }

            /// <summary>One mesh per set of rooms its triangles belong to (TriRooms); a mesh wholly in one room stays whole.</summary>
            static List<(int, Mesh)> SplitByRoom(Mesh m)
            {
                var v = m.vertices; var n = m.normals; var c = m.colors; var uv = m.uv; var t = m.triangles;
                var groups = new Dictionary<int, List<int>>();
                for (int k = 0; k + 2 < t.Length; k += 3)
                {
                    int mask = TriRooms(v[t[k]], v[t[k + 1]], v[t[k + 2]]);
                    if (!groups.TryGetValue(mask, out var list)) groups[mask] = list = new List<int>();
                    list.Add(k);
                }
                var result = new List<(int, Mesh)>();
                if (groups.Count == 1) { result.Add((groups.Keys.First(), m)); return result; }
                foreach (var kv in groups.OrderBy(g => g.Key))
                {
                    var remap = new Dictionary<int, int>();
                    var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pc = new List<Color>(); var pu = new List<Vector2>(); var pt = new List<int>();
                    foreach (int k in kv.Value)
                        for (int j = 0; j < 3; j++)
                        {
                            int i = t[k + j];
                            if (!remap.TryGetValue(i, out int o))
                            {
                                o = pv.Count; remap[i] = o; pv.Add(v[i]);
                                if (n.Length == v.Length) pn.Add(n[i]);
                                if (c.Length == v.Length) pc.Add(c[i]);
                                if (uv.Length == v.Length) pu.Add(uv[i]);
                            }
                            pt.Add(o);
                        }
                    var part = new Mesh { name = m.name, indexFormat = IndexFormat.UInt32 };
                    part.SetVertices(pv); if (pn.Count > 0) part.SetNormals(pn); if (pc.Count > 0) part.SetColors(pc); if (pu.Count > 0) part.SetUVs(0, pu);
                    part.SetTriangles(pt, 0); part.RecalculateBounds();
                    result.Add((kv.Key, part));
                }
                Object.DestroyImmediate(m);
                return result;
            }

            /// <summary>Skirting and crown moulding (broken at doorways and where a partition meets the wall), casings,
            /// sills, sashes and daylight at the windows (the kitchen's arched), and the glazed front door.</summary>
            static void Mouldings(Template.Wall w, int side, SidneyPolish.MB trim, SidneyPolish.MB day)
            {
                float face = side == 0 ? 0 : w.thick;
                float F(float d) => side == 0 ? -d : w.thick + d;               // d metres out from this face
                var stops = w.gaps.Where(g => g.kind != 1 && g.kind != 4).Select(g => (a: g.s0 - 0.08f, b: g.s1 + 0.08f)).ToList();
                if (w.name == "Back" || (w.name == "Partition A" && side == 1)) stops.Add((HW + PBx - PT / 2, HW + PBx + PT / 2));
                if (w.name == "Left" || w.name == "Right") stops.Add((HD + PAz - PT / 2, HD + PAz + PT / 2));
                var runs = new List<(float a, float b)> { (0, w.len) };
                foreach (var d in stops)
                {
                    var next = new List<(float, float)>();
                    foreach (var r in runs)
                    {
                        if (d.b <= r.a || d.a >= r.b) { next.Add(r); continue; }
                        if (d.a > r.a) next.Add((r.a, d.a));
                        if (d.b < r.b) next.Add((d.b, r.b));
                    }
                    runs = next;
                }
                foreach (var (ra, rb) in runs)
                {
                    w.Box(trim, ra, rb, 0, 0.13f, face, F(0.022f), Trim);                    // skirting
                    w.Box(trim, ra, rb, 0.13f, 0.15f, face, F(0.012f), Trim * 0.97f);
                    w.Box(trim, ra, rb, H - 0.12f, H, face, F(0.06f), Trim);                // crown
                    w.Box(trim, ra, rb, H - 0.16f, H - 0.12f, face, F(0.03f), Trim * 0.97f);
                }
                foreach (var g in w.gaps)
                {
                    float c = 0.08f, sm = (g.s0 + g.s1) / 2, gw = w.thick * 0.55f;
                    if (g.kind == 1 || g.kind == 4)
                    {
                        float spring = g.kind == 4 ? ArchSpring : g.y1;
                        w.Box(trim, g.s0 - c, g.s0, g.y0, spring, face, F(0.03f), Trim);
                        w.Box(trim, g.s1, g.s1 + c, g.y0, spring, face, F(0.03f), Trim);
                        if (g.kind == 1) w.Box(trim, g.s0 - c - 0.03f, g.s1 + c + 0.03f, g.y1, g.y1 + c + 0.02f, face, F(0.035f), Trim);
                        w.Box(trim, g.s0 - 0.12f, g.s1 + 0.12f, g.y0 - 0.05f, g.y0, F(-w.thick * 0.6f), F(0.07f), Trim);        // deep sill
                        w.Box(trim, g.s0 - 0.05f, g.s1 + 0.05f, g.y0 - 0.16f, g.y0 - 0.05f, face, F(0.02f), Trim);           // apron
                        // sash frame and glazing bars inside the daylight panel
                        w.Box(trim, g.s0, g.s1, g.y0, g.y0 + 0.05f, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s0, g.s0 + 0.05f, g.y0, spring, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s1 - 0.05f, g.s1, g.y0, spring, gw - 0.02f, gw + 0.02f, Trim);
                        if (g.kind == 1)
                        {   // a double window: two sashes of two panes across and three up
                            w.Box(trim, g.s0, g.s1, g.y1 - 0.05f, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                            w.Box(trim, sm - 0.03f, sm + 0.03f, g.y0, g.y1, gw - 0.025f, gw + 0.025f, Trim);
                            foreach (var f in new[] { 0.25f, 0.75f }) { float s = g.s0 + f * (g.s1 - g.s0); w.Box(trim, s - 0.015f, s + 0.015f, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim); }
                            foreach (var f in new[] { 1 / 3f, 2 / 3f }) { float y = g.y0 + f * (g.y1 - g.y0); w.Box(trim, g.s0, g.s1, y - 0.015f, y + 0.015f, gw - 0.02f, gw + 0.02f, Trim); }
                            w.Box(day, g.s0, g.s1, g.y0, g.y1, w.thick - 0.02f, w.thick - 0.01f, Color.white);
                        }
                        else
                        {   // the arch: casing and sash round the half circle, daylight in strips, glazing bars (k.png)
                            float r = (g.s1 - g.s0) / 2; int n = 12;
                            var u3 = new Vector3(w.u.x, 0, w.u.y); var n3 = new Vector3(w.n.x, 0, w.n.y);
                            for (int k = 0; k < n; k++)
                            {
                                float a0 = Mathf.PI * k / n, a1 = Mathf.PI * (k + 1) / n, am = (a0 + a1) / 2;
                                // each piece's own axes: x along the arc, y out from its centre, z through the wall
                                var q = Quaternion.LookRotation(n3, (-Mathf.Cos(am) * u3 + Mathf.Sin(am) * Vector3.up).normalized);
                                float len = 2 * (r + c) * Mathf.Sin((a1 - a0) / 2) + 0.02f;
                                trim.Box(w.P(sm - Mathf.Cos(am) * (r + c / 2), spring + Mathf.Sin(am) * (r + c / 2), (face + F(0.03f)) / 2), new Vector3(len, c, Mathf.Abs(F(0.03f) - face)), Trim, q);
                                trim.Box(w.P(sm - Mathf.Cos(am) * (r - 0.025f), spring + Mathf.Sin(am) * (r - 0.025f), gw), new Vector3(len * 0.8f, 0.05f, 0.04f), Trim, q);
                            }
                            int strips = 14;
                            for (int k = 0; k < strips; k++)
                            {
                                float a = g.s0 + k * (2 * r) / strips, b = a + 2 * r / strips, m = (a + b) / 2 - sm;
                                float top = spring + Mathf.Sqrt(Mathf.Max(0, r * r - m * m));
                                w.Box(day, a, b, g.y0, top, w.thick - 0.02f, w.thick - 0.01f, Color.white);
                            }
                            w.Box(trim, g.s0, g.s1, spring - 0.015f, spring + 0.015f, gw - 0.02f, gw + 0.02f, Trim);
                            foreach (var f in new[] { 0.25f, 0.5f, 0.75f }) { float s = g.s0 + f * (g.s1 - g.s0), m = s - sm; float top = spring + Mathf.Sqrt(Mathf.Max(0, r * r - m * m)); w.Box(trim, s - 0.015f, s + 0.015f, g.y0, top, gw - 0.02f, gw + 0.02f, Trim); }
                            float yh = g.y0 + (spring - g.y0) / 2; w.Box(trim, g.s0, g.s1, yh - 0.015f, yh + 0.015f, gw - 0.02f, gw + 0.02f, Trim);
                        }
                        continue;
                    }
                    // doors: casing on this face, linings across the reveals
                    w.Box(trim, g.s0 - c, g.s0, 0, g.y1 + c, face, F(0.03f), Trim);
                    w.Box(trim, g.s1, g.s1 + c, 0, g.y1 + c, face, F(0.03f), Trim);
                    w.Box(trim, g.s0 - c, g.s1 + c, g.y1, g.y1 + c, face, F(0.03f), Trim);
                    if (side == 0)
                    {
                        w.Box(trim, g.s0, g.s0 + 0.02f, 0, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s1 - 0.02f, g.s1, 0, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s0, g.s1, g.y1 - 0.02f, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s0, g.s1, 0, 0.015f, 0, w.thick, FloorLine);           // threshold
                    }
                    if (g.kind == 0 && side == 0)
                    {   // the front door from inside (lv.png): wood, four glazed lights over two raised panels, brass handle
                        float dm = w.thick / 2;
                        w.Box(trim, g.s0 + 0.02f, g.s1 - 0.02f, 0.015f, g.y1 - 0.02f, dm - 0.025f, dm + 0.025f, Door);
                        float gy0 = 1.15f, gy1 = 2.0f, gs0 = g.s0 + 0.2f, gs1 = g.s1 - 0.2f;
                        w.Box(day, gs0, gs1, gy0, gy1, dm - 0.032f, dm - 0.027f, Color.white);
                        w.Box(trim, sm - 0.02f, sm + 0.02f, gy0, gy1, dm - 0.04f, dm - 0.03f, DoorDark);
                        w.Box(trim, gs0, gs1, (gy0 + gy1) / 2 - 0.02f, (gy0 + gy1) / 2 + 0.02f, dm - 0.04f, dm - 0.03f, DoorDark);
                        foreach (var y in new[] { 0.2f, 0.62f }) foreach (var s in new[] { sm - 0.27f, sm + 0.04f }) w.Box(trim, s, s + 0.23f, y, y + 0.36f, dm - 0.04f, dm - 0.025f, Door * 1.1f);
                        w.Box(trim, g.s1 - 0.17f, g.s1 - 0.13f, 0.95f, 1.15f, dm - 0.06f, dm - 0.025f, Brass);
                        trim.Sphere(w.P(g.s1 - 0.15f, 1.0f, dm - 0.075f), 0.035f, Brass, 8);
                    }
                }
            }
        }

        static string San(string s) => new string(s.Where(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == ' ').ToArray()).Replace(' ', '_');
        static Color H(string hex) => SidUI.Hex(hex);

        // =====================================================================================================
        // interior plans: one per kind of house (SidHouseType.interior), every lot gets all of them
        // =====================================================================================================
        /// <summary>The interior plans by kind, with the name of the frame each is built under.  The first is the shared
        /// plan of the kit cottages (its frame keeps the original name, so saved paths and older tools still find it).</summary>
        static readonly Dictionary<string, string> Plans = new Dictionary<string, string> { { SidPlotInterior.Cottage, "Frame" }, { HouseOne.Kind, "Frame " + HouseOne.Kind }, { HouseTwo.Kind, "Frame " + HouseTwo.Kind } };

        /// <summary>One interior plan as BuildFrame needs it: its meshes, rooms, doorways, walls, collision and lights,
        /// all in the frame (origin on the floor in the middle, +z to the back, +x to the right walking in).</summary>
        sealed class Plan
        {
            public string kind, houseType; public List<Piece> pieces;
            public float hw, hd, h;
            public Rect[] rooms, keepClear; public string[] roomNames;
            public Vector3 arrive, exitDoor;
            public List<(Vector3 at, float range)> lights = new List<(Vector3, float)>();
            public List<Bounds> overhead = new List<Bounds>();
            public List<Template.Wall> walls;
            public List<(Vector3 c, Vector3 s, string name)> solids = new List<(Vector3, Vector3, string)>();
            public List<(string name, Vector3 cam, Vector3 look)> shots = new List<(string, Vector3, Vector3)>();
            // shown room by room (SidRoomView): the pieces carry their rooms, and the inner doors take you through
            public bool roomView;
            public List<(Vector3 at, Vector3 to, float yaw, int from, int into)> innerDoors = new List<(Vector3, Vector3, float, int, int)>();
            // each inner door's prompt verb ("Go upstairs"); null or missing: "Enter" and the room behind it
            public List<string> innerDoorVerbs = new List<string>();
            // a back door you can use (House 2's French doors): where it lets you in (facing yaw) and its E prompt out
            public Vector3? backArrive, backExit; public float backArriveYaw;
            // a garage (House 2): its "Open garage" prompt by the garage door, and where you come in from the real garage
            public Vector3? garageInside, garageArrive; public float garageArriveYaw;
        }

        /// <summary>The plan of this kind around these meshes (fresh from Build, or the shared meshes an installed frame
        /// already uses).</summary>
        static Plan MakePlan(string kind, List<Piece> pieces) => kind == HouseOne.Kind ? HouseOne.ToPlan(pieces) : kind == HouseTwo.Kind ? HouseTwo.ToPlan(pieces) : Template.ToPlan(pieces);

        /// <summary>One plot's interior: a room below the lot holding every interior plan (BuildFrame), the first one in
        /// use.  The lot's frame / arrive / exitDoor point at it; SidHousing switches plans per house type.</summary>
        static void BuildInterior(Transform root, SidHousePlot plot, float y, List<Plan> plans)
        {
            var roomGo = new GameObject("Interior " + plot.id + " (" + plot.label + ")");
            roomGo.transform.SetParent(root, false);
            roomGo.transform.position = new Vector3(plot.center.x, y, plot.center.y);
            plot.room = roomGo.AddComponent<SidRoom>();
            plot.interiors = new List<SidPlotInterior>();
            for (int i = 0; i < plans.Count; i++) plot.interiors.Add(BuildFrame(roomGo.transform, plot, plans[i], i == 0));
            var first = plot.interiors[0];
            plot.frame = first.frame; plot.arrive = first.arrive; plot.exitDoor = first.exitDoor;
            Report.Add("  " + plot.id + " interior at y " + y.ToString("F0") + " (frame yaw " + (plot.yaw + 180) % 360 + "): " + string.Join(", ", plans.Select(p => p.kind)));
        }

        /// <summary>One interior plan under a lot's room: its meshes under a frame (turned so that you walk in facing the
        /// way you walked up to the door), colliders, lights, the arrival spot, the way out and the SidInteriorLayout.
        /// Plans not in use are switched off.</summary>
        static SidPlotInterior BuildFrame(Transform roomT, SidHousePlot plot, Plan plan, bool active)
        {
            var frame = new GameObject(Plans[plan.kind]).transform; frame.SetParent(roomT, false);
            frame.localRotation = Quaternion.Euler(0, plot.yaw + 180, 0);
            var layout = frame.gameObject.AddComponent<SidInteriorLayout>();
            layout.houseType = plan.houseType;
            layout.size = new Vector2(2 * plan.hw, 2 * plan.hd); layout.ceiling = plan.h;
            layout.rooms = plan.rooms.ToList(); layout.roomNames = plan.roomNames.ToList(); layout.keepClear = plan.keepClear.ToList();
            // what hangs from the ceiling: decorate mode keeps tall pieces from standing through a lamp shade or a beam
            layout.overhead = plan.overhead.ToList();
            foreach (var p in plan.pieces)
            {
                var go = new GameObject(p.name); go.transform.SetParent(frame, false);
                go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = p.mat;
                mr.shadowCastingMode = p.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                if (p.name == "Garden") mr.receiveShadows = false;           // never darkened by the town's shadow far overhead
                // not batching-static: decorate mode hides walls and ceiling one renderer at a time (like the cottage's Home_* meshes)
                if (p.ceiling) layout.ceilingRenderers.Add(mr);
                if (p.wall) { layout.wallRenderers.Add(mr); layout.wallRendererInward.Add(p.inward); }
            }
            // walls, floor and ceiling you can't walk or look through
            var cols = new GameObject("Colliders").transform; cols.SetParent(frame, false);
            foreach (var (c, s, n) in plan.solids) { var g = new GameObject(n); g.transform.SetParent(cols, false); g.transform.localPosition = c; g.AddComponent<BoxCollider>().size = s; }
            // warm lights (no shadows: four lights at most, the forward renderer's per-pixel budget)
            foreach (var (at, range) in plan.lights)
            {
                var lg = new GameObject("Light"); lg.transform.SetParent(frame, false); lg.transform.localPosition = at;
                var light = lg.AddComponent<Light>(); light.type = LightType.Point; light.range = range;
                light.intensity = 0.9f; light.color = new Color(1f, 0.86f, 0.68f); light.shadows = LightShadows.None;      // the shop rooms' warm pendants
            }
            // in through the front door, facing into the room; out through it to the path (set when the house exists)
            var arrive = new GameObject("Arrive").transform; arrive.SetParent(frame, false); arrive.localPosition = plan.arrive; arrive.localRotation = Quaternion.identity;
            var exit = new GameObject("Exit House"); exit.transform.SetParent(frame, false); exit.transform.localPosition = plan.exitDoor;
            var door = exit.AddComponent<SidInteractable>();
            door.kind = SidKind.Door; door.id = "house_exit"; door.verb = "Exit House"; door.label = ""; door.key = "E"; door.radius = 1.8f; door.interior = false;
            layout.arrive = arrive; layout.exitDoor = exit.transform;
            Transform backArrive = null; SidInteractable backExit = null;
            if (plan.backArrive.HasValue && plan.backExit.HasValue)
            {
                backArrive = new GameObject("Arrive back").transform; backArrive.SetParent(frame, false);
                backArrive.localPosition = plan.backArrive.Value; backArrive.localRotation = Quaternion.Euler(0, plan.backArriveYaw, 0);
                var bx = new GameObject("Exit House back"); bx.transform.SetParent(frame, false); bx.transform.localPosition = plan.backExit.Value;
                backExit = bx.AddComponent<SidInteractable>();
                backExit.kind = SidKind.Door; backExit.id = "house_exit_back"; backExit.verb = "Go out the back"; backExit.label = ""; backExit.key = "E"; backExit.radius = 1.5f; backExit.interior = false;
            }
            layout.walls = plan.walls.Select(w => Seg(w, plan.h)).ToList();
            // partitions are two-faced: their other face is a wall of the room behind them
            foreach (var w in plan.walls.Where(w => w.partition))
            {
                var back = new Template.Wall { name = w.name + " (back)", a = w.a - w.n * w.thick + w.u * w.len, u = -w.u, n = -w.n, len = w.len, thick = w.thick, partition = true };
                foreach (var g in w.gaps) back.gaps.Add((w.len - g.s1, w.len - g.s0, g.y0, g.y1, g.kind));
                layout.walls.Add(Seg(back, plan.h));
            }
            if (plan.roomView) RoomView(frame, layout, plan);
            EditorUtility.SetDirty(layout);
            frame.gameObject.SetActive(active);
            string prefix = "housing_interior" + (plan.kind == SidPlotInterior.Cottage ? "" : "_" + plan.kind);
            if (Shots.All(s => !s.StartsWith(prefix + "_")))
                foreach (var (name, cam, look) in plan.shots)
                    Shots.Add(prefix + "_" + name + " 11 " + V(frame.TransformPoint(cam)) + " " + V(frame.TransformPoint(look)) + " 70");
            SidInteractable garageUse = null, garageExit = null; Transform garageArrive = null;
            if (plan.garageInside.HasValue && plan.garageArrive.HasValue)
            {
                var gu = new GameObject("Garage door inside"); gu.transform.SetParent(frame, false); gu.transform.localPosition = plan.garageInside.Value;
                garageUse = gu.AddComponent<SidInteractable>();
                garageUse.kind = SidKind.Garage; garageUse.id = "house_garage_inside"; garageUse.verb = "Open garage"; garageUse.label = ""; garageUse.key = "E"; garageUse.radius = 1.8f;
                // the way out into the real garage: a door with no prompt of its own (switched off), used by that prompt
                var gx = new GameObject("Out into the garage"); gx.transform.SetParent(gu.transform, false);
                garageExit = gx.AddComponent<SidInteractable>(); garageExit.kind = SidKind.Door; garageExit.id = "house_exit_garage"; garageExit.verb = ""; garageExit.label = ""; garageExit.interior = false;
                gx.SetActive(false);
                garageArrive = new GameObject("Arrive from the garage").transform; garageArrive.SetParent(frame, false);
                garageArrive.localPosition = plan.garageArrive.Value; garageArrive.localRotation = Quaternion.Euler(0, plan.garageArriveYaw, 0);
            }
            return new SidPlotInterior { kind = plan.kind, frame = frame, arrive = arrive, exitDoor = door, backArrive = backArrive, backExit = backExit,
                garageUse = garageUse, garageExit = garageExit, garageArrive = garageArrive };
        }

        /// <summary>A plan shown room by room: the SidRoomView with every piece's renderer and every light by room, and
        /// each inner door's E prompt on both sides ("Enter · Kitchen"), leading a step into the room behind it.</summary>
        static void RoomView(Transform frame, SidInteriorLayout layout, Plan plan)
        {
            var view = frame.gameObject.AddComponent<SidRoomView>();
            view.layout = layout;
            foreach (var mr in frame.GetComponentsInChildren<MeshRenderer>(true))
            {
                var p = plan.pieces.FirstOrDefault(x => x.name == mr.name && mr.transform.parent == frame);
                if (p == null) continue;
                view.renderers.Add(mr); view.masks.Add(p.rooms);
            }
            int RoomOf(Vector3 l)
            {
                for (int i = 0; i < plan.rooms.Length; i++) if (plan.rooms[i].Contains(new Vector2(l.x, l.z))) return i;
                return 0;
            }
            foreach (var light in frame.GetComponentsInChildren<Light>(true)) { view.lights.Add(light); view.lightMasks.Add(1 << RoomOf(light.transform.localPosition)); }
            var doors = new GameObject("Inner doors").transform; doors.SetParent(frame, false);
            for (int d = 0; d < plan.innerDoors.Count; d++)
            {
                var (at, to, yaw, from, into) = plan.innerDoors[d];
                string verb = d < plan.innerDoorVerbs.Count ? plan.innerDoorVerbs[d] : null;     // the stairs: "Go upstairs"
                string name = plan.roomNames[into];
                var target = new GameObject("Into " + name + " (from " + plan.roomNames[from] + ")").transform;
                target.SetParent(doors, false); target.localPosition = to; target.localRotation = Quaternion.Euler(0, yaw, 0);
                var go = new GameObject((verb ?? "Door to " + name) + " (in " + plan.roomNames[from] + ")"); go.transform.SetParent(doors, false); go.transform.localPosition = at;
                var it = go.AddComponent<SidInteractable>();
                it.kind = SidKind.Door; it.id = "house_room"; it.verb = verb ?? "Enter"; it.label = verb != null ? "" : name; it.key = "E"; it.radius = verb != null ? 1.6f : 1.3f;
                it.target = target; it.interior = true;
                view.doors.Add(it); view.doorRooms.Add(from);
            }
            EditorUtility.SetDirty(view);
        }

        /// <summary>Kinds 1 (window) and 4 (arched window) are windows; 0 (front door), 2 (doorway or shut inner door) and
        /// 3 (glazed doors that stay shut) keep the floor in front of them free.</summary>
        static SidWallSeg Seg(Template.Wall w, float height)
        {
            var seg = new SidWallSeg { a = w.a, b = w.a + w.u * w.len, height = height, inward = w.n, openings = new List<SidOpening>() };
            foreach (var g in w.gaps) seg.openings.Add(new SidOpening { from = g.s0, to = g.s1, bottom = g.y0, top = g.y1, door = g.kind != 1 && g.kind != 4 });
            return seg;
        }
    }
}
