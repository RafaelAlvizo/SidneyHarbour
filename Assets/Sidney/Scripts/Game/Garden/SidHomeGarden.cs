using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One garden per house, seen two ways.  The record lives on the house (SidHouse.garden): the full garden behind
    /// the house's garden door (SidGardenSpace, a room high above the lot, visible only to whoever is in it) and the small
    /// garden in the house's yard that the whole town sees (SidGardenYard) are both drawn from it, and every change -
    /// planting, watering, weeding, trimming, picking, decorating, expanding - goes to that one record.  Solo, the record is
    /// in your save.  Online, the host keeps every house's record (SidNetPlayer.GardenActRpc applies each action after the
    /// house's visitor permissions allow it) and every screen redraws both views from the snapshots.  Nights grow it.
    /// One view of a house per screen: your own house ("own") and each other player's house you can visit (by its id).</summary>
    public class SidHomeGarden : MonoBehaviour
    {
        public static SidHomeGarden I;
        /// <summary>The full gardens float this high over their lots, one level per online room slot.</summary>
        public const float GardenY = 1500, Spacing = 40;

        public sealed class Garden
        {
            public string key;                      // "own", or the shared house id of another player's house
            public bool own;
            public string ownerName = "";
            public SidGardenData data;              // the house's record (your save's, or this screen's copy of the host's)
            public SidHousePlot plot; public SidHouseType type;
            public int slot;
            public SidHomeContext house;            // the house interior this garden opens from
            public SidHomeContext ctx;              // the garden's own context: decorating, SidHomes.Current, permissions
            public SidGardenSpace space;
            public SidGardenDoor.Placed door;
            public Transform backInside;            // where the garden's door lets you back in (no garden door found: the front door)
            public SidGardenYard yard;
            public int signature = int.MinValue; public bool rain;
            public string SharedId => ctx != null ? ctx.sharedId : null;
            public string Label => own ? "Your garden" : (string.IsNullOrEmpty(ownerName) ? "A neighbour" : ownerName) + "'s garden";
            public SidRoom Room => space ? space.GetComponent<SidRoom>() : null;
        }

        static readonly Dictionary<string, Garden> gardens = new Dictionary<string, Garden>();
        public static Garden Own => gardens.TryGetValue("own", out var g) ? g : null;
        public static IEnumerable<Garden> All => gardens.Values;
        public static Garden ByKey(string key) => key != null && gardens.TryGetValue(key, out var g) ? g : null;
        public static Garden ByShared(string id) => string.IsNullOrEmpty(id) ? null : gardens.Values.FirstOrDefault(g => g.ctx != null && g.ctx.sharedId == id);
        /// <summary>The garden of a shared house (the host checks visitors' actions and decorating against it).</summary>
        public static SidHomeContext Context(string sharedId) => ByShared(sharedId)?.ctx;
        /// <summary>Someone at this point is in that house's garden (a little slack for network samples).</summary>
        public static bool InsideGarden(string sharedId, Vector3 world) { var g = ByShared(sharedId); return g != null && g.ctx.Contains(world, -0.6f); }
        /// <summary>The garden whose room is loaded (the one you are standing in), or null.</summary>
        public static Garden Current { get { var r = SidRoom.Current; if (!r) return null; foreach (var g in gardens.Values) if (g.space && g.Room == r) return g; return null; } }
        /// <summary>You are in a garden: outdoors under the town's sky, though behind a door.</summary>
        public static bool InGarden { get { var r = SidRoom.Current; return r && r.GetComponent<SidGardenSpace>(); } }
        public static bool Raining => SidWorld.I && SidWorld.I.rain > 0.2f;

        public static Vector3 Origin(SidHousePlot p, int slot) => new Vector3(p.center.x, GardenY + Mathf.Max(0, slot) * Spacing, p.center.y);
        public static Quaternion Rotation(SidHousePlot p) => Quaternion.Euler(0, p.yaw + 180, 0);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            var go = new GameObject("Home gardens"); DontDestroyOnLoad(go);
            I = go.AddComponent<SidHomeGarden>();
        }
        void Awake() { I = this; SidGame.Handlers[SidKind.HomeGarden] = Use; }
        void OnDestroy() { if (I == this) { SidGame.Handlers.Remove(SidKind.HomeGarden); I = null; } }

        // ------------------------------------------------------------ your own house (SidHousing)
        /// <summary>Your house went up (or came back on load, or moved): its garden opens from it.  Call before the house's
        /// context is registered, so the chore board keeps off the garden door.</summary>
        public static void OwnSpawned(SidHousing.House h)
        {
            if (h == null || h.save == null || h.ctx == null) return;
            Remove("own");
            if (h.save.garden == null) h.save.garden = new SidGardenData();
            SidGardenRules.Normalize(h.save.garden);
            int slot = SidOnline.InSession && SidHouseSecurity.Own != null ? SidHouseSecurity.Own.slot : 0;
            var g = new Garden { key = "own", own = true, ownerName = SidSave.Settings.playerName, data = h.save.garden, plot = h.plot, type = h.type, slot = slot, house = h.ctx };
            Create(g);
            g.yard = SidGardenYard.Attach(h.root.transform, g, h.plot, h.type);
        }
        /// <summary>Your house on this lot went (moved, renovated, an online town began or ended).</summary>
        public static void OwnGone(string plotId)
        {
            var g = Own;
            if (g != null && g.plot != null && g.plot.id == plotId) Remove("own");
        }
        /// <summary>Your interior moved to an online room slot (SidHouseSession.MoveOwnRoom): the garden follows, with you if you're in it.</summary>
        public static void MoveOwn(int slot)
        {
            var g = Own; if (g == null || !g.space || g.slot == slot) return;
            var at = Origin(g.plot, slot);
            var delta = at - g.space.transform.position;
            bool inside = SidPlayer.I && g.ctx.Contains(SidPlayer.I.transform.position, -0.6f) && SidRoom.Current == g.Room;
            g.slot = slot;
            g.space.transform.position = at;
            Entrance(g);
            Physics.SyncTransforms();
            if (inside && delta.sqrMagnitude > 0.001f && SidGame.I && SidGame.I.Started)
                SidGame.I.PlaceAt(new SidSpawn { pos = SidPlayer.I.transform.position + delta, yaw = SidPlayer.I.transform.eulerAngles.y, room = g.Room, interior = true });
        }

        // ------------------------------------------------------------ other players' houses (SidHouseSession)
        /// <summary>A visiting copy of another player's house was made: its garden too, from the snapshot's record.</summary>
        public static void AddGuest(SidSharedHouse data, SidHomeContext house, SidHouse backing, SidHousePlot p, SidHouseType t)
        {
            if (data == null || house == null || backing == null || p == null) return;
            Remove(data.Id);
            if (backing.garden == null) backing.garden = new SidGardenData();
            SidGardenRules.Normalize(backing.garden);
            var g = new Garden { key = data.Id, own = false, ownerName = data.name, data = backing.garden, plot = p, type = t, slot = data.slot, house = house };
            Create(g);
        }
        /// <summary>The house's exterior on this screen (another player's): the yard garden goes on its lot.</summary>
        public static void AttachYard(string id, Transform root, SidHousePlot p, SidHouseType t)
        {
            var g = ByKey(id); if (g == null || !root) return;
            g.yard = SidGardenYard.Attach(root, g, p, t);
        }
        /// <summary>A snapshot of a house arrived: its garden record follows it (and both views redraw).</summary>
        public static void Sync(SidSharedHouse data, bool own)
        {
            if (data?.house == null) return;
            var g = own ? Own : ByKey(data.Id);
            if (g == null) return;
            if (own) g.ctx.sharedId = data.Id;
            else g.ownerName = data.name;
            SidGardenRules.CopyInto(data.house.garden ?? new SidGardenData(), g.data);
            SidGardenRules.Normalize(g.data);
            SidHome.SyncItems(g.ctx, g.data.decor);
            Redraw(g);
        }
        /// <summary>Your house is no longer shared (the session ended or it moved): the garden is yours alone again.</summary>
        public static void Unshare() { var g = Own; if (g?.ctx != null) g.ctx.sharedId = null; }
        public static void RemoveGuest(string id) => Remove(id);

        // ------------------------------------------------------------ building and taking down
        static void Create(Garden g)
        {
            g.door = SidGardenDoor.Place(g.house, g.Label);
            g.space = SidGardenSpace.Create(g, Origin(g.plot, g.slot), Rotation(g.plot), (g.own ? "Your garden" : g.Label) + " (" + g.plot.label + ")");
            g.space.Build();
            if (g.door != null) g.backInside = g.door.arrive;
            else
            {
                // no wall for a garden door: the garden still opens, from the front door's spot
                var back = new GameObject("Back from the garden").transform;
                back.SetParent(g.house.furnitureRoot ? g.house.furnitureRoot : g.house.frame, false);
                back.SetPositionAndRotation(g.house.entrance.pos, Quaternion.Euler(0, g.house.entrance.yaw, 0));
                g.backInside = back;
            }
            if (g.door != null) g.door.use.target = g.space.arrive;
            g.space.door.target = g.backInside;
            var room = g.Room;
            g.ctx = new SidHomeContext
            {
                id = g.own ? "garden:" + g.plot.id : "garden:online:" + g.key, sharedId = g.house.sharedId, guest = !g.own, garden = true,
                label = g.Label, frame = g.space.frame, layout = g.space.Layout, furnitureRoot = g.space.decorRoot, room = room, items = g.data.decor,
                outside = g.house.outside,
            };
            Entrance(g);
            gardens[g.key] = g;
            if (g.own) SidHomes.Register(g.ctx);                         // SidHome spawns the ornaments from the record
            else { SidHomes.All.Add(g.ctx); SidHome.SyncItems(g.ctx, g.data.decor); }
            g.signature = SidGardenRules.Signature(g.data); g.rain = Raining;
        }
        static void Entrance(Garden g)
        {
            if (g.ctx == null || !g.space) return;
            g.ctx.entrance = new SidSpawn { pos = g.space.arrive.position, yaw = g.space.arrive.eulerAngles.y, room = g.Room, interior = true };
        }

        static void Remove(string key)
        {
            if (!gardens.TryGetValue(key, out var g)) return;
            gardens.Remove(key);
            var room = g.Room;
            // you were in it: out onto the street in front of the house
            if (room && SidRoom.Current == room && SidGame.I && SidGame.I.Started)
            {
                if (SidDecor.Active && SidDecor.Ctx == g.ctx) SidDecor.I.End(true);
                SidGame.I.PlaceAt(g.ctx.outside);
            }
            if (g.ctx != null)
            {
                if (g.own) SidHomes.Unregister(g.ctx.id);
                else { SidHome.ClearShared(g.ctx); SidHomes.All.Remove(g.ctx); }
            }
            SidGardenDoor.Remove(g.house, g.door);
            if (g.door == null && g.backInside) Destroy(g.backInside.gameObject);
            if (g.space) { g.space.gameObject.SetActive(false); Destroy(g.space.gameObject); }
            if (g.yard) { g.yard.gameObject.SetActive(false); Destroy(g.yard.gameObject); }
        }

        /// <summary>Redraw both views of a garden from its record.</summary>
        public static void Redraw(Garden g)
        {
            if (g == null) return;
            g.signature = SidGardenRules.Signature(g.data); g.rain = Raining;
            if (g.space) g.space.Build();
            if (g.yard) g.yard.Refresh();
        }

        float tick, saveAt; bool savePending;
        void Update()
        {
            if ((tick -= Time.unscaledDeltaTime) <= 0)
            {
                tick = 0.5f;
                bool rain = Raining;
                foreach (var g in gardens.Values)
                {
                    if (g.data == null) continue;
                    int sig = SidGardenRules.Signature(g.data);
                    if (sig != g.signature || rain != g.rain) Redraw(g);
                }
            }
            if (savePending && Time.unscaledTime >= saveAt && SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play)
            { savePending = false; SidGame.I.SaveNow(false); }
        }
        static void SaveSoon() { if (!I) return; I.savePending = true; I.saveAt = Time.unscaledTime + 1.5f; }

        // ------------------------------------------------------------ nights
        /// <summary>The town moved on to a new day (SidWorld.Sleep): solo, your garden grows; online, the host grows every
        /// player's garden and sends the snapshots out.</summary>
        public static void Nights(int nights, bool rain)
        {
            if (nights <= 0) return;
            if (SidOnline.InSession) { SidNetPlayer.GardenNights(nights, rain); return; }
            var g = Own; if (g == null) return;
            SidGardenRules.Night(g.data, nights, rain);
            Redraw(g);
        }

        // ------------------------------------------------------------ using it
        static void Use(SidInteractable t)
        {
            if (!t || string.IsNullOrEmpty(t.id)) return;
            int bar = t.id.LastIndexOf('|'); if (bar <= 0) return;
            var g = ByKey(t.id.Substring(0, bar)); if (g == null) return;
            string what = t.id.Substring(bar + 1);
            if (what == "sign") { SidGardenWindow.Plan(g); return; }
            if (!int.TryParse(what, out int spot) || !SidGardenRules.FindSpot(g.data.level, spot, out var s)) return;
            var p = SidGardenRules.Plant(g.data, spot); if (p == null) return;
            var c = SidGardenRules.Get(p.crop);
            if (c != null && SidGardenRules.Ready(p)) Act(g, SidGardenRules.Act.Harvest, spot, "");
            else if (p.weeds > 0) Act(g, SidGardenRules.Act.Weed, spot, "");
            else if (SidGardenRules.NeedsTrim(p)) Act(g, SidGardenRules.Act.Trim, spot, "");
            else if (c == null) SidGardenWindow.Seeds(g, s);
            else if (SidGardenRules.Thirsty(p, Raining)) Act(g, SidGardenRules.Act.Water, spot, "");
            else if (c.Perennial || c.Tree) SidGardenWindow.Tend(g, s, p);
            else SidHUD.I?.Toast(c.name + " " + (p.growth >= c.nights ? "are" : "is") + " growing nicely: night " + p.growth + " of " + c.nights + ". Watered plants grow each night.", SidUI.Sage, 3.5f);
        }

        /// <summary>Can you do this here?  (A quick answer for your screen; online the host decides.)</summary>
        public static string Refusal(Garden g, SidGardenRules.Act act)
        {
            if (g == null) return "This garden isn't available.";
            if (act == SidGardenRules.Act.Expand && !g.own) return "Only the owner can expand this garden.";
            if (!g.own && SidOnline.InSession && !SidHouseSecurity.Allows(g.SharedId, SidGardenRules.Permission(act)))
                return "The owner hasn't allowed that in their garden.";
            return null;
        }

        /// <summary>Do a gardening action: online through the host (the house's permissions apply), else on your record.
        /// Your bag and purse change once it's done (seeds in, crops out, coins for a bigger garden).</summary>
        public static void Act(Garden g, SidGardenRules.Act act, int spot, string item, Action after = null)
        {
            var why = Refusal(g, act);
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Coral, 4); return; }
            var s = SidSave.State;
            if (act == SidGardenRules.Act.Plant && s.Count(item) <= 0) { SidHUD.I?.Toast("You have no " + SidCatalog.Name(item) + " left.", SidUI.Coral); return; }
            if (act == SidGardenRules.Act.Expand)
            {
                if (g.data.level >= SidGardenRules.MaxLevel) { SidHUD.I?.Toast("Your garden is as big as it can be.", SidUI.Sea); return; }
                int price = SidGardenRules.Levels[g.data.level + 1].price;
                if (s.coins < price) { SidHUD.I?.Toast("Expanding costs " + price + " coins. You have " + s.coins + ".", SidUI.Coral); return; }
            }
            if (SidOnline.InSession && !string.IsNullOrEmpty(g.SharedId) && SidNetPlayer.Local)
            {
                if (SidHouseSecurity.Busy) return;
                SidNetPlayer.Local.GardenAct(SidHouseSecurity.AskResult((ok, result) => { if (ok) Done(g, act, item, result); after?.Invoke(); }), g.SharedId, act, spot, item);
                return;
            }
            if (SidOnline.InSession && !g.own) { SidHUD.I?.Toast("This garden is still connecting. Please try again.", SidUI.Coral); return; }
            why = SidGardenRules.Apply(g.data, act, spot, item, out int amount, out string product);
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Sea, 3); return; }
            Done(g, act, item, amount + "|" + product);
            Redraw(g);
            SaveSoon();
            after?.Invoke();
        }

        /// <summary>The action went through: your bag, purse, a little animation and a note.</summary>
        static void Done(Garden g, SidGardenRules.Act act, string item, string result)
        {
            int amount = 0; string product = "";
            if (!string.IsNullOrEmpty(result))
            {
                var bits = result.Split('|');
                int.TryParse(bits[0], out amount);
                if (bits.Length > 1) product = bits[1];
            }
            var s = SidSave.State; var pl = SidPlayer.I; var hud = SidHUD.I;
            switch (act)
            {
                case SidGardenRules.Act.Plant:
                {
                    var c = SidGardenRules.Get(item);
                    s.Add(item, -1); s.SetFlag("garden_planted");
                    if (pl && pl.body) { pl.body.Kneel(true); if (I) I.StartCoroutine(Unkneel(pl)); }
                    SidAudio.Play("dig", 0.6f);
                    hud?.Toast("Planted " + (c != null ? c.name.ToLowerInvariant() : SidCatalog.Name(item)) + ". Water it each day: it grows every night it has had water.", SidUI.Sage, 4.5f);
                    break;
                }
                case SidGardenRules.Act.Water:
                    pl?.body?.Do(SidCharacter.Action.Interact); SidAudio.Play("water", 0.7f);
                    hud?.Toast("Watered. It'll grow overnight.", SidUI.Sea, 2.5f); break;
                case SidGardenRules.Act.Weed:
                    pl?.body?.Do(SidCharacter.Action.PickUp); SidAudio.Play("pickup", 0.5f);
                    hud?.Toast(amount > 1 ? "Pulled " + amount + " weeds." : "Pulled the weeds.", SidUI.Sage, 2.5f); break;
                case SidGardenRules.Act.Trim:
                    pl?.body?.Do(SidCharacter.Action.Interact); SidAudio.Play("pickup", 0.5f);
                    hud?.Toast("Trimmed the rose bush. It'll flower again.", SidUI.Sage, 3); break;
                case SidGardenRules.Act.Harvest:
                    if (!string.IsNullOrEmpty(product) && amount > 0) s.Add(product, amount);
                    s.SetFlag("garden_harvested");
                    pl?.body?.Do(SidCharacter.Action.PickUp); SidAudio.Play("pickup", 0.7f);
                    hud?.Toast("Harvested " + amount + " × " + SidCatalog.Name(product), SidUI.Gold, 3.5f); break;
                case SidGardenRules.Act.DigUp:
                    SidAudio.Play("dig", 0.6f);
                    hud?.Toast("Dug up the " + (SidGardenRules.Get(product)?.name.ToLowerInvariant() ?? "plant") + ". The spot is free to plant again.", SidUI.Sea, 3.5f); break;
                case SidGardenRules.Act.Expand:
                {
                    s.Spend(amount, "Garden expansion", "Your garden");
                    var L = SidGardenRules.At(g.data.level);
                    SidAudio.Play("chime_soft", 0.7f, true);
                    hud?.Toast("Your garden grew into " + ("AEIOU".IndexOf(L.name[0]) >= 0 ? "an " : "a ") + L.name + " (" + L.w + " × " + L.d + " m): " + SidGardenRules.BedCount(g.data.level) + " beds and "
                        + SidGardenRules.TreeCount(g.data.level) + " tree spots. Your lot outside stays the same size.", SidUI.Gold, 6); break;
                }
                case SidGardenRules.Act.TrimHedges:
                    SidAudio.Play("pickup", 0.5f); hud?.Toast("The hedges are neatly clipped again (in the yard outside too).", SidUI.Sage, 3.5f); break;
                case SidGardenRules.Act.WaterAll:
                    SidAudio.Play("water", 0.7f); hud?.Toast("Watered " + amount + " plant" + (amount == 1 ? "" : "s") + " from the rain barrel.", SidUI.Sea, 3); break;
            }
        }
        static IEnumerator Unkneel(SidPlayer p) { yield return new WaitForSeconds(1.8f); if (p && p.body) p.body.Kneel(false); }

        // ------------------------------------------------------------ checks
        /// <summary>One line per garden, for test logs.</summary>
        public static string Describe()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var g in gardens.Values)
            {
                sb.Append(g.key).Append(" plot=").Append(g.plot?.id).Append(" level=").Append(g.data?.level).Append(" plants=")
                  .Append(g.data?.plants.Count(p => SidGardenRules.Get(p.crop) != null)).Append(" decor=").Append(g.data?.decor.Count)
                  .Append(" shared=").Append(g.SharedId ?? "-").Append(" yard=").Append(g.yard ? (g.yard.hasRoom ? g.yard.width.ToString("0.0") + "x" + g.yard.depth.ToString("0.0") : "none") : "-").Append('\n');
            }
            return sb.ToString();
        }
    }
}
