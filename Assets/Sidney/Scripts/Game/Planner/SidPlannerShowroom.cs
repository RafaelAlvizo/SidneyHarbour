using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner: the asset showroom (F4).  One asset at a time (or up to three side by side) on a neutral
    /// grey stage far from town, with a turntable, a 1.7 m figure for scale, its measurements, triangle and material
    /// counts.  Town assets are drawn from the town's own meshes (nothing is copied or moved); house presets,
    /// furniture and characters are instantiated from their prefabs and stripped of behaviours.  Proposed changes to an
    /// asset (tint, scale, catalogue fields, a note) go into the proposal as assetTweaks.</summary>
    public sealed partial class SidPlanner
    {
        public const string KindTown = "Town buildings", KindOld = "Old buildings", KindHouse = "House presets", KindFurniture = "Furniture",
            KindProps = "Props & trees", KindCharacters = "Characters";
        public static readonly string[] ShowKinds = { KindTown, KindOld, KindHouse, KindFurniture, KindProps, KindCharacters };
        // far from town and high above the sea, so nothing of the town or the water is within the camera's range
        public static readonly Vector3 StagePos = new Vector3(4000, 800, 4000);

        /// <summary>One browsable asset.</summary>
        public sealed class ShowAsset
        {
            public string id, kind, name, prefabName, sourceFile, sourceRef, detail;
            public PlanItem item;              // drawn from the town (kit buildings, props, old buildings)
            public GameObject prefab;          // instantiated (house presets, furniture)
            public string characterId;         // spawned with SidCharacterCatalog
            public SidItem furniture; public SidHouseType house; public SidCharacterCatalog.Entry character;
            public int instances;
        }
        sealed class StageSlot
        {
            public ShowAsset asset; public GameObject go; public Bounds local; public float x; public string error;
            public readonly List<Renderer> renderers = new List<Renderer>();
        }

        public List<ShowAsset> ShowAssets { get; private set; } = new List<ShowAsset>();
        public ShowAsset ShowSelected { get; private set; }
        readonly List<StageSlot> stage = new List<StageSlot>();
        public int StageCount => stage.Count;
        public bool Turntable = true;
        float spin, showYaw = 35, showPitch = 18, showDist = 14; Vector3 showTarget;
        GameObject stageRoot, stageHolder, floor, figure;
        string showKind = KindTown, showSearch = ""; Vector2 showScroll, showInspScroll; List<ShowAsset> showFiltered = new List<ShowAsset>(); string showKey;
        // what the showroom changes, restored on the way out
        CameraClearFlags savedClear; Color savedBg; float savedFar; bool savedFog; float savedHour; bool envSaved;

        // ================================================================== assets
        void BuildShowAssets()
        {
            var list = new List<ShowAsset>();
            // town kit buildings and props: one entry per model, drawn from a standing copy
            foreach (var g in Catalog.Items.Where(i => i.root && i.renderers.Length > 0 && i.category != SidPlannerCatalog.Fittings && i.sourceKind != "housing.house" && i.sourceKind != "old.building")
                .GroupBy(i => KitKey(i)).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var rep = g.Where(i => i.root.gameObject.activeInHierarchy).OrderBy(i => i.id, StringComparer.Ordinal).FirstOrDefault() ?? g.First();
                bool building = rep.category == SidPlannerCatalog.Buildings || rep.category == SidPlannerCatalog.Homes;
                list.Add(new ShowAsset
                {
                    id = (building ? "kit/" : "prop/") + g.Key, kind = building ? KindTown : KindProps, name = g.Key, prefabName = g.Key, item = rep, instances = g.Count(),
                    sourceFile = building ? SidPlannerCatalog.MetaFile + " (kit model)" : rep.sourceFile, sourceRef = building ? "Town/Cozy/" + g.Key + ".fbx" : rep.category,
                    detail = rep.category + " · " + g.Count() + " in town · shown: " + rep.id,
                });
            }
            foreach (var it in Catalog.Items.Where(i => i.sourceKind == "old.building").OrderBy(i => i.id, StringComparer.Ordinal))
                list.Add(new ShowAsset { id = "old/" + it.id.Substring("old.building/".Length), kind = KindOld, name = it.name.Replace(" (merged into the town mesh)", "") + " @" + SidPlannerCatalog.At(it.origPos), item = it, instances = 1,
                    sourceFile = it.sourceFile, sourceRef = it.sourceRef, detail = "Baked into the merged chunk mesh; drawn from the in-memory cut." });
            var hs = SidHousing.I;
            if (hs) foreach (var t in hs.types.Where(t => t != null && t.prefab))
                    list.Add(new ShowAsset { id = "house/" + t.id, kind = KindHouse, name = (string.IsNullOrEmpty(t.label) ? t.id : t.label), prefabName = t.prefab.name, prefab = t.prefab, house = t,
                        instances = Catalog.Items.Count(i => i.sourceKind == "housing.house" && i.root && i.root.GetComponentsInChildren<Transform>(true).Any(x => x.name == t.prefab.name)),
                        sourceFile = "SidHousing.types (house type '" + t.id + "', prefab " + t.prefab.name + ")", sourceRef = t.id, detail = (t.dims ?? "") + " · " + t.price + " coins" + (string.IsNullOrEmpty(t.desc) ? "" : " · " + t.desc) });
            if (SidHome.I && SidHome.I.prefabs != null)
                foreach (var p in SidHome.I.prefabs.Where(p => p).OrderBy(p => p.name, StringComparer.Ordinal))
                {
                    var item = SidCatalog.Get(p.name);
                    list.Add(new ShowAsset { id = "furniture/" + p.name, kind = KindFurniture, name = item != null ? item.name : p.name, prefabName = p.name, prefab = p, furniture = item,
                        sourceFile = "Assets/Sidney/Resources/sidney_catalog.json", sourceRef = "items[id=" + p.name + "]",
                        detail = item != null ? item.group + " · " + item.mount + " · " + item.price + " coins" : "no catalogue entry" });
                }
            try
            {
                foreach (var e in SidCharacterCatalog.Wearable.Where(e => e != null && !string.IsNullOrEmpty(e.resource)))
                    list.Add(new ShowAsset { id = "character/" + e.id, kind = KindCharacters, name = string.IsNullOrEmpty(e.displayName) ? e.id : e.displayName, prefabName = e.id, characterId = e.id, character = e,
                        sourceFile = "Assets/Sidney/Resources/SidCharacterCatalog.asset", sourceRef = "entries[id=" + e.id + "] (Resources/" + e.resource + ")",
                        detail = (e.fullName ?? "") + (string.IsNullOrEmpty(e.role) ? "" : " · " + e.role) + " · " + e.group + " · " + e.height.ToString("0.00", CultureInfo.InvariantCulture) + " m" });
            }
            catch (Exception e) { Debug.LogWarning("TOWN_PLANNER showroom: characters unavailable: " + e.Message); }
            ShowAssets = list; showKey = null;
        }

        static string KitKey(PlanItem i)
        {
            if (i.sourceKind == "meshy") return i.name;
            string p = i.prefab ?? i.root.name;
            // buildings: the kit model (cozy_house_2); props: the prop with its model (street_tree (Tree_03))
            if (i.category == SidPlannerCatalog.Buildings || i.category == SidPlannerCatalog.Homes) p = p.Split(' ')[0];
            return string.IsNullOrEmpty(p) ? i.root.name : p;
        }

        // ================================================================== enter / leave
        public void EnterShowroom()
        {
            if (!Ready) return;
            if (CurrentView == View.Character || CurrentView == View.Houses) EnterPlanning(View.Fly);
            if (photoMode) SetPhotoMode(false);
            if (ShowAssets.Count == 0) BuildShowAssets();
            CurrentView = View.Showroom;
            if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play) SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            if (SidCamera.I) SidCamera.I.enabled = false;
            if (SidUI.Root) SidUI.Root.enabled = false;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (!envSaved && cam)
            {
                savedClear = cam.clearFlags; savedBg = cam.backgroundColor; savedFar = cam.farClipPlane; savedFog = RenderSettings.fog; savedHour = SidSave.State.Hours;
                envSaved = true;
            }
            SetHour(13);
            BuildStage();
            if (ShowSelected == null) ShowSelect(ShowAssets.FirstOrDefault(a => a.kind == showKind) ?? ShowAssets.FirstOrDefault(), false);
            else LayoutStage();
            Status("Asset showroom: pick an asset on the left. F4 or Esc goes back to town.", 5);
        }

        void ExitShowroom()
        {
            foreach (var s in stage) if (s.go) Destroy(s.go);
            stage.Clear();
            if (stageRoot) Destroy(stageRoot);
            stageRoot = null; floor = null; figure = null;
            if (envSaved && cam)
            {
                cam.clearFlags = savedClear; cam.backgroundColor = savedBg; cam.farClipPlane = savedFar; RenderSettings.fog = savedFog;
                SetHour(savedHour); envSaved = false;
            }
        }

        void BuildStage()
        {
            if (stageRoot) return;
            stageRoot = new GameObject("Town Planner showroom (dev)");
            stageRoot.transform.position = StagePos;
            stageHolder = new GameObject("staging (inactive)"); stageHolder.SetActive(false); stageHolder.transform.SetParent(stageRoot.transform, false);
            floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder); floor.name = "Floor"; Destroy(floor.GetComponent<Collider>());
            floor.transform.SetParent(stageRoot.transform, false); floor.transform.localPosition = new Vector3(0, -0.03f, 0); floor.transform.localScale = new Vector3(90, 0.03f, 90);
            var fr = floor.GetComponent<Renderer>(); fr.material.color = new Color(0.56f, 0.57f, 0.59f); fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            figure = GameObject.CreatePrimitive(PrimitiveType.Capsule); figure.name = "1.7 m figure"; Destroy(figure.GetComponent<Collider>());
            figure.transform.SetParent(stageRoot.transform, false); figure.transform.localScale = new Vector3(0.42f, 0.85f, 0.42f);
            figure.GetComponent<Renderer>().material.color = new Color(0.36f, 0.38f, 0.42f);
        }

        // ================================================================== selection and the stage
        public void ShowSelect(ShowAsset a, bool compare)
        {
            if (a == null) return;
            if (!compare) { foreach (var s in stage) if (s.go) Destroy(s.go); stage.Clear(); }
            else
            {
                if (stage.Any(s => s.asset == a)) { ShowSelected = a; return; }
                if (stage.Count >= 3) { Status("Up to three assets side by side: clear the comparison first.", 3); return; }
            }
            var slot = new StageSlot { asset = a };
            try { MakeSlot(slot); } catch (Exception e) { slot.error = e.Message; Debug.LogException(e); }
            stage.Add(slot);
            ShowSelected = a; showKind = a.kind;
            LayoutStage(); FrameStage();
            RefreshTweakFields();
        }

        public void ClearComparison()
        {
            var keep = stage.FirstOrDefault(s => s.asset == ShowSelected) ?? stage.FirstOrDefault();
            foreach (var s in stage) if (s != keep && s.go) Destroy(s.go);
            stage.RemoveAll(s => s != keep);
            LayoutStage(); FrameStage();
        }

        void MakeSlot(StageSlot s)
        {
            var a = s.asset;
            if (a.item != null) { s.local = ItemBounds(a.item); return; }
            GameObject go = null;
            if (a.prefab)
            {
                go = Instantiate(a.prefab, stageHolder.transform, false);
                Strip(go);
            }
            else if (!string.IsNullOrEmpty(a.characterId))
            {
                var ctrl = SidPlayer.I ? SidPlayer.I.PlayerController : null;
                var ch = SidCharacterCatalog.Spawn(a.characterId, stageHolder.transform, ctrl, out string err);
                if (!ch) { s.error = err ?? "could not spawn"; return; }
                go = ch.gameObject;
            }
            if (!go) { s.error = "nothing to show"; return; }
            go.name = "Showroom: " + a.name;
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            go.transform.SetParent(stageRoot.transform, false);
            go.SetActive(true);
            s.go = go;
            s.renderers.AddRange(go.GetComponentsInChildren<Renderer>(true));
            // bounds in the asset's own frame (it stands at the stage origin, unrotated, right now)
            bool any = false; var b = new Bounds();
            foreach (var r in s.renderers)
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                var rb = r.bounds; rb.center -= stageRoot.transform.position;
                if (!any) { b = rb; any = true; } else b.Encapsulate(rb);
            }
            s.local = any ? b : new Bounds(new Vector3(0, 0.5f, 0), Vector3.one);
        }

        /// <summary>Everything but the visible body: behaviours, physics, navigation, audio (the prefab's scripts must not
        /// run here, e.g. register interactables or furniture).</summary>
        static void Strip(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true)) if (c) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<Joint>(true)) if (c) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<Component>(true))
                if (c is Collider || c is Rigidbody || c is UnityEngine.AI.NavMeshObstacle || c is UnityEngine.AI.NavMeshAgent || c is AudioSource) DestroyImmediate(c);
        }

        Bounds ItemBounds(PlanItem it)
        {
            if (it.sourceKind == "old.building" && Catalog.SplitsOf.TryGetValue(it.id, out var splits))
            {
                bool any = false; var b = new Bounds(); var inv = Quaternion.Inverse(it.origRot);
                foreach (var sp in splits)
                    if (sp.pieces.TryGetValue(it.id, out var m) && m)
                    {
                        var wb = m.bounds;
                        for (int i = 0; i < 8; i++)
                        {
                            var w = new Vector3((i & 1) == 0 ? wb.min.x : wb.max.x, (i & 2) == 0 ? wb.min.y : wb.max.y, (i & 4) == 0 ? wb.min.z : wb.max.z);
                            var l = inv * (w - it.origPos);
                            if (!any) { b = new Bounds(l, Vector3.zero); any = true; } else b.Encapsulate(l);
                        }
                    }
                if (any) return b;
            }
            return it.local;
        }

        // the footprint's diagonal: the turntable never swings one asset into its neighbour
        float SlotWidth(StageSlot s) { var t = Tweak(s.asset, false); float sc = t != null ? t.scale : 1; return new Vector2(s.local.size.x, s.local.size.z).magnitude * sc; }

        void LayoutStage()
        {
            float gap = 2.5f, total = stage.Sum(SlotWidth) + gap * Mathf.Max(0, stage.Count - 1), x = -total / 2;
            foreach (var s in stage) { float w = SlotWidth(s); s.x = x + w / 2; x += w + gap; }
            if (figure) figure.transform.localPosition = new Vector3(-total / 2 - 1.4f, 0.85f, 0);
        }

        public void FrameStage()
        {
            float w = stage.Sum(SlotWidth) + 3, h = stage.Count == 0 ? 2 : stage.Max(s => s.local.size.y * (Tweak(s.asset, false)?.scale ?? 1));
            float r = Mathf.Max(1.2f, Mathf.Max(w * 0.6f, h * 0.75f));
            showTarget = StagePos + new Vector3(0, Mathf.Max(0.6f, h * 0.45f), 0);
            showDist = r / Mathf.Tan(camFov * 0.5f * Mathf.Deg2Rad) * 1.25f;
        }

        // ================================================================== per-frame
        void ShowroomUpdate(bool typing)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (Turntable) spin = (spin + dt * 20f) % 360f;
            bool overUI = MouseOverUI();
            if (!typing)
            {
                if (Input.GetKeyDown(KeyCode.F1)) help = !help;
                if (Input.GetKeyDown(KeyCode.Space)) Turntable = !Turntable;
                if (Input.GetKeyDown(KeyCode.F)) FrameStage();
                if (Input.GetKeyDown(KeyCode.Alpha1)) { showYaw = 0; showPitch = 8; spin = 0; Turntable = false; }
                if (Input.GetKeyDown(KeyCode.Alpha2)) { showYaw = 90; showPitch = 8; spin = 0; Turntable = false; }
                if (Input.GetKeyDown(KeyCode.Alpha3)) { showYaw = 0; showPitch = 88; spin = 0; Turntable = false; }
                if (Input.GetKeyDown(KeyCode.Alpha4)) { showYaw = 35; showPitch = 18; }
                bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (ctrl && Input.GetKeyDown(KeyCode.S)) SaveProposal();
                if (ctrl && Input.GetKeyDown(KeyCode.E)) ExportProposal();
            }
            if (Input.GetMouseButtonDown(1) && !overUI) lookHeld = true;
            if (!Input.GetMouseButton(1)) lookHeld = false;
            if (lookHeld) { showYaw += Input.GetAxis("Mouse X") * 3f; showPitch = Mathf.Clamp(showPitch - Input.GetAxis("Mouse Y") * 3f, -10, 89); }
            if (Input.GetMouseButton(2) && !overUI)
            {
                var r = Quaternion.Euler(showPitch, showYaw, 0);
                showTarget -= (r * Vector3.right * Input.GetAxis("Mouse X") + r * Vector3.up * Input.GetAxis("Mouse Y")) * showDist * 0.03f;
            }
            float wheel = overUI ? 0 : Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(wheel) > 0.001f) showDist = Mathf.Clamp(showDist * (wheel > 0 ? 0.88f : 1.14f), 0.8f, 400);
        }

        void ShowroomCamera()
        {
            if (!cam) return;
            cam.orthographic = false; cam.fieldOfView = camFov;
            var rot = Quaternion.Euler(showPitch, showYaw, 0);
            var p = showTarget - rot * Vector3.forward * showDist;
            if (p.y < StagePos.y + 0.15f) p.y = StagePos.y + 0.15f;
            cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(showTarget - p));
            // a neutral studio: grey backdrop, no fog, nothing of the town in range
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.66f, 0.67f, 0.69f);
            cam.farClipPlane = Mathf.Clamp(showDist * 4, 300, 700);
            RenderSettings.fog = false;
        }

        void DrawStage()
        {
            foreach (var s in stage)
            {
                var t = Tweak(s.asset, false);
                float sc = t != null ? t.scale : 1;
                var tint = t != null && t.tinted ? HexColor(t.tint) : Color.white;
                // the asset's base centre to the slot, turned by the turntable
                var c = new Vector3(s.local.center.x, s.local.min.y, s.local.center.z);
                var place = Matrix4x4.TRS(StagePos + new Vector3(s.x, 0, 0), Quaternion.Euler(0, spin, 0), Vector3.one * sc) * Matrix4x4.Translate(-c);
                if (s.go)
                {
                    s.go.transform.SetPositionAndRotation(place.MultiplyPoint3x4(Vector3.zero), Quaternion.Euler(0, spin, 0));
                    s.go.transform.localScale = Vector3.one * sc;
                    foreach (var r in s.renderers) ApplyTint(r, tint, t != null && t.tinted);
                    continue;
                }
                var it = s.asset.item; if (it == null) continue;
                var toWorld = place * Matrix4x4.TRS(it.origPos, it.origRot, Vector3.one).inverse;
                if (it.sourceKind == "old.building")
                {
                    if (Catalog.SplitsOf.TryGetValue(it.id, out var splits))
                        foreach (var sp in splits) if (sp.pieces.TryGetValue(it.id, out var m)) DrawPiece(sp, m, toWorld, null);
                    continue;
                }
                foreach (var r in it.renderers)
                {
                    if (!r) continue;
                    if (!meshCache.TryGetValue(r, out var mf)) meshCache[r] = mf = r.GetComponent<MeshFilter>();
                    var mesh = mf ? mf.sharedMesh : null; if (!mesh) continue;
                    var mats = r.sharedMaterials; int start = 0; Matrix4x4 baseM;
                    if (r.isPartOfStaticBatch) { var root = BatchRoot(r); baseM = root ? root.localToWorldMatrix : Matrix4x4.identity; start = r is MeshRenderer mr ? mr.subMeshStartIndex : 0; }
                    else baseM = r.localToWorldMatrix;
                    var m = toWorld * baseM;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        int sub = start + Mathf.Min(i, Mathf.Max(0, (r.isPartOfStaticBatch ? mats.Length : mesh.subMeshCount) - 1));
                        if (sub >= mesh.subMeshCount || !mats[i]) continue;
                        Graphics.DrawMesh(mesh, m, mats[i], r.gameObject.layer, null, sub, t != null && t.tinted ? TintBlock(mats[i], tint) : null, UnityEngine.Rendering.ShadowCastingMode.On, true);
                    }
                }
            }
        }

        // ---- tint preview: a multiply on each material's own colour
        readonly Dictionary<Material, MaterialPropertyBlock> tintBlocks = new Dictionary<Material, MaterialPropertyBlock>();
        MaterialPropertyBlock TintBlock(Material m, Color tint)
        {
            if (!tintBlocks.TryGetValue(m, out var b)) tintBlocks[m] = b = new MaterialPropertyBlock();
            b.Clear();
            if (m.HasProperty("_Color")) b.SetColor("_Color", m.GetColor("_Color") * tint);
            if (m.HasProperty("_BaseColor")) b.SetColor("_BaseColor", m.GetColor("_BaseColor") * tint);
            return b;
        }
        static readonly MaterialPropertyBlock emptyBlock = new MaterialPropertyBlock();
        void ApplyTint(Renderer r, Color tint, bool on)
        {
            if (!r) return;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (!mats[i]) continue;
                r.SetPropertyBlock(on ? TintBlock(mats[i], tint) : emptyBlock, i);
            }
        }
        static Color HexColor(string hex) { return ColorUtility.TryParseHtmlString("#" + (hex ?? "FFFFFF"), out var c) ? c : Color.white; }

        // ================================================================== info
        public string AssetDims(ShowAsset a, out Vector3 size)
        {
            var s = stage.FirstOrDefault(x => x.asset == a);
            var b = s != null ? s.local : a.item != null ? ItemBounds(a.item) : new Bounds();
            float sc = Tweak(a, false)?.scale ?? 1;
            size = b.size * sc;
            var inv = CultureInfo.InvariantCulture;
            return size.x.ToString("0.00", inv) + " wide × " + size.z.ToString("0.00", inv) + " deep × " + size.y.ToString("0.00", inv) + " m tall";
        }

        public int AssetTriangles(ShowAsset a, out string materials)
        {
            long tris = 0; var mats = new List<string>();
            void Add(Material m) { if (m) { string n = m.name + " (" + (m.shader ? m.shader.name : "?") + ")"; if (!mats.Contains(n)) mats.Add(n); } }
            var s = stage.FirstOrDefault(x => x.asset == a);
            if (a.item != null && a.item.sourceKind == "old.building")
            {
                if (Catalog.SplitsOf.TryGetValue(a.item.id, out var splits))
                    foreach (var sp in splits) if (sp.pieces.TryGetValue(a.item.id, out var m) && m) { for (int i = 0; i < m.subMeshCount; i++) tris += m.GetIndexCount(i) / 3; foreach (var mm in sp.materials) Add(mm); }
            }
            else if (a.item != null)
            {
                foreach (var r in a.item.renderers)
                {
                    if (!r) continue; var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null; if (!mesh) continue;
                    var ms = r.sharedMaterials; int start = r.isPartOfStaticBatch && r is MeshRenderer mr ? mr.subMeshStartIndex : 0;
                    int n = r.isPartOfStaticBatch ? ms.Length : mesh.subMeshCount;
                    for (int i = 0; i < n && start + i < mesh.subMeshCount; i++) tris += mesh.GetIndexCount(start + i) / 3;
                    foreach (var m in ms) Add(m);
                }
            }
            else if (s != null)
            {
                foreach (var r in s.renderers)
                {
                    Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null;
                    if (mesh) for (int i = 0; i < mesh.subMeshCount; i++) tris += mesh.GetIndexCount(i) / 3;
                    foreach (var m in r.sharedMaterials) Add(m);
                }
            }
            materials = mats.Count == 0 ? "-" : string.Join(", ", mats.Take(8)) + (mats.Count > 8 ? " (+" + (mats.Count - 8) + ")" : "");
            return (int)Math.Min(int.MaxValue, tris);
        }

        // ================================================================== tweaks (exported with the proposal)
        public PlanAssetTweak Tweak(ShowAsset a, bool create)
        {
            if (a == null || Proposal == null) return null;
            if (Proposal.assetTweaks.TryGetValue(a.id, out var t)) return t;
            if (!create) return null;
            t = new PlanAssetTweak { assetId = a.id, kind = a.kind, name = a.name, prefab = a.prefabName ?? "", sourceFile = a.sourceFile ?? "", sourceRef = a.sourceRef ?? "", instancesInTown = a.instances };
            Proposal.assetTweaks[a.id] = t;
            return t;
        }

        /// <summary>The catalogue fields an asset kind exposes for editing (key, current value).</summary>
        public static List<(string key, string value)> AssetFields(ShowAsset a)
        {
            var l = new List<(string, string)>();
            if (a.furniture != null) { l.Add(("name", a.furniture.name)); l.Add(("price", a.furniture.price.ToString(CultureInfo.InvariantCulture))); l.Add(("group", a.furniture.group)); }
            else if (a.house != null) { l.Add(("label", a.house.label)); l.Add(("price", a.house.price.ToString(CultureInfo.InvariantCulture))); l.Add(("desc", a.house.desc ?? "")); }
            else if (a.character != null) { l.Add(("displayName", a.character.displayName)); l.Add(("role", a.character.role ?? "")); }
            return l;
        }

        /// <summary>Set (or clear) a proposed value for one catalogue field of an asset.</summary>
        public void SetAssetField(ShowAsset a, string key, string original, string proposed)
        {
            var t = Tweak(a, true);
            t.fields.RemoveAll(f => f.key == key);
            if (proposed != null && proposed != original) t.fields.Add(new PlanAssetField { key = key, original = original, proposed = proposed });
            CleanTweak(a); Proposal.Touch();
        }
        public void SetAssetTint(ShowAsset a, bool on, Color c) { var t = Tweak(a, true); t.tinted = on; t.tint = ColorUtility.ToHtmlStringRGB(c); CleanTweak(a); Proposal.Touch(); }
        public void SetAssetScale(ShowAsset a, float s) { var t = Tweak(a, true); t.scale = (float)Math.Round(Mathf.Clamp(s, 0.25f, 4f), 3); CleanTweak(a); LayoutStage(); Proposal.Touch(); }
        public void SetAssetNote(ShowAsset a, string n) { var t = Tweak(a, true); t.note = n ?? ""; CleanTweak(a); Proposal.Touch(); }
        public void ResetAssetTweak(ShowAsset a)
        {
            if (a == null) return;
            if (Proposal.assetTweaks.Remove(a.id)) Proposal.Touch();
            foreach (var s in stage.Where(x => x.asset == a)) foreach (var r in s.renderers) ApplyTint(r, Color.white, false);
            LayoutStage(); RefreshTweakFields();
        }
        void CleanTweak(ShowAsset a) { if (Proposal.assetTweaks.TryGetValue(a.id, out var t) && t.Empty) Proposal.assetTweaks.Remove(a.id); }

        // ================================================================== UI
        float tintH, tintS, tintV = 1; bool tintOn; string tweakNote = ""; readonly Dictionary<string, string> fieldEdits = new Dictionary<string, string>();
        void RefreshTweakFields()
        {
            var a = ShowSelected; fieldEdits.Clear(); tweakNote = ""; tintOn = false; tintH = 0; tintS = 0; tintV = 1;
            if (a == null) return;
            var t = Tweak(a, false);
            foreach (var (k, v) in AssetFields(a)) fieldEdits[k] = t?.fields.FirstOrDefault(f => f.key == k)?.proposed ?? v;
            if (t != null) { tweakNote = t.note ?? ""; tintOn = t.tinted; Color.RGBToHSV(HexColor(t.tint), out tintH, out tintS, out tintV); }
        }

        void ShowroomGUI(float W, float H)
        {
            // ---- left: asset list
            var r = Panel(new Rect(6, 40, 316, H - 40 - 36));
            float x = r.x + 8, y = r.y + 6, w = r.width - 16;
            GUI.Label(new Rect(x, y, w, 18), "ASSET SHOWROOM", title); y += 22;
            float cx = x;
            foreach (var k in ShowKinds)
            {
                int n = ShowAssets.Count(a => a.kind == k); if (n == 0) continue;
                string lbl = k + " " + n; float cw = chip.CalcSize(new GUIContent(lbl)).x + 4;
                if (cx + cw > x + w) { cx = x; y += 20; }
                if (GUI.Toggle(new Rect(cx, y, cw, 18), showKind == k, lbl, chip) && showKind != k) { showKind = k; showScroll = Vector2.zero; }
                cx += cw + 2;
            }
            y += 24;
            GUI.Label(new Rect(x, y + 2, 46, 18), "Search", small); showSearch = GUI.TextField(new Rect(x + 48, y, w - 48, 20), showSearch ?? ""); y += 24;
            string key = showKind + "|" + showSearch + "|" + ShowAssets.Count;
            if (key != showKey)
            {
                showKey = key; string q = (showSearch ?? "").Trim().ToLowerInvariant();
                showFiltered = ShowAssets.Where(a => a.kind == showKind && (q.Length == 0 || a.name.ToLowerInvariant().Contains(q) || a.id.ToLowerInvariant().Contains(q))).ToList();
            }
            GUI.Label(new Rect(x, y, w, 18), showFiltered.Count + " · click shows · Shift+click compares (up to 3)", small); y += 18;
            const float RowH = 18; var view = new Rect(x, y, w, r.yMax - y - 6);
            showScroll = GUI.BeginScrollView(view, showScroll, new Rect(0, 0, view.width - 16, showFiltered.Count * RowH));
            int first = Mathf.Max(0, (int)(showScroll.y / RowH) - 1), last = Mathf.Min(showFiltered.Count, first + (int)(view.height / RowH) + 3);
            for (int i = first; i < last; i++)
            {
                var a = showFiltered[i];
                bool onStage = stage.Any(s => s.asset == a);
                string mark = Proposal.assetTweaks.ContainsKey(a.id) ? "• " : "   ";
                if (GUI.Button(new Rect(0, i * RowH, view.width - 16, RowH), mark + a.name + (a.instances > 1 ? "  ×" + a.instances : ""), a == ShowSelected ? rowSel : onStage ? rowSel : row))
                    ShowSelect(a, Event.current.shift || Event.current.control);
            }
            GUI.EndScrollView();

            // ---- right: the asset
            var sel = ShowSelected; if (sel == null) return;
            var ir = Panel(new Rect(W - 336, 40, 330, H - 40 - 36));
            showInspScroll = GUI.BeginScrollView(new Rect(ir.x + 6, ir.y + 6, ir.width - 10, ir.height - 12), showInspScroll, new Rect(0, 0, ir.width - 28, 980));
            float iw = ir.width - 28, iy = 0;
            void Text(string s, GUIStyle st = null) { var g = st ?? wrap; float h = g.CalcHeight(new GUIContent(s), iw); GUI.Label(new Rect(0, iy, iw, h), s, g); iy += h + 1; }
            Text(sel.name, title);
            GUI.TextField(new Rect(0, iy, iw, 20), sel.id, mono); iy += 22;
            Text(sel.kind + (string.IsNullOrEmpty(sel.detail) ? "" : " · " + sel.detail));
            Text("Size: " + AssetDims(sel, out _));
            int tris = AssetTriangles(sel, out string mats);
            Text("Triangles: " + tris.ToString("N0", CultureInfo.InvariantCulture) + " · materials: " + mats);
            Text("Source: " + sel.sourceFile + (string.IsNullOrEmpty(sel.sourceRef) ? "" : " · " + sel.sourceRef));
            var slot = stage.FirstOrDefault(s => s.asset == sel);
            if (slot != null && !string.IsNullOrEmpty(slot.error)) Text("Could not show it: " + slot.error, bad);
            if (sel.kind == KindOld && !Catalog.OldGeometryReadable) Text("This build cannot read the merged town meshes, so old buildings show as their box only.", warn);
            iy += 4;
            if (GUI.Button(new Rect(0, iy, iw / 2 - 2, 22), Turntable ? "Stop turntable (Space)" : "Turntable (Space)")) Turntable = !Turntable;
            if (GUI.Button(new Rect(iw / 2, iy, iw / 2, 22), "Frame (F)")) FrameStage(); iy += 24;
            if (GUI.Button(new Rect(0, iy, iw / 4 - 2, 20), "Front")) { showYaw = 0; showPitch = 8; spin = 0; Turntable = false; }
            if (GUI.Button(new Rect(iw / 4, iy, iw / 4 - 2, 20), "Side")) { showYaw = 90; showPitch = 8; spin = 0; Turntable = false; }
            if (GUI.Button(new Rect(iw / 2, iy, iw / 4 - 2, 20), "Top")) { showYaw = 0; showPitch = 88; spin = 0; Turntable = false; }
            if (GUI.Button(new Rect(3 * iw / 4, iy, iw / 4, 20), "3/4")) { showYaw = 35; showPitch = 18; }
            iy += 24;
            GUI.enabled = stage.Count > 1; if (GUI.Button(new Rect(0, iy, iw / 2 - 2, 22), "Clear comparison")) ClearComparison(); GUI.enabled = true;
            if (sel.item != null && GUI.Button(new Rect(iw / 2, iy, iw / 2, 22), "Show in town"))
            {
                var it = sel.item; EnterPlanning(View.Fly); Select(it.id, false, true); FrameSelection();
                GUI.EndScrollView(); return;
            }
            iy += 30;

            // ---- proposed changes to this asset
            GUI.Label(new Rect(0, iy, iw, 18), "Propose a change to this asset", title); iy += 20;
            Text("Applies to every copy of it. Previewed here, saved and exported with the proposal (Ctrl+S / Ctrl+E). Not in the undo history.", small.wordWrap ? small : wrap);
            var t = Tweak(sel, false);
            bool nt = GUI.Toggle(new Rect(0, iy, iw, 18), tintOn, " tint (multiplies its colours)", tog); iy += 20;
            float nh = tintH, ns = tintS, nv = tintV;
            GUI.enabled = nt;
            GUI.Label(new Rect(0, iy, 50, 18), "Hue", small); nh = GUI.HorizontalSlider(new Rect(50, iy + 4, iw - 90, 16), tintH, 0, 1); iy += 18;
            GUI.Label(new Rect(0, iy, 50, 18), "Amount", small); ns = GUI.HorizontalSlider(new Rect(50, iy + 4, iw - 90, 16), tintS, 0, 1); iy += 18;
            GUI.Label(new Rect(0, iy, 50, 18), "Light", small); nv = GUI.HorizontalSlider(new Rect(50, iy + 4, iw - 90, 16), tintV, 0.3f, 1.3f); iy += 18;
            var col = Color.HSVToRGB(nh, ns, Mathf.Min(1, nv)) * Mathf.Max(1, nv); col.a = 1;
            var swatch = new Rect(iw - 32, iy - 50, 30, 46); var pc = GUI.color; GUI.color = col; GUI.Box(swatch, GUIContent.none, chip); GUI.color = pc;
            GUI.enabled = true;
            if (nt != tintOn || Mathf.Abs(nh - tintH) > 1e-4f || Mathf.Abs(ns - tintS) > 1e-4f || Mathf.Abs(nv - tintV) > 1e-4f)
            {
                tintOn = nt; tintH = nh; tintS = ns; tintV = nv;
                SetAssetTint(sel, tintOn, col);
                if (!tintOn) foreach (var s in stage.Where(x => x.asset == sel)) foreach (var rr in s.renderers) ApplyTint(rr, Color.white, false);
            }
            float sc = t != null ? t.scale : 1;
            GUI.Label(new Rect(0, iy, iw, 18), "Scale ×" + sc.ToString("0.00", CultureInfo.InvariantCulture), small); iy += 18;
            float nsc = GUI.HorizontalSlider(new Rect(0, iy + 2, iw - 60, 16), sc, 0.5f, 2f);
            if (GUI.Button(new Rect(iw - 56, iy, 56, 18), "1.00")) nsc = 1;
            if (Mathf.Abs(nsc - sc) > 0.004f) SetAssetScale(sel, Mathf.Round(nsc * 100) / 100f);
            iy += 24;
            foreach (var (k, v) in AssetFields(sel))
            {
                GUI.Label(new Rect(0, iy + 1, 80, 18), k, small);
                fieldEdits.TryGetValue(k, out var cur); cur = cur ?? v;
                var nv2 = GUI.TextField(new Rect(80, iy, iw - 80, 20), cur, mono);
                if (nv2 != cur) { fieldEdits[k] = nv2; SetAssetField(sel, k, v, nv2); }
                iy += 22;
            }
            GUI.Label(new Rect(0, iy, iw, 18), "Note for the implementer", small); iy += 18;
            var nn = GUI.TextArea(new Rect(0, iy, iw, 44), tweakNote ?? "");
            if (nn != tweakNote) { tweakNote = nn; SetAssetNote(sel, nn); }
            iy += 48;
            t = Tweak(sel, false);
            GUI.enabled = t != null; if (GUI.Button(new Rect(0, iy, iw, 22), "Reset this asset's proposal")) ResetAssetTweak(sel); GUI.enabled = true; iy += 26;
            Text(t == null ? "No change proposed for this asset." : "Proposed: " + DescribeTweak(t), t == null ? small : warn);
            Text(Proposal.assetTweaks.Count + " asset(s) with proposed changes in this proposal.", small);
            GUI.EndScrollView();
        }

        static string DescribeTweak(PlanAssetTweak t)
        {
            var b = new List<string>();
            if (t.tinted) b.Add("tint #" + t.tint);
            if (Mathf.Abs(t.scale - 1) > 0.001f) b.Add("scale ×" + t.scale.ToString("0.##", CultureInfo.InvariantCulture));
            foreach (var f in t.fields) b.Add(f.key + " → '" + f.proposed + "'");
            if (!string.IsNullOrWhiteSpace(t.note)) b.Add("note");
            return string.Join(", ", b);
        }

        void ShowroomLabels()
        {
            if (!cam) return;
            void Label(Vector3 w, string text)
            {
                var sp = cam.WorldToScreenPoint(w); if (sp.z <= 0) return;
                var size = small.CalcSize(new GUIContent(text));
                var rr = new Rect(sp.x / uiScale - size.x / 2, (Screen.height - sp.y) / uiScale - size.y - 4, size.x + 6, size.y);
                GUI.Box(rr, GUIContent.none, panel); GUI.Label(rr, text, small);
            }
            if (figure) Label(figure.transform.position + Vector3.up * 1.05f, "1.7 m");
            var inv = CultureInfo.InvariantCulture;
            foreach (var s in stage)
            {
                float sc = Tweak(s.asset, false)?.scale ?? 1; var size = s.local.size * sc;
                Label(StagePos + new Vector3(s.x, size.y + 0.4f, 0), s.asset.name + "  " + size.x.ToString("0.0", inv) + " × " + size.z.ToString("0.0", inv) + " × " + size.y.ToString("0.0", inv) + " m");
            }
        }

        /// <summary>Floor grid (1 m, 5 m bold) and each asset's measured box, drawn with the overlay lines.</summary>
        void ShowroomLines()
        {
            var g1 = new Color(0.3f, 0.32f, 0.36f, 0.35f); var g5 = new Color(0.22f, 0.24f, 0.28f, 0.7f);
            float ext = Mathf.Clamp(stage.Sum(SlotWidth) * 0.8f + 6, 8, 40); float y = StagePos.y + 0.005f;
            for (int i = -(int)ext; i <= (int)ext; i++)
            {
                var c = i % 5 == 0 ? g5 : g1;
                L(StagePos + new Vector3(i, y, -ext), StagePos + new Vector3(i, y, ext), c);
                L(StagePos + new Vector3(-ext, y, i), StagePos + new Vector3(ext, y, i), c);
            }
            var bc = new Color(1f, 0.85f, 0.2f, 0.85f);
            foreach (var s in stage)
            {
                float sc = Tweak(s.asset, false)?.scale ?? 1; var size = s.local.size * sc;
                var q = Quaternion.Euler(0, spin, 0); var o = StagePos + new Vector3(s.x, 0, 0);
                var v = new Vector3[8];
                for (int i = 0; i < 8; i++) v[i] = o + q * new Vector3(((i & 1) == 0 ? -0.5f : 0.5f) * size.x, (i & 2) == 0 ? 0 : size.y, ((i & 4) == 0 ? -0.5f : 0.5f) * size.z);
                int[] e = { 0, 1, 1, 3, 3, 2, 2, 0, 4, 5, 5, 7, 7, 6, 6, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
                for (int i = 0; i < e.Length; i += 2) L(v[e[i]], v[e[i + 1]], bc);
                // the front (+z of the asset)
                L(o + Vector3.up * 0.02f, o + q * new Vector3(0, 0.02f, size.z * 0.5f + 1f), new Color(0.4f, 1f, 0.5f, 0.9f));
            }
        }
    }
}
