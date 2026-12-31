using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in three-process house acceptance test: reciprocal entry, owner access, visitor policy,
    /// revocation and persistence. Always requires an isolated save directory.</summary>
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
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            yield return Wait(() => SidGame.I && SidGame.I.Started && SidNetPlayer.Local && !string.IsNullOrEmpty(SidNetPlayer.Local.HouseIdentity), "Session and server identity ready", 90);
            yield return ChooseLot();
            yield return Wait(() => SidHouseSecurity.Own != null, "Own house registered");
            AuthorityMatrix();
            if (role == "restart")
            {
                var policy = SidHouseSecurity.Policy;
                Check(policy.access == SidHouseAccess.Selected && policy.allowed.Count == 1 && !policy.decorate && !policy.chores
                    && policy.closet && !policy.other, "Privacy, allowed visitor and independent toggles survive process restart");
                yield return Layout();
                SidOnline.Leave();
                yield return SoloOwnerModes();
                Signal("restart-done"); Application.Quit(failed == 0 ? 0 : 1); yield break;
            }
            if (role == "rejoin")
            {
                yield return Wait(() => HostHome != null, "Owner still present after rejoin"); AtDoor(); yield return new WaitForSecondsRealtime(.6f);
                yield return Ask(SidHouseAction.Enter, true, true);
                yield return Ask(SidHouseAction.Closet, true);
                yield return Ask(SidHouseAction.Decorate, false);
                Check(!SidHouseSecurity.OwnerAtDoor, "Visitor has no owner permissions");
                Signal("rejoin-done");
                yield return Wait(() => !SidOnline.InSession, "Host departure ends the visit (back to the title: online only)", 90);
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
            yield return Tour();
            yield return Set(SidHouseAccess.Public); yield return Step("public");
            yield return Set(SidHouseAccess.Private); yield return Step("private");
            yield return Set(SidHouseAccess.Friends); yield return Step("friends");
            yield return Set(SidHouseAccess.Selected, selected: true); yield return Step("selected");
            yield return Set(SidHouseAccess.Selected); yield return Step("removed");
            yield return Set(SidHouseAccess.Public, true, true, true, true); yield return Step("all");
            yield return Set(SidHouseAccess.Public, true, true, true, false); yield return Step("seating-other-off");
            yield return Set(SidHouseAccess.Public, true, false, true, true); yield return Step("chores-off");
            yield return Set(SidHouseAccess.Private); yield return Step("evicted");
            yield return Set(SidHouseAccess.Selected, true, false, true, false, true); yield return Step("edit");
            yield return Step("invalid-edit");
            yield return Set(SidHouseAccess.Selected, false, false, true, false, true); yield return Step("edit-revoked");
            yield return Layout();
            Signal("visitor-leave");
            yield return Wait(() => SidNetPlayer.All.Count == 2, "Visitor left", 60);
            Signal("ready-rejoin");
            yield return Wait(() => Signalled("rejoin-done"), "Remembered visitor rejoined and retained access", 180);
            Check(SidHouseSecurity.Policy.access == SidHouseAccess.Selected && SidHouseSecurity.Policy.allowed.Count == 1, "Owner settings unchanged by visitor requests");
            SidGame.I.SaveNow(false); Signal("host-done");
            SidOnline.Leave(); yield return new WaitForSecondsRealtime(1);
            Check(SidHouseSecurity.Houses.Count() == 0, "Session presentation cleared after leaving");
            Application.Quit(failed == 0 ? 0 : 1);
        }
        IEnumerator Visitor()
        {
            yield return Tour();
            foreach (var step in new[] { "public", "private", "friends", "selected", "removed", "all", "seating-other-off", "chores-off", "evicted", "edit", "invalid-edit", "edit-revoked" })
            {
                yield return Wait(() => Signalled("step-" + step), "Phase " + step, 120);
                yield return new WaitForSecondsRealtime(.4f);
                bool visitor = role == "visitor";
                if (step == "evicted")
                {
                    yield return Wait(() => SidHomes.Current == null || !SidHomes.Current.guest, "Private mode evicts visitor");
                    Check(!SidPlayer.I.InInterior, "Evicted onto the street safely");
                    Check(!SidPlayer.I.IsSeated, "Revoking entry also ends sitting");
                }
                else if (step == "seating-other-off")
                {
                    if (SidPlayer.I.IsSeated || visitor) Check(SidPlayer.I.IsSeated && SidHomes.Current?.sharedId == HostHome.Id,
                        "Disabling Other does not interrupt an admitted visitor's seating");
                    yield return Ask(SidHouseAction.Other, false);
                    SidPlayer.I.Stand();
                    var seat = SidHouseSession.Context(HostHome.Id).furnitureRoot.GetComponentsInChildren<SidInteractable>()
                        .Where(s => s.kind == SidKind.Seat && s.seat).ElementAtOrDefault(visitor ? 0 : 1);
                    if (seat)       // (a new home has one seat since SH-068: only one visitor sits)
                    {
                        SidGame.I.Interact(seat);
                        yield return Wait(() => !SidHouseSecurity.Busy, "Reseating authorization answered");
                        Check(SidPlayer.I.SeatedOn == seat, "Admitted visitor can sit again while Other is disabled");
                    }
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
                        Check(!SidHouseSecurity.OwnerAtDoor, "Non-owner cannot open house security");
                        foreach (var action in new[] { SidHouseAction.Decorate, SidHouseAction.Chores, SidHouseAction.Closet, SidHouseAction.Other })
                            yield return Ask(action, step == "all" || step == "edit" && (action == SidHouseAction.Decorate || action == SidHouseAction.Closet));
                        if (step == "public")
                        {
                            SidGame.I.Interact(SidHouseSession.Exit(HostHome.Id));
                            yield return Wait(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, "Visitor E exits with all visitor permissions disabled");
                            yield return new WaitForSecondsRealtime(1);
                            Check(string.IsNullOrEmpty(SidNetPlayer.Local.HouseInside), "Exit clears authoritative interior membership");
                        }
                        if (step == "selected")
                        {
                            var home = SidHouseSession.Context(HostHome.Id);
                            var seat = home.furnitureRoot.GetComponentsInChildren<SidInteractable>().First(s => s.kind == SidKind.Seat && s.seat);
                            yield return TrySeat(HostHome, home, seat, true, "selected visitor with Other disabled");
                        }
                        if (step == "edit" && visitor)
                        {
                            yield return Edit(true, false);
                            SidHome.Enter();
                            yield return Wait(() => SidDecor.Active, "Visitor opens actual decorating UI");
                            SidDecor.I.Paint(SidHome.WallPaints[3], true);
                            // SH-099: a dresser and a lamp on its top, from the visitor's bag: the host's own check takes them
                            string dresser = null, lamp = null, no = null; var here = SidHomes.Current; var rv = SidRoomView.Of(here); var area = rv ? rv.CurrentRect : here.layout.rooms[0];
                            SidSave.State.Add("furn_dresser", 1); SidSave.State.Add("furn_table_lamp", 1);
                            for (float x = area.xMin + .6f; x < area.xMax - .5f && dresser == null; x += .3f)
                                for (float z = area.yMin + .4f; z < area.yMax - .3f && dresser == null; z += .3f)
                                    if ((no = SidDecor.IsValidAt("furn_dresser", new Vector3(x, 0, z), 0)) == null) dresser = SidDecor.TestPlace("furn_dresser", new Vector3(x, 0, z), 0);
                            var on = dresser != null ? SidDecor.Find(dresser) : null;
                            if (on)
                                for (float x = -.4f; x < .45f && lamp == null; x += .1f)
                                    for (float z = -.05f; z < .15f && lamp == null; z += .05f)
                                    {
                                        var at = on.lpos + new Vector3(x, SidDecorPlacement.TopsOf(on.Item)[0].y, z);
                                        if ((no = SidDecor.IsValidAt("furn_table_lamp", at, 0, "surface")) == null) lamp = SidDecor.TestPlace("furn_table_lamp", at, 0, "surface");
                                    }
                            Check(lamp != null, "Visitor sets out a dresser with a lamp on it (" + no + ")");
                            // ... and colours of its own for the trim of one room and for the dresser
                            var lilac = SidUI.Hex("#B7A3DC"); SidDecor.I.PaintPart(SidHomePaint.Trim, 0, lilac); if (on) SidDecor.I.PaintPiece(on, 0, SidUI.Hex("#33A7A0")); string dye = on ? on.placed.variant : ""; var matHere = SidHome.Pieces.FirstOrDefault(f => f && f.home == SidDecor.Ctx && f.item == SidDoormat.Item); Check(matHere && SidDecor.TestStore(matHere.uid), "Visitor puts the host's doormat away (" + SidDecor.LastTestError + ")");
                            var sky = SidUI.Hex("#8FB3C9"); int slot = SidHouseFront.Slot(SidDecor.Ctx); SidDecor.I.GoOutside(); Check(SidDecor.Outside && slot >= 0, "Visitor looks at the host's house from the street"); SidDecor.I.PaintPart(SidHomePaint.OutWall, slot, sky); SidDecor.I.GoInside();
                            SidDecor.I.End(false);
                            yield return Wait(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, "Actual decorating transaction completed");
                            Check(HostHome.house.wallTint == SidHome.WallPaints[3], "Decorating UI paint accepted by host");
                            Check(HostHome.house.paints.Any(p => p.part == "trim" && p.room == 0 && p.color == lilac), "The colour of one part of a room comes back from the host");
                            Check(HostHome.house.mat && HostHome.house.items.All(p => p.item != SidDoormat.Item) && SidHouseSession.Context(HostHome.Id).frame.GetComponentsInChildren<MeshRenderer>().All(r => !SidDoormat.BuiltIn(r)), "The doormat a visitor put away is accepted by the host and gone");
                            var onStreet = SidHouseFront.TestDrawn(SidHouseFront.Model(SidHouseSession.Context(HostHome.Id)), HostHome.house.type, SidHomePaint.OutWall); Check(HostHome.house.paints.Any(p => p.part == "out_wall" && p.color == sky) && Mathf.Abs(onStreet.r - sky.r) + Mathf.Abs(onStreet.g - sky.g) + Mathf.Abs(onStreet.b - sky.b) < .1f, "The outside a visitor painted is accepted by the host and stands on the street (" + onStreet + ")");
                            Check(dye != "" && HostHome.house.items.Any(p => p.item == "furn_dresser" && p.variant == dye), "The dresser's own colour comes back from the host (" + dye + ")");
                            var drawn = SidHomePaint.TestDrawn(SidHouseSession.Context(HostHome.Id), SidHomePaint.Trim, 0);
                            Check(drawn.b > drawn.r && drawn.r > drawn.g && drawn.b - drawn.g > .1f, "The trim is drawn in it (" + drawn + ")");
                            Check(HostHome.house.items.Any(p => p.item == "furn_dresser" && p.mount == "floor") && HostHome.house.items.Any(p => p.item == "furn_table_lamp" && p.mount == "surface" && p.ly > .5f), "Host accepted the dresser and the lamp on it");
                        }
                        if (step == "all")
                        {
                            var home = SidHouseSession.Context(HostHome.Id);
                            var seat = home.furnitureRoot.GetComponentsInChildren<SidInteractable>()
                                .Where(s => s.kind == SidKind.Seat && s.seat).ElementAtOrDefault(visitor ? 0 : 1);
                            if (seat)
                            {
                                yield return TrySeat(HostHome, home, seat, true, "before Other is disabled");
                                SidGame.I.Interact(seat);
                                yield return Wait(() => !SidHouseSecurity.Busy && SidPlayer.I.SeatedOn == seat, "Visitor stays seated for policy change");
                            }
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
        IEnumerator Tour()
        {
            yield return Wait(() => SidHouseSecurity.Houses.Count() == 3
                && SidHouseSecurity.Houses.All(h => SidHouseSession.Context(h.Id) != null), "All three home destinations ready", 100);
            yield return DoorVisit(SidHouseSecurity.Own);
            yield return OwnerSeatWithoutMembership();
            yield return Set(SidHouseAccess.Public, decorate: role == "host", chores: role == "visitor",
                closet: role == "outsider", other: role == "visitor");
            // Keep idle players off the shared arrival point while each player tests every house.
            SidGame.I.PlaceAt(SidHousing.I.HouseContext.outside);
            SidNetPlayer.Local.LeaveHouse();
            Signal("tour-ready-" + role);
            yield return Wait(() => new[] { "host", "visitor", "outsider" }.All(r => Signalled("tour-ready-" + r)), "All homes public for reciprocal visits");
            foreach (var actor in new[] { "host", "visitor", "outsider" })
            {
                if (role == actor)
                {
                    foreach (var h in SidHouseSecurity.Houses.OrderBy(h => h.client).ToArray())
                    {
                        yield return DoorVisit(h);
                        var expected = h.client == SidNetPlayer.Local.OwnerClientId ? SidHousing.I.HouseContext : SidHouseSession.Context(h.Id);
                        Check(SidHomes.Current == expected && SidRoom.Current == expected.room, actor + " enters selected home " + h.Id);
                        yield return new WaitForSecondsRealtime(1.2f);
                        Check(SidHomes.Current == expected && SidNetPlayer.Local.HouseInside == h.Id, "Selected home remains authorized " + h.Id);
                        yield return ExploreAndSit(h, expected);
                        foreach (SidHouseAction action in Enum.GetValues(typeof(SidHouseAction)))
                        {
                            if (action == SidHouseAction.Enter) continue;
                            bool owner = h.client == SidNetPlayer.Local.OwnerClientId;
                            bool allowed = owner || action == SidHouseAction.Sit || action == SidHouseAction.Decorate && h.house.security.decorate
                                || action == SidHouseAction.Chores && h.house.security.chores
                                || action == SidHouseAction.Closet && h.house.security.closet
                                || action == SidHouseAction.Other && h.house.security.other;
                            bool? result = null;
                            SidNetPlayer.Local.RequestHouse(SidHouseSecurity.Ask(ok => result = ok), h.Id, action);
                            yield return Wait(() => result.HasValue, "Action answered in selected home " + h.Id, 12);
                            Check(result == allowed, action + " uses selected homeowner's setting " + h.Id);
                            yield return new WaitForSecondsRealtime(.2f);
                        }
                        SidGame.I.Interact(SidHouseSession.Exit(h.Id));
                        yield return Wait(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, "Exit selected home " + h.Id);
                        Check(Vector3.Distance(SidPlayer.I.transform.position, expected.outside.pos) < 1, "Return to selected home's street " + h.Id);
                    }
                    Signal("tour-done-" + actor);
                }
                yield return Wait(() => Signalled("tour-done-" + actor), "Reciprocal tour completed by " + actor, 240);
            }
            foreach (SidHouseAccess access in Enum.GetValues(typeof(SidHouseAccess)))
            {
                yield return Set(access);
                SidGame.I.Interact(SidHousing.I.Mine.plot.exitDoor);
                yield return Wait(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, "Owner exits in " + access);
                yield return DoorVisit(SidHouseSecurity.Own);
                Check(SidHomes.Current == SidHousing.I.HouseContext, "Owner enters own home in " + access);
                var ownerSeat = SidHousing.I.HouseContext.furnitureRoot.GetComponentsInChildren<SidInteractable>()
                    .First(s => s.kind == SidKind.Seat && s.seat);
                yield return TrySeat(SidHouseSecurity.Own, SidHousing.I.HouseContext, ownerSeat, true, "owner privacy=" + access);
            }
            Signal("owner-modes-" + role);
            yield return Wait(() => new[] { "host", "visitor", "outsider" }.All(r => Signalled("owner-modes-" + r)), "All owners retain access under every privacy setting", 100);
        }

        IEnumerator ExploreAndSit(SidSharedHouse shared, SidHomeContext home)
        {
            var living = home.layout.rooms[0]; var kitchen = home.layout.rooms[1]; var bedroom = home.layout.rooms[2];
            float kitchenDoor = (living.yMax + kitchen.yMin) * .5f;
            float bedroomDoor = (living.yMax + bedroom.yMin) * .5f;
            var opening = home.layout.walls.SelectMany(w => w.openings.Where(o => o.door)
                .Select(o => w.a + (w.b - w.a).normalized * ((o.from + o.to) * .5f)))
                .First(p => Mathf.Abs(p.y - bedroomDoor) < .2f && p.x > bedroom.xMin && p.x < bedroom.xMax);
            foreach (var doorway in new[] { new Vector3(0, .025f, kitchenDoor), new Vector3(opening.x, .025f, bedroomDoor) })
            {
                var from = doorway - Vector3.forward * .8f;
                SidGame.I.PlaceAt(new SidSpawn { pos = home.ToWorld(from), room = home.room, interior = true });
                yield return new WaitForSecondsRealtime(.4f);
                yield return WalkInside(home, doorway);
                // Longer than both the entry grace and the host's occupancy sampling interval.
                yield return new WaitForSecondsRealtime(3.5f);
                Check(SidHomes.Current == home && SidNetPlayer.Local.HouseInside == shared.Id,
                    "Door threshold retains visit and current home " + shared.Id + " local=" + doorway);
                yield return WalkInside(home, doorway + Vector3.forward * .8f);
                yield return new WaitForSecondsRealtime(.4f);
                Check(SidHomes.Current == home && SidNetPlayer.Local.HouseInside == shared.Id,
                    "Walk into kitchen/bedroom without expulsion " + shared.Id);
                if (SidHomes.Current != home) { Application.Quit(1); yield break; }
                yield return WalkInside(home, from);
            }
            bool allowed = true; // Every actor in this tour has already been admitted, independently of Other.
            var existing = home.furnitureRoot.GetComponentsInChildren<SidInteractable>()
                .Where(s => s.kind == SidKind.Seat && s.seat).ToArray();
            Check(existing.Length > 0, "Existing house seating is available " + shared.Id);
            foreach (var seat in existing) yield return TrySeat(shared, home, seat, allowed, "existing");
            // Use the real furniture models/interactions, including both sofa cushions, in every area.
            // Loose pieces never enter a save, a decorating transaction, or anyone's inventory.
            var positions = new[] { new Vector3(.6f, 0, living.yMin + .5f), new Vector3(kitchen.xMax - .5f, 0, 3.3f), new Vector3(3.5f, 0, bedroom.yMin + .8f) };
            var yaws = new[] { 0f, -90f, 180f };
            for (int area = 0; area < positions.Length; area++)
            foreach (var item in new[] { "furn_chair", "furn_sofa" })
            {
                var fixture = SidHome.SpawnLoose(home, item, positions[area], yaws[area], "floor");
                Check(fixture, "Seating fixture " + item + " in " + home.layout.roomNames[area]);
                if (!fixture) continue;
                try
                {
                    foreach (var seat in fixture.GetComponentsInChildren<SidInteractable>().Where(s => s.kind == SidKind.Seat && s.seat))
                        yield return TrySeat(shared, home, seat, allowed, home.layout.roomNames[area]);
                }
                finally { if (SidPlayer.I.IsSeated) SidPlayer.I.Stand(); SidHome.Despawn(fixture); }
                yield return null;
            }
            Check(!home.ContainsInterior(home.ToWorld(new Vector3(home.layout.size.x + 1, 0, 0)))
                && !home.ContainsInterior(home.ToWorld(Vector3.up * (home.layout.ceiling + 1))), "Occupancy excludes outside/above this house " + shared.Id);
            SidGame.I.PlaceAt(home.entrance);
            yield return new WaitForSecondsRealtime(.4f);
        }

        IEnumerator WalkInside(SidHomeContext home, Vector3 local)
        {
            var target = home.ToWorld(local);
            float until = Time.unscaledTime + 3;
            while (Time.unscaledTime < until && SidRoom.Current == home.room)
            {
                var delta = Vector3.ProjectOnPlane(target - SidPlayer.I.transform.position, Vector3.up);
                if (delta.magnitude < .04f) break;
                SidPlayer.I.Navigation.Move(delta.normalized, Mathf.Min(1.6f, delta.magnitude / Mathf.Max(.001f, Time.deltaTime)), -2, Time.deltaTime, true);
                yield return null;
            }
            Check(Vector3.ProjectOnPlane(target - SidPlayer.I.transform.position, Vector3.up).magnitude < .15f,
                "Walk through actual room doorway to " + local + " in " + home.sharedId);
        }

        IEnumerator TrySeat(SidSharedHouse shared, SidHomeContext home, SidInteractable seat, bool allowed, string area)
        {
            var furniture = seat.GetComponentInParent<SidFurniture>();
            var near = seat.seat.position + seat.seat.forward * .65f;
            bool clear = SidPlayer.I.Navigation.FindStanding(near, home.frame.position.y, seat.seat.position,
                furniture ? furniture.transform : null, out var at);
            Check(clear, "Clear approach to " + furniture?.item + " / " + area);
            if (!clear) yield break;
            SidGame.I.PlaceAt(new SidSpawn { pos = at, room = home.room, interior = true });
            yield return new WaitForSecondsRealtime(.4f);
            var previousRefusal = SidHouseSecurity.LastRefusal;
            SidGame.I.Interact(seat);
            if (SidHouseSecurity.IsOwner(home))
                Check(SidPlayer.I.SeatedOn == seat && !SidHouseSecurity.Busy, "Owner sits immediately without a permission request");
            yield return Wait(() => !SidHouseSecurity.Busy, "Seat authorization answered", 12);
            yield return new WaitForSecondsRealtime(.2f);
            Check((SidPlayer.I.SeatedOn == seat) == allowed, "E seating follows entry access (Other=" + shared.house.security.other + ") " + furniture?.item + " / " + area + " / " + shared.Id);
            Check(SidHouseSecurity.LastRefusal == previousRefusal, "Seating emits no door-distance or permission refusal");
            Check(SidHomes.Current == home && SidNetPlayer.Local.HouseInside == shared.Id, "Seating retains selected house membership " + area);
            if (SidPlayer.I.IsSeated)
            {
                Check(SidNetPlayer.Local.Current.Has(SidNetPlayer.Seated), "Seated pose is published to other players");
                SidPlayer.I.Stand();
                Check(SidPlayer.I.GetComponent<CharacterController>().enabled, "Standing restores normal movement");
            }
            yield return new WaitForSecondsRealtime(.15f);
        }

        IEnumerator DoorVisit(SidSharedHouse home)
        {
            var door = home.client == SidNetPlayer.Local.OwnerClientId ? SidHousing.I.Mine.door
                : SidInteractable.All.FirstOrDefault(d => d.id == "online_house:" + home.house.plotId);
            Check(door, "Selected home's exterior door exists " + home.Id);
            SidGame.I.PlaceAt(new SidSpawn { pos = door.transform.position - Vector3.up, yaw = door.transform.eulerAngles.y + 180 });
            SidGame.I.SetMode(SidGame.GameMode.Play);
            SidNetPlayer.Local.LeaveHouse();
            yield return new WaitForSecondsRealtime(.6f);
            if (home.client != SidNetPlayer.Local.OwnerClientId)
            {
                bool? seated = null;
                SidNetPlayer.Local.RequestHouse(SidHouseSecurity.Ask(ok => seated = ok), home.Id, SidHouseAction.Sit);
                yield return Wait(() => seated.HasValue, "Exterior seating request answered");
                Check(seated == false && string.IsNullOrEmpty(SidNetPlayer.Local.HouseInside), "Sitting outside cannot grant entry or interior membership");
                Check(SidHouseSecurity.LastRefusal == "You must be inside this house.", "Seating request uses interior checks instead of the front door");
            }
            SidGame.I.Interact(door);
            yield return Wait(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, "Selected door transition completes " + home.Id, 14);
            Check(SidHomes.Current?.sharedId == home.Id, "Actual E door reaches requested interior " + home.Id + "; current=" + SidHomes.Current?.sharedId);
            if (SidHomes.Current?.sharedId != home.Id) { Application.Quit(1); yield break; }
        }

        IEnumerator OwnerSeatWithoutMembership()
        {
            var home = SidHousing.I.HouseContext;
            var seat = home.furnitureRoot.GetComponentsInChildren<SidInteractable>().First(s => s.kind == SidKind.Seat && s.seat);
            var furniture = seat.GetComponentInParent<SidFurniture>();
            Check(SidPlayer.I.Navigation.FindStanding(seat.seat.position + seat.seat.forward * .65f, home.frame.position.y,
                seat.seat.position, furniture.transform, out var at), "Owner seat has a clear approach");
            SidGame.I.PlaceAt(new SidSpawn { pos = at, room = home.room, interior = true });
            yield return new WaitForSecondsRealtime(.4f);
            SidNetPlayer.Local.LeaveHouse();
            yield return Wait(() => string.IsNullOrEmpty(SidNetPlayer.Local.HouseInside), "Owner membership temporarily absent for seating regression", 3);
            SidGame.I.Interact(seat);
            Check(SidPlayer.I.SeatedOn == seat && !SidHouseSecurity.Busy, "Owner can sit with no server membership and no door permission");
            SidPlayer.I.Stand();
            yield return Wait(() => SidNetPlayer.Local.HouseInside == home.sharedId, "Owner occupancy restores normally after sitting", 3);
        }

        void AuthorityMatrix()
        {
            int count = 0; bool exact = true;
            var me = SidNetPlayer.Local;
            foreach (SidHouseAccess access in Enum.GetValues(typeof(SidHouseAccess)))
            for (int mask = 0; mask < 16; mask++)
            foreach (bool friend in new[] { false, true })
            foreach (bool selected in new[] { false, true })
            {
                var policy = new SidHousePolicy { access = access, decorate = (mask & 1) != 0,
                    chores = (mask & 2) != 0, closet = (mask & 4) != 0, other = (mask & 8) != 0 };
                if (selected) policy.allowed.Add(new SidPlayerRef { id = me.HouseIdentity });
                var home = new SidSharedHouse { client = ulong.MaxValue, owner = "fixture-owner", house = new SidHouse { security = policy } };
                if (friend) home.friends.Add(me.HouseIdentity);
                foreach (SidHouseAction action in Enum.GetValues(typeof(SidHouseAction)))
                {
                    bool entry = access == SidHouseAccess.Public || access == SidHouseAccess.Friends && friend || access == SidHouseAccess.Selected && selected;
                    bool permission = action == SidHouseAction.Enter || action == SidHouseAction.Sit || action == SidHouseAction.Decorate && policy.decorate
                        || action == SidHouseAction.Chores && policy.chores || action == SidHouseAction.Closet && policy.closet
                        || action == SidHouseAction.Other && policy.other;
                    exact &= SidNetPlayer.Allowed(home, me, action) == (entry && permission); count++;
                    home.client = me.OwnerClientId;
                    exact &= SidNetPlayer.Allowed(home, me, action); count++;
                    home.client = ulong.MaxValue;
                }
            }
            Check(exact, "Authority permission matrix: " + count + " owner/friend/selected/stranger decisions across all access modes and action toggles");
        }

        IEnumerator SoloOwnerModes()
        {
            yield return Wait(() => !SidOnline.InSession && !SidHousing.I.Online && SidHousing.I.Mine != null, "Solo home restored after online play");
            foreach (SidHouseAccess access in Enum.GetValues(typeof(SidHouseAccess)))
            {
                var home = SidHousing.I.HouseContext;
                var exit = SidHousing.I.Mine.plot.exitDoor;
                SidGame.I.PlaceAt(new SidSpawn { pos = exit.transform.position - Vector3.up * .8f, room = home.room, interior = true });
                SidGame.I.SetMode(SidGame.GameMode.Play);
                SidHouseSecurity.ChangePolicy(new SidHousePolicy { access = access });
                SidGame.I.Interact(exit);
                yield return Wait(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, "Solo exit in " + access);
                var door = SidHousing.I.Mine.door;
                SidGame.I.PlaceAt(new SidSpawn { pos = door.transform.position - Vector3.up });
                SidGame.I.Interact(door);
                yield return Wait(() => SidGame.I.Mode == SidGame.GameMode.Play, "Solo entry transition in " + access);
                yield return new WaitForSecondsRealtime(1);
                Check(SidHomes.Current == home && SidRoom.Current == home.room, "Solo owner retains own interior in " + access);
                Check(SidHouseSecurity.Policy.access == access, "Solo entry preserves privacy " + access);
                var seat = home.furnitureRoot.GetComponentsInChildren<SidInteractable>().First(s => s.kind == SidKind.Seat && s.seat);
                var furniture = seat.GetComponentInParent<SidFurniture>();
                Check(SidPlayer.I.Navigation.FindStanding(seat.seat.position + seat.seat.forward * .65f, home.frame.position.y,
                    seat.seat.position, furniture.transform, out var at), "Solo owner has a clear seating approach");
                SidGame.I.PlaceAt(new SidSpawn { pos = at, room = home.room, interior = true });
                SidGame.I.Interact(seat);
                Check(SidPlayer.I.SeatedOn == seat && !SidHouseSecurity.Busy, "Solo owner sits without permission in " + access);
                SidPlayer.I.Stand();
            }
            var room = SidHomes.Current.room;
            SidGame.I.PlaceAt(new SidSpawn { pos = SidPlayer.I.transform.position - Vector3.up * 61, room = room, interior = true });
            yield return Wait(() => !SidPlayer.I.InInterior, "Falling below the loaded room still rescues the player");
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
            SidSave.State.Spend(1, "Audit purchase", "House security audit"); SidSave.State.Add(boughtItem, 1);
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
            Check(SidHouseSecurity.OwnerAtDoor && !SidUI.RootRT.Find("House settings chip"), "Owner at door without a settings prompt");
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
            Check(SidHouseSecurity.ExitNear == exit, "E exit remains available at the door");
            Check(SidHousing.I.TestExit(), "Owner uses the real E exit interaction");
            yield return Wait(() => !SidPlayer.I.InInterior && SidGame.I.Mode == SidGame.GameMode.Play, "Owner door transition returns to street");
            Screen.SetResolution(1024, 768, false);
        }
    }
}
