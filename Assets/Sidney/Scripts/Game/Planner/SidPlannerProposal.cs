using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The proposal being edited: planned states, reserved areas, notes, undo / redo.  Pure data: the scene is
    /// never changed by it (SidPlanner draws the proposal on top of the untouched town).</summary>
    public sealed class SidPlannerProposal
    {
        public string name = "town-plan", notes = "", createdUtc;
        public readonly Dictionary<string, PlanState> edits = new Dictionary<string, PlanState>();
        public readonly List<PlanArea> areas = new List<PlanArea>();
        public readonly Dictionary<string, string> objectNotes = new Dictionary<string, string>();
        public readonly List<PlanUnresolved> unresolved = new List<PlanUnresolved>();
        /// <summary>Showroom proposals for assets themselves (tint, scale, catalogue fields), by asset id.  Not in the undo history.</summary>
        public readonly Dictionary<string, PlanAssetTweak> assetTweaks = new Dictionary<string, PlanAssetTweak>();
        public SidPlannerCatalog catalog;
        public int Revision { get; private set; }
        /// <summary>Mark the proposal as changed outside an edit (a load).</summary>
        public void Touch() => Revision++;

        // ---------------------------------------------------------------- state
        public PlanState StateOf(PlanItem it) => edits.TryGetValue(it.id, out var s) ? s : it.Original;
        public bool Changed(PlanItem it) => edits.ContainsKey(it.id);
        public bool Removed(PlanItem it) => edits.TryGetValue(it.id, out var s) && s.removed;
        public bool Moved(PlanItem it) => edits.TryGetValue(it.id, out var s) && !s.removed;

        void SetRaw(string id, PlanState? s)
        {
            if (s == null) edits.Remove(id); else edits[id] = s.Value;
            Revision++;
        }
        static PlanState Normal(PlanItem it, PlanState s) { s.yaw = SidPlannerMath.Yaw360(s.yaw); s.pos.y = it.origPos.y; return s; }

        // ---------------------------------------------------------------- undo / redo
        class Change { public string id; public PlanState? before, after; public PlanArea areaBefore, areaAfter; public string areaId; }
        class Command { public string label; public readonly List<Change> changes = new List<Change>(); }
        readonly List<Command> undo = new List<Command>(), redo = new List<Command>();
        Command open;
        public bool CanUndo => undo.Count > 0; public bool CanRedo => redo.Count > 0;
        public string UndoLabel => undo.Count > 0 ? undo[undo.Count - 1].label : ""; public string RedoLabel => redo.Count > 0 ? redo[redo.Count - 1].label : "";

        public void Begin(string label) { if (open == null) open = new Command { label = label }; }
        public void End()
        {
            if (open == null) return;
            var c = open; open = null;
            c.changes.RemoveAll(ch => ch.id != null && Eq(ch.before, ch.after));
            if (c.changes.Count == 0) return;
            undo.Add(c); redo.Clear();
            if (undo.Count > 500) undo.RemoveAt(0);
        }
        static bool Eq(PlanState? a, PlanState? b) => a == null ? b == null : b != null && a.Value.Same(b.Value);

        /// <summary>Plan a state for an object (inside Begin/End).  A state equal to the original clears the edit.</summary>
        public void Set(PlanItem it, PlanState s)
        {
            s = Normal(it, s);
            PlanState? before = edits.TryGetValue(it.id, out var b) ? b : (PlanState?)null;
            PlanState? after = s.Same(it.Original) ? (PlanState?)null : s;
            Record(new Change { id = it.id, before = before, after = after });
            SetRaw(it.id, after);
        }
        public void Reset(PlanItem it) { if (edits.ContainsKey(it.id)) Set(it, it.Original); }

        void Record(Change c)
        {
            bool solo = open == null; if (solo) Begin("edit");
            // keep the first 'before' of an object within one command
            var prev = c.id != null ? open.changes.FirstOrDefault(x => x.id == c.id) : open.changes.FirstOrDefault(x => x.areaId != null && x.areaId == c.areaId);
            if (prev != null) { prev.after = c.after; prev.areaAfter = c.areaAfter; } else open.changes.Add(c);
            if (solo) End();
        }

        public PlanArea Area(string id) => areas.FirstOrDefault(a => a.id == id);
        public void SetArea(string id, PlanArea after)
        {
            var cur = Area(id);
            Record(new Change { areaId = id, areaBefore = cur?.Clone(), areaAfter = after?.Clone() });
            ApplyArea(id, after);
        }
        void ApplyArea(string id, PlanArea a)
        {
            int i = areas.FindIndex(x => x.id == id);
            if (a == null) { if (i >= 0) areas.RemoveAt(i); }
            else if (i >= 0) areas[i] = a.Clone(); else areas.Add(a.Clone());
            Revision++;
        }
        public string NewAreaId() { int n = 1; while (areas.Any(a => a.id == "area-" + n)) n++; return "area-" + n; }

        public bool Undo() { if (undo.Count == 0) return false; var c = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1); Play(c, true); redo.Add(c); return true; }
        public bool Redo() { if (redo.Count == 0) return false; var c = redo[redo.Count - 1]; redo.RemoveAt(redo.Count - 1); Play(c, false); undo.Add(c); return true; }
        void Play(Command c, bool back)
        {
            foreach (var ch in back ? Enumerable.Reverse(c.changes) : c.changes)
            {
                if (ch.id != null) SetRaw(ch.id, back ? ch.before : ch.after);
                else ApplyArea(ch.areaId, back ? ch.areaBefore : ch.areaAfter);
            }
        }
        public void ClearHistory() { undo.Clear(); redo.Clear(); open = null; }

        /// <summary>Back to the original town (one undoable step).</summary>
        public void ResetAll()
        {
            Begin("reset proposal");
            foreach (var id in edits.Keys.ToList()) { var it = catalog.Get(id); if (it != null) Set(it, it.Original); }
            foreach (var a in areas.ToList()) SetArea(a.id, null);
            End();
        }
    }

    /// <summary>Reading and writing proposals: Reports/Sidney/TownPlanner/Proposals (saved work) and Exports
    /// (JSON + Markdown for an AI assistant).  The files are data only.</summary>
    public static class SidPlannerIO
    {
        public const string Schema = "sidney-town-proposal";
        public const int SchemaVersion = 1;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string Folder => Path.Combine(SidSave.ReportsDir, "TownPlanner");
        public static string ProposalsDir { get { var d = Path.Combine(Folder, "Proposals"); Directory.CreateDirectory(d); return d; } }
        public static string ExportsDir { get { var d = Path.Combine(Folder, "Exports"); Directory.CreateDirectory(d); return d; } }

        public static string SafeName(string n)
        {
            var sb = new StringBuilder();
            foreach (char c in (n ?? "").Trim()) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-');
            var s = sb.ToString().Trim('-'); return s.Length == 0 ? "town-plan" : s.Length > 60 ? s.Substring(0, 60) : s;
        }

        // ---------------------------------------------------------------- build the file
        public static TownProposalFile ToFile(SidPlannerProposal p, string townState)
        {
            var c = p.catalog;
            var f = new TownProposalFile { name = p.name, notes = p.notes ?? "", createdUtc = p.createdUtc ?? DateTime.UtcNow.ToString("o"), savedUtc = DateTime.UtcNow.ToString("o") };
            f.baseline = Baseline(c, townState);
            foreach (var kv in p.edits.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var it = c.Get(kv.Key); if (it == null) continue;
                f.changes.Add(Change(it, kv.Value, p.objectNotes.TryGetValue(it.id, out var n) ? n : ""));
            }
            // operations: removals, then moves, then rotations (each in id order)
            foreach (var ch in f.changes.Where(x => x.removed)) f.operations.Add(Op("remove", ch));
            foreach (var ch in f.changes.Where(x => !x.removed && x.ops.Contains("move"))) f.operations.Add(Op("move", ch));
            foreach (var ch in f.changes.Where(x => !x.removed && x.ops.Contains("rotate"))) f.operations.Add(Op("rotate", ch));
            // groups with changed members
            foreach (var g in c.Groups.Values.OrderBy(g => g.id, StringComparer.Ordinal))
            {
                var changed = g.members.Where(m => p.edits.ContainsKey(m)).ToList();
                if (changed.Count == 0) continue;
                var gc = new PlanGroupChange { id = g.id, kind = g.kind, label = g.label, rule = g.rule, sourceKind = g.sourceKind, sourceFile = g.sourceFile, sourceRef = g.sourceRef, anchorId = g.anchorId, note = g.note ?? "" };
                gc.members.AddRange(g.members); gc.changedMembers.AddRange(changed);
                var states = g.members.Select(m => (it: c.Get(m), s: p.edits.TryGetValue(m, out var s) ? s : (PlanState?)null)).Where(x => x.it != null).ToList();
                gc.removedEntirely = states.All(x => x.s != null && x.s.Value.removed);
                var anchor = c.Get(g.anchorId);
                if (anchor != null)
                {
                    var a = p.StateOf(anchor);
                    gc.dyaw = (float)Math.Round(Mathf.DeltaAngle(anchor.origYaw, a.yaw), 2);
                    gc.dx = PlanPose.R3(a.pos.x - anchor.origPos.x); gc.dz = PlanPose.R3(a.pos.z - anchor.origPos.z);
                    // every member got the same rigid transform as the anchor
                    var rot = Quaternion.Euler(0, gc.dyaw, 0);
                    gc.movedTogether = !a.removed && states.All(x =>
                    {
                        var s = x.s ?? x.it.Original; if (s.removed) return false;
                        var want = a.pos + rot * (x.it.origPos - anchor.origPos);
                        return (new Vector2(want.x - s.pos.x, want.z - s.pos.z)).magnitude < 0.02f && Mathf.Abs(Mathf.DeltaAngle(x.it.origYaw + gc.dyaw, s.yaw)) < 0.2f;
                    });
                    if (g.hasFrame)
                    {
                        gc.hasFrame = true; gc.frameX = PlanPose.R3(g.frameCenter.x); gc.frameZ = PlanPose.R3(g.frameCenter.y); gc.frameWidth = g.frameSize.x; gc.frameDepth = g.frameSize.y; gc.frameYaw = g.frameYaw;
                        var fc = a.pos + rot * (new Vector3(g.frameCenter.x, anchor.origPos.y, g.frameCenter.y) - anchor.origPos);
                        gc.proposedFrameX = PlanPose.R3(fc.x); gc.proposedFrameZ = PlanPose.R3(fc.z); gc.proposedFrameYaw = PlanPose.R2(SidPlannerMath.Yaw360(g.frameYaw + gc.dyaw));
                    }
                }
                f.groups.Add(gc);
            }
            // reserved areas with what is inside them
            foreach (var a0 in p.areas)
            {
                var a = a0.Clone(); a.containedIds = new List<string>(); a.removedInside = new List<string>(); a.remainingInside = new List<string>();
                foreach (var it in c.Items)
                {
                    var s = p.StateOf(it);
                    bool inside = a.Contains(it.origPos) || (!s.removed && a.Contains(s.pos));
                    if (!inside) continue;
                    a.containedIds.Add(it.id);
                    if (s.removed) a.removedInside.Add(it.id);
                    else if (a.Contains(s.pos) && !it.hiddenByGame) a.remainingInside.Add(it.id);
                }
                Round(a); f.reservedAreas.Add(a);
            }
            f.unresolved.AddRange(p.unresolved);
            foreach (var kv in p.objectNotes.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).OrderBy(k => k.Key, StringComparer.Ordinal)) f.objectNotes.Add(new PlanNote { id = kv.Key, note = kv.Value });
            foreach (var kv in p.assetTweaks.Where(kv => !kv.Value.Empty).OrderBy(k => k.Key, StringComparer.Ordinal)) f.assetTweaks.Add(kv.Value.Clone());
            f.summary = Summary(f);
            f.limitations = Limitations(c, f);
            return f;
        }

        static void Round(PlanArea a) { a.cx = PlanPose.R3(a.cx); a.cz = PlanPose.R3(a.cz); a.width = PlanPose.R3(a.width); a.depth = PlanPose.R3(a.depth); a.yaw = PlanPose.R2(SidPlannerMath.Yaw360(a.yaw)); }

        public static PlanBaseline Baseline(SidPlannerCatalog c, string townState) => new PlanBaseline
        {
            townState = townState, dataHash = c.DataHash, sceneHash = c.SceneHash, objectCount = c.Items.Count, dataFiles = new List<PlanFileHash>(c.DataFiles),
            unityVersion = Application.unityVersion, gameVersion = Application.version, capturedUtc = DateTime.UtcNow.ToString("o"),
        };

        static PlanObjectChange Change(PlanItem it, PlanState s, string note)
        {
            var ch = new PlanObjectChange
            {
                id = it.id, name = it.name, category = it.category, prefab = it.prefab, groupId = it.groupId ?? "",
                sourceKind = it.sourceKind, sourceFile = it.sourceFile, sourceRef = it.sourceRef ?? "", sourceIndex = it.sourceIndex, matchDistance = it.matchDistance,
                original = new PlanPose(it.origPos, it.origYaw), proposed = new PlanPose(s.removed ? it.origPos : s.pos, s.removed ? it.origYaw : s.yaw),
                hasSourcePose = it.sourcePose != null, sourcePose = it.sourcePose ?? new PlanPose(), removed = s.removed, protectedNote = it.protectedNote ?? "", sceneNote = it.sceneNote ?? "", note = note ?? "",
            };
            if (s.removed) ch.ops.Add("remove");
            else
            {
                ch.dx = PlanPose.R3(s.pos.x - it.origPos.x); ch.dz = PlanPose.R3(s.pos.z - it.origPos.z); ch.dyaw = PlanPose.R2(Mathf.DeltaAngle(it.origYaw, s.yaw));
                if (Mathf.Abs(ch.dx) >= 0.005f || Mathf.Abs(ch.dz) >= 0.005f) ch.ops.Add("move");
                if (Mathf.Abs(ch.dyaw) >= 0.05f) ch.ops.Add("rotate");
            }
            return ch;
        }
        static PlanOperation Op(string op, PlanObjectChange ch) => new PlanOperation { op = op, id = ch.id, groupId = ch.groupId, category = ch.category, sourceKind = ch.sourceKind, sourceRef = ch.sourceRef, from = ch.original, to = ch.proposed };

        static PlanSummary Summary(TownProposalFile f)
        {
            var s = new PlanSummary
            {
                moved = f.changes.Count(c => c.ops.Contains("move")), rotated = f.changes.Count(c => c.ops.Contains("rotate")), removed = f.changes.Count(c => c.removed),
                groupsChanged = f.groups.Count, reservedAreas = f.reservedAreas.Count, unresolved = f.unresolved.Count, protectedTouched = f.changes.Count(c => !string.IsNullOrEmpty(c.protectedNote)),
            };
            var parts = new List<string>();
            if (s.removed > 0) parts.Add("remove " + s.removed + " object" + (s.removed == 1 ? "" : "s") + " (" + string.Join(", ", f.changes.Where(c => c.removed).GroupBy(c => c.category).Select(g => g.Count() + " " + g.Key.ToLowerInvariant())) + ")");
            if (s.moved > 0) parts.Add("move " + s.moved);
            if (s.rotated > 0) parts.Add("rotate " + s.rotated);
            if (f.assetTweaks.Count > 0) parts.Add("change " + f.assetTweaks.Count + " asset" + (f.assetTweaks.Count == 1 ? "" : "s") + " (" + string.Join(", ", f.assetTweaks.Take(6).Select(a => a.name)) + (f.assetTweaks.Count > 6 ? ", ..." : "") + ")");
            if (s.reservedAreas > 0) parts.Add("reserve " + s.reservedAreas + " area" + (s.reservedAreas == 1 ? "" : "s") + " (" + string.Join("; ", f.reservedAreas.Select(a => "'" + a.label + "' " + a.width.ToString("0.#", Inv) + " x " + a.depth.ToString("0.#", Inv) + " m")) + ")");
            s.text = parts.Count == 0 ? "No changes." : "Proposal: " + string.Join(", ", parts) + "." + (s.unresolved > 0 ? " " + s.unresolved + " change(s) are unresolved against the current town." : "")
                + (s.protectedTouched > 0 ? " " + s.protectedTouched + " protected Beacon Avenue object(s) are affected." : "");
            return s;
        }

        static List<string> Limitations(SidPlannerCatalog c, TownProposalFile f)
        {
            var l = new List<string>
            {
                "Old fences, low walls and trims baked into the merged ground meshes (Ground_*) are not selectable objects (TOWN_RULES RC1); reserved areas list only catalogued objects. Old buildings baked into Buildings_* are selectable (old.building/...), cut out of the chunk mesh in memory by their collision box.",
                "The planner moves objects horizontally only; terrain height, collisions, navmesh and NPC routes were not re-evaluated for the proposed layout.",
                "Positions are the scene pivots. Where a post-build pass moved an object away from its data entry, matchDistance and sourcePose say by how much.",
            };
            if (f.changes.Any(x => x.sourceKind == "gen.dress")) l.Add("Some changes touch procedural garden dressing (gen.dress): implement them as a rule or data in SidneyStreets.Dress, never by coordinates.");
            if (f.changes.Any(x => x.sourceKind == "old.building")) l.Add("Some changes touch old buildings baked into the merged Buildings_X_Y chunk meshes (old.building/...). They have no object of their own: export them as separate objects first (TOWN_RULES BLD-5) or replace them by rule like SidneyRebuild.Buildings; move or delete their collision box (sidney_layout.json colliders[]) with them. Never edit chunk triangles by coordinates.");
            if (f.changes.Any(x => x.sourceKind == "storybook")) l.Add("Storybook buildings are a rule applied to old merged buildings: moving or removing one also involves the old building's collider box and cut triangles. Ask the user before a structural change.");
            if (f.changes.Any(x => x.sourceKind == "scene")) l.Add("Some changed objects matched no data entry (prefix 'scene/'): find their producer before editing (TOWN_RULES §4).");
            if (f.changes.Any(x => !string.IsNullOrEmpty(x.protectedNote))) l.Add("Protected Beacon Avenue transforms are affected: implement only with the user's explicit approval (TOWN_RULES §6.8).");
            if (f.assetTweaks.Count > 0) l.Add("Asset tweaks (tint, scale, catalogue fields) were previewed in the showroom only. A tint is a multiply on each material's _Color, which some shaders ignore; implement it in the asset's own materials or data, never per scene object.");
            if (f.reservedAreas.Any(a => a.remainingInside.Count > 0)) l.Add("Some reserved areas still contain standing objects (see remainingInside).");
            l.AddRange(c.Notes.Where(n => n.StartsWith("ERROR")));
            return l;
        }

        // ---------------------------------------------------------------- files
        public static string ToJson(TownProposalFile f) => JsonUtility.ToJson(f, true);

        public static string Save(SidPlannerProposal p, string townState, out TownProposalFile file)
        {
            file = ToFile(p, townState);
            string path = Path.Combine(ProposalsDir, SafeName(p.name) + ".townplan.json");
            File.WriteAllText(path, ToJson(file), new UTF8Encoding(false));
            return path;
        }

        public static string Export(SidPlannerProposal p, string townState, out string mdPath, out TownProposalFile file)
        {
            file = ToFile(p, townState);
            string stem = Path.Combine(ExportsDir, SafeName(p.name));
            File.WriteAllText(stem + ".townplan.json", ToJson(file), new UTF8Encoding(false));
            mdPath = stem + ".townplan.md";
            File.WriteAllText(mdPath, Markdown(file, p.catalog), new UTF8Encoding(false));
            return stem + ".townplan.json";
        }

        public static IEnumerable<string> SavedProposals()
        {
            var list = new List<string>();
            foreach (var d in new[] { ProposalsDir, ExportsDir })
                list.AddRange(Directory.GetFiles(d, "*.townplan.json"));
            return list.OrderByDescending(File.GetLastWriteTimeUtc);
        }

        // ---------------------------------------------------------------- load + validate
        public class LoadReport
        {
            public bool ok; public string error;
            public bool schemaOk, baselineSame, dataSame, sceneSame, townStateSame;
            public int applied, missing, conflicts, areas;
            public readonly List<string> lines = new List<string>();
        }

        /// <summary>Read a proposal file into p (replacing its contents).  Every change is validated against the current
        /// town: one whose object is missing, or whose object no longer stands where the proposal says it stood, is kept
        /// as unresolved and NOT applied.  Nothing is dropped silently and nothing is applied to a different object.</summary>
        public static LoadReport Load(string path, SidPlannerProposal p, string townState)
        {
            var r = new LoadReport();
            TownProposalFile f;
            try { f = JsonUtility.FromJson<TownProposalFile>(File.ReadAllText(path)); }
            catch (Exception e) { r.error = "Not a readable proposal: " + e.Message; return r; }
            if (f == null || f.schema != Schema) { r.error = "Not a town proposal (schema '" + (f?.schema ?? "?") + "', expected '" + Schema + "')."; return r; }
            if (f.schemaVersion > SchemaVersion) { r.error = "Proposal schema version " + f.schemaVersion + " is newer than this planner (" + SchemaVersion + ")."; return r; }
            r.schemaOk = true;
            var c = p.catalog;
            r.dataSame = f.baseline != null && f.baseline.dataHash == c.DataHash;
            r.sceneSame = f.baseline != null && f.baseline.sceneHash == c.SceneHash;
            r.townStateSame = f.baseline != null && f.baseline.townState == townState;
            r.baselineSame = r.dataSame && r.sceneSame;
            r.lines.Add(r.baselineSame ? "Baseline matches the current town." : "Baseline differs: data " + (r.dataSame ? "same" : "CHANGED") + ", scene objects " + (r.sceneSame ? "same" : "CHANGED") + ". Every change was checked one by one.");
            if (!r.townStateSame) r.lines.Add("Town state differs: proposal '" + f.baseline?.townState + "', now '" + townState + "'.");

            p.edits.Clear(); p.areas.Clear(); p.objectNotes.Clear(); p.unresolved.Clear(); p.assetTweaks.Clear(); p.ClearHistory();
            p.name = string.IsNullOrEmpty(f.name) ? Path.GetFileNameWithoutExtension(path) : f.name; p.notes = f.notes ?? ""; p.createdUtc = f.createdUtc;
            var all = new List<PlanObjectChange>(f.changes ?? new List<PlanObjectChange>());
            // earlier unresolved changes get another chance against this town
            if (f.unresolved != null) all.AddRange(f.unresolved.Where(u => u.change != null && !string.IsNullOrEmpty(u.change.id)).Select(u => u.change));
            foreach (var ch in all)
            {
                var it = c.Get(ch.id);
                if (it == null)
                {
                    r.missing++; p.unresolved.Add(new PlanUnresolved { id = ch.id, reason = "missing", detail = "No object with this id in the current town (" + ch.name + ", " + ch.sourceRef + ").", change = ch });
                    continue;
                }
                float tol = it.dynamicPose ? 1.5f : 0.05f;
                var o = ch.original ?? new PlanPose();
                float drift = new Vector2(o.x - it.origPos.x, o.z - it.origPos.z).magnitude; float dyaw = Mathf.Abs(Mathf.DeltaAngle(o.yaw, it.origYaw));
                if (drift > tol || (!it.dynamicPose && dyaw > 0.5f))
                {
                    r.conflicts++; p.unresolved.Add(new PlanUnresolved { id = ch.id, reason = "original-changed",
                        detail = "The object now stands at " + new PlanPose(it.origPos, it.origYaw) + "; the proposal was made when it stood at " + o + " (moved " + drift.ToString("F2", Inv) + " m, turned " + dyaw.ToString("F1", Inv) + "°).", change = ch });
                    continue;
                }
                var s = ch.removed ? new PlanState(it.origPos, it.origYaw, true) : new PlanState(new Vector3(ch.proposed.x, it.origPos.y, ch.proposed.z), ch.proposed.yaw, false);
                if (!s.Same(it.Original)) p.edits[it.id] = s;
                r.applied++;
            }
            if (f.reservedAreas != null) foreach (var a in f.reservedAreas) { if (string.IsNullOrEmpty(a.id)) a.id = p.NewAreaId(); p.areas.Add(a.Clone()); r.areas++; }
            if (f.objectNotes != null) foreach (var n in f.objectNotes) if (!string.IsNullOrEmpty(n.id)) p.objectNotes[n.id] = n.note;
            if (f.assetTweaks != null) foreach (var a in f.assetTweaks) if (!string.IsNullOrEmpty(a.assetId)) p.assetTweaks[a.assetId] = a.Clone();
            if (p.assetTweaks.Count > 0) r.lines.Add(p.assetTweaks.Count + " asset tweak(s) from the showroom (check them there: F4).");
            r.lines.Add(r.applied + " change(s) applied, " + r.areas + " reserved area(s)." + (r.missing + r.conflicts > 0 ? " " + r.missing + " missing, " + r.conflicts + " conflicting: kept as unresolved (not applied)." : ""));
            p.Touch();
            r.ok = true;
            return r;
        }

        /// <summary>The user chose to apply an unresolved change anyway: it is rebased onto the object's current position
        /// (same planned end state).  Explicit, one change at a time.</summary>
        public static bool ApplyUnresolved(SidPlannerProposal p, PlanUnresolved u)
        {
            var it = p.catalog.Get(u.id); if (it == null) return false;
            var ch = u.change;
            p.Begin("apply unresolved change");
            p.Set(it, ch.removed ? new PlanState(it.origPos, it.origYaw, true) : new PlanState(new Vector3(ch.proposed.x, it.origPos.y, ch.proposed.z), ch.proposed.yaw, false));
            p.End();
            p.unresolved.Remove(u);
            return true;
        }

        // ---------------------------------------------------------------- markdown for an AI assistant
        public static string Markdown(TownProposalFile f, SidPlannerCatalog c)
        {
            var sb = new StringBuilder();
            string F2(float v) => v.ToString("0.00", Inv);
            string Pose(PlanPose q) => q == null ? "-" : "(" + F2(q.x) + ", " + F2(q.z) + ") yaw " + q.yaw.ToString("0.#", Inv) + "°";
            sb.AppendLine("# Town restructuring proposal: " + f.name);
            sb.AppendLine();
            sb.AppendLine("> Made with the Sidney Harbour Town Planner (`dev.cmd`). The JSON file with the same name is the exact, machine-readable version of this summary. This file describes intended changes as data; it contains no code.");
            sb.AppendLine();
            sb.AppendLine("**Summary.** " + f.summary.text);
            if (!string.IsNullOrWhiteSpace(f.notes)) { sb.AppendLine(); sb.AppendLine("**Intent (from the planner).** " + f.notes.Trim()); }
            sb.AppendLine();
            sb.AppendLine("## Baseline");
            sb.AppendLine();
            sb.AppendLine("| | |"); sb.AppendLine("|---|---|");
            sb.AppendLine("| Map / scene | " + f.baseline.mapId + " / `" + f.baseline.scene + "` |");
            sb.AppendLine("| Town state | `" + f.baseline.townState + "` |");
            sb.AppendLine("| Town phase | " + f.baseline.townPhase + " |");
            sb.AppendLine("| Data hash | `" + f.baseline.dataHash + "` (" + string.Join(", ", f.baseline.dataFiles.Select(d => Path.GetFileName(d.file) + " " + d.hash)) + ") |");
            sb.AppendLine("| Scene hash | `" + f.baseline.sceneHash + "` over " + f.baseline.objectCount + " catalogued objects |");
            sb.AppendLine("| Captured | " + f.baseline.capturedUtc + " (Unity " + f.baseline.unityVersion + ") |");
            sb.AppendLine();
            sb.AppendLine("Coordinates: " + f.conventions.units + "; " + f.conventions.axes + ". Positions: " + f.conventions.position + ". Yaw: " + f.conventions.yaw + ". " + f.conventions.height + ". Note: " + f.conventions.caveat + ".");
            sb.AppendLine();
            if (f.reservedAreas.Count > 0)
            {
                sb.AppendLine("## Reserved areas");
                sb.AppendLine();
                foreach (var a in f.reservedAreas)
                {
                    sb.AppendLine("### " + a.label + " (`" + a.id + "`)");
                    sb.AppendLine();
                    sb.AppendLine("- Rectangle centred at (" + F2(a.cx) + ", " + F2(a.cz) + "), " + F2(a.width) + " m wide (local x) by " + F2(a.depth) + " m deep (local z), yaw " + a.yaw.ToString("0.#", Inv) + "°.");
                    if (!string.IsNullOrWhiteSpace(a.note)) sb.AppendLine("- Purpose: " + a.note.Trim());
                    sb.AppendLine("- Objects inside: " + a.containedIds.Count + "; removed by this proposal: " + a.removedInside.Count + "; still standing inside: " + a.remainingInside.Count + ".");
                    if (a.removedInside.Count > 0) sb.AppendLine("- Removed to free the area: " + Describe(a.removedInside, c));
                    if (a.remainingInside.Count > 0) sb.AppendLine("- **Still inside (decide or report):** " + Describe(a.remainingInside, c));
                    sb.AppendLine();
                }
            }
            var groups = f.groups.Where(g => g.changedMembers.Count > 0).ToList();
            if (groups.Count > 0)
            {
                sb.AppendLine("## Logical structures");
                sb.AppendLine();
                foreach (var g in groups)
                {
                    string what = g.removedEntirely ? "removed entirely" : g.movedTogether ? "moved together by (" + F2(g.dx) + ", " + F2(g.dz) + ") m, turned " + g.dyaw.ToString("0.#", Inv) + "°" : g.changedMembers.Count + " of " + g.members.Count + " members changed individually";
                    sb.AppendLine("- **" + g.label + "** (`" + g.id + "`, " + g.kind + "): " + what + ". Members: " + g.members.Count + " (anchor `" + g.anchorId + "`). Rule: " + g.rule + ".");
                    if (g.hasFrame && !g.removedEntirely) sb.AppendLine("  - Plot frame: centre (" + F2(g.frameX) + ", " + F2(g.frameZ) + ") yaw " + g.frameYaw.ToString("0.#", Inv) + "° → (" + F2(g.proposedFrameX) + ", " + F2(g.proposedFrameZ) + ") yaw " + g.proposedFrameYaw.ToString("0.#", Inv) + "°; size " + F2(g.frameWidth) + " x " + F2(g.frameDepth) + " m. Source: " + g.sourceFile + " " + g.sourceRef + ".");
                    if (!string.IsNullOrEmpty(g.note)) sb.AppendLine("  - Note: " + g.note);
                }
                sb.AppendLine();
            }
            var removed = f.changes.Where(x => x.removed).ToList();
            if (removed.Count > 0)
            {
                sb.AppendLine("## Removals (" + removed.Count + ")");
                sb.AppendLine();
                sb.AppendLine("| id | object | category | source | at |"); sb.AppendLine("|---|---|---|---|---|");
                foreach (var x in removed) sb.AppendLine("| `" + x.id + "` | " + x.name + " | " + x.category + " | " + Src(x) + " | " + Pose(x.original) + " |");
                sb.AppendLine();
            }
            var moved = f.changes.Where(x => !x.removed && x.ops.Count > 0).ToList();
            if (moved.Count > 0)
            {
                sb.AppendLine("## Moves and rotations (" + moved.Count + ")");
                sb.AppendLine();
                sb.AppendLine("| id | object | ops | from | to | delta | source |"); sb.AppendLine("|---|---|---|---|---|---|---|");
                foreach (var x in moved) sb.AppendLine("| `" + x.id + "` | " + x.name + " | " + string.Join("+", x.ops) + " | " + Pose(x.original) + " | " + Pose(x.proposed) + " | (" + F2(x.dx) + ", " + F2(x.dz) + ") " + x.dyaw.ToString("0.#", Inv) + "° | " + Src(x) + " |");
                sb.AppendLine();
            }
            var noted = f.changes.Where(x => !string.IsNullOrEmpty(x.protectedNote) || !string.IsNullOrEmpty(x.note) || (x.matchDistance > 0.6f)).ToList();
            if (noted.Count > 0 || f.objectNotes.Count > 0)
            {
                sb.AppendLine("## Notes on specific objects");
                sb.AppendLine();
                foreach (var x in noted)
                {
                    if (!string.IsNullOrEmpty(x.protectedNote)) sb.AppendLine("- `" + x.id + "`: **" + x.protectedNote + "**");
                    if (!string.IsNullOrEmpty(x.note)) sb.AppendLine("- `" + x.id + "`: " + x.note);
                    if (x.matchDistance > 0.6f && x.hasSourcePose) sb.AppendLine("- `" + x.id + "`: the scene object is " + F2(x.matchDistance) + " m from its data entry " + Pose(x.sourcePose) + "; a post-build pass moved it.");
                }
                foreach (var n in f.objectNotes.Where(n => !f.changes.Any(x => x.id == n.id))) sb.AppendLine("- `" + n.id + "` (unchanged): " + n.note);
                sb.AppendLine();
            }
            if (f.assetTweaks.Count > 0)
            {
                sb.AppendLine("## Asset tweaks from the showroom (" + f.assetTweaks.Count + ")");
                sb.AppendLine();
                sb.AppendLine("These change an asset itself (every copy of it), not where one copy stands. Implement them in the asset's material, prefab or catalogue entry named below.");
                sb.AppendLine();
                foreach (var a in f.assetTweaks)
                {
                    var bits = new List<string>();
                    if (a.tinted) bits.Add("tint (multiply) #" + a.tint);
                    if (Mathf.Abs(a.scale - 1) > 0.001f) bits.Add("scale x" + a.scale.ToString("0.###", Inv));
                    foreach (var fl in a.fields) bits.Add(fl.key + ": '" + fl.original + "' -> '" + fl.proposed + "'");
                    sb.AppendLine("- **" + a.name + "** (`" + a.assetId + "`, " + a.kind + (a.instancesInTown > 0 ? ", " + a.instancesInTown + " in town" : "") + "): " + (bits.Count > 0 ? string.Join("; ", bits) : "no value changes") + ". Source: " + a.sourceFile + (string.IsNullOrEmpty(a.sourceRef) ? "" : " " + a.sourceRef) + ".");
                    if (!string.IsNullOrWhiteSpace(a.note)) sb.AppendLine("  - Note: " + a.note.Trim());
                }
                sb.AppendLine();
            }
            if (f.unresolved.Count > 0)
            {
                sb.AppendLine("## Unresolved (" + f.unresolved.Count + ") — do not guess");
                sb.AppendLine();
                foreach (var u in f.unresolved) sb.AppendLine("- `" + u.id + "` (" + u.reason + "): " + u.detail);
                sb.AppendLine();
            }
            sb.AppendLine("## Limitations");
            sb.AppendLine();
            foreach (var l in f.limitations) sb.AppendLine("- " + l);
            sb.AppendLine();
            sb.AppendLine("## How to implement (for the AI assistant)");
            sb.AppendLine();
            sb.AppendLine("Follow `Docs/TOWN_PLANNER.md` (section *Implementing a proposal*) and `TOWN_RULES.md` (§0, §6, §9.1). In short:");
            sb.AppendLine();
            sb.AppendLine("1. Check compatibility: compare `baseline.dataHash` / per-file hashes and `baseline.sceneHash` with the current project. If they differ, re-resolve every id and report what changed before editing.");
            sb.AppendLine("2. Resolve each change to its producer using `sourceKind`, `sourceFile` and `sourceRef` (table in the guide). Confirm the entry by id **and** original position; never by array index alone.");
            sb.AppendLine("3. Apply only the listed changes in the authoritative data or rule (sidney_cozy.json, sidney_layout.json, sidney_plots.json, the named producer). Never edit only the saved scene, never delete chunk triangles, never add coordinate spot patches.");
            sb.AppendLine("4. Preserve everything else. Report conflicts (unresolved items, protected objects, objects still inside reserved areas, rule violations from TOWN_RULES §5) before making assumptions.");
            sb.AppendLine("5. Rebuild through the full pipeline (TOWN_RULES §9.2) and verify that the changes survive regeneration, e.g. by loading this proposal again in the planner: every applied change should now report the new position as the original.");
            return sb.ToString();
        }

        static string Src(PlanObjectChange x) => "`" + x.sourceKind + "` " + Path.GetFileName((x.sourceFile ?? "").Split(' ')[0]) + " " + x.sourceRef;
        static string Describe(List<string> ids, SidPlannerCatalog c)
        {
            var by = ids.Select(i => c?.Get(i)).Where(i => i != null).GroupBy(i => i.category).Select(g => g.Count() + " " + g.Key.ToLowerInvariant()).ToList();
            string list = string.Join(", ", ids.Take(40).Select(i => "`" + i + "`")) + (ids.Count > 40 ? " … (+" + (ids.Count - 40) + ", all in the JSON)" : "");
            return (by.Count > 0 ? string.Join(", ", by) + ": " : "") + list;
        }
    }
}
