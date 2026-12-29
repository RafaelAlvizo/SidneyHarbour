using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Pin = SidneyHarbor.Game.SidPinUI.Pin;

namespace SidneyHarbor.Game
{
    /// <summary>Lives on the location HUD. Follow fixed and orbit cameras after they have framed the room.</summary>
    [DefaultExecutionOrder(350)]
    internal sealed class SidLocationPins : MonoBehaviour
    {
        internal readonly List<Pin> pins = new List<Pin>();
        /// <summary>The tutorial: a link among a pin's choices, drawn as a marker of its own under that pin
        /// (SidSlideTour.LinkUnder): "The Victoria Sampler" under the two Stitchery pins that lead to it.</summary>
        readonly Dictionary<Pin, Pin> links = new Dictionary<Pin, Pin>();
        internal IEnumerable<Pin> Links => links.Values.Where(l => l.visible);
        internal Pin Selected { get; private set; }
        internal RectTransform Sheet { get; private set; }
        internal static bool Open => SidLocationHud.I && SidLocationHud.I.Pins && SidLocationHud.I.Pins.Selected != null;
        bool outdoor;
        /// <summary>The pins speak for this thing, so the HUD's older prompt card must not say it again: it has a pin of
        /// its own, or the player is in a room or a home whose pins are up and it is a kind of thing the pins are made
        /// for (doors, seats, counters, furniture: there the pins and the hover bubble are the whole of it).  People, a
        /// job's counter, the tour and the Mystery Club never get pins, so their prompt stays.</summary>
        internal static bool Covers(SidInteractable it)
        {
            var p = SidLocationHud.I ? SidLocationHud.I.Pins : null;
            if (p && it && SidLocationView.CloseUp && Pinned(it.kind)) return true;          // (the pins are only put away for the picture)
            if (!p || !p.built || !p.layer || !p.layer.gameObject.activeInHierarchy || !it) return false;
            foreach (var pin in p.pins) if (pin.data.target == it) return true;
            return !p.outdoor && (p.pins.Count > 0 || SidLocationView.On) && Pinned(it.kind);
        }
        /// <summary>The kinds of thing a room's pins can stand for (SidLocationOptions leaves the others out).</summary>
        static bool Pinned(SidKind k) => k != SidKind.Npc && k != SidKind.Handshake && k != SidKind.Job && k != SidKind.Tutorial && k != SidKind.Mystery;
        RectTransform layer, banner, icon;
        CanvasGroup sheetGroup;
        SidRoom room;
        SidHomeContext home;
        SidLocationView view;
        SidInteractable exit;
        int subroom;
        bool refreshHome;
        float entered, idle, changed, nextScan;
        bool built, intro;
        readonly List<SidInteractable> nearby = new List<SidInteractable>();

        void OnEnable() => SidGame.EscapeHandlers.Add(Escape);
        void OnDisable()
        {
            SidGame.EscapeHandlers.Remove(Escape);
            Close();
            if (layer) layer.gameObject.SetActive(false);
            nextScan = 0;
            refreshHome = home != null;
        }

        bool Escape()
        {
            if (!layer || !layer.gameObject.activeInHierarchy || !SidGame.I || !SidGame.I.CanUseGameplayInput || SidWindows.HasOpen || SidTutorial.Active) return false;
            if (Selected != null) { Close(); return true; }
            if (!room || room != SidRoom.Current || !exit || !exit.target || !exit.isActiveAndEnabled) return false;
            var pl = SidPlayer.I;
            pl.Click.Stop();
            if (pl.IsSeated) pl.Stand();
            SidGame.I.Interact(exit);
            return true;
        }

        internal void Close()
        {
            if (Selected == null) return;
            Selected = null;
            if (Sheet) { Sheet.gameObject.SetActive(false); Destroy(Sheet.gameObject); Sheet = null; }
            changed = idle = Time.unscaledTime;
        }

        void Select(Pin pin)
        {
            if (Selected == pin) { Close(); return; }
            if (!SidGame.I.CanUseGameplayInput || Selected != null || !pin.visible || room != SidRoom.Current || SidTutorial.Active) return;
            SidPlayer.I.Click.Stop();
            // at home a pin with one thing to do does it straight away: no options card to confirm
            if (home != null && pin.data.choices.Length == 1) { changed = idle = Time.unscaledTime; pin.data.choices[0].run(); return; }
            Selected = pin;
            intro = false;
            changed = Time.unscaledTime;
            Sheet = SidPinUI.Sheet(layer, pin.data, Choose, Close);
            sheetGroup = Sheet.gameObject.AddComponent<CanvasGroup>();
            sheetGroup.alpha = 0;
            sheetGroup.blocksRaycasts = false;
        }

        void Choose(int index)
        {
            if (Selected == null || !SidGame.I.CanUseGameplayInput || room != SidRoom.Current || SidTutorial.Active) return;
            var choice = Selected.data.choices[index];
            Close();
            choice.run();
        }

        // The town is continuous. Only consider nearby outdoor activities, and rebuild when the set changes.
        bool Outdoors(Vector3 player)
        {
            if (Selected != null || Time.unscaledTime < nextScan) return false;
            nextScan = Time.unscaledTime + .35f;
            int count = 0; bool dirty = false;
            foreach (var it in SidInteractable.All)
            {
                if (!it || !SidLocationOptions.Outdoor(it) || (it.transform.position - player).sqrMagnitude > 14 * 14 ||
                    !it.Available || SidRoom.Of(it.transform)) continue;
                if (count == nearby.Count) { nearby.Add(it); dirty = true; }
                else if (nearby[count] != it) { nearby[count] = it; dirty = true; }
                count++;
            }
            if (nearby.Count > count) { nearby.RemoveRange(count, nearby.Count - count); dirty = true; }
            return dirty;
        }

        void Build(Camera cam, bool outside)
        {
            Close();
            if (layer) { layer.gameObject.SetActive(false); Destroy(layer.gameObject); }
            layer = SidUI.New("Location pins", transform).Fill();
            layer.SetAsFirstSibling();
            pins.Clear();
            links.Clear();
            built = true;
            outdoor = outside;
            exit = null;
            var store = room ? SidStore.All.FirstOrDefault(s => s && s.room == room) : null;
            var targets = outside ? nearby : room ? room.GetComponentsInChildren<SidInteractable>().ToList()
                : SidInteractable.All.Where(i => i && home.Contains(i.transform.position)).ToList();
            if (!outside)
            {
                // (in a home a thing belongs to the room its furniture stands in, not the one its use spot reaches into)
                targets.RemoveAll(i => !i || SidRoomView.Hidden(home != null ? SidLocationOptions.HomeAnchor(i) : i.transform.position));
                exit = view ? view.exit : targets.FirstOrDefault(i => i.kind == SidKind.Door && !i.interior && i.target && (!store || i.target == store.outside));
            }
            if (SidHouseSecurity.CurrentExit) exit = SidHouseSecurity.CurrentExit;
            var definitions = store ? SidLocationOptions.Reference(store.id, room) : null;
            if (definitions == null)
            {
                var cash = SidJobCashier.I;
                var venue = store && cash ? cash.Get(store.id) : null;
                if (venue != null && !cash.PlayerInside(venue)) venue = null;
                definitions = SidLocationOptions.FromTargets(targets, view, venue);
            }
            foreach (var data in definitions.OrderBy(d => cam.WorldToViewportPoint(d.point).x))
                pins.Add(new Pin(layer, data, Select));
            changed = entered = idle = Time.unscaledTime;
            intro = !outside && pins.Count > 0;
            if (intro)
            {
                banner = SidPinUI.Banner(layer, out icon);
                banner.gameObject.SetActive(false);
            }
        }

        void LateUpdate()
        {
            var pl = SidPlayer.I; var game = SidGame.I;
            var cam = SidCamera.I ? SidCamera.I.cam : null;
            if (!game || !game.Started || !pl || !cam || game.Mode != SidGame.GameMode.Play || !SidPov.Click ||
                SidTutorial.Active || SidSlideTour.HidesPins || SidLocationView.CloseUp || pl.InVehicle || pl.RidingIn || pl.Aboard || SidCamera.CinematicActive)
            {
                Close();
                if (home != null) refreshHome = true;
                if (layer) layer.gameObject.SetActive(false);
                return;
            }

            var current = SidRoom.Current;
            var h = SidHomes.Current;
            if (h != null && h.garden) h = null;
            var rooms = SidRoomView.Of(h);
            int part = rooms ? rooms.Current : -1;
            bool outside = !current && h == null;
            bool scan = outside && Outdoors(pl.transform.position);
            if (refreshHome || !built || current != room || h != home || view != SidLocationView.Active || part != subroom || scan)
            {
                refreshHome = false;
                room = current; home = h; view = SidLocationView.Active; subroom = part;
                Build(cam, outside);
            }
            if (!layer.gameObject.activeSelf) layer.gameObject.SetActive(true);
            if (pins.Count == 0) return;
            bool reduce = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            float now = Time.unscaledTime;
            var half = layer.rect.size * .5f;
            Pin hover = null;
            for (int i = 0; i < pins.Count; i++)
            {
                var pin = pins[i];
                var target = pin.data.target;
                var screen = cam.WorldToScreenPoint(pin.data.point);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out var p);
                pin.visible = screen.z > 0 && Mathf.Abs(p.x) < half.x - 22 && p.y > -half.y + 28 && p.y < half.y - 54 &&
                    (ReferenceEquals(target, null) || target && target.isActiveAndEnabled && !target.occupied && SidLocationOptions.Available(target));
                // (the tutorial's Stitchery slide keeps only the pins Summer talks about)
                if (pin.visible) pin.visible = SidSlideTour.KeepsPin(pin.data) && Place(i, ref p, half.y);
                if (pin == Selected && !pin.visible) Close();
                pin.position = p;
                if (pin.visible && Selected == null && (pin.button.Over || target && view && view.HasMarker(target) && pl.Click.Hover == target))
                    hover = pin;
            }
            if (hover != null || Selected != null) idle = now;
            if (hover != null) hover.rt.SetAsLastSibling();
            for (int i = 0; i < pins.Count; i++)
            {
                var pin = pins[i];
                bool active = pin == Selected, show = Selected == null || active;
                float age = now - changed;
                float delay = outside ? 0 : .3f + i * .12f;
                float t = age - delay;
                float alpha = reduce || active ? (show ? 1 : 0) : show ? Mathf.Clamp01(t / .12f) : 1 - Mathf.Clamp01((age - i * .025f) / .16f);
                if (!pin.visible) alpha = 0;
                pin.group.alpha = alpha;
                pin.group.blocksRaycasts = pin.button.interactable = show && alpha > .8f;
                pin.hover = pin == hover || SidSlideTour.OpensPins;          // (the tutorial shows them open, their names in view)
                pin.Draw(active, reduce ? 1 : Time.unscaledDeltaTime);
                if (alpha <= 0) continue;
                float k = reduce || active ? 1 : show ? Spring(t, 7, 21) : alpha;
                float hop = 0;
                if (!reduce && Selected == null && hover == null)
                {
                    float phase = (now - idle - 2.4f - i * .12f) % 5.2f;
                    if (phase > 0 && phase < .54f)
                        hop = phase < .32f ? 13 * Mathf.Sin(phase * Mathf.PI / .32f) : 5 * Mathf.Sin((phase - .32f) * Mathf.PI / .22f);
                }
                float margin = Mathf.Max(0, half.x - pin.rt.sizeDelta.x * .5f - 6);
                pin.rt.anchoredPosition = new Vector2(Mathf.Clamp(pin.position.x, -margin, margin), pin.position.y + 26 * (1 - k) + hop);
                pin.rt.localScale = Vector3.one * (.3f + .7f * k);
            }
            DrawLinks(reduce);

            if (banner)
            {
                float t = now - entered - (1 + pins.Count * .12f);
                bool visible = intro && t >= 0 && t < 9.3f;
                if (banner.gameObject.activeSelf != visible) banner.gameObject.SetActive(visible);
                if (visible)
                {
                    float k = reduce ? 1 : t < 9 ? Spring(t, 9, 11) : Mathf.Clamp01((9.3f - t) / .3f);
                    banner.anchoredPosition = Vector2.up * (42 - 180 * (1 - k));
                    icon.anchoredPosition = Vector2.up * (-22 + (reduce ? 0 : 2 * Mathf.Sin(t * 3.5f)));
                }
            }
            if (Sheet)
            {
                float t = now - changed - .12f;
                float k = reduce ? 1 : Spring(t, 13, 14);
                Sheet.anchoredPosition = Vector2.up * (45 - 90 * (1 - k));
                Sheet.localScale = Vector3.one * (.94f + .06f * k);
                sheetGroup.alpha = reduce ? 1 : Mathf.Clamp01(t / .16f);
                sheetGroup.blocksRaycasts = sheetGroup.alpha > .8f;
            }
        }

        /// <summary>The tutorial's slide about a shop's links: under each pin that leads to the link Summer names, that
        /// link as a marker of its own, open, moving with its pin.  Only drawn: it cannot be pressed.</summary>
        void DrawLinks(bool reduce)
        {
            foreach (var pin in pins)
            {
                string name = pin.visible && pin.group.alpha > 0 ? SidSlideTour.LinkUnder(pin.data) : null;
                links.TryGetValue(pin, out var link);
                if (name == null) { if (link != null) { link.visible = false; link.group.alpha = 0; } continue; }
                if (link == null) links[pin] = link = new Pin(layer, new SidLocationOptions(pin.data.point, name, name), null);
                link.visible = link.hover = true;
                link.Draw(false, reduce ? 1 : Time.unscaledDeltaTime);
                link.group.alpha = pin.group.alpha;
                link.rt.localScale = pin.rt.localScale;
                link.rt.anchoredPosition = pin.rt.anchoredPosition + Vector2.down * 46 * pin.rt.localScale.y;      // (its top edge over the pin's tail)
                link.position = link.rt.anchoredPosition;
            }
        }

        // Try the actual tip, then the nearest free slot above or below it. Integer steps
        // bound the search even when several cabinets project to the same screen pixel.
        bool Place(int index, ref Vector2 point, float halfHeight)
        {
            for (int step = 0; step <= index * 2; step++)
            {
                int row = (step + 1) / 2;
                float y = point.y + (step % 2 == 0 ? -row : row) * 60;
                if (y < -halfHeight + 28 || y > halfHeight - 54) continue;
                bool clear = true;
                for (int j = 0; j < index; j++)
                {
                    var other = pins[j];
                    if (other.visible && Mathf.Abs(point.x - other.position.x) < 55 && Mathf.Abs(y - other.position.y) < 58)
                    { clear = false; break; }
                }
                if (clear) { point.y = y; return true; }
            }
            return false;
        }

        static float Spring(float seconds, float damping, float frequency)
        {
            if (seconds <= 0) return 0;
            if (seconds > 1) return 1;
            return 1 - Mathf.Exp(-seconds * damping) * (Mathf.Cos(seconds * frequency) + damping / frequency * Mathf.Sin(seconds * frequency));
        }
    }
}
