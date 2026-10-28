using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in three-process house acceptance test; always requires an isolated save directory.</summary>
    public sealed class SidHouseSecurityAudit : MonoBehaviour
    {
        string role, dir;
        int failed;
        readonly List<string> checks = new List<string>();
        SidSharedHouse HostHome => SidHouseSecurity.Houses.FirstOrDefault(h => h.client == 0);
        bool IsHost => role == "host" || role == "restart";
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyHouseAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("House security audit").AddComponent<SidHouseSecurityAudit>();
        }
        void Awake()
        {
            role = SidSave.Arg("-sidneyHouseAudit"); dir = SidSave.Arg("-sidneyHouseAuditOut");
            Directory.CreateDirectory(dir); Application.logMessageReceived += Log;
            StartCoroutine(Run());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string text, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            Check(false, text + " " + trace); Application.Quit(1);
        }
        void Check(bool ok, string text)
        {
            checks.Add((ok ? "PASS " : "FAIL ") + text); if (!ok) failed++;
            File.WriteAllLines(Path.Combine(dir, role + "-checks.txt"), checks);
        }
        IEnumerator Wait(Func<bool> ready, string name, float timeout = 60)
        {
            float end = Time.unscaledTime + timeout;
            while (!ready() && Time.unscaledTime < end) yield return new WaitForSecondsRealtime(.1f);
            Check(ready(), name);
            if (!ready()) { Application.Quit(1); throw new Exception("Audit timeout: " + name); }
        }
        void Signal(string name) => File.WriteAllText(Path.Combine(dir, name), "ready");
        bool Signalled(string name) => File.Exists(Path.Combine(dir, name));
        void Outside()
        {
            var h = HostHome; if (h == null) return;
            SidGame.I.PlaceAt(SidHouseSession.Context(h.Id).outside); SidGame.I.SetMode(SidGame.GameMode.Play);
            SidNetPlayer.Local.LeaveHouse();
        }
        void AtDoor()
        {
            var p = SidHouseSession.DoorPosition(HostHome.Id);
            SidGame.I.PlaceAt(new SidSpawn { pos = p - Vector3.up, yaw = 0 });
            SidGame.I.SetMode(SidGame.GameMode.Play);
        }
        IEnumerator Ask(SidHouseAction action, bool expected, bool enter = false)
        {
            bool? result = null;
            var h = HostHome;
            SidNetPlayer.Local.RequestHouse(SidHouseSecurity.Ask(ok => result = ok), h.Id, action);
            yield return Wait(() => result.HasValue, action + " reply", 12);
            Check(result == expected, action + " server decision " + expected + (result == false ? " (" + SidHouseSecurity.LastRefusal + ")" : ""));
            if (result == true && enter)
            {
                SidGame.I.PlaceAt(SidHouseSession.Context(h.Id).entrance);
                yield return new WaitForSecondsRealtime(1.2f);
            }
        }
        IEnumerator Set(SidHouseAccess mode, bool decorate = false, bool chores = false, bool closet = false, bool other = false, bool selected = false)
        {
            var ctx = SidHousing.I.HouseContext;
            var exit = SidHousing.I.Mine.plot.exitDoor;
            SidGame.I.PlaceAt(new SidSpawn { pos = exit.transform.position - Vector3.up * .8f, yaw = 0, room = ctx.room, interior = true });
            SidGame.I.SetMode(SidGame.GameMode.Play);
            yield return new WaitForSecondsRealtime(.5f);
            int rev = SidHouseSecurity.Own.revision;
            var policy = new SidHousePolicy { access = mode, decorate = decorate, chores = chores, closet = closet, other = other };
            if (selected)
            {
                var visitor = SidNetPlayer.All.First(p => p.PlayerName == "Visitor");
                policy.allowed.Add(new SidPlayerRef { id = visitor.HouseIdentity, name = visitor.PlayerName });
            }
            SidHouseSecurity.ChangePolicy(policy);
            yield return Wait(() => SidHouseSecurity.Own.revision > rev && SidHouseSecurity.Policy.access == mode, "Policy synchronized " + mode);
            Check(SidHouseSecurity.Policy.decorate == decorate && SidHouseSecurity.Policy.chores == chores
                && SidHouseSecurity.Policy.closet == closet && SidHouseSecurity.Policy.other == other, "Independent permission toggles");
        }
        IEnumerator Step(string step)
        {
            Signal("step-" + step);
            yield return Wait(() => Signalled("visitor-" + step) && Signalled("outsider-" + step), "Both visitors completed " + step, 90);
        }
        IEnumerator Run()
        {
            Application.targetFrameRate = 30;
            yield return Wait(() => SidGame.I && SidGame.I.Started && SidNetPlayer.Local && !string.IsNullOrEmpty(SidNetPlayer.Local.HouseIdentity), "Session and server identity ready", 90);
            yield return ChooseLot();
            yield return Wait(() => SidHouseSecurity.Own != null, "Own house registered");
            if (role == "restart")
            {
                var policy = SidHouseSecurity.Policy;
                Check(policy.access == SidHouseAccess.Selected && policy.allowed.Count == 1 && !policy.decorate && !policy.chores
                    && policy.closet && !policy.other, "Privacy, allowed visitor and independent toggles survive process restart");
                yield return Layout(); Signal("restart-done"); Application.Quit(failed == 0 ? 0 : 1); yield break;
            }
            if (role == "rejoin")
            {
                yield return Wait(() => HostHome != null, "Owner still present after rejoin"); AtDoor(); yield return new WaitForSecondsRealtime(.6f);
                yield return Ask(SidHouseAction.Enter, true, true);
                yield return Ask(SidHouseAction.Closet, true);
                yield return Ask(SidHouseAction.Decorate, false);
                Check(!SidHouseSecurity.PromptVisible, "Visitor never gets owner settings prompt");
                Signal("rejoin-done");
                yield return Wait(() => !SidOnline.InSession, "Host departure returns to offline play", 90);
                Check(SidHomes.Current == null || !SidHomes.Current.guest, "No stranded guest room after owner departure");
                Application.Quit(failed == 0 ? 0 : 1); yield break;
            }
            if (role == "host") { Signal("seed-ready"); yield return Host(); }
            else yield return Visitor();
        }
        /// <summary>Every player chooses a lot on joining. The copies arrive side by side and race for nearby lots:
        /// a refused claim (another player got there first) simply tries the next free one.</summary>
        IEnumerator ChooseLot()
        {
            yield return Wait(() => SidHousing.I.Online, "Housing follows the online town", 30);
            Check(SidHousing.I.Choosing, "A lot is chosen on every visit");
            for (int tries = 0; tries < 6 && SidHouseSecurity.Own == null; tries++)
            {
                yield return Wait(() => !SidHousing.I.Building, "Claim finished", 30);
                if (!SidHousing.I.Choosing) break;
                var me = SidPlayer.I.transform.position;
                var lot = SidHousing.I.PlotIds.Where(SidHousing.I.IsFree).Select(SidHousing.I.Plot)
                    .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).Skip(tries % 2 == 0 ? 0 : 3).FirstOrDefault();
                Check(lot != null && SidHousing.I.TestClaim(lot.id, ""), "Lot claim sent (" + lot?.id + ")");
                float until = Time.unscaledTime + 15;
                while (Time.unscaledTime < until && SidHousing.I.Building) yield return null;    // refused: Choosing again
            }
            // the build saves when it finishes; the script copies this save for the visitors after seed-ready
            yield return Wait(() => !SidHousing.I.Building, "House built and saved", 30);
        }

        IEnumerator Host()
        {
            yield return Wait(() => SidHouseSecurity.Houses.Count() == 3, "Three owners synchronized", 100);
            Check(SidHouseSecurity.Houses.Select(h => h.house.plotId).Distinct().Count() == 3, "Every owner has a lot of their own");
            Check(SidHouseSecurity.Houses.Select(h => SidHouseSession.Context(h.Id).frame.position).Distinct().Count() == 3, "Owner interiors occupy separate slots");
            yield return Set(SidHouseAccess.Public); yield return Step("public");
            yield return Set(SidHouseAccess.Private); yield return Step("private");
            yield return Set(SidHouseAccess.Friends); yield return Step("friends");
            yield return Set(SidHouseAccess.Selected, selected: true); yield return Step("selected");
            yield return Set(SidHouseAccess.Selected); yield return Step("removed");
            yield return Set(SidHouseAccess.Public, true, true, true, true); yield return Step("all");
            yield return Set(SidHouseAccess.Public, true, false, true, true); yield return Step("chores-off");
            yield return Set(SidHouseAccess.Private); yield return Step("evicted");
            yield return Set(SidHouseAccess.Selected, true, false, true, false, true); yield return Step("edit");
            yield return Step("invalid-edit");
            yield return Set(SidHouseAccess.Selected, false, false, true, false, true); yield return Step("edit-revoked");
            yield return Layout();
            Signal("visitor-leave");
            yield return Wait(() => SidNetPlayer.All.Count == 2, "Visitor left", 60);
            Signal("ready-rejoin");
            yield return Wait(() => Signalled("rejoin-done"), "Remembered visitor rejoined and retained access", 100);
            Check(SidHouseSecurity.Policy.access == SidHouseAccess.Selected && SidHouseSecurity.Policy.allowed.Count == 1, "Owner settings unchanged by visitor requests");
            SidGame.I.SaveNow(false); Signal("host-done");
            SidOnline.Leave(); yield return new WaitForSecondsRealtime(1);
            Check(SidHouseSecurity.Houses.Count() == 0, "Session presentation cleared after leaving");
            Application.Quit(failed == 0 ? 0 : 1);
        }
        IEnumerator Visitor()
        {
            foreach (var step in new[] { "public", "private", "friends", "selected", "removed", "all", "chores-off", "evicted", "edit", "invalid-edit", "edit-revoked" })
            {
                yield return Wait(() => Signalled("step-" + step), "Phase " + step, 120);
                yield return new WaitForSecondsRealtime(.4f);
                bool visitor = role == "visitor";
                if (step == "evicted")
                {
                    yield return Wait(() => SidHomes.Current == null || !SidHomes.Current.guest, "Private mode evicts visitor");
                    Check(!SidPlayer.I.InInterior, "Evicted onto the street safely");
                }
                else if (step == "chores-off")
                {
                    yield return Ask(SidHouseAction.Chores, false);
                    yield return Ask(SidHouseAction.Decorate, true);
                    yield return Ask(SidHouseAction.Closet, true);
                    yield return Ask(SidHouseAction.Other, true);
                }
                else if (step == "invalid-edit" || step == "edit-revoked")
                {
                    if (visitor)
                    {
                        yield return Edit(false, step == "invalid-edit");
                        if (step == "invalid-edit") yield return Draft();
                        else
                        {
                            yield return Wait(() => !SidDecor.Active, "Revocation ends active decorating");
                            Check(SidSave.State.Count(boughtItem) == boughtCount + 1, "Rejected draft keeps a purchase made during decorating");
                            Check(SidSave.State.coins == boughtCoins - 1, "Purchased item and its coin charge remain consistent");
                        }
                    }
                }
                else
                {
                    Outside(); AtDoor(); yield return new WaitForSecondsRealtime(.6f);
                    if (step == "public")
                    {
                        // Every owner has a lot of their own, so the owner's front door goes straight in (no chooser).
                        var door = FindObjectsByType<SidInteractable>(FindObjectsSortMode.None).FirstOrDefault(d => d.id == "online_house:" + HostHome.house.plotId);
                        Check(door, "Owner's front door stands on its lot");
                        SidGame.I.Interact(door);
                        yield return Wait(() => SidHomes.Current?.sharedId == HostHome.Id && SidGame.I.Mode == SidGame.GameMode.Play, "Owner's front door enters owner's house");
                        SidGame.I.Interact(SidHouseSession.Exit(HostHome.Id));
                        yield return Wait(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, "Guest room exits normally");
                        AtDoor(); yield return new WaitForSecondsRealtime(.6f);
                    }
                    // Automated LAN players have no account friendship; a claimed friend must not bypass the host.
                    bool canEnter = step == "public" || step == "all" || (step == "selected" || step == "edit") && visitor;
                    yield return Ask(SidHouseAction.Enter, canEnter, canEnter);
                    if (canEnter)
                    {
                        Check(!SidHouseSecurity.PromptVisible, "Non-owner settings prompt hidden");
                        foreach (var action in new[] { SidHouseAction.Decorate, SidHouseAction.Chores, SidHouseAction.Closet, SidHouseAction.Other })
                            yield return Ask(action, step == "all" || step == "edit" && (action == SidHouseAction.Decorate || action == SidHouseAction.Closet));
                        if (step == "public")
                        {
                            SidGame.I.Interact(SidHouseSession.Exit(HostHome.Id));
                            yield return Wait(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, "Visitor E exits with all visitor permissions disabled");
                            yield return new WaitForSecondsRealtime(1);
                            Check(string.IsNullOrEmpty(SidNetPlayer.Local.HouseInside), "Exit clears authoritative interior membership");
                        }
                        if (step == "edit" && visitor)
                        {
                            yield return Edit(true, false);
                            SidHome.Enter();
                            yield return Wait(() => SidDecor.Active, "Visitor opens actual decorating UI");
                            SidDecor.I.Paint(SidHome.WallPaints[3], true); SidDecor.I.End(false);
                            yield return Wait(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, "Actual decorating transaction completed");
                            Check(HostHome.house.wallTint == SidHome.WallPaints[3], "Decorating UI paint accepted by host");
                        }
                    }
                    if (step != "all" && step != "edit") Outside();
                }
                Signal(role + "-" + step);
            }
            if (role == "visitor")
            {
                yield return Wait(() => Signalled("visitor-leave"), "Owner finished UI tests", 100);
                SidOnline.Leave(); yield return new WaitForSecondsRealtime(.4f); Application.Quit(failed == 0 ? 0 : 1);
            }
            else
            {
                yield return Wait(() => !SidOnline.InSession, "Host left gracefully", 140);
                Check(SidHouseSecurity.Houses.Count() == 0, "All remote houses removed after session");
                Application.Quit(failed == 0 ? 0 : 1);
            }
        }
        IEnumerator Edit(bool expected, bool stale)
        {
            var before = HostHome; var proposal = before.Copy().house;
            proposal.wallTint = SidHome.WallPaints[2];
            proposal.security.access = SidHouseAccess.Public; // must never change the owner's security through a decorating RPC
            bool? result = null;
            SidNetPlayer.Local.CommitHouse(SidHouseSecurity.Ask(ok => result = ok), before.Id, stale ? before.revision - 1 : before.revision, proposal);
            yield return Wait(() => result.HasValue, "Decorating transaction answered", 12);
            Check(result == expected, "Host validates decorating transaction, expected " + expected);
            Check(HostHome.house.security.access == SidHouseAccess.Selected, "Decorating cannot change privacy");
            if (expected) Check(HostHome.house.wallTint == proposal.wallTint, "Allowed visitor's paint synchronized");
        }
        string boughtItem; int boughtCount, boughtCoins;
        IEnumerator Draft()
        {
            SidHome.Enter(); yield return Wait(() => SidDecor.Active, "Decorating draft opened for revocation test");
            var ctx = SidHomes.Current;
            var f = SidHome.Pieces.First(p => p && p.home == ctx && string.IsNullOrEmpty(p.Item.essential));
            boughtItem = f.item; boughtCount = SidSave.State.Count(boughtItem); boughtCoins = SidSave.State.coins;
            // The same bag changes as Buy & place, followed by storing a piece. No actual account or player data is used.
            SidSave.State.Spend(1); SidSave.State.Add(boughtItem, 1);
            SidHome.PutAway(f);
            SidSave.Save();
            Check(SidHouseSecurity.IsDraft(ctx), "Draft stays separate from canonical house");
        }
        IEnumerator Layout()
        {
            var home = SidHousing.I.HouseContext; var exit = SidHousing.I.Mine.plot.exitDoor;
            SidGame.I.PlaceAt(new SidSpawn { pos = exit.transform.position - Vector3.up * .8f, room = home.room, interior = true });
            SidGame.I.SetMode(SidGame.GameMode.Play);
            yield return new WaitForSecondsRealtime(.7f);
            Check(SidHouseSecurity.PromptVisible, "Owner F prompt appears only near the inside door");
            Screen.SetResolution(1100, 760, false); yield return new WaitForSecondsRealtime(1);
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "-door-prompts.png"));
            foreach (var size in new[] { new Vector2Int(1024, 768), new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
            {
                Screen.SetResolution(size.x, size.y, false); yield return new WaitForSecondsRealtime(1);
                SidHouseSecurity.Open(); yield return new WaitForSecondsRealtime(.6f);
                Canvas.ForceUpdateCanvases();
                Check(SidHouseSecurity.IsOpen && SidGame.I.Mode == SidGame.GameMode.Window, "House panel blocks gameplay " + size);
                var modal = SidUI.RootRT.Find("Modal House security");
                var card = modal.Find("Card") as RectTransform;
                var corners = new Vector3[4]; card.GetWorldCorners(corners);
                bool fit = true;
                foreach (var b in modal.GetComponentsInChildren<Button>())
                {
                    if (b.GetComponentInParent<ScrollRect>()) continue;
                    var c = new Vector3[4]; ((RectTransform)b.transform).GetWorldCorners(c);
                    fit &= c.All(p => p.x >= corners[0].x - 1 && p.x <= corners[2].x + 1 && p.y >= corners[0].y - 1 && p.y <= corners[2].y + 1);
                }
                Check(fit, "All house buttons fit inside card " + size);
                yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "-house-" + size.x + "x" + size.y + ".png"));
                SidWindows.CloseTop(); yield return new WaitForSecondsRealtime(.2f);
            }
            Check(SidGame.I.Mode == SidGame.GameMode.Play && !SidHouseSecurity.IsOpen, "Closing security restores gameplay");
            Check(SidHouseSecurity.ExitNear == exit, "E exit remains available beside F settings");
            Check(SidHousing.I.TestExit(), "Owner uses the real E exit interaction");
            yield return Wait(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, "Owner door transition returns to street");
        }
    }
}
