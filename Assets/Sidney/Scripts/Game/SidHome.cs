using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{

    /// <summary>Cottage furniture: spawning from the save, functional furniture (bed, sewing
    /// table, seats, kitchen) and the decorating mode with a cut-away camera, catalogue bar,
    /// ghost placement with wall snapping, rotation, moving and storing.</summary>
    public class SidHome : MonoBehaviour
    {
        public static SidHome I;
        public GameObject[] prefabs;         // named furn_* (filled by the scene builder)
        public GameObject plantPrefab, easelPrefab;
        public string[] seatIds; public float[] seatTops;    // measured seat heights of the sittable furniture (scene builder)
        static float SeatTop(string item, float fallback)
        {
            if (I && I.seatIds != null) for (int i = 0; i < I.seatIds.Length && i < I.seatTops.Length; i++) if (I.seatIds[i] == item) return I.seatTops[i];
            return fallback;
        }
        readonly Dictionary<string, SidFurniture> live = new Dictionary<string, SidFurniture>();
        // decorate state
        GameObject bar; RectTransform tiles; Text help;
        SidFurniture held; string newItem; bool fromInventory; float heldYaw; Vector3 heldOrigPos; float heldOrigYaw;
        GameObject footprint; Material fpMat;
        Vector3 camPivot; float camYaw, camYawTarget, camPitch = 58, camDist = 10;
        int viewIndex;      // Q / E step the view round the four corners of the room

        void Awake() { I = this; SidGarden.plantPrefab = plantPrefab; }

        public GameObject Prefab(string id) => prefabs?.FirstOrDefault(p => p && p.name == id);

        public static void LoadFurniture()
        {
            if (!I) return;
            var s = SidSave.State; var w = SidWorld.I;
            foreach (var f in I.live.Values) if (f) Destroy(f.gameObject);
            I.live.Clear();
            if (s.home.Count == 0 && !s.Flag("home_seeded"))
            {
                s.SetFlag("home_seeded");
                foreach (var p in w.Pois("home_item"))
                {
                    var pos = p.V3("pos");
                    s.home.Add(new SidPlaced { uid = System.Guid.NewGuid().ToString("N"), item = p.S("id"), x = pos.x, y = pos.y, z = pos.z, yaw = p.F("yaw") });
                }
            }
            foreach (var pl in s.home) I.Spawn(pl);
            ApplyPaint();
        }

        SidFurniture Spawn(SidPlaced pl)
        {
            var prefab = Prefab(pl.item);
            if (!prefab) return null;
            var go = Instantiate(prefab, pl.Pos, Quaternion.Euler(0, pl.yaw, 0), transform);
            go.name = pl.item;
            var f = go.AddComponent<SidFurniture>(); f.uid = pl.uid; f.item = pl.item;
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) { b.Encapsulate(r.bounds); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
            f.box = go.AddComponent<BoxCollider>();
            var lb = go.transform.InverseTransformVector(b.size);
            f.box.center = go.transform.InverseTransformPoint(b.center); f.box.size = new Vector3(Mathf.Abs(lb.x), Mathf.Abs(lb.y), Mathf.Abs(lb.z));
            if (pl.item.StartsWith("furn_rug") || pl.item.Contains("wall_art") || pl.item.Contains("wall_quilt")) f.box.isTrigger = true;
            Functional(go, pl.item);
            live[pl.uid] = f;
            return f;
        }

        static void Functional(GameObject go, string item)
        {
            void Add(SidKind k, string label, string verb, Vector3 local, float radius = 1.6f)
            {
                var c = new GameObject(label); c.transform.SetParent(go.transform, false); c.transform.localPosition = local;
                var it = c.AddComponent<SidInteractable>(); it.kind = k; it.id = "home_" + item; it.label = label; it.verb = verb; it.radius = radius;
            }
            void Seat(Vector3 local, float h)
            {
                var c = new GameObject("Seat"); c.transform.SetParent(go.transform, false); c.transform.localPosition = local + new Vector3(0, 0, 0.35f);
                var it = c.AddComponent<SidInteractable>(); it.kind = SidKind.Seat; it.id = "home_seat"; it.label = "Seat"; it.verb = "Sit"; it.radius = 1.3f;
                var sp = new GameObject("SeatPoint").transform; sp.SetParent(go.transform, false); sp.localPosition = local + new Vector3(0, 0, 0.05f); sp.localRotation = Quaternion.identity;
                it.seat = sp; it.seatTop = SeatTop(item, h);
            }
            switch (item)
            {
                case "furn_bed_double": case "furn_bed_single": Add(SidKind.Bed, "Bed", "Sleep", new Vector3(0, 0.5f, 0.6f), 1.8f); break;
                case "furn_sewing_table": Add(SidKind.Sewing, "Sewing table", "Sew", new Vector3(0, 0.8f, 0.5f), 1.6f); break;
                case "furn_kitchen_counter": Add(SidKind.Sink, "Sink", "Wash dishes", new Vector3(-0.5f, 0.9f, 0.6f), 1.5f); break;
                case "furn_stove": Add(SidKind.Kitchen, "Stove", "Cook", new Vector3(0, 0.9f, 0.7f), 1.5f); break;
                case "furn_dresser": Add(SidKind.Wardrobe, "Dresser", "Change clothes", new Vector3(0, 0.8f, 0.6f), 1.5f); break;
                case "furn_sofa": case "furn_sofa_navy": Seat(new Vector3(-0.45f, 0, 0.05f), 0.45f); Seat(new Vector3(0.45f, 0, 0.05f), 0.45f); break;
                case "furn_armchair": case "furn_armchair_mustard": case "furn_rocking_chair": Seat(new Vector3(0, 0, 0.05f), 0.47f); break;
                case "furn_chair": case "furn_chair_sage": Seat(Vector3.zero, 0.47f); break;
                case "furn_bench": case "furn_garden_bench": Seat(Vector3.zero, 0.47f); break;
                case "furn_piano": Add(SidKind.Easel, "Piano", "Play a tune", new Vector3(0, 0.8f, 0.6f)); break;
            }
        }

        // ------------------------------------------------------------ decorating
        // Big friendly tiles by room category (owned pieces, plus anything from Woods & Co. you can buy on
        // the spot), a ghost that snaps to a grid and glows green / red, wheel to rotate, click a placed
        // piece to move it, floating Rotate / Put away buttons, wall & floor paint, and a Cozy rating.
        static readonly string[] Tabs = { "All", "Living", "Bedroom", "Dining", "Kitchen", "Lighting", "Plants", "Decor", "Craft", "Garden", "Paint" };
        static readonly Color[] WallPaints = { Color.white, SidUI.Hex("#FBE7D6"), SidUI.Hex("#E3EFD9"), SidUI.Hex("#DCEAF4"), SidUI.Hex("#F6DCE4"), SidUI.Hex("#FFF1C9"), SidUI.Hex("#E8DFF2"), SidUI.Hex("#D9CBB8") };
        static readonly Color[] FloorPaints = { Color.white, SidUI.Hex("#D9B48C"), SidUI.Hex("#B98A62"), SidUI.Hex("#8E6A50"), SidUI.Hex("#E6D5BE"), SidUI.Hex("#C9A7A0") };
        string tab = "All";
        RectTransform tabRow, actions; Text cozyText; Image cozyBar;
        SidFurniture hover;

        public static void Enter()
        {
            if (!I) return;
            var g = SidGame.I; g.SetMode(SidGame.GameMode.Decorate);
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            var w = SidWorld.I;
            I.camPivot = w.homeCenter + Vector3.up * w.homeFloor;
            I.viewIndex = 0; I.camYawTarget = I.ViewYaw(); I.camYaw = I.camYawTarget;
            SidCamera.I.mode = SidCamera.CamMode.Shot;
            I.BuildBar();
            SidAudio.Play("ui_open", 0.5f, true);
        }
        public static void Exit()
        {
            if (!I) return;
            I.Drop(true);
            if (I.bar) Destroy(I.bar);
            if (I.footprint) I.footprint.SetActive(false);
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            SidGame.I.SetMode(SidGame.GameMode.Play);
            SidSave.Save();
        }

        void BuildBar()
        {
            if (bar) Destroy(bar);
            var root = SidUI.New("Decorate UI", SidUI.RootRT); root.Fill(); bar = root.gameObject;
            // top: title, cozy rating, done
            var top = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.95f), SidUI.Pill, "Top", true);
            var tr = ((RectTransform)top.transform).At(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(1180, 84));
            var title = SidUI.Label(tr, "Decorate your cottage", 30, SidUI.Title, SidUI.Ink, TextAnchor.MiddleLeft); ((RectTransform)title.transform).Place(Vector2.zero, new Vector2(0.4f, 1), new Vector2(34, 0), Vector2.zero);
            cozyText = SidUI.Label(tr, "", 22, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft); ((RectTransform)cozyText.transform).Place(new Vector2(0.4f, 0.45f), new Vector2(0.82f, 1), Vector2.zero, Vector2.zero);
            var barBg = SidUI.Panel(tr, new Color(0, 0, 0, 0.1f), SidUI.Pill, "Cozy bar"); ((RectTransform)barBg.transform).Place(new Vector2(0.4f, 0.18f), new Vector2(0.8f, 0.4f), Vector2.zero, Vector2.zero);
            cozyBar = SidUI.Panel(barBg.transform, SidUI.Hex("#F2B630"), SidUI.Pill, "Fill"); var cbr = (RectTransform)cozyBar.transform; cbr.anchorMin = Vector2.zero; cbr.anchorMax = new Vector2(0, 1); cbr.offsetMin = cbr.offsetMax = Vector2.zero;
            var done = SidUI.Button(tr, "Done", Exit, SidUI.Style.Primary, 26, 170, 62); ((RectTransform)done.transform).At(new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(170, 62));
            // bottom: tabs and tiles
            var card = SidUI.Panel(root, new Color(1, 0.985f, 0.955f, 0.96f), SidUI.RoundLg, "Tray", true);
            var r = ((RectTransform)card.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 24), new Vector2(-40, 300));
            tabRow = SidUI.HStack(r, 8, 0, TextAnchor.MiddleLeft); tabRow.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -66), new Vector2(-20, -10));
            help = SidUI.Label(r, "", 19, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleRight); ((RectTransform)help.transform).Place(new Vector2(0.55f, 0), new Vector2(1, 0), new Vector2(0, 4), new Vector2(-24, 30));
            var view = SidUI.Scroll(r, out tiles, false); view.Place(Vector2.zero, Vector2.one, new Vector2(20, 30), new Vector2(-20, -72));
            tiles.anchorMin = new Vector2(0, 0); tiles.anchorMax = new Vector2(0, 1); tiles.pivot = new Vector2(0, 0.5f);
            var h = tiles.gameObject.AddComponent<HorizontalLayoutGroup>(); h.spacing = 12; h.childControlWidth = false; h.childControlHeight = false; h.childForceExpandHeight = false; h.childAlignment = TextAnchor.MiddleLeft;
            SidUI.Fit(tiles, false);
            // floating buttons that follow the piece in hand
            actions = SidUI.HStack(root, 10, 0, TextAnchor.MiddleCenter); actions.anchorMin = actions.anchorMax = new Vector2(0.5f, 0.5f); actions.sizeDelta = new Vector2(420, 56);
            SidUI.Button(actions, "Rotate", () => { heldYaw += 90; SidAudio.Click(); }, SidUI.Style.Secondary, 20, 130, 52);
            SidUI.Button(actions, "Put away", () => { if (held) Store(held); }, SidUI.Style.Secondary, 20, 130, 52);
            SidUI.Button(actions, "Cancel", () => Drop(true), SidUI.Style.Ghost, 20, 110, 52);
            actions.gameObject.SetActive(false);
            // the starter furniture counts as already earned; rewards are for what you add
            var st = SidSave.State; if (!st.Flag("cozy_init")) { st.SetFlag("cozy_init"); st.cozyStars = Stars.Count(t => CozyScore() >= t); }
            BuildTabs(); RefreshTiles(); UpdateCozy(false);
        }

        void BuildTabs()
        {
            SidUI.Clear(tabRow);
            foreach (var t in Tabs)
            {
                var k = t;
                SidUI.Button(tabRow, t, () => { tab = k; BuildTabs(); RefreshTiles(); }, tab == t ? SidUI.Style.Primary : SidUI.Style.Secondary, 18, t.Length * 11 + 40, 46);
            }
        }

        void RefreshTiles()
        {
            if (!tiles) return;
            SidUI.Clear(tiles);
            var s = SidSave.State;
            if (tab == "Paint") { PaintTiles(); return; }
            var all = SidCatalog.Items.Values.Where(i => i.furniture && (tab == "All" || i.category == tab) && (i.price > 0 || s.Count(i.id) > 0))
                .OrderByDescending(i => s.Count(i.id) > 0).ThenBy(i => i.price).ToList();
            foreach (var it in all)
            {
                var item = it; int owned = s.Count(it.id);
                var b = SidUI.Button(tiles, "", () => Choose(item), SidUI.Style.Tile);
                var br = (RectTransform)b.transform; br.sizeDelta = new Vector2(150, 180);
                var ic = SidUI.Icon(br, SidUI.ItemIcon(it.id), Color.white, 104); ((RectTransform)ic.transform).At(new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(104, 104));
                var n = SidUI.Label(br, it.name, 16, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter); ((RectTransform)n.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(6, 30), new Vector2(-6, 70));
                var tagC = owned > 0 ? SidUI.Sage : (s.coins >= it.price ? SidUI.Gold : SidUI.Hex("#C9B8A6"));
                var tag = SidUI.Panel(br, tagC, SidUI.Pill, "Tag"); ((RectTransform)tag.transform).Place(new Vector2(0.1f, 0), new Vector2(0.9f, 0), new Vector2(0, 8), new Vector2(0, 34));
                var tt = SidUI.Label(tag.transform, owned > 0 ? "Place ×" + owned : "Buy · " + it.price, 16, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); ((RectTransform)tt.transform).Fill();
            }
        }

        void PaintTiles()
        {
            var s = SidSave.State;
            void Row(string label, Color[] cols, bool walls)
            {
                var l = SidUI.Label(tiles, label, 20, SidUI.Heavy, SidUI.InkSoft, TextAnchor.MiddleCenter); ((RectTransform)l.transform).sizeDelta = new Vector2(110, 150);
                foreach (var c in cols)
                {
                    var cc = c;
                    var b = SidUI.Button(tiles, "", () => { if (walls) s.wallTint = cc; else s.floorTint = cc; ApplyPaint(); SidAudio.Play("pop", 0.4f, true); UpdateCozy(true); }, SidUI.Style.Tile);
                    ((RectTransform)b.transform).sizeDelta = new Vector2(96, 150);
                    var sw = SidUI.Icon(b.transform, SidUI.Circle, cc, 70); ((RectTransform)sw.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(70, 70));
                    sw.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.2f);
                }
            }
            Row("Walls", WallPaints, true); Row("Floor", FloorPaints, false);
        }

        /// <summary>Tint the cottage's inside walls and floor (kept in the save).</summary>
        public static void ApplyPaint()
        {
            var s = SidSave.State; var mpb = new MaterialPropertyBlock();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.name.StartsWith("Home_")) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    bool wall = mats[i].name.StartsWith("M_Interior"), floor = mats[i].name.StartsWith("M_Floor");
                    if (!wall && !floor) continue;
                    r.GetPropertyBlock(mpb, i);
                    mpb.SetColor("_Color", wall ? s.wallTint : s.floorTint);
                    r.SetPropertyBlock(mpb, i);
                }
            }
        }

        void Choose(SidItem it)
        {
            var s = SidSave.State;
            if (s.Count(it.id) < 1)
            {
                if (!s.Spend(it.price)) { SidHUD.I?.Toast("You need " + it.price + " coins for the " + it.name + ".", SidUI.Coral, 3); SidAudio.Play("ui_error", 0.5f, true); return; }
                s.Add(it.id, 1); SidAudio.Play("coin", 0.6f);
            }
            StartNew(it.id);
        }

        void StartNew(string id)
        {
            Drop(true);
            var s = SidSave.State; if (s.Count(id) < 1) return;
            var pl = new SidPlaced { uid = System.Guid.NewGuid().ToString("N"), item = id, x = camPivot.x, y = SidWorld.I.homeFloor, z = camPivot.z, yaw = SidWorld.I.homeYaw };
            var f = Spawn(pl);
            if (!f) return;
            s.Add(id, -1); s.home.Add(pl);
            held = f; fromInventory = true; heldYaw = pl.yaw; heldOrigPos = f.transform.position; heldOrigYaw = heldYaw;
            if (f.box) f.box.enabled = false;
            RefreshTiles();
        }

        void Pick(SidFurniture f)
        {
            held = f; fromInventory = false; heldYaw = f.transform.eulerAngles.y; heldOrigPos = f.transform.position; heldOrigYaw = heldYaw;
            if (f.box) f.box.enabled = false;
            SidAudio.Play("pickup", 0.4f);
        }

        void Drop(bool cancel)
        {
            if (!held) return;
            var s = SidSave.State; var pl = s.home.Find(p => p.uid == held.uid);
            if (cancel)
            {
                if (fromInventory) { Store(held); return; }
                held.transform.position = heldOrigPos; held.transform.rotation = Quaternion.Euler(0, heldOrigYaw, 0);
            }
            if (pl != null) { var p = held.transform.position; pl.x = p.x; pl.y = p.y; pl.z = p.z; pl.yaw = held.transform.eulerAngles.y; }
            if (held.box) held.box.enabled = true;
            var placed = held; held = null;
            if (!cancel) { SidAudio.Play("place", 0.5f); SidAudio.Play("pop", 0.35f, true); SidSave.State.SetFlag("decorated"); StartCoroutine(Boing(placed.transform)); UpdateCozy(true); }
        }

        /// <summary>Placed pieces land with a happy little squash.</summary>
        System.Collections.IEnumerator Boing(Transform t)
        {
            var baseScale = t.localScale;
            for (float k = 0; k < 0.45f && t; k += Time.unscaledDeltaTime)
            {
                float a = Mathf.Exp(-k * 9) * Mathf.Cos(k * 30) * 0.12f;
                t.localScale = Vector3.Scale(baseScale, new Vector3(1 + a, 1 - a, 1 + a));
                yield return null;
            }
            if (t) t.localScale = baseScale;
        }

        void Store(SidFurniture f)
        {
            var s = SidSave.State;
            s.home.RemoveAll(p => p.uid == f.uid); live.Remove(f.uid);
            var it = SidCatalog.Get(f.item);
            if (it != null && (it.price > 0 || fromInventory)) s.Add(f.item, 1);
            Destroy(f.gameObject);
            if (held == f) held = null;
            RefreshTiles(); UpdateCozy(false);
            SidAudio.Play("pickup", 0.4f);
        }

        // ------------------------------------------------------------ cozy rating
        static readonly int[] Stars = { 90, 170, 260, 360, 480 };
        public static int CozyScore()
        {
            var s = SidSave.State;
            var items = s.home.Select(p => SidCatalog.Get(p.item)).Where(i => i != null).ToList();
            int variety = items.Select(i => i.id).Distinct().Count(), rooms = items.Select(i => i.category).Distinct().Count();
            int value = items.Sum(i => Mathf.Min(60, i.price / 10));
            int paint = (s.wallTint != Color.white ? 8 : 0) + (s.floorTint != Color.white ? 8 : 0);
            return variety * 9 + rooms * 14 + value + paint;
        }
        void UpdateCozy(bool reward)
        {
            if (!cozyText) return;
            int score = CozyScore(), stars = Stars.Count(t => score >= t);
            float next = stars < Stars.Length ? Stars[stars] : Stars[Stars.Length - 1];
            float prev = stars > 0 ? Stars[stars - 1] : 0;
            cozyText.text = "Cozy rating  " + new string('★', stars) + "<color=#D8CBB8>" + new string('★', Stars.Length - stars) + "</color>" + (stars < Stars.Length ? "   <size=17>next star at " + next + "</size>" : "   <size=17>perfectly cozy!</size>");
            cozyBar.rectTransform.anchorMax = new Vector2(stars >= Stars.Length ? 1 : Mathf.Clamp01((score - prev) / Mathf.Max(1, next - prev)), 1);
            var s = SidSave.State;
            if (reward && stars > s.cozyStars)
            {
                int coins = 0; for (int k = s.cozyStars + 1; k <= stars; k++) coins += 25 * k;
                s.cozyStars = stars; s.coins += coins;
                SidAudio.Play("chime_soft", 0.7f, true);
                SidHUD.I?.Toast("Your cottage earned " + stars + " cozy star" + (stars > 1 ? "s" : "") + "! +" + coins + " coins", SidUI.Gold, 5);
            }
        }

        void Update()
        {
            var g = SidGame.I;
            if (!g || g.Mode != SidGame.GameMode.Decorate) return;
            var w = SidWorld.I; var cam = SidCamera.I ? SidCamera.I.cam : Camera.main;
            // camera: WASD pans, right-drag orbits, wheel zooms (or rotates the piece in hand)
            float dt = Time.unscaledDeltaTime;
            var fwd = Quaternion.Euler(0, camYaw, 0) * Vector3.forward; var right = Quaternion.Euler(0, camYaw, 0) * Vector3.right;
            camPivot += (fwd * Input.GetAxisRaw("Vertical") + right * Input.GetAxisRaw("Horizontal")) * dt * 5f;
            var local = Quaternion.Euler(0, -w.homeYaw, 0) * (camPivot - w.homeCenter);
            local.x = Mathf.Clamp(local.x, -w.homeSize.x / 2, w.homeSize.x / 2); local.z = Mathf.Clamp(local.z, -w.homeSize.y / 2, w.homeSize.y / 2);
            camPivot = w.homeCenter + Quaternion.Euler(0, w.homeYaw, 0) * local; camPivot.y = w.homeFloor;
            // Q / E: swing the view to the next corner of the room (smoothly), 1-4 jump straight to a corner
            if (Input.GetKeyDown(KeyCode.Q)) { viewIndex = (viewIndex + 3) % 4; camYawTarget -= 90; SidAudio.Click(); }
            if (Input.GetKeyDown(KeyCode.E)) { viewIndex = (viewIndex + 1) % 4; camYawTarget += 90; SidAudio.Click(); }
            for (int k = 0; k < 4; k++) if (Input.GetKeyDown(KeyCode.Alpha1 + k)) { camYawTarget += Mathf.DeltaAngle(camYawTarget, ViewYaw(k)); viewIndex = k; }
            if (Input.GetKeyDown(KeyCode.Tab)) camPitch = camPitch < 70 ? 84 : 58;           // top-down floor plan and back
            if (Input.GetMouseButton(1)) { camYawTarget += Input.GetAxis("Mouse X") * 3f; camYaw = camYawTarget; camPitch = Mathf.Clamp(camPitch - Input.GetAxis("Mouse Y") * 2f, 35, 85); }
            camYaw = Mathf.LerpAngle(camYaw, camYawTarget, 1 - Mathf.Exp(-9 * dt));
            if (!held) camDist = Mathf.Clamp(camDist - Input.GetAxis("Mouse ScrollWheel") * 8, 4, 14);
            var rot = Quaternion.Euler(camPitch, camYaw, 0);
            SidCamera.I.Shot(camPivot + rot * new Vector3(0, 0, -camDist), camPivot, 45);
            bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            var floor = new Plane(Vector3.up, new Vector3(0, w.homeFloor, 0));
            if (held)
            {
                var item = SidCatalog.Get(held.item);
                bool fine = Input.GetKey(KeyCode.LeftControl);
                float step = fine ? 15 : 45;
                bool back = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if ((Input.GetKeyDown(KeyCode.R) && !back) || Input.mouseScrollDelta.y > 0) heldYaw += step;
                if ((Input.GetKeyDown(KeyCode.R) && back) || Input.mouseScrollDelta.y < 0) heldYaw -= step;
                if (floor.Raycast(ray, out float t))
                {
                    var p = ray.GetPoint(t);
                    float grid = Input.GetKey(KeyCode.LeftAlt) ? 0.05f : 0.25f;
                    p.x = Mathf.Round(p.x / grid) * grid; p.z = Mathf.Round(p.z / grid) * grid;
                    float yaw = heldYaw;
                    if (item != null && item.surface == "wall") SnapToWall(ref p, ref yaw, item);
                    held.transform.position = Vector3.Lerp(held.transform.position, p, 1 - Mathf.Exp(-25 * dt));
                    held.transform.rotation = Quaternion.Slerp(held.transform.rotation, Quaternion.Euler(0, yaw, 0), 1 - Mathf.Exp(-20 * dt));
                }
                bool ok = Valid(held, item);
                ShowFootprint(held, item, ok ? 1 : 0);
                help.text = ok ? "Click to place  ·  wheel or R to turn the piece  ·  Q / E turn the view  ·  right-click to cancel" : "Not enough room here — try another spot";
                if (Input.GetMouseButtonDown(0) && !overUI && ok) { Drop(false); RefreshTiles(); }
                if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace)) Store(held);
                if (Input.GetKeyDown(KeyCode.Escape) || (Input.GetMouseButtonUp(1) && Input.GetAxis("Mouse X") == 0)) Drop(true);
                // floating buttons next to the piece
                if (held && actions)
                {
                    actions.gameObject.SetActive(true);
                    var sp = cam.WorldToScreenPoint(held.transform.position + Vector3.up * 1.8f);
                    RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)bar.transform, sp, null, out var lp);
                    actions.anchoredPosition = lp;
                }
            }
            else
            {
                if (actions) actions.gameObject.SetActive(false);
                hover = null;
                // look through the hidden cut-away walls: the nearest piece of furniture under the mouse wins
                if (!overUI)
                {
                    float best = float.MaxValue;
                    foreach (var h2 in Physics.RaycastAll(ray, 60, ~0, QueryTriggerInteraction.Collide))
                    {
                        var f2 = h2.collider.GetComponentInParent<SidFurniture>();
                        if (f2 && h2.distance < best) { best = h2.distance; hover = f2; }
                    }
                }
                if (hover) ShowFootprint(hover, SidCatalog.Get(hover.item), 2); else if (footprint) footprint.SetActive(false);
                help.text = hover ? "Click to pick up the " + SidCatalog.Name(hover.item) : "Pick a piece below, or click anything to move it  ·  Q / E turn the view · Tab top-down · WASD pan · wheel zoom";
                if (Input.GetMouseButtonDown(0) && hover) Pick(hover);
            }
        }

        /// <summary>Automated tour hook: as if Q / E had been pressed until view k.</summary>
        public static void TestView(int k) { if (!I) return; I.viewIndex = k; I.camYawTarget = I.ViewYaw(k); }

        /// <summary>The four dollhouse views look in from the room's corners.</summary>
        float ViewYaw(int k = -1) => SidWorld.I.homeYaw + 180 + 45 + 90 * (k < 0 ? viewIndex : k);

        void SnapToWall(ref Vector3 p, ref float yaw, SidItem item)
        {
            var w = SidWorld.I;
            var local = Quaternion.Euler(0, -w.homeYaw, 0) * (p - w.homeCenter);
            float hx = w.homeSize.x / 2, hz = w.homeSize.y / 2, depth = item.size != null && item.size.Length > 1 ? item.size[1] / 2 : 0.2f;
            float[] d = { hx - local.x, local.x + hx, hz - local.z, local.z + hz };
            int k = System.Array.IndexOf(d, d.Min());
            float baseYaw = w.homeYaw;
            if (k == 0) { local.x = hx - depth - 0.02f; yaw = baseYaw - 90; }
            else if (k == 1) { local.x = -hx + depth + 0.02f; yaw = baseYaw + 90; }
            else if (k == 2) { local.z = hz - depth - 0.02f; yaw = baseYaw + 180; }
            else { local.z = -hz + depth + 0.02f; yaw = baseYaw; }
            p = w.homeCenter + Quaternion.Euler(0, w.homeYaw, 0) * local; p.y = w.homeFloor;
        }

        bool Valid(SidFurniture f, SidItem item)
        {
            var w = SidWorld.I;
            var b = new Bounds(f.transform.position, Vector3.zero);
            foreach (var r in f.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            var c = b.center; c.y = w.homeFloor + 0.5f;
            if (!w.InHome(c)) return false;
            if (item != null && item.id.StartsWith("furn_rug")) return true;
            var ext = b.extents * 0.85f; ext.y = 0.3f;
            foreach (var hit in Physics.OverlapBox(c, ext, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                var other = hit.GetComponentInParent<SidFurniture>();
                if (other && other != f) return false;
                if (hit.GetComponent<CharacterController>()) return false;
            }
            return true;
        }

        /// <summary>Glowing outline on the floor: green fits, red doesn't, gold = hovering a placed piece.</summary>
        void ShowFootprint(SidFurniture f, SidItem item, int state)
        {
            if (!footprint)
            {
                footprint = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(footprint.GetComponent<Collider>());
                fpMat = new Material(Shader.Find("Sprites/Default")); footprint.GetComponent<Renderer>().sharedMaterial = fpMat;
                footprint.transform.rotation = Quaternion.Euler(90, 0, 0);
            }
            footprint.SetActive(true);
            var b = new Bounds(f.transform.position, Vector3.zero);
            foreach (var r in f.GetComponentsInChildren<Renderer>()) if (r.gameObject != footprint) b.Encapsulate(r.bounds);
            footprint.transform.position = new Vector3(b.center.x, SidWorld.I.homeFloor + 0.02f, b.center.z);
            float pulse = 1 + Mathf.Sin(Time.unscaledTime * 6) * 0.03f;
            footprint.transform.localScale = new Vector3((b.size.x + 0.15f) * pulse, (b.size.z + 0.15f) * pulse, 1);
            fpMat.color = state == 1 ? new Color(0.45f, 0.82f, 0.55f, 0.5f) : state == 2 ? new Color(1f, 0.82f, 0.35f, 0.45f) : new Color(0.95f, 0.4f, 0.35f, 0.55f);
        }
    }
}
