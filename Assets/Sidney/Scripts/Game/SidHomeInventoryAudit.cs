using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for SH-076 (-sidneyInventoryAudit folder, with an isolated -sidneySaveDir): the home's
    /// decorate tray is an inventory, not a shop.  Every tab shows only pieces waiting in the player's bag ("Place"; SH-088: a
    /// piece already out in the home is in the room, not on the tray), never a price; clicking a piece you don't own buys nothing and opens nothing; the tray's
    /// "More furniture?" card points to the Department Store and its Go to store button takes you there after a yes (SH-099).  The pieces the
    /// tray used to sell (the classic range and the garden planters) are on the Department Store's shelves at their prices
    /// and can be bought there, and a piece bought there shows up in the tray to place.  Writes checks.txt and pictures to
    /// the folder, then quits (exit code 0 = pass).</summary>
    public sealed class SidHomeInventoryAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyInventoryAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("SH-076 checks").AddComponent<SidHomeInventoryAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyInventoryAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " " + stack.Split('\n').FirstOrDefault() : ""));
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(600); Check(false, "finished within ten minutes"); Finish(); }
        void Finish()
        {
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 && errors == 0 ? 0 : 1);
#endif
        }
        IEnumerator Guarded()
        {
            var run = Run();
            while (true)
            {
                object step;
                try { if (!run.MoveNext()) break; step = run.Current; }
                catch (System.Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                yield return step;
            }
            Finish();
        }
        IEnumerator Shot(string name, float wait = 0.6f)
        {
            yield return new WaitForSecondsRealtime(wait);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            yield return null;
        }

        const string BagPiece = "dept_liv_round_side_table", NotOwned = "furn_sofa", Planter = "garden_bed";

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);

            // ---- the store sells what the tray used to: the classic range in Furniture, the planters in Gardening
            var classic = SidCatalog.Items.Values.Where(i => i.furniture && i.price > 0 && !SidDeptItems.IsDeptItem(i.id)).ToList();
            Info("pieces the tray used to sell: " + classic.Count + " (" + string.Join(", ", classic.Select(i => i.id)) + ")");
            Check(classic.Count >= 30, "the classic range and the planters are still in the game (" + classic.Count + ")");
            var missing = classic.Where(i => { var d = SidDeptCatalog.Item(i.id); return d == null || !d.classic || !d.Purchasable || d.price != i.price; }).Select(i => i.id).ToList();
            Check(missing.Count == 0, "every one is on the Department Store's shelves at its price" + (missing.Count > 0 ? " (missing or wrong: " + string.Join(", ", missing) + ")" : ""));
            Check(SidGardenRules.Planters.All(p => SidDeptCatalog.Item(p.id)?.section == SidDeptCatalog.Gardening && SidDeptCatalog.Item(p.id).category == "Planters"),
                "the planters are in the Gardening section, under Planters");
            var sofa = SidDeptCatalog.Item(NotOwned);
            Check(sofa != null && sofa.section == SidDeptCatalog.Furniture && sofa.room == SidDeptCatalog.ClassicRoom, "the classic pieces are in Furniture, under their own \"Classic\" room");
            Check(SidDeptCatalog.Sections.SelectMany(s => s.items).GroupBy(i => i.id).All(g => g.Count() == 1), "no item is on two shelves");

            Game.NewGame("SH-076 test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 150);
            Check(Playing, "a fresh adventure starts");
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 660;
            yield return new WaitForSecondsRealtime(2);
            if (SidTutorial.Busy) { SidTutorial.Abandon(); yield return null; Info("the guided tour was put away"); }
            var s = SidSave.State;
            s.coins = 50000;
            foreach (var id in new[] { NotOwned, Planter }) if (s.Count(id) > 0) s.Add(id, -s.Count(id));
            if (s.Count(BagPiece) == 0) s.Add(BagPiece, 1);

            var lot = Housing.Mine != null ? Housing.Mine.plot : Housing.plots.FirstOrDefault(p => p != null && p.types.Contains("primrose") && Housing.IsFree(p.id));
            if (Housing.Mine == null && lot != null) Housing.TestClaim(lot.id, "primrose");
            yield return Until(() => Housing.Mine != null && !Housing.Building, 60);
            var home = Housing.Mine;
            Check(home != null, "a home is built" + (home != null ? " (" + home.type.id + " on " + home.plot.id + ")" : ""));
            if (home == null) yield break;
            yield return new WaitForSecondsRealtime(1);
            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 10);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(Housing.InsideHouse, "inside the home");
            if (!Housing.InsideHouse) yield break;
            var placed = home.ctx.items.Select(p => p.item).ToList();
            Info("set out in the home: " + string.Join(", ", placed));

            // ---- the tray: only what you own, no prices
            yield return Decorate();
            var ui = SidDecor.Ui;
            Check(ui != null, "decorating starts (H)");
            if (ui == null) yield break;
            yield return Shot("01-tray-opened");
            var seen = new List<string>(); bool priced = false, foreign = false;
            foreach (var g in SidDecorUI.Groups)
            {
                if (g == "paint" || ui.TabOf(g) == null) continue;
                ui.SetGroup(g); yield return null;
                foreach (var id in ui.ShownIds)
                {
                    seen.Add(id);
                    var tag = ui.TagOf(id) ?? "";
                    if (tag.Contains("coin")) priced = true;
                    if (s.Count(id) == 0 && !placed.Contains(id)) { foreign = true; Info("tab " + g + " shows " + id + ", not owned"); }
                }
                if (ui.ShownIds.Count == 0) Info("tab " + g + ": " + ui.EmptyNote);
            }
            Info("the tray shows: " + string.Join(", ", seen));
            Check(!foreign, "every tab shows only pieces the player owns");
            Check(!priced, "no tile shows a price");
            Check(!seen.Contains(NotOwned), "the classic sofa (not owned) is not offered in the home");
            var bagItem = SidCatalog.Get(BagPiece);
            ui.SetGroup(bagItem.group); yield return null;
            Check(ui.TagOf(BagPiece) == "Place", "a piece in the bag reads \"Place\" (" + ui.TagOf(BagPiece) + ")");
            var bed = placed.FirstOrDefault(id => SidHomeEssentials.Role(id) == SidHomeEssentials.Bed);
            if (bed != null)
            {
                ui.SetGroup(SidCatalog.Get(bed).group); yield return null;
                // SH-088: a piece is in the home or in the bag, never both: what is set out is not on the tray
                Check(ui.TagOf(bed) == null && !ui.ShownIds.Contains(bed), "the bed, already out in the room, is not on the tray");
                yield return Shot("02-tray-in-your-home");
                int coins0 = s.coins;
                SidDecor.I.Choose(SidCatalog.Get(bed)); yield return null;
                Check(!SidWindows.HasOpen && SidDecor.HeldItem == "" && s.coins == coins0 && SidDecor.Active, "clicking a piece that's already out buys nothing and opens nothing");
            }
            else Check(false, "the home has a bed set out");
            // a tab with nothing owned says where to buy more
            string emptyTab = SidDecorUI.Groups.FirstOrDefault(g => g != "paint" && g != SidDecorUI.All && ui.TabOf(g) != null && !SidCatalog.Items.Values.Any(i => i.furniture && i.group == g && (s.Count(i.id) > 0 || placed.Contains(i.id))));
            if (emptyTab != null)
            {
                ui.SetGroup(emptyTab); yield return null;
                Check(ui.EmptyNote != null && ui.EmptyNote.Contains("Department Store"), "an empty tab (" + emptyTab + ") points to the Department Store: " + ui.EmptyNote);
                yield return Shot("03-tray-empty-tab");
            }
            else Info("every tab has something owned: no empty tab to check");

            // ---- a piece you don't own: nothing to buy here
            int coins = s.Count(NotOwned) == 0 ? s.coins : -1;
            SidDecor.I.Choose(SidCatalog.Get(NotOwned)); yield return null; yield return null;
            Check(!SidWindows.HasOpen && s.coins == coins && s.Count(NotOwned) == 0 && SidDecor.HeldItem == "", "choosing a piece you don't own opens no purchase and spends nothing");
            // ---- the bag piece still goes into your hands
            SidDecor.I.Choose(bagItem); yield return null;
            Check(SidDecor.HeldItem == BagPiece, "a piece in the bag goes into your hands to place (" + SidDecor.HeldItem + ")");
            if (SidDecor.HeldItem != "") { SidDecor.I.CancelHeld(); yield return null; }

            // ---- the Department Store card and its button
            var btn = ui.StoreButton;
            Check(btn && btn.isActiveAndEnabled && ui.StoreLine.Contains("Department Store"), "the tray shows where to buy more furniture: " + ui.StoreLine);
            if (btn) { btn.onClick.Invoke(); yield return null; yield return null; }
            var store = SidStore.Get(SidDepartmentStore.StoreId);
            Check(SidWindows.HasOpen && SidDecor.Active, "Go to store asks first, with decorating still open behind the question");
            yield return Shot("04-tray-go-to-store");
            SidWindows.CloseTop(); yield return null; yield return null;
            Check(SidDecor.Active && Game.Mode == SidGame.GameMode.Decorate && Housing.InsideHouse, "Stay here: decorating goes on");
            if (btn) { btn.onClick.Invoke(); yield return null; yield return null; }
            var yes = SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Button>().LastOrDefault(b => b.GetComponentsInChildren<UnityEngine.UI.Text>().Any(x => x.text == "Go there"));
            Check(yes, "the question has a Go there button");
            if (yes) yes.onClick.Invoke();
            yield return Until(() => Playing && !SidDecor.Active && !Housing.InsideHouse, 15);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(Playing && !SidDecor.Active && store && Vector3.Distance(SidPlayer.I.transform.position, store.DoorPosition) < 8,
                "Go there: you are at the Department Store's door (" + (store ? Vector3.Distance(SidPlayer.I.transform.position, store.DoorPosition).ToString("0.0") : "?") + " m from it)");
            yield return Shot("04b-at-the-store");

            // ---- the store: a classic piece and a planter bought there
            yield return Buy(SidDeptCatalog.Furniture, NotOwned, SidDeptCatalog.ClassicRoom, "05-store-classic");
            yield return Buy(SidDeptCatalog.Gardening, Planter, null, "06-store-planters");

            // ---- what was bought shows in the tray, ready to place
            Check(Housing.TestEnter(), "home again");
            yield return Until(() => Playing && Housing.InsideHouse, 15);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Decorate();
            ui = SidDecor.Ui;
            if (ui != null)
            {
                ui.SetGroup(SidCatalog.Get(NotOwned).group); yield return null;
                Check(ui.TagOf(NotOwned) == "Place", "the sofa bought at the store is in the home's tray to place (" + ui.TagOf(NotOwned) + ")");
                yield return Shot("07-tray-bought-piece");
                SidHome.Exit();
                yield return Until(() => !SidDecor.Active, 5);
            }
            else Check(false, "decorating starts again");
        }

        IEnumerator Decorate()
        {
            yield return Until(() => SidDecor.I && SidDecor.I.CanBegin && Playing, 5);
            SidHome.Enter();
            yield return Until(() => SidDecor.Active && SidDecor.Ui != null && SidDecor.Ui.Visible, 5);
            yield return new WaitForSecondsRealtime(0.8f);
        }

        IEnumerator Buy(string section, string id, string room, string shot)
        {
            var s = SidSave.State; int coins = s.coins, owned = s.Count(id);
            var shop = SidDeptShop.Open(section);
            yield return null; yield return null;
            Check(shop, section + ": the shop opens");
            if (!shop) yield break;
            if (room != null) { shop.FilterRoom(room); yield return null; }
            var item = SidDeptCatalog.Item(id);
            string price = item != null ? item.PriceText : "?";
            Check(shop.CardItems.Any(i => i.id == id) && shop.CardPriceShown(id) == price && item.HasPrice, section + ": " + id + " has a card at " + price);
            Check(shop.CardItems.Count(i => i.classic) > 0, section + ": " + shop.CardItems.Count(i => i.classic) + " of the game's own pieces on show" + (room != null ? " under " + room : ""));
            shop.Select(id); yield return null;
            Check(shop.BuyButton && shop.BuyButton.interactable && shop.DetailPriceShown == price, section + ": it can be bought (" + shop.DetailPriceShown + ")");
            yield return Shot(shot, 0.5f);
            shop.PressBuy(); yield return null;
            Check(s.coins == coins - item.price.Value && s.Count(id) == owned + 1, section + ": buying spends " + item.price.Value + " coins and puts it in the bag (" + s.Count(id) + " owned)");
            shop.Close(); yield return null;
            yield return Until(() => Playing, 3);
        }
    }
}
