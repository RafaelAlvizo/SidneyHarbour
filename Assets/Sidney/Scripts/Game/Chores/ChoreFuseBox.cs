using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Fuse Box (web FuseBoxGame): the house breaker panel with six circuits, one (sometimes two) of them
    /// tripped half-way.  Drag a tripped breaker fully down to OFF, then back up to ON to reset it; a healthy one pulled
    /// down just has to go back up.  Done when every breaker is on and every fault was reset.  The panel, switches and
    /// room icons are the web chore's own art; logical space 1146 x 642 (the web scene as captured).</summary>
    public sealed class ChoreFuseBox : ChoreGame
    {
        const float SW = 1146, SH = 642, OffAt = 0.78f, OnAt = 0.22f, TravelFrac = 74f / 642;
        static readonly (string id, string label)[] Circuits = { ("bedroom", "Bedroom"), ("kitchen", "Kitchen"), ("bathroom", "Bathroom"), ("living-room", "Living room"), ("garage", "Garage"), ("appliances", "Appliances") };
        // the six columns (fractions of the scene, from the captured web layout)
        static readonly float[] ColX = { 0.0897f, 0.2276f, 0.3654f, 0.5033f, 0.6412f, 0.7791f };
        const float ColW = 0.1312f, TrackY = 0.4656f, TrackH = 0.2305f, SwitchW = 0.0723f, SwitchH = 0.1053f;

        sealed class Circuit { public string id, label; public string state; public bool wasTripped, reset; public float pos; public RectTransform sw; public Image iconOn, iconOff, led; public Text stateT; public float pulse, hint; public RectTransform hintArrow; }
        readonly List<Circuit> circuits = new List<Circuit>();
        readonly HashSet<string> armed = new HashSet<string>();
        Circuit drag; float dragStartY, dragStartPos;
        bool complete;
        Text statusT; Image statusLed;

        static float StatePos(string s) => s == "on" ? 0 : s == "tripped" ? 0.5f : 1;

        public override void Build()
        {
            View(SW, SH, ChoreArt.Get("Fuse/scene"));
            var order = Circuits.ToList(); Shuffle(order);
            var tripIds = Circuits.Select(c => c.id).ToList(); Shuffle(tripIds);
            int tripped = Random.value < 0.25f ? 2 : 1;
            var trip = new HashSet<string>(tripIds.Take(tripped));
            // header: the panel's status light and words
            statusLed = Pic(Scene, ChoreArt.Disc(), 0.1052f * SW + 10, 0.1518f * SH + 0.0245f * SH, 14, 14, 0, ArcUI.Bad, false, "Status light");
            statusT = ArcUI.Txt(Scene, "CIRCUIT FAULT", 22, ArcUI.Display, SidUI.Hex("#F6E7C8"), TextAnchor.MiddleLeft, 0.1052f * SW + 26, 0.1518f * SH, 300, 0.0491f * SH, "Status");
            for (int i = 0; i < 6; i++)
            {
                var (id, label) = order[i];
                var c = new Circuit { id = id, label = label, state = trip.Contains(id) ? "tripped" : "on", wasTripped = trip.Contains(id) };
                c.pos = StatePos(c.state);
                float cx = (ColX[i] + ColW / 2) * SW;
                c.iconOff = Pic(Scene, ChoreArt.Get("Fuse/icon-" + id + "-off"), cx, (0.2598f + 0.0476f) * SH, 0.0533f * SW, 0.0951f * SH, 0, null, false, "Icon " + id);
                c.iconOn = Pic(Scene, ChoreArt.Get("Fuse/icon-" + id + "-on"), cx, (0.2598f + 0.0476f) * SH, 0.0533f * SW, 0.0951f * SH, 0, null, false, "Icon on " + id);
                Label(Scene, label, 15, SidUI.Hex("#2C2A28"), cx, (0.3679f + 0.0132f) * SH, ColW * SW, 20, ArcUI.Heavy);
                c.led = Pic(Scene, ChoreArt.Disc(), cx - 30, (0.7689f + 0.012f) * SH, 9, 9, 0, ArcUI.Good, false, "Light");
                c.stateT = ArcUI.Txt(Scene, "ON", 11, ArcUI.Heavy, SidUI.Hex("#2C2A28"), TextAnchor.MiddleLeft, cx - 22, 0.7689f * SH, 80, 0.0241f * SH, "State");
                var swi = Pic(Scene, ChoreArt.Get("Fuse/switch"), cx, 0, SwitchW * SW, SwitchH * SH, 0, null, false, "Switch " + id);
                c.sw = swi.rectTransform;
                var arrow = ArcUI.Panel(Scene, ArcUI.Warn, 0, 0, 30, 30, SidUI.Circle, "Down hint");
                ArcUI.Icon(arrow.transform, "down", Color.white, 15, 15, 20);
                arrow.rectTransform.CC(cx + 0.045f * SW, (TrackY + TrackH * 0.75f) * SH, 30, 30);
                arrow.gameObject.SetActive(false); c.hintArrow = arrow.rectTransform;
                circuits.Add(c);
                Refresh(c);
            }
            Step("!"); Meter(0);
            UpdateStatus();
        }

        float SwitchCenterY(float pos) => (TrackY + TrackH * (0.16f + 0.6f * pos) + 0.004f) * SH;

        void Refresh(Circuit c)
        {
            float pos = drag == c ? c.pos : StatePos(c.state);
            var p = c.sw.anchoredPosition; c.sw.anchoredPosition = new Vector2(p.x, -SwitchCenterY(pos));
            bool on = c.state == "on";
            c.iconOn.enabled = on;
            c.led.color = c.state == "on" ? SidUI.Hex("#7ED68B") : c.state == "tripped" ? SidUI.Hex("#E2655A") : SidUI.Hex("#8C8A86");
            c.stateT.text = c.state == "on" ? "ON" : c.state == "off" ? "OFF" : "TRIPPED";
        }

        protected override void OnDown(Vector2 p)
        {
            if (complete || drag != null) return;
            foreach (var c in circuits)
            {
                var sp = new Vector2(c.sw.anchoredPosition.x, -c.sw.anchoredPosition.y);
                if (Mathf.Abs(p.x - sp.x) < SwitchW * SW * 0.6f && Mathf.Abs(p.y - sp.y) < SwitchH * SH * 0.6f)
                {
                    drag = c; dragStartY = p.y; dragStartPos = StatePos(c.state); c.pos = dragStartPos;
                    c.sw.localScale = Vector3.one * 1.05f;
                    return;
                }
            }
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (drag == null) return;
            float pos = Mathf.Clamp01(dragStartPos + (p.y - dragStartY) / (TravelFrac * SH));
            if (drag.state == "tripped" && pos < 0.34f) pos = 0.34f;
            drag.pos = pos;
            Refresh(drag);
        }

        protected override void OnUp(Vector2 p)
        {
            if (drag == null) return;
            var c = drag; drag = null;
            c.sw.localScale = Vector3.one;
            string next = c.state; bool restored = false;
            if (c.state == "tripped")
            {
                if (c.pos >= OffAt) { next = "off"; armed.Add(c.id); Sfx("tick", 0.6f); }
                else if (c.pos < 0.5f - 0.08f) { c.hint = 0.9f; Sfx("ui_error", 0.35f); }
            }
            else if (c.state == "on") { if (c.pos >= OffAt) { next = "off"; Sfx("tick", 0.6f); } }
            else if (c.pos <= OnAt)
            {
                next = "on"; restored = c.wasTripped && armed.Contains(c.id); Sfx("tick", 0.6f);
                if (restored) { c.pulse = 0.65f; Sparkles((c.sw.anchoredPosition.x), -c.sw.anchoredPosition.y, 40, 5); Sfx("chime_soft", 0.5f); }
            }
            c.state = next; c.reset |= restored;
            Refresh(c);
            UpdateStatus();
            bool allOn = circuits.All(x => x.state == "on"), faultsReset = circuits.Where(x => x.wasTripped).All(x => x.reset);
            if (allOn && faultsReset && !complete)
            {
                complete = true;
                statusT.text = "HOUSE POWER ON"; statusLed.color = SidUI.Hex("#7ED68B");
                Sfx("success", 0.6f);
                Step("OK"); Meter(1);
                var glow = Pic(Scene, ChoreArt.Blob(0.1f), SW / 2, SH / 2, SW * 0.9f, SH * 0.8f, 0, new Color(1, 0.95f, 0.6f, 0.25f), false, "Glow");
                ArcFx.Pop(glow, 0.5f); ArcFx.Life(glow, 1.4f, 0.8f);
                Later(0.9f, Complete);
            }
        }

        void UpdateStatus()
        {
            int faultsLeft = circuits.Count(c => c.wasTripped && !c.reset), accidental = circuits.Count(c => !c.wasTripped && c.state == "off");
            Hint(complete ? "Power restored! All circuits are healthy."
                : accidental > 0 ? "Slide the switched-off breaker back up."
                : faultsLeft > 0 ? "Find the tripped breaker. Slide it fully down, then back up."
                : "Return every breaker to ON.");
            int total = circuits.Count(c => c.wasTripped);
            Meter(complete ? 1 : (total - faultsLeft) / (float)(total + 1));
            Badge((total - faultsLeft) + "/" + total + " reset");
        }

        protected override void Tick(float dt)
        {
            float now = Time.unscaledTime;
            foreach (var c in circuits)
            {
                c.hint -= dt; c.pulse -= dt;
                c.hintArrow.gameObject.SetActive(c.hint > 0);
                if (c.hint > 0) c.hintArrow.anchoredPosition = new Vector2(c.hintArrow.anchoredPosition.x, -((TrackY + TrackH * 0.75f) * SH + Mathf.Sin(now * 12) * 4));
                c.led.rectTransform.localScale = Vector3.one * (c.pulse > 0 ? 1.6f : c.state == "tripped" ? 1 + Mathf.Sin(now * 6) * 0.15f : 1);
                if (drag != c) Refresh(c);
            }
            if (!complete) statusLed.color = Color.Lerp(SidUI.Hex("#E2655A"), SidUI.Hex("#7A2E28"), (Mathf.Sin(now * 5) + 1) / 2);
        }

        public override string AutoPlay()
        {
            foreach (var c in circuits)
            {
                if (c.state == "tripped") { drag = c; dragStartPos = c.pos = 1; OnUp(Vector2.zero); }
                if (c.state == "off") { drag = c; dragStartPos = c.pos = 0; OnUp(Vector2.zero); }
            }
            return "reset " + circuits.Count(c => c.wasTripped) + " breaker(s)";
        }
    }
}
