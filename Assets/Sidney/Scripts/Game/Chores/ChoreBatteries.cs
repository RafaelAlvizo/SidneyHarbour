using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Change Batteries (web ChangeBatteriesGame): the back of a TV remote.  Slide the battery cover down, pull
    /// both dead batteries out into the tray, put the two new ones in matching + and - to the slot marks (click a loose
    /// battery to flip it), then slide the cover back up: the remote powers on.  The cover won't close while a battery is
    /// missing.  The remote, cover, slots and batteries are the web chore's own art; logical space 400 x 300.</summary>
    public sealed class ChoreBatteries : ChoreGame
    {
        const float Travel = 108, OpenAt = 0.35f, CloseAt = 0.5f, BlockedMin = 0.62f, TapSlop = 3;
        static readonly Rect Body = new Rect(24, 40, 352, 108), Compartment = new Rect(206, 52, 152, 84), CoverR = new Rect(200, 48, 164, 92), Tray = new Rect(216, 256, 158, 38);
        static readonly Vector2[] SlotC = { new Vector2(282, 76), new Vector2(282, 112) };
        static readonly Vector2[] DiscardSpots = { new Vector2(256, 273), new Vector2(334, 273) };
        const float SlotW = 130, SlotH = 32, BatW = 118, BatH = 28;

        sealed class Bat { public bool dead; public string status; public int turns; public float tilt; public int slot = -1; public Vector2 pos, home, from; public float t = 1; public RectTransform rt; public float shake; }
        readonly List<Bat> bats = new List<Bat>();
        bool[] slotRight = new bool[2];
        Image[] slotImg = new Image[2];
        string phase = "closed";
        float cover;               // 0 closed .. Travel open
        RectTransform coverRt; Image coverDown, coverUp, ledOn, displayOn, trayImg;
        Bat drag; bool dragCover, moved, blockedOnce; Vector2 downAt, startPos; float startCover;
        string temp; float tempT, missingT;
        int hoverSlot = -1; bool hoverValid;

        public override void Build()
        {
            View(400, 300, ChoreArt.Get("Batteries/table"));
            bool topRight = Random.value < 0.5f;
            bool bottomRight = Random.value < 0.75f ? !topRight : topRight;
            slotRight[0] = topRight; slotRight[1] = bottomRight;
            var needed = new[] { topRight, bottomRight }.OrderBy(b => b).ToArray();
            bool[] fresh;
            do fresh = new[] { Random.value < 0.5f, Random.value < 0.5f }; while (fresh.OrderBy(b => b).SequenceEqual(needed));
            var homes = new List<Vector2> { new Vector2(108 + Rand(-16, 16), 188 + Rand(-6, 8)), new Vector2(116 + Rand(-16, 16), 250 + Rand(-8, 6)) };
            if (Random.value < 0.5f) homes.Reverse();

            trayImg = Art("Batteries/tray", 0.5346f, 0.8461f, 0.4059f, 0.1439f);
            Art("Batteries/remote", 0.0546f, 0.1261f, 0.8909f, 0.3745f);
            Art("Batteries/display-low", 0.1546f, 0.2261f, 0.2109f, 0.1745f);
            displayOn = Art("Batteries/display-on", 0.1546f, 0.2261f, 0.2109f, 0.1745f); displayOn.enabled = false;
            Art("Batteries/led-off", 0.0826f, 0.2834f, 0.0449f, 0.0599f);
            ledOn = Art("Batteries/led-on", 0.0826f, 0.2834f, 0.0449f, 0.0599f); ledOn.enabled = false;
            Art("Batteries/compartment", 0.5096f, 0.1661f, 0.3909f, 0.2945f);
            for (int s = 0; s < 2; s++)
                slotImg[s] = Pic(Scene, ChoreArt.Get(slotRight[s] ? "Batteries/slot-right" : "Batteries/slot-left"), SlotC[s].x, SlotC[s].y, 0.3359f * 400, 0.1212f * 300, 0, null, false, "Slot");
            for (int s = 0; s < 2; s++)
                bats.Add(new Bat { dead = true, status = "seated", turns = slotRight[s] ? 0 : 1, slot = s, pos = SlotC[s], home = SlotC[s] });
            for (int i = 0; i < 2; i++)
                bats.Add(new Bat { dead = false, status = "loose", turns = fresh[i] ? 0 : 1, tilt = Rand(-9, 9), pos = homes[i], home = homes[i] });
            foreach (var b in bats)
            {
                var img = Pic(Scene, ChoreArt.Get(b.dead ? "Batteries/battery-dead" : "Batteries/battery-fresh"), b.pos.x, b.pos.y, 0.3059f * 400, 0.1101f * 300, 0, null, false, b.dead ? "Dead battery" : "New battery");
                var sh = img.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.24f, 0.16f, 0.08f, 0.3f); sh.effectDistance = new Vector2(0, -2);
                b.rt = img.rectTransform;
            }
            coverRt = ArcUI.Box(Scene, "Cover", 0, 0, 0.4209f * 400, 0.3212f * 300);
            coverDown = ArcUI.Img(coverRt, ChoreArt.Get("Batteries/cover-down"), Color.white, 0, 0, 0.4209f * 400, 0.3212f * 300, false);
            coverUp = ArcUI.Img(coverRt, ChoreArt.Get("Batteries/cover-up"), Color.white, 0, 0, 0.4209f * 400, 0.3212f * 300, false);
            Layout();
        }

        Image Art(string path, float x, float y, float w, float h)
        {
            var i = ArcUI.Img(Scene, ChoreArt.Get(path), Color.white, x * 400, y * 300, w * 400, h * 300, false);
            i.name = path.Substring(path.IndexOf('/') + 1);
            return i;
        }

        static bool Right(Bat b) => b.turns % 2 == 0;
        Rect CoverNow => new Rect(CoverR.x, CoverR.y + cover, CoverR.width, CoverR.height);
        bool CoverOpen => cover >= Travel - 0.5f;
        static Rect SlotRect(int s) => new Rect(SlotC[s].x - SlotW / 2, SlotC[s].y - SlotH / 2, SlotW, SlotH);
        static Rect BatRect(Vector2 c) => new Rect(c.x - BatW / 2, c.y - BatH / 2, BatW, BatH);
        static bool Inside(Rect r, Vector2 p, float mx = 0, float my = 0) => p.x >= r.x - mx && p.x <= r.xMax + mx && p.y >= r.y - my && p.y <= r.yMax + my;
        int Occupant(int s) { var b = bats.FirstOrDefault(x => x.status == "seated" && x.slot == s); return b == null ? -1 : bats.IndexOf(b); }

        int SlotUnder(Vector2 p)
        {
            int best = -1; float bd = float.MaxValue;
            for (int s = 0; s < 2; s++)
            {
                if (!Inside(SlotRect(s), p, 20, 12)) continue;
                float d = Vector2.Distance(p, SlotC[s]); if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        void Layout()
        {
            coverRt.anchoredPosition = new Vector2(0.4946f * 400, -(0.1527f * 300 + cover));
            coverDown.enabled = phase == "closed" || phase == "removing" || phase == "installing";
            coverUp.enabled = !coverDown.enabled;
            float pulse = (phase == "closed" || phase == "closing") && !dragCover ? 1 + Mathf.Sin(Time.unscaledTime * 5) * 0.012f : 1;
            coverRt.localScale = Vector3.one * pulse;
            foreach (var b in bats)
            {
                b.rt.anchoredPosition = new Vector2(b.pos.x + (b.shake > 0 ? Mathf.Sin(Time.unscaledTime * 60) * 2 : 0), -b.pos.y);
                b.rt.localRotation = Quaternion.Euler(0, 0, -(b.turns * 180 + (b.status == "loose" ? b.tilt : 0)));
                b.rt.localScale = Vector3.one * (drag == b ? 1.08f : 1);
            }
            for (int s = 0; s < 2; s++)
            {
                Color c = Color.white;
                if (hoverSlot == s) c = hoverValid ? new Color(0.75f, 1, 0.78f) : new Color(1, 0.7f, 0.68f);
                if (missingT > 0 && phase == "installing" && Occupant(s) < 0) c = Color.Lerp(Color.white, ArcUI.Warn, (Mathf.Sin(Time.unscaledTime * 14) + 1) / 2);
                slotImg[s].color = c;
            }
            trayImg.color = drag != null && drag.dead && !Inside(Compartment, drag.pos) ? new Color(1, 0.95f, 0.7f) : Color.white;
            if (drag != null) drag.rt.SetAsLastSibling();
            coverRt.SetAsLastSibling();
            if (drag != null && !drag.dead) drag.rt.SetAsLastSibling();
        }

        protected override void OnDown(Vector2 p)
        {
            if (phase == "powered" || drag != null || dragCover) return;
            downAt = p; moved = false;
            if (Inside(CoverNow, p))
            {
                // the cover sits on top of the compartment while it's not fully open
                if (!CoverOpen || !bats.Any(b => b.status != "discarded" && Inside(BatRect(b.pos), p) && (b.dead ? phase == "removing" : b.status == "loose")))
                { dragCover = true; startCover = cover; blockedOnce = false; return; }
            }
            for (int i = bats.Count - 1; i >= 0; i--)
            {
                var b = bats[i];
                if (b.status == "discarded" || !Inside(BatRect(b.pos), p, 4, 6)) continue;
                if (!b.dead && b.status == "seated") continue;
                if (b.dead && (phase != "removing" || !CoverOpen)) continue;
                drag = b; startPos = b.pos; b.t = 1;
                Sfx("pickup", 0.4f);
                return;
            }
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (dragCover) { CoverMove(p); return; }
            if (drag == null) return;
            if (!moved && Vector2.Distance(p, downAt) < TapSlop) return;
            moved = true;
            drag.pos = new Vector2(Mathf.Clamp(startPos.x + p.x - downAt.x, 8, 392), Mathf.Clamp(startPos.y + p.y - downAt.y, 8, 292));
            if (!drag.dead)
            {
                int s = CoverOpen && phase != "closed" ? SlotUnder(drag.pos) : -1;
                hoverSlot = s >= 0 && Occupant(s) < 0 ? s : -1;
                hoverValid = hoverSlot >= 0 && phase == "installing" && Right(drag) == slotRight[hoverSlot];
            }
        }

        void CoverMove(Vector2 p)
        {
            float offset = Mathf.Clamp(startCover + (p.y - downAt.y), 0, Travel);
            if (phase == "closed")
            {
                if (offset >= Travel * OpenAt) { dragCover = false; cover = Travel; phase = "removing"; Sfx("paper", 0.6f); UpdateHint(); return; }
            }
            else if (phase == "closing")
            {
                if (offset <= Travel * CloseAt) { dragCover = false; PowerOn(); return; }
            }
            else if (offset < Travel * BlockedMin)
            {
                offset = Travel * BlockedMin;
                if (!blockedOnce)
                {
                    blockedOnce = true; missingT = 1;
                    Flash(phase == "removing" ? "Take the dead batteries out and put new ones in first." : "Both new batteries need to be in before the cover closes.");
                    Sfx("ui_error", 0.5f);
                }
            }
            cover = offset;
        }

        protected override void OnUp(Vector2 p)
        {
            if (dragCover)
            {
                dragCover = false;
                cover = phase == "closed" ? 0 : Travel;
                if (phase == "closed" && Vector2.Distance(p, downAt) < 7) Flash("Drag the cover downward to slide it open.");
                return;
            }
            if (drag == null) return;
            var b = drag; drag = null; hoverSlot = -1;
            if (!moved)
            {
                if (!b.dead && b.status == "loose") { b.turns++; Sfx("tick", 0.6f); }
                return;
            }
            if (b.dead) DropDead(b); else DropFresh(b);
        }

        void Return(Bat b) { b.from = b.pos; b.t = 0; }

        void DropDead(Bat b)
        {
            if (Inside(Compartment, b.pos)) { b.home = SlotC[b.slot]; Return(b); return; }
            int removed = bats.Count(x => x.dead && x.status == "discarded");
            b.status = "discarded"; b.slot = -1; b.home = DiscardSpots[removed % 2]; b.tilt = removed > 0 ? 6 : -5; Return(b);
            Sfx("place", 0.6f);
            if (removed + 1 >= 2) { phase = "installing"; temp = null; }
            UpdateHint();
        }

        void Reject(Bat b, int slot, string msg, bool orient)
        {
            Return(b); b.shake = 0.5f;
            if (slot >= 0) { hoverSlot = slot; hoverValid = false; Later(0.52f, () => hoverSlot = -1); }
            Flash(msg); Sfx("ui_error", orient ? 0.6f : 0.4f);
        }

        void DropFresh(Bat b)
        {
            int s = CoverOpen && phase != "closed" ? SlotUnder(b.pos) : -1;
            if (s >= 0)
            {
                if (phase == "removing") { Reject(b, s, "Take both dead batteries out first.", false); return; }
                if (Occupant(s) >= 0) { Reject(b, s, "That slot is already full.", false); return; }
                if (Right(b) != slotRight[s]) { Reject(b, s, "Wrong way round! Click the battery to flip it.", true); return; }
                b.status = "seated"; b.slot = s; b.home = SlotC[s]; b.tilt = 0; Return(b);
                Sfx("place", 0.8f); Sparkles(SlotC[s].x, SlotC[s].y, 30, 4, 8);
                if (bats.Count(x => !x.dead && x.status == "seated") >= 2) { phase = "closing"; temp = null; }
                UpdateHint();
                return;
            }
            var r = BatRect(b.pos);
            bool blocked = r.Overlaps(Body) || r.Overlaps(Tray) || r.Overlaps(CoverNow) || bats.Any(x => x != b && x.status == "loose" && r.Overlaps(BatRect(x.pos)));
            if (blocked) Return(b);
            else { b.pos = new Vector2(Mathf.Clamp(b.pos.x, 62, 338), Mathf.Clamp(b.pos.y, 18, 284)); b.home = b.pos; }
        }

        void PowerOn()
        {
            cover = 0; phase = "powered";
            Sfx("paper", 0.6f);
            Later(0.18f, () => { Sfx("ui_chime", 0.7f); displayOn.enabled = true; ledOn.enabled = true; Sparkles(105, 92, 50, 6); });
            UpdateHint();
            Later(1.3f, Complete);
        }

        void Flash(string text) { temp = text; tempT = 1.8f; UpdateHint(); }

        void UpdateHint()
        {
            int removed = bats.Count(x => x.dead && x.status == "discarded");
            string step = phase == "closed" ? "1" : phase == "removing" ? "2" : phase == "installing" ? "3" : phase == "closing" ? "4" : "OK";
            string h = phase == "closed" ? "Slide the battery cover down to open it."
                : phase == "removing" ? "Pull both dead batteries out of the remote (" + removed + "/2)."
                : phase == "installing" ? "Match + and - to the slot marks. Click a battery to flip it."
                : phase == "closing" ? "Slide the cover back up to close it." : "The remote has power again!";
            Step(step); Hint(temp ?? h);
            Meter(phase == "closed" ? 0 : phase == "removing" ? 0.2f + removed * 0.1f : phase == "installing" ? 0.45f + bats.Count(x => !x.dead && x.status == "seated") * 0.15f : phase == "closing" ? 0.85f : 1);
        }

        protected override void Tick(float dt)
        {
            if (tempT > 0) { tempT -= dt; if (tempT <= 0) { temp = null; UpdateHint(); } }
            missingT -= dt;
            foreach (var b in bats)
            {
                b.shake -= dt;
                if (b.t < 1 && b != drag) { b.t = Mathf.Min(1, b.t + dt / 0.25f); b.pos = Vector2.Lerp(b.from, b.home, 1 - Mathf.Pow(1 - b.t, 3)); }
            }
            Layout();
            if (Time.frameCount % 30 == 0 && temp == null) UpdateHint();
        }

        public override string AutoPlay()
        {
            phase = "removing"; cover = Travel;
            foreach (var b in bats.Where(x => x.dead).ToList()) { b.pos = new Vector2(120, 200); DropDead(b); }
            foreach (var b in bats.Where(x => !x.dead).ToList())
            {
                int s = Occupant(0) < 0 ? 0 : 1;
                b.turns = slotRight[s] ? 0 : 1; b.pos = SlotC[s]; DropFresh(b);
            }
            PowerOn();
            return "swapped both batteries";
        }
    }
}
