using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in department store check (-sidneyDeptAudit [dir]): the ticket's acceptance criteria in the running game (a
    /// built player, or the editor's Play Mode with the same argument).  The store stands on the three cleared lots at the west end
    /// of Beacon Avenue; the three old buildings are gone and the neighbours stay; the sign is in view; the door in; then the player
    /// WALKS (its own controller and collision) from the door to each of the five sections in turn, and at each one: the "Shop ·
    /// section" prompt shows, E opens the full-screen shop of that section only (its name, "No items available yet", no cards, a
    /// visible Close button), the character cannot move while it is open (Window mode, no gameplay input, a second E does nothing),
    /// closing it (the Close button, the cross, or Esc) gives the controls back on the same spot, and the walk to the next section
    /// starts at once.  The zones, the catalogs, the door out.  -deptQuick skips the screenshots.  checks.txt and the screenshots go
    /// to the folder given (default LocalToolData/DeptAudit next to the build).</summary>
    public sealed class SidDeptStoreAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        bool quick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyDeptAudit") && !FindAnyObjectByType<SidDeptStoreAudit>())
                new GameObject("Department store audit").AddComponent<SidDeptStoreAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyDeptAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "DeptAudit"));
            Directory.CreateDirectory(folder);
            int ci = Array.FindIndex(args, x => string.Equals(x, "-sidneyDeptCatalogFile", StringComparison.OrdinalIgnoreCase));
            catalogFile = ci >= 0 && ci + 1 < args.Length ? args[ci + 1] : null;
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }

        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }

        IEnumerator Capture(string name, float delay = 0.5f)
        {
            if (quick) yield break;
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        static void CameraAt(Vector3 pos, Vector3 look, float fov)
        {
            SidCamera.I.Shot(pos, look, fov);
            SidCamera.I.transform.position = pos; SidCamera.I.transform.LookAt(look); SidCamera.I.cam.fieldOfView = fov;
        }

        static bool PromptShows(string text) =>
            FindObjectsByType<Text>(FindObjectsInactive.Exclude).Any(t => t && t.isActiveAndEnabled && t.text == text);

        static IEnumerator Walk(SidPlayer p, Vector3 to, float seconds, Action<bool> done)
        {
            float t = 0;
            while (t < seconds)
            {
                var d = Vector3.ProjectOnPlane(to - p.transform.position, Vector3.up);
                if (d.magnitude < 0.35f) { done(true); yield break; }
                p.transform.rotation = Quaternion.LookRotation(d.normalized);
                p.Navigation.Move(d.normalized, 2.3f, -2f, Time.deltaTime, true);
                t += Time.deltaTime;
                yield return null;
            }
            done(Vector3.ProjectOnPlane(to - p.transform.position, Vector3.up).magnitude < 0.35f);
        }

        static bool OnScreen(RectTransform rt)
        {
            if (!rt || !rt.gameObject.activeInHierarchy) return false;
            var c = new Vector3[4]; rt.GetWorldCorners(c);
            return c.All(p => p.x >= -1 && p.y >= -1 && p.x <= Screen.width + 1 && p.y <= Screen.height + 1) && (c[2].x - c[0].x) > Screen.width * 0.02f && (c[2].y - c[0].y) > Screen.height * 0.02f;     // big enough at any window size
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I;
            game.NewGame("Department store check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            var player = SidPlayer.I;
            quick = Environment.GetCommandLineArgs().Contains("-deptQuick");
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            results.Add("INFO screen " + Screen.width + " x " + Screen.height + (Application.isEditor ? " (editor Play Mode)" : " (player)"));
            var store = SidStore.Get(SidDepartmentStore.StoreId);
            Check(store && store.outside && store.room && store.label == SidDepartmentStore.VenueName, SidDepartmentStore.VenueName + " store exists with a street door and a room");
            if (!store) { Finish(); yield break; }
            Check(SidStore.All.Count(s => s && s.id == SidDepartmentStore.StoreId) == 1, "exactly one department store");
            Check(store.kind == SidStore.Kind.Shop, "it is a shop on the map");
            Check(SidDepartmentStore.I && SidGame.Handlers.ContainsKey(SidKind.DepartmentStore), "department store interaction handler registered");
            var o = store.outside.position;
            Check(o.x > -262f && o.x < -256f && o.z > -12f && o.z < -9f, "it stands on Beacon Avenue's south side at the west end, where the town plan cleared three lots (door " + o.ToString("F1") + ")");
            var all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var kit = all.FirstOrDefault(t => t.name == "cozy_dept_0");
            Check(kit && Mathf.Abs(kit.position.x + 259f) < 0.3f && Mathf.Abs(kit.position.z + 12.5f) < 0.3f && Mathf.Abs(Mathf.DeltaAngle(kit.eulerAngles.y, 0)) < 1f,
                "the building (cozy_dept_0) has the placement file's front line and facing: (" + (kit ? kit.position.x.ToString("F2") + ", " + kit.position.z.ToString("F2") + ") yaw " + kit.eulerAngles.y.ToString("F0") : "missing") + ")");
            foreach (var (name, x) in new[] { ("cozy_shoprow_4", -249f), ("cozy_shoprow_2", -259.8f), ("cozy_shop_3", -269.8f) })
                Check(!all.Any(t => t && t.name == name && t.gameObject.activeInHierarchy && Mathf.Abs(t.position.x - x) < 0.5f && Mathf.Abs(t.position.z + 12.5f) < 0.5f), "the removed building " + name + " at x " + x + " is gone");
            Check(all.Any(t => t && t.name.StartsWith("cozy_apartment") && t.gameObject.activeInHierarchy && Mathf.Abs(t.position.x + 285.8f) < 3f && t.position.z > -16f && t.position.z < -8f)
                || all.Any(t => t && t.name.StartsWith("Buildings_")), "the tall apartment block to the west is still there");
            foreach (var id in new[] { "cafe", "library", "bank", "stitchery", "books", "market", "flowers", "supplies" })
                Check(SidStore.Get(id) && SidStore.Get(id).outside && SidStore.Get(id).room, "the other store \"" + id + "\" still has its door and room");

            // ---- the street front
            var outside = store.outside; var f = outside.forward; var right = Vector3.Cross(Vector3.up, f);
            var face = outside.position - f * 1.9f;
            player.Teleport(outside.position + f * 3f, outside.eulerAngles.y + 180);
            var sign = kit ? kit.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.transform.name == "Department store sign" || r.transform.parent && r.transform.parent.name == "Department store sign") : null;
            CameraAt(face + f * 22f + Vector3.up * 3f, face + Vector3.up * 5.5f, 58);
            yield return new WaitForSecondsRealtime(1.2f);
            bool signSeen = false;
            if (sign)
            {
                var cam = SidCamera.I.cam; var vp = cam.WorldToViewportPoint(sign.bounds.center);
                var from = cam.transform.position; var to = sign.bounds.center;
                bool blocked = Physics.Raycast(from, (to - from).normalized, out var hit, Vector3.Distance(from, to) - 0.4f, ~0, QueryTriggerInteraction.Ignore);
                signSeen = vp.z > 0 && vp.x > 0.05f && vp.x < 0.95f && vp.y > 0.05f && vp.y < 0.95f && !blocked;
                if (blocked) results.Add("INFO sign view blocked by " + hit.collider.name);
            }
            Check(sign && signSeen, "the store's cloud sign is in view from across Beacon Avenue");
            yield return Capture("01-front-day", 0.8f);
            CameraAt(face + f * 12f - right * 14f + Vector3.up * 2.4f, face + Vector3.up * 3.5f, 60); yield return Capture("02-front-angle");
            CameraAt(face + f * 5f + Vector3.up * 1.6f, face + Vector3.up * 2.2f, 64); yield return Capture("03-entrance");
            SidSave.State.minutes = 21.5f * 60;
            CameraAt(face + f * 22f + Vector3.up * 3f, face + Vector3.up * 5.5f, 58); yield return Capture("04-front-night", 2f);
            SidSave.State.minutes = 14 * 60;

            // ---- going in
            SidCamera.I.mode = SidCamera.CamMode.Follow;
            player.Teleport(outside.position, outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = player.Target;
            Check(door && door.kind == SidKind.Door && door.target && SidRoom.Of(door.target) == store.room && PromptShows("Go inside · " + SidDepartmentStore.VenueName), "E prompt at the street door leads into the store (" + (door ? door.Prompt : "none") + ")");
            if (door) game.Interact(door);
            yield return new WaitForSecondsRealtime(1.8f);
            Check(player.InInterior && SidRoom.Current == store.room && SidDepartmentStore.I.PlayerInside, "entering puts you inside the store");
            yield return Capture("10-arrive", 0.6f);
            var room = store.room.transform;
            Vector3 PL(float u, float y, float db) => room.TransformPoint(new Vector3(-u, y, -11f + db));
            CameraAt(PL(0, 1.8f, 21.3f), PL(0, 1.4f, 8f), 74); yield return Capture("11-room-from-door");
            CameraAt(PL(-1, 4.2f, 21.6f), PL(0, 0.4f, 9f), 84); yield return Capture("12-room-overview");
            SidCamera.I.mode = SidCamera.CamMode.Follow;

            // ---- the catalogs: the build's items, then the catalog as Firebase serves it (a local file stands in for the database)
            Check(SidDeptCatalog.Sections.Count == 5 && SidDeptCatalog.Sections.Select(s => s.id).Distinct().Count() == 5, "five sections: " + string.Join(", ", SidDeptCatalog.Sections.Select(s => s.name)));
            Check(SidDeptCatalog.Sections.Select(s => s.items).Distinct().Count() == 5, "each section has a catalog of its own");
            yield return ItemAssetChecks();
            if (catalogFile != null)
            {
                WriteCatalog(null);
                yield return SyncNow();
                Check(SidDeptCatalog.CatalogSource == SidDeptCatalog.Source.Live, "the catalog is read from the (stand-in) Firebase records (" + SidDeptCatalog.CatalogSource + ", " + SidDeptCatalogSync.Problem + ")");
            }
            var defs = SidDeptItems.All;
            // (SH-076: the game's own classic pieces and planters, sold at their built-in prices, are left out of the Firebase checks)
            Check(SidDeptCatalog.Sections.All(s => s.items.Count(i => !i.classic) == defs.Count(d => d.section == s.id)) && SidDeptCatalog.Sections.Sum(s => s.items.Count(i => !i.classic)) == defs.Count,
                "every item appears in its own section (" + string.Join(", ", SidDeptCatalog.Sections.Select(s => s.id + " " + s.items.Count(i => !i.classic))) + ")");
            Check(SidDeptCatalog.Sections.SelectMany(s => s.items).All(i => SidDeptCatalog.Sections.Count(s => s.items.Any(x => x.id == i.id)) == 1 && i.section == SidDeptCatalog.Sections.First(s => s.items.Contains(i)).id),
                "no item is in two sections");
            Check(SidDeptCatalog.Sections.SelectMany(s => s.items).Where(i => !i.classic).All(i => !i.HasPrice && !i.price.HasValue && !i.Purchasable), "no item has a price (all null) and none can be bought before a price is set");

            // ---- the five sections, walked in turn from the door
            var points = SidDepartmentStore.I.ShopPoints.Where(i => SidRoom.Of(i.transform) == store.room).ToList();
            Check(points.Count == 5 && SidDeptCatalog.Sections.All(s => points.Count(p => p.id == s.id) == 1), "one shop point per section (" + string.Join(", ", points.Select(p => p.id)) + ")");
            // the walk: (section, waypoints in plan (u, db), where to stand), from the door: grocery, furniture, appliances, cleaning, gardening
            var route = new (string id, Vector2[] via, Vector2 stand, string close)[]
            {
                ("grocery", new[] { new Vector2(0, 18.5f) }, new Vector2(0, 16.4f), "button"),
                ("furniture", new[] { new Vector2(4.8f, 17.2f), new Vector2(7.0f, 13.6f) }, new Vector2(8.0f, 12.1f), "cross"),
                ("appliances", new[] { new Vector2(7.0f, 10.6f), new Vector2(7.0f, 7.3f) }, new Vector2(3.4f, 6.9f), "esc"),
                ("cleaning", new[] { new Vector2(-1.0f, 7.4f) }, new Vector2(-5.0f, 7.5f), "button"),
                ("gardening", new[] { new Vector2(-8.6f, 7.4f) }, new Vector2(-8.6f, 10.4f), "button"),
            };
            int shotN = 20;
            foreach (var leg in route)
            {
                var pt = points.FirstOrDefault(p => p.id == leg.id); var sec = SidDeptCatalog.Get(leg.id);
                if (!pt || sec == null) { Check(false, leg.id + ": shop point exists"); continue; }
                bool walked = true;
                foreach (var v in leg.via.Concat(new[] { leg.stand }))
                {
                    bool ok = false; yield return Walk(player, PL(v.x, 0, v.y), 16f, r => ok = r);
                    walked &= ok;
                    if (!ok) results.Add("INFO " + leg.id + ": walk stopped at " + room.InverseTransformPoint(player.transform.position).ToString("F1") + " heading for u " + v.x + " db " + v.y);
                }
                Check(walked, sec.name + ": the player walks there from the last stop (own controller and collision)");
                if (!walked) game.PlaceAt(new SidSpawn { pos = PL(leg.stand.x, 0.05f, leg.stand.y), yaw = 0, room = store.room, interior = true });
                var look = Vector3.ProjectOnPlane(pt.transform.position - player.transform.position, Vector3.up);
                player.transform.rotation = Quaternion.LookRotation(look.normalized);
                yield return null; yield return null; yield return new WaitForSecondsRealtime(0.1f);
                bool tgt = player.Target == pt;
                Check(tgt && PromptShows(SidDepartmentStore.ShopVerb + " · " + sec.name), sec.name + ": the \"E · Shop · " + sec.name + "\" prompt shows (" + (player.Target ? player.Target.Prompt : "none") + ")");
                if (!quick) { SidCamera.I.mode = SidCamera.CamMode.Follow; yield return Capture((shotN++) + "-" + leg.id + "-prompt", 0.3f); }
                if (!tgt) continue;
                var before = player.transform.position; float yawBefore = player.transform.eulerAngles.y;
                game.Interact(player.Target);                                         // what E does
                yield return null; yield return null;
                var shop = SidDeptShop.Current;
                Check(SidDeptShop.IsOpen && shop.Section == sec, sec.name + ": E opens the shop of this section (" + (shop ? shop.Section.name : "none") + ")");
                if (!shop) continue;
                Check(shop.TitleShown == sec.name && PromptShowsAny(sec.name), sec.name + ": the shop shows the section's name (\"" + shop.TitleShown + "\")");
                if (sec.items.Count == 0)
                    Check(shop.EmptyShown == "No items available yet" && shop.CardCount == 0, sec.name + ": the empty catalog reads \"No items available yet\" (" + shop.CardCount + " cards)");
                else
                {
                    Check(shop.EmptyShown == null && shop.CardCount == sec.items.Count && shop.CardItems.All(i => i.section == sec.id), sec.name + ": all " + sec.items.Count + " of its items are shown, and only its own (" + shop.CardCount + " cards)");
                    Check(shop.CardItems.Where(i => !i.classic).All(i => shop.CardHasPicture(i.id)), sec.name + ": every card shows its item's preview picture");
                    Check(shop.CardItems.Where(i => !i.classic).All(i => shop.CardPriceShown(i.id) == "Price coming soon"), sec.name + ": every card says \"Price coming soon\" (no placeholder prices)");
                    Check(shop.Selected != null && shop.BuyButton && !shop.BuyButton.interactable && shop.DetailPriceShown == "Price coming soon", sec.name + ": the selected item (" + (shop.Selected != null ? shop.Selected.name : "none") + ") cannot be bought");
                }
                var rootRt = (RectTransform)shop.Root.transform; var c = new Vector3[4]; rootRt.GetWorldCorners(c);
                Check(c[0].x <= 1 && c[0].y <= 1 && c[2].x >= Screen.width - 1 && c[2].y >= Screen.height - 1, sec.name + ": the shop fills the screen");
                Check(shop.CloseButton && shop.CloseButton.interactable && OnScreen((RectTransform)shop.CloseButton.transform) && shop.CrossButton && OnScreen((RectTransform)shop.CrossButton.transform), sec.name + ": the Close button (and the cross) are visible");
                Check(game.Mode == SidGame.GameMode.Window && !game.CanUseGameplayInput && Cursor.visible, sec.name + ": while it is open the game is in a window: no movement or gameplay input, the cursor is free (" + game.Mode + ")");
                yield return Capture((shotN++) + "-" + leg.id + "-shop", 0.4f);
                // trying to move and pressing E again do nothing
                for (int k = 0; k < 20; k++) yield return null;
                game.Interact(pt); yield return null;
                Check(Vector3.Distance(player.transform.position, before) < 0.02f && SidDeptShop.Current == shop && FindObjectsByType<SidDeptShop>(FindObjectsInactive.Exclude).Length == 1,
                    sec.name + ": the character stays put while shopping and a second E opens nothing more");
                // close: the Close button, the cross, or Esc
                if (leg.close == "button") shop.CloseButton.onClick.Invoke();
                else if (leg.close == "cross") shop.CrossButton.onClick.Invoke();
                else SidWindows.Escape();
                yield return null; yield return null;
                Check(!SidDeptShop.IsOpen && game.Mode == SidGame.GameMode.Play && !Cursor.visible, sec.name + ": " + (leg.close == "esc" ? "Esc" : leg.close == "cross" ? "the cross" : "Close") + " shuts the shop and gives the controls back");
                Check(Vector3.Distance(player.transform.position, before) < 0.05f && Mathf.Abs(Mathf.DeltaAngle(player.transform.eulerAngles.y, yawBefore)) < 1f && player.GetComponent<CharacterController>().enabled,
                    sec.name + ": the player is on the same spot, facing the same way");
                yield return new WaitForSecondsRealtime(0.15f);
                Check(game.CanUseGameplayInput, sec.name + ": gameplay input is live again");
                // walking on at once: a step back from the counter
                bool moved = false; var away = player.transform.position - player.transform.forward * 0.8f;
                yield return Walk(player, away, 3f, r => moved = r);
                Check(moved, sec.name + ": the player can walk away at once");
            }

            // ---- the Harbour Office changes the catalog: a price, an item switched off, one removed, odd values
            if (catalogFile != null) yield return AdminChanges();

            // ---- zones; the windows
            var zones = SidDepartmentStore.I.Zones.ToList();
            Check(SidDeptCatalog.Sections.All(s => zones.Any(z => z.section == s.id && z.points.Length == 1 && z.points[0] && z.points[0].id == s.id && z.Contains(z.points[0].transform.position))),
                "every section has its zone holding its shop point (" + zones.Count + " zones)");
            Check(SidDepartmentStore.I.streetViews.Length >= 2 && SidDepartmentStore.I.gardenViews.Length == 3, "the front windows show the avenue and the gardening windows the side street");

            // ---- out
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == store.outside && SidRoom.Of(i.transform) == store.room);
            Check(exit, "the room has a door back to the street");
            if (exit) { game.PlaceAt(new SidSpawn { pos = exit.transform.position - room.TransformDirection(Vector3.forward) * 1.2f - Vector3.up * 0.95f, yaw = room.eulerAngles.y, room = store.room, interior = true }); yield return null; game.Interact(exit); yield return new WaitForSecondsRealtime(1.6f); }
            Check(!player.InInterior && !SidRoom.Current && Vector3.Distance(player.transform.position, store.outside.position) < 1.5f, "leaving puts you back on Beacon Avenue");
            Finish();
        }

        // ------------------------------------------------------------------ items and the Firebase catalog
        string catalogFile;

        IEnumerator ItemAssetChecks()
        {
            var defs = SidDeptItems.All;
            Check(defs.Count >= 100 && defs.Select(d => d.id).Distinct().Count() == defs.Count && defs.All(d => d.id.StartsWith("dept_")), "the build has its department store items, each with a unique id (" + defs.Count + ")");
            var noPrefab = defs.Where(d => !SidDeptItems.Prefab(d.id)).Select(d => d.id).ToList();
            var noPreview = defs.Where(d => !SidDeptItems.Preview(d.id)).Select(d => d.id).ToList();
            Check(noPrefab.Count == 0, "every item has its prefab (" + string.Join(", ", noPrefab.Take(8)) + ")");
            Check(noPreview.Count == 0, "every item has its preview picture (" + string.Join(", ", noPreview.Take(8)) + ")");
            var notFurniture = defs.Where(d => { var it = SidCatalog.Get(d.id); return it == null || !it.furniture || it.price != 0; }).Select(d => d.id).ToList();
            Check(notFurniture.Count == 0, "every item is a placeable piece of furniture in the catalogue, sold only by the store (" + string.Join(", ", notFurniture.Take(8)) + ")");
            Check(!SidHome.I || defs.All(d => SidHome.I.Prefab(d.id)), "home decorating finds every item's model");
            var badBox = defs.Where(d => d.box.size.x < 0.05f || d.box.size.y < 0.005f || d.box.size.z < 0.005f || d.box.size.y > 2.9f).Select(d => d.id).ToList();
            Check(badBox.Count == 0, "every model has a sensible size (" + string.Join(", ", badBox.Take(8)) + ")");
            yield return null;
        }

        IEnumerator SyncNow()
        {
            float t = 0;
            while (SidDeptCatalogSync.Busy && t < 10) { t += Time.unscaledDeltaTime; yield return null; }
            int before = SidDeptCatalogSync.Completed;
            SidDeptCatalog.Refresh(true);
            t = 0;
            while (SidDeptCatalogSync.Completed == before && t < 10) { t += Time.unscaledDeltaTime; yield return null; }
            yield return null;
        }

        /// <summary>Write the stand-in database: every item of the build as the seed has it (no price, active), changed by
        /// <paramref name="edit"/>.</summary>
        void WriteCatalog(Action<Dictionary<string, object>> edit)
        {
            var recs = new Dictionary<string, object>();
            foreach (var d in SidDeptItems.All)
                recs[d.id] = new Dictionary<string, object> { { "id", d.id }, { "name", d.name }, { "section", d.section }, { "room", d.room }, { "category", d.category },
                    { "description", d.description }, { "active", true }, { "sortOrder", (double)d.order }, { "inventoryId", d.id }, { "assetKey", d.prefab }, { "previewKey", d.preview } };
            edit?.Invoke(recs);
            File.WriteAllText(catalogFile, SidFirebase.Json(recs));
        }

        IEnumerator AdminChanges()
        {
            var furn = SidDeptCatalog.Get(SidDeptCatalog.Furniture); var gard = SidDeptCatalog.Get(SidDeptCatalog.Gardening);
            var seats = furn.items.Where(i => !i.classic && i.category == "Seating").ToList();
            if (seats.Count < 4 || gard.items.Count < 2) { Check(false, "enough seating and garden items for the catalog-change test"); yield break; }
            string priced = seats[0].id, off = seats[1].id, zero = seats[2].id, text = seats[3].id, removed = gard.items.First(i => !i.classic).id;
            WriteCatalog(r =>
            {
                ((Dictionary<string, object>)r[priced])["price"] = 120.0;
                ((Dictionary<string, object>)r[off])["active"] = false;
                ((Dictionary<string, object>)r[zero])["price"] = 0.0;
                ((Dictionary<string, object>)r[text])["price"] = "a lot";
                r.Remove(removed);
                r["dept_not_in_this_game"] = new Dictionary<string, object> { { "id", "dept_not_in_this_game" }, { "name", "Future sofa" }, { "section", "furniture" }, { "active", true }, { "price", 50.0 } };
            });
            yield return SyncNow();
            var pi = SidDeptCatalog.Item(priced);
            Check(pi != null && pi.HasPrice && pi.price == 120 && pi.Purchasable, "a price set in Firebase reaches the game (" + (pi != null ? pi.PriceText : "missing") + ")");
            Check(SidDeptCatalog.Item(off) == null, "an item switched off (active false) leaves the shop");
            Check(SidDeptCatalog.Item(removed) == null && gard.items.Count(i => !i.classic) == SidDeptItems.All.Count(d => d.section == SidDeptCatalog.Gardening) - 1, "a removed record takes only that item out of the shop");
            Check(SidDeptCatalog.Item(zero) != null && !SidDeptCatalog.Item(zero).HasPrice && SidDeptCatalog.Item(text) != null && !SidDeptCatalog.Item(text).HasPrice,
                "a price of 0 or a non-number counts as no price");
            Check(SidDeptCatalog.Item("dept_not_in_this_game") == null && SidDeptCatalog.Notes.Any(n => n.StartsWith("dept_not_in_this_game")), "a record without a model in this game is skipped");
            Check(SidDeptCatalog.Sections.SelectMany(s => s.items).Count(i => i.HasPrice && !i.classic) == 1, "the other items are not affected (one priced item in the whole store)");

            var shop = SidDeptShop.Open(SidDeptCatalog.Furniture);
            yield return null; yield return null;
            Check(shop && shop.CardPriceShown(priced) == "120 coins" && shop.CardPriceShown(zero) == "Price coming soon" && !shop.CardItems.Any(i => i.id == off),
                "the shop shows the price on the card, and the others still say \"Price coming soon\"");
            if (!shop) yield break;
            shop.Select(priced); yield return null;
            int coins = SidSave.State.coins, owned = SidSave.State.Count(priced);
            Check(shop.BuyButton.interactable && shop.DetailPriceShown == "120 coins", "an item with a price can be bought (" + coins + " coins in hand)");
            yield return Capture("40-priced-item", 0.4f);
            shop.PressBuy(); yield return null;
            Check(SidSave.State.coins == coins - 120 && SidSave.State.Count(priced) == owned + 1, "buying spends 120 coins and puts the item in the bag (" + SidSave.State.coins + " coins, " + SidSave.State.Count(priced) + " owned)");
            Check(SidCatalog.Get(priced) != null && SidCatalog.Get(priced).furniture && SidHome.I && SidHome.I.Prefab(priced), "the bought item is placeable furniture at home");
            shop.Select(zero); yield return null;
            Check(!shop.BuyButton.interactable, "an item without a valid price still cannot be bought");
            // a change while the shop is open shows at once
            WriteCatalog(r => ((Dictionary<string, object>)r[priced])["price"] = 95.0);
            yield return SyncNow(); yield return null;
            Check(SidDeptShop.Current == shop && shop.CardPriceShown(priced) == "95 coins" && shop.CardItems.Any(i => i.id == off), "changes made while the shop is open show straight away (" + shop.CardPriceShown(priced) + ")");
            yield return Capture("41-price-changed", 0.3f);
            shop.Close(); yield return null;
            WriteCatalog(null); yield return SyncNow();
        }

        static bool PromptShowsAny(string text) => FindObjectsByType<Text>(FindObjectsInactive.Exclude).Any(t => t && t.isActiveAndEnabled && t.text != null && t.text.Contains(text));

        void Finish()
        {
            Check(errors == 0, "runtime has no errors (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
#if UNITY_EDITOR
            if (Application.isEditor) { UnityEditor.EditorApplication.isPlaying = false; if (Environment.GetCommandLineArgs().Contains("-deptExitEditor")) UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1); return; }
#endif
            Application.Quit(failures == 0 ? 0 : 1);
        }
    }
}
