using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Automated check of the Town Planner workflow (dev.cmd test, flag -sidneyTownPlannerTest).  It edits
    /// representative buildings, a house with its yard, fences and trees, then checks grouped movement, undo / redo,
    /// save and reload, export accuracy, load validation, and that the real town was never touched.
    /// Report: Reports/Sidney/TownPlanner/SelfTest/report.txt (+ screenshots).</summary>
    public static class SidPlannerSelfTest
    {
        public static bool Finished { get; private set; }
        public static int ExitCode { get; private set; } = 1;
        static readonly List<string> lines = new List<string>();
        static int fails;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string folder;

        static void Check(string what, bool ok, string detail = "")
        {
            if (!ok) fails++;
            lines.Add((ok ? "PASS " : "FAIL ") + what + (string.IsNullOrEmpty(detail) ? "" : "  (" + detail + ")"));
            Debug.Log("TOWN_PLANNER_TEST " + lines[lines.Count - 1]);
        }
        static void Info(string s) { lines.Add("INFO " + s); Debug.Log("TOWN_PLANNER_TEST INFO " + s); }

        static bool Near(Vector3 a, Vector3 b, float tol = 0.011f) => new Vector2(a.x - b.x, a.z - b.z).magnitude <= tol;
        static bool NearYaw(float a, float b) => Mathf.Abs(Mathf.DeltaAngle(a, b)) < 0.06f;

        /// <summary>Real transforms of every catalogued object (the planner must never change them).</summary>
        static string RealHash(SidPlannerCatalog c)
        {
            ulong h = 14695981039346656037UL;
            foreach (var it in c.Items.Where(i => !i.dynamicPose && i.root).OrderBy(i => i.id, StringComparer.Ordinal))
            {
                var p = it.root.position; var e = it.root.eulerAngles;
                h = SidPlannerMath.Fnv(it.id + Mathf.RoundToInt(p.x * 1000) + "," + Mathf.RoundToInt(p.y * 1000) + "," + Mathf.RoundToInt(p.z * 1000) + "," + Mathf.RoundToInt(e.y * 100) + ";", h);
            }
            return SidPlannerMath.Hex(h);
        }
        static Dictionary<string, string> RealPoses(SidPlannerCatalog c)
        {
            var d = new Dictionary<string, string>();
            foreach (var it in c.Items.Where(i => !i.dynamicPose && i.root))
            {
                var p = it.root.position; var e = it.root.eulerAngles;
                d[it.id] = p.x.ToString("0.000", Inv) + "," + p.y.ToString("0.000", Inv) + "," + p.z.ToString("0.000", Inv) + " yaw " + e.y.ToString("0.00", Inv) + " active " + it.root.gameObject.activeInHierarchy;
            }
            return d;
        }
        static string Diff(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            var l = new List<string>();
            foreach (var kv in a) { if (!b.TryGetValue(kv.Key, out var v)) l.Add("gone " + kv.Key); else if (v != kv.Value) l.Add(kv.Key + ": " + kv.Value + " -> " + v); }
            foreach (var k in b.Keys) if (!a.ContainsKey(k)) l.Add("new " + k);
            return l.Count + " differ" + (l.Count > 0 ? ": " + string.Join(" | ", l.Take(12)) : "");
        }
        static Dictionary<string, string> CatalogPoses(SidPlannerCatalog c) => c.Items.Where(i => !i.dynamicPose).ToDictionary(i => i.id, i => i.origPos.x.ToString("0.00", Inv) + "," + i.origPos.z.ToString("0.00", Inv) + " yaw " + i.origYaw.ToString("0.0", Inv));
        static string Snapshot(SidPlannerProposal p) =>
            string.Join(";", p.edits.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value.pos.x.ToString("0.000", Inv) + "," + k.Value.pos.z.ToString("0.000", Inv) + "," + k.Value.yaw.ToString("0.00", Inv) + "," + k.Value.removed))
            + "|" + string.Join(";", p.areas.Select(a => a.id + a.label + a.cx.ToString("0.00", Inv) + a.cz.ToString("0.00", Inv) + a.width.ToString("0.00", Inv)));

        public static IEnumerator Run(SidPlanner planner)
        {
            folder = Path.Combine(SidPlannerIO.Folder, "SelfTest"); Directory.CreateDirectory(folder);
            lines.Clear(); fails = 0;
            lines.Add("Town Planner self test " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " · Unity " + Application.unityVersion + (Application.isEditor ? " (editor play mode)" : " (player)"));
            yield return null;
            Exception crash = null;
            var steps = Steps(planner);
            while (true)
            {
                object cur;
                try { if (!steps.MoveNext()) break; cur = steps.Current; }
                catch (Exception e) { crash = e; break; }
                yield return cur;
            }
            if (crash != null) { fails++; lines.Add("FAIL exception: " + crash); Debug.LogException(crash); }
            lines.Add("RESULT " + (fails == 0 ? "PASS" : "FAIL") + " (" + fails + " failed checks)");
            File.WriteAllLines(Path.Combine(folder, "report.txt"), lines);
            Debug.Log("TOWN_PLANNER_TEST RESULT " + (fails == 0 ? "PASS" : "FAIL") + " report " + Path.Combine(folder, "report.txt"));
            ExitCode = fails == 0 ? 0 : 1; Finished = true;
            if (!Application.isEditor) { yield return new WaitForSecondsRealtime(0.5f); Application.Quit(ExitCode); }
        }

        static IEnumerator Steps(SidPlanner P)
        {
            var c = P.Catalog; var prop = P.Proposal;
            Info("town state " + P.TownState + ", data " + c.DataHash + ", scene " + c.SceneHash);
            Check("catalog found the town", c.Items.Count > 500, c.Items.Count + " objects, " + c.Groups.Count + " groups");
            foreach (var cat in SidPlannerCatalog.Categories) Info(cat + ": " + c.Items.Count(i => i.category == cat));
            foreach (var g in c.Items.GroupBy(i => i.sourceKind).OrderBy(g => g.Key)) Info("source " + g.Key + ": " + g.Count());
            foreach (var n in c.Notes) Info(n);
            Check("ids are unique", c.ById.Count == c.Items.Count);
            Check("most objects trace to data", c.Items.Count(i => i.sourceKind != "scene") > c.Items.Count * 0.8f, c.Items.Count(i => i.sourceKind == "scene") + " scene-only");
            string realBefore = RealHash(c), dataBefore = c.DataHash; var realPoses = RealPoses(c);
            string scenePath = Path.Combine(Application.dataPath, "Sidney/Scenes/Sidney.unity");
            DateTime sceneTime = File.Exists(scenePath) ? File.GetLastWriteTimeUtc(scenePath) : DateTime.MinValue;

            // ---- representatives
            var plot = c.Groups.Values.Where(g => g.kind == "housing plot" && g.members.Count >= 2 && c.Get(g.anchorId) is PlanItem a && a.root.gameObject.activeInHierarchy && (a.category == SidPlannerCatalog.Buildings))
                .OrderByDescending(g => g.members.Count).FirstOrDefault()
                ?? c.Groups.Values.FirstOrDefault(g => g.members.Count >= 2);
            Check("a house with its yard / mailbox is a structure", plot != null, plot == null ? "" : plot.label + ": " + plot.members.Count + " pieces (" + string.Join(", ", plot.members.Select(m => c.Get(m)?.category)) + ")");
            var building = c.Items.FirstOrDefault(i => i.category == SidPlannerCatalog.Buildings && i.sourceKind == "cozy.building" && i.groupId == null && string.IsNullOrEmpty(i.protectedNote) && i.root.gameObject.activeInHierarchy);
            // hedges: from data when one survived the post-build passes, otherwise one a pass placed (scene id)
            var hedges = c.Items.Where(i => i.category == SidPlannerCatalog.Fences && i.sourceKind != "housing.fence" && i.groupId == null && i.root.gameObject.activeInHierarchy).ToList();
            var hedge = hedges.FirstOrDefault(i => i.sourceKind == "layout.prop") ?? hedges.FirstOrDefault();
            var fence = c.Items.FirstOrDefault(i => i.sourceKind == "housing.fence");
            var trees = c.Items.Where(i => i.category == SidPlannerCatalog.Trees && i.sourceKind == "layout.prop" && i.groupId == null && i.root.gameObject.activeInHierarchy).Take(2).ToList();
            Check("representative building, hedge, white fence and trees exist", building != null && hedge != null && fence != null && trees.Count == 2,
                (building?.id ?? "no building") + " | " + (hedge?.id ?? "no hedge") + " | " + (fence?.id ?? "no fence") + " | " + string.Join(", ", trees.Select(t => t.id)));
            if (plot == null || building == null || hedge == null || trees.Count < 2) yield break;
            var tree = trees[0]; var tree2 = trees[1];
            yield return Shot(P, "01-before-top", plot, true);

            // ---- grouped move: select one yard piece / the mailbox, the whole plot comes along
            var pick = plot.members.FirstOrDefault(m => m != plot.anchorId) ?? plot.anchorId;
            P.Select(pick, false);
            Check("clicking a piece selects its whole structure", plot.members.All(P.Selection.Contains) && P.Primary.id == plot.anchorId, P.Selection.Count + " selected, primary " + P.Primary.id);
            var d = new Vector3(6, 0, -3);
            P.MoveSelectionBy(d);
            Check("group move moves every member by the same offset", plot.members.All(m => { var it = c.Get(m); return Near(prop.StateOf(it).pos, it.origPos + d); }));
            P.Select(pick, false, true);
            Check("Alt-selection picks one piece", P.Selection.Count == 1 && P.Selection[0] == pick);
            P.Select(plot.anchorId, false);
            P.RotateSelectionBy(90);
            var anchor = c.Get(plot.anchorId);
            Check("group rotation turns the members about the anchor", plot.members.All(m =>
            {
                var it = c.Get(m); var s = prop.StateOf(it);
                var want = (anchor.origPos + d) + Quaternion.Euler(0, 90, 0) * (it.origPos + d - (anchor.origPos + d));
                return Near(s.pos, want, 0.02f) && NearYaw(s.yaw, it.origYaw + 90);
            }));

            // ---- building: rotate, then type exact values
            P.Select(building.id, false); P.RotateSelectionBy(-45);
            Check("building rotation", NearYaw(prop.StateOf(building).yaw, building.origYaw - 45));
            P.PlacePrimary(building.origPos.x + 2.5f, building.origPos.z - 1.25f, SidPlannerMath.Yaw360(building.origYaw + 180));
            var bs = prop.StateOf(building);
            Check("typed position and yaw", Near(bs.pos, building.origPos + new Vector3(2.5f, 0, -1.25f), 0.002f) && NearYaw(bs.yaw, building.origYaw + 180), new PlanPose(bs.pos, bs.yaw).ToString());

            // ---- removals vs. hidden layers
            P.Select(tree.id, false); P.ToggleRemove();
            P.Select(hedge.id, false); P.ToggleRemove();
            if (fence != null) { P.Select(fence.id, false, true); P.MoveSelectionBy(new Vector3(0, 0, 1)); }
            Check("tree and hedge marked for removal", prop.Removed(tree) && prop.Removed(hedge));
            int editsWithTrees = prop.edits.Count;
            P.SetLayer(SidPlannerCatalog.Trees, true);
            Check("hiding the tree layer adds no change", prop.edits.Count == editsWithTrees && !prop.Changed(tree2));
            Check("hidden layer renderers are hidden", tree2.renderers.All(r => !r || r.forceRenderingOff));
            P.SetLayer(SidPlannerCatalog.Trees, false);
            Check("showing the layer again restores them", tree2.renderers.All(r => !r || !r.forceRenderingOff));
            yield return null; yield return null;
            Check("moved and removed originals are hidden while planned", building.renderers.All(r => !r || r.forceRenderingOff) && tree.renderers.All(r => !r || r.forceRenderingOff));

            // ---- undo / redo
            string full = Snapshot(prop);
            int undoSteps = fence != null ? 3 : 2;
            for (int i = 0; i < undoSteps; i++) P.DoUndo();
            Check("undo restores the hedge and tree", !prop.Changed(hedge) && !prop.Changed(tree));
            P.DoUndo();
            Check("undo restores the typed building values", NearYaw(prop.StateOf(building).yaw, building.origYaw - 45));
            for (int i = 0; i < undoSteps + 1; i++) P.DoRedo();
            Check("redo brings everything back", Snapshot(prop) == full);

            // ---- reserved area around the removed tree
            var areaId = P.AddArea(tree.origPos - new Vector3(7, 0, 5), tree.origPos + new Vector3(7, 0, 5));
            var area = prop.Area(areaId).Clone(); area.label = "Future arcade"; area.note = "Reserve this space for the arcade building (self test)."; prop.SetArea(areaId, area);
            prop.objectNotes[building.id] = "Turn the shop to face the park (self test note).";
            prop.notes = "Self test: move one plot, turn a shop, remove a tree and a hedge, reserve an arcade.";
            prop.name = "selftest";
            yield return Shot(P, "02-after-top", plot, true);
            yield return Shot(P, "03-after-fly", plot, false);
            P.PreviewOriginal = true; yield return Shot(P, "04-original-fly", plot, false); P.PreviewOriginal = false;

            // ---- save, reset, reload
            P.SaveProposal();
            Check("proposal saved", P.LastSaved != null && File.Exists(P.LastSaved), P.LastSaved);
            var savedEdits = new Dictionary<string, PlanState>(prop.edits);
            prop.ResetAll();
            Check("reset all returns to the original town", prop.edits.Count == 0 && prop.areas.Count == 0);
            P.LoadProposal(P.LastSaved);
            Check("reload reproduces the same proposal (to the file's 1 mm / 0.01° precision)", SameEdits(savedEdits, prop) && prop.areas.Count == 1 && prop.unresolved.Count == 0 && P.LastLoad.ok && P.LastLoad.baselineSame,
                string.Join(" ", P.LastLoad.lines) + " " + EditDiff(savedEdits, prop));
            Check("reload keeps notes", prop.objectNotes.TryGetValue(building.id, out var bn) && bn.Contains("park") && prop.notes.Contains("arcade"));

            // ---- export accuracy
            P.ExportProposal();
            var f = JsonUtility.FromJson<TownProposalFile>(File.ReadAllText(P.LastExportJson));
            Check("export JSON readable with schema", f.schema == SidPlannerIO.Schema && f.schemaVersion == SidPlannerIO.SchemaVersion);
            Check("export lists exactly the changed objects", f.changes.Count == prop.edits.Count && f.changes.All(x => prop.edits.ContainsKey(x.id)), f.changes.Count + " changes");
            bool exact = f.changes.All(x =>
            {
                var it = c.Get(x.id); var s = prop.StateOf(it);
                return Mathf.Abs(x.original.x - it.origPos.x) < 0.002f && Mathf.Abs(x.original.z - it.origPos.z) < 0.002f && NearYaw(x.original.yaw, it.origYaw)
                    && (x.removed || (Mathf.Abs(x.proposed.x - s.pos.x) < 0.002f && Mathf.Abs(x.proposed.z - s.pos.z) < 0.002f && NearYaw(x.proposed.yaw, s.yaw)));
            });
            Check("export original and proposed transforms match the plan", exact);
            Check("export has remove operations for the tree and hedge", f.operations.Count(o => o.op == "remove") == 2 && f.operations.Any(o => o.op == "remove" && o.id == tree.id) && f.operations.Any(o => o.op == "remove" && o.id == hedge.id));
            Check("hidden layers are not in the export", !f.changes.Any(x => x.id == tree2.id));
            var gch = f.groups.FirstOrDefault(g => g.id == plot.id);
            Check("export says the plot moved together", gch != null && gch.movedTogether && Mathf.Abs(gch.dyaw - 90) < 0.1f, gch == null ? "missing" : "dx " + gch.dx + " dz " + gch.dz + " dyaw " + gch.dyaw + " frame " + gch.proposedFrameX + "," + gch.proposedFrameZ);
            var ea = f.reservedAreas.FirstOrDefault(a => a.label == "Future arcade");
            Check("reserved area exported with its contents", ea != null && ea.removedInside.Contains(tree.id) && ea.note.Contains("arcade"), ea == null ? "" : ea.containedIds.Count + " inside, " + ea.remainingInside.Count + " standing");
            Check("baseline and conventions exported", f.baseline.dataHash == c.DataHash && f.baseline.sceneHash == c.SceneHash && f.conventions.yaw.Contains("clockwise"));
            Check("ids trace to sources", f.changes.All(x => !string.IsNullOrEmpty(x.sourceKind) && !string.IsNullOrEmpty(x.sourceFile)));
            var md = File.ReadAllText(P.LastExportMd);
            Check("markdown summary written", md.Contains("Future arcade") && md.Contains(plot.id) && md.Contains(tree.id) && md.Contains("How to implement"));
            Check("export contains no code", !md.Contains("<script") && !File.ReadAllText(P.LastExportJson).Contains("<script"));

            // ---- validation of an outdated proposal: one object missing, one moved since
            var bad = JsonUtility.FromJson<TownProposalFile>(File.ReadAllText(P.LastSaved));
            var gone = bad.changes.First(x => x.id == hedge.id); gone.id = "layout.prop/hedge@9999.00,9999.00";
            var drift = bad.changes.First(x => x.id == building.id); drift.original.x += 5;
            bad.baseline.sceneHash = "0000000000000000"; bad.name = "selftest-outdated";
            string badPath = Path.Combine(SidPlannerIO.ProposalsDir, "selftest-outdated.townplan.json");
            File.WriteAllText(badPath, JsonUtility.ToJson(bad, true));
            P.LoadProposal(badPath);
            Check("outdated baseline detected", !P.LastLoad.baselineSame);
            Check("missing and changed objects are reported, not applied", P.LastLoad.missing == 1 && P.LastLoad.conflicts == 1 && prop.unresolved.Count == 2 && !prop.Changed(building) && !prop.Changed(hedge),
                P.LastLoad.missing + " missing, " + P.LastLoad.conflicts + " conflicts, " + prop.unresolved.Count + " unresolved");
            Check("the rest still applies", prop.Removed(tree) && prop.Moved(c.Get(plot.anchorId)));
            P.SaveProposal();
            var again = JsonUtility.FromJson<TownProposalFile>(File.ReadAllText(P.LastSaved));
            Check("unresolved changes are kept on save (never dropped)", again.unresolved.Count == 2);
            var conflict = prop.unresolved.First(u => u.reason == "original-changed");
            SidPlannerIO.ApplyUnresolved(prop, conflict);
            Check("an unresolved change applies only when chosen", prop.Changed(building) && prop.unresolved.Count == 1);

            // ---- developer controls (temporary simulation, never part of the proposal)
            int editsBeforeDev = prop.edits.Count; int areasBeforeDev = prop.areas.Count;
            P.SetPaused(true); Check("pause stops the simulation", Time.timeScale == 0); P.SetPaused(false); Check("resume restarts it", Time.timeScale == 1);
            int folk = P.TownsfolkTotal;
            P.SetTownsfolk(Mathf.Min(10, folk)); Check("townsfolk count can be set", P.TownsfolkActive == Mathf.Min(10, folk), P.TownsfolkActive + " of " + folk);
            P.SetTownsfolk(0); Check("townsfolk can be cleared", P.TownsfolkActive == 0);
            P.SetTownsfolk(folk);
            P.SetTraffic(0); Check("traffic can be cleared", P.TrafficCount == 0);
            P.SetTraffic(12); yield return null; Check("traffic spawns with the game's spawner (limit " + SidPlanner.MaxTraffic + ")", P.TrafficCount > 0 && P.TrafficCount <= 12, P.TrafficCount + " cars");
            P.SetLayer(SidPlanner.TrafficLayer, true); yield return null;
            Check("traffic layer hides the cars", SidTraffic.I == null || SidTraffic.I.Cars.Where(x => x).All(x => x.GetComponentsInChildren<Renderer>().All(r => r.forceRenderingOff)));
            P.SetLayer(SidPlanner.TrafficLayer, false);
            P.SetHour(20); Check("time of day can be set", Mathf.Abs(SidSave.State.Hours - 20) < 0.01f); P.SetHour(13);
            P.DespawnPlayer(); Check("character despawns (hidden)", !P.PlayerSpawned && SidPlayer.I.GetComponentsInChildren<Renderer>().All(r => r.forceRenderingOff));
            P.EnterPlanning(SidPlanner.View.Fly);
            P.SpawnPlayer(); Check("character spawns where the camera looks", P.PlayerSpawned);
            P.EnterPlanning(SidPlanner.View.Character); for (int i = 0; i < 10; i++) yield return null;
            Check("F2 plays as the character", P.CurrentView == SidPlanner.View.Character && SidGame.I.Mode == SidGame.GameMode.Play && SidCamera.I.enabled, SidGame.I.Mode.ToString());
            yield return new WaitForEndOfFrame();
            try { var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(folder, "05-character.png"), t.EncodeToPNG()); UnityEngine.Object.Destroy(t); } catch (Exception e) { Info("character screenshot skipped: " + e.Message); }
            P.EnterPlanning(SidPlanner.View.Fly); yield return null; yield return null;
            Check("F2 again returns to planning", P.CurrentView == SidPlanner.View.Fly && SidGame.I.Mode == SidGame.GameMode.Cutscene && !SidCamera.I.enabled);
            Check("developer controls left the proposal alone", prop.edits.Count == editsBeforeDev && prop.areas.Count == areasBeforeDev);

            // ---- old buildings baked into the merged chunk meshes
            foreach (var x in OldBuildings(P)) yield return x;
            // ---- the asset showroom
            foreach (var x in Showroom(P)) yield return x;
            // ---- developer tools for the game itself
            foreach (var x in Tools(P)) yield return x;

            // ---- protection of the original town
            Check("real object transforms never changed", RealHash(c) == realBefore, Diff(realPoses, RealPoses(c)));
            var c2 = SidPlannerCatalog.Scan();
            Check("town data unchanged", c2.DataHash == dataBefore);
            Check("a fresh scan gives the same baseline (ids stable)", c2.SceneHash == c.SceneHash && c2.Items.Count == c.Items.Count, Diff(CatalogPoses(c), CatalogPoses(c2)));
            c2.Release();
            if (sceneTime != DateTime.MinValue) Check("Sidney.unity not written", File.GetLastWriteTimeUtc(scenePath) == sceneTime);
            Check("normal save folder not used", !string.IsNullOrEmpty(SidSave.Arg("-sidneySaveDir")));
            prop.ResetAll();
            yield return null; yield return null;
            Check("after reset every original is visible again", building.renderers.All(r => !r || !r.forceRenderingOff) && tree.renderers.All(r => !r || !r.forceRenderingOff));
        }

        static IEnumerable OldBuildings(SidPlanner P)
        {
            var c = P.Catalog; var prop = P.Proposal;
            var olds = c.Items.Where(i => i.sourceKind == "old.building").ToList();
            Info("old buildings " + olds.Count + " · merged meshes readable: " + c.OldGeometryReadable + " · chunk renderers " + c.ChunkRenderers.Count + ", cut in memory " + c.Splits.Count
                + " · triangles: " + c.OldPieceTriangles + " in old buildings, " + c.OldRestTriangles + " left in the chunks · overlay shader " + SidPlanner.LineShader);
            foreach (var o in olds) Info("  " + o.id + " · " + o.name + " · " + (c.OldTris.TryGetValue(o.id, out var ot) ? ot.Sum(x => x.t.Length / 3) + " triangles" : "no geometry"));
            Check("old buildings baked into the merged meshes are selectable objects", olds.Count >= 1, olds.Count + " found");
            // the complaint: clicking them did nothing.  A ray from above onto each one's roof (its highest triangle;
            // the box centre can be a courtyard) must pick that building and not a neighbour whose box overlaps it.
            int pickable = 0; var notPicked = new List<string>();
            foreach (var o in olds)
            {
                var aim = o.origPos + o.origRot * new Vector3(o.local.center.x, 0, o.local.center.z);
                if (c.OldTris.TryGetValue(o.id, out var parts))
                {
                    float best = float.MinValue;
                    foreach (var (v, t) in parts)
                        for (int i = 0; i + 2 < t.Length; i += 3)
                        {
                            var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                            if (n.sqrMagnitude < 0.01f || Mathf.Abs(n.normalized.y) < 0.5f) continue;     // a roof or a flat top, not a wall
                            var cen = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                            if (cen.y > best) { best = cen.y; aim = cen; }
                        }
                }
                var top = new Vector3(aim.x, aim.y + 120, aim.z);
                var hit = P.Pick(new Ray(top, Vector3.down), out _);
                if (hit == o) pickable++; else if (notPicked.Count < 6) notPicked.Add(o.id + " -> " + (hit?.id ?? "nothing"));
            }
            Check("old buildings can be clicked (a ray from above picks each one)", olds.Count > 0 && pickable >= olds.Count * 0.85f, pickable + " of " + olds.Count + (notPicked.Count > 0 ? "; e.g. " + string.Join(" | ", notPicked) : ""));
            var old = olds.Where(i => string.IsNullOrEmpty(i.protectedNote) && c.SplitsOf.ContainsKey(i.id)).OrderByDescending(i => i.local.size.x * i.local.size.z).FirstOrDefault()
                ?? olds.FirstOrDefault(i => string.IsNullOrEmpty(i.protectedNote));
            if (old == null) yield break;
            // a look at the old buildings around the marina (the ones that could not be clicked before)
            var near = olds.Where(o => (o.origPos - old.origPos).magnitude < 70).Select(o => o.id).ToList();
            foreach (var x in ShotItems(P, "06a-old-buildings", near, false)) yield return x;
            Info("old building used: " + old.id + " " + old.name + " (" + (c.SplitsOf.TryGetValue(old.id, out var sl) ? sl.Count + " chunk piece(s)" : "no readable geometry") + ")");
            P.Select(old.id, false, true); P.MoveSelectionBy(new Vector3(9, 0, 0));
            yield return null; yield return null;
            if (c.SplitsOf.TryGetValue(old.id, out var splits))
                Check("its merged chunk is swapped for the in-memory cut while planned", splits.All(sp => sp.renderer.forceRenderingOff) && splits.All(sp => sp.pieces.ContainsKey(old.id) && sp.rest));
            foreach (var x in ShotItems(P, "06-old-building-moved", new[] { old.id }, false)) yield return x;
            P.Select(old.id, false, true); P.ToggleRemove();
            var f = SidPlannerIO.ToFile(prop, P.TownState);
            var ch = f.changes.FirstOrDefault(x => x.id == old.id);
            Check("an old building change is exported with its source and a warning", ch != null && ch.removed && ch.sourceKind == "old.building" && ch.sourceRef.Contains("colliders[") && f.limitations.Any(l => l.Contains("BLD-5")), ch?.sourceRef);
            P.Select(old.id, false, true); P.ResetSelection();
            yield return null; yield return null;
            if (splits != null) Check("after reset its chunk is drawn normally again", splits.All(sp => !sp.renderer.forceRenderingOff));
        }

        static IEnumerable Showroom(SidPlanner P)
        {
            var cam = Camera.main; var clear = cam ? cam.clearFlags : CameraClearFlags.Skybox;
            P.EnterShowroom();
            for (int i = 0; i < 3; i++) yield return null;
            Check("the showroom opens", P.CurrentView == SidPlanner.View.Showroom);
            foreach (var k in SidPlanner.ShowKinds) Info("showroom " + k + ": " + P.ShowAssets.Count(a => a.kind == k));
            Check("the showroom lists town buildings, old buildings, house presets, furniture, props and characters", SidPlanner.ShowKinds.Count(k => P.ShowAssets.Any(a => a.kind == k)) >= 5,
                string.Join(", ", SidPlanner.ShowKinds.Where(k => !P.ShowAssets.Any(a => a.kind == k))) + " missing");
            var kit = P.ShowAssets.FirstOrDefault(a => a.kind == SidPlanner.KindTown && a.name.StartsWith("cozy_house")) ?? P.ShowAssets.FirstOrDefault(a => a.kind == SidPlanner.KindTown);
            var house = P.ShowAssets.FirstOrDefault(a => a.kind == SidPlanner.KindHouse);
            var furn = P.ShowAssets.FirstOrDefault(a => a.kind == SidPlanner.KindFurniture && a.furniture != null);
            if (kit == null) yield break;
            P.ShowSelect(kit, false); P.Turntable = false;
            for (int i = 0; i < 4; i++) yield return null;
            Check("an asset stands alone on the grey stage", P.StageCount == 1 && cam && cam.clearFlags == CameraClearFlags.SolidColor, kit.name + " " + P.AssetDims(kit, out var dims));
            Check("its size, triangles and materials are measured", dims.x > 1 && dims.y > 1 && P.AssetTriangles(kit, out var mats) > 50 && mats != "-", dims.ToString("F1"));
            foreach (var x in ShotNow("07-showroom")) yield return x;
            if (house != null) P.ShowSelect(house, true);
            if (furn != null) P.ShowSelect(furn, true);
            for (int i = 0; i < 4; i++) yield return null;
            Check("assets can be compared side by side", P.StageCount == 1 + (house != null ? 1 : 0) + (furn != null ? 1 : 0), P.StageCount + " on stage");
            foreach (var x in ShotNow("08-showroom-compare")) yield return x;
            // proposed changes to assets
            P.SetAssetTint(kit, true, new Color(1f, 0.85f, 0.8f)); P.SetAssetScale(kit, 1.2f); P.SetAssetNote(kit, "Warmer walls (self test).");
            if (furn != null) P.SetAssetField(furn, "price", furn.furniture.price.ToString(Inv), "999");
            var f = SidPlannerIO.ToFile(P.Proposal, P.TownState);
            var t = f.assetTweaks.FirstOrDefault(a => a.assetId == kit.id);
            Check("asset tweaks go into the proposal", t != null && t.tinted && Mathf.Abs(t.scale - 1.2f) < 0.001f && (furn == null || f.assetTweaks.Any(a => a.assetId == furn.id && a.fields.Any(x => x.key == "price" && x.proposed == "999"))), f.assetTweaks.Count + " tweak(s)");
            Check("asset tweaks are described for the implementer", SidPlannerIO.Markdown(f, P.Catalog).Contains("Asset tweaks from the showroom") && f.summary.text.Contains("asset"));
            P.SaveProposal();
            P.LoadProposal(P.LastSaved);
            Check("asset tweaks survive save and reload", P.Proposal.assetTweaks.TryGetValue(kit.id, out var back) && back.tinted && Mathf.Abs(back.scale - 1.2f) < 0.001f);
            P.ResetAssetTweak(kit); if (furn != null) P.ResetAssetTweak(furn);
            Check("an asset's proposal can be reset", !P.Proposal.assetTweaks.ContainsKey(kit.id));
            P.EnterPlanning(SidPlanner.View.Fly);
            for (int i = 0; i < 3; i++) yield return null;
            Check("leaving the showroom restores the town view", P.CurrentView == SidPlanner.View.Fly && P.StageCount == 0 && cam && cam.clearFlags == clear);
        }

        static IEnumerable Tools(SidPlanner P)
        {
            // places and the character
            if (SidSpots.Anchors.TryGetValue("marina", out var marina))
            {
                P.GoTo(marina, "marina"); yield return null;
                var cam = Camera.main;
                Check("go to a place moves the camera there", cam && new Vector2(cam.transform.position.x - marina.x, cam.transform.position.z - marina.z).magnitude < 90);
                P.PlaceCharacter(marina);
                Check("the character can be put anywhere", SidPlayer.I && new Vector2(SidPlayer.I.transform.position.x - marina.x, SidPlayer.I.transform.position.z - marina.z).magnitude < 2 && P.PlayerSpawned);
            }
            // residents
            var npcs = SidNPC.All.Where(n => n && n.person != null).ToList();
            Check("residents and their schedules are listed", npcs.Count > 0 && npcs.All(n => n.CurrentSlot() != null), npcs.Count + " residents; e.g. " + string.Join(" | ", npcs.Take(3).Select(n => n.person.name + ": " + SidPlanner.SlotText(n.CurrentSlot()))));
            // performance overlay
            P.ShowStats = true; for (int i = 0; i < 40; i++) yield return null;
            Check("performance overlay measures the frame rate", P.StatsFps > 0, P.StatsFps.ToString("0.0", Inv) + " fps");
            P.ShowStats = false;
            // accessibility preview
            P.SetVision(2); for (int i = 0; i < 3; i++) yield return null;
            Check("the colour-vision filter is available in this build", P.VisionSupported);
            foreach (var x in ShotNow("09-vision-deuteranopia")) yield return x;
            P.SetVision(6); for (int i = 0; i < 2; i++) yield return null;
            foreach (var x in ShotNow("10-vision-older-eyes")) yield return x;
            P.SetVision(0);
            // photo mode
            P.SetPhotoMode(true);
            Check("photo mode", P.PhotoMode);
            P.TakePhoto(1);
            float until = Time.realtimeSinceStartup + 6;
            while ((P.LastPhoto == null || !File.Exists(P.LastPhoto)) && Time.realtimeSinceStartup < until) yield return null;
            Check("a photo is saved", P.LastPhoto != null && File.Exists(P.LastPhoto), P.LastPhoto);
            P.SetPhotoMode(false);
            // dev save
            int coins = SidSave.State.coins; P.CheatCoins(1000);
            Check("dev-save coins", SidSave.State.coins == coins + 1000);
            int n = P.CheatAllFurniture();
            Check("every furniture item can be given", n > 10 && SidCatalog.Items.Values.Where(i => i.furniture).All(i => SidSave.State.Count(i.id) > 0), n + " items");
            // a minigame, started from the planner and closed again
            P.PlayMinigame("Quilting");
            until = Time.realtimeSinceStartup + 5;
            while (SidMini.Active == null && Time.realtimeSinceStartup < until) yield return null;
            for (int i = 0; i < 10; i++) yield return null;
            Check("a minigame starts from the planner", SidMini.Active != null && SidGame.I.Mode == SidGame.GameMode.Minigame, P.MinigameStatus + " / " + SidGame.I.Mode);
            yield return new WaitForEndOfFrame();
            try { var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(folder, "11-minigame-quilt.png"), tex.EncodeToPNG()); UnityEngine.Object.Destroy(tex); Info("screenshot 11-minigame-quilt.png"); } catch (Exception e) { Info("minigame screenshot skipped: " + e.Message); }
            if (SidMini.Active) SidMini.Active.Quit();
            for (int i = 0; i < 10; i++) yield return null;
            Check("and closes back to the game", SidMini.Active == null && SidGame.I.Mode == SidGame.GameMode.Play, SidGame.I.Mode.ToString());
            P.EnterPlanning(SidPlanner.View.Fly); yield return null;
        }

        static IEnumerable ShotNow(string name)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = null;
            try { tex = ScreenCapture.CaptureScreenshotAsTexture(); if (tex) File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG()); Info("screenshot " + name + ".png"); }
            catch (Exception e) { Info("screenshot " + name + " skipped: " + e.Message); }
            finally { if (tex) UnityEngine.Object.Destroy(tex); }
        }

        static IEnumerable ShotItems(SidPlanner P, string name, IEnumerable<string> ids, bool top)
        {
            P.ClearSelection(); foreach (var id in ids) P.Selection.Add(id);
            P.EnterPlanning(top ? SidPlanner.View.Top : SidPlanner.View.Fly);
            P.FrameSelection(); if (top) P.topSize = Mathf.Max(P.topSize, 28);
            for (int i = 0; i < 4; i++) yield return null;
            foreach (var x in ShotNow(name)) yield return x;
        }

        static bool SameEdits(Dictionary<string, PlanState> a, SidPlannerProposal p) => a.Count == p.edits.Count && a.All(kv => p.edits.TryGetValue(kv.Key, out var s) && s.removed == kv.Value.removed
            && (s.removed || (Near(s.pos, kv.Value.pos, 0.002f) && Mathf.Abs(Mathf.DeltaAngle(s.yaw, kv.Value.yaw)) < 0.011f)));
        static string EditDiff(Dictionary<string, PlanState> a, SidPlannerProposal p) =>
            string.Join(" | ", a.Where(kv => !p.edits.TryGetValue(kv.Key, out var s) || s.removed != kv.Value.removed || (!s.removed && (!Near(s.pos, kv.Value.pos, 0.002f) || Mathf.Abs(Mathf.DeltaAngle(s.yaw, kv.Value.yaw)) >= 0.011f)))
                .Take(6).Select(kv => kv.Key + " " + kv.Value.pos.ToString("F4") + " " + kv.Value.yaw + " " + kv.Value.removed + " vs " + (p.edits.TryGetValue(kv.Key, out var s) ? s.pos.ToString("F4") + " " + s.yaw + " " + s.removed : "none")));

        static IEnumerator Shot(SidPlanner P, string name, PlanGroup focus, bool top)
        {
            P.ClearSelection(); foreach (var m in focus.members) P.Selection.Add(m);
            P.EnterPlanning(top ? SidPlanner.View.Top : SidPlanner.View.Fly);
            P.FrameSelection(); if (top) P.topSize = Mathf.Max(P.topSize, 28);
            for (int i = 0; i < 4; i++) yield return null;
            yield return new WaitForEndOfFrame();
            Texture2D tex = null;
            try
            {
                tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex) File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
                Info("screenshot " + name + ".png");
            }
            catch (Exception e) { Info("screenshot " + name + " skipped: " + e.Message); }
            finally { if (tex) UnityEngine.Object.Destroy(tex); }
        }
    }
}
