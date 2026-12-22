using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Reset Wi-Fi Router (web ResetWifiGame): the internet is down because one cable (Internet, LAN 1 or LAN 2)
    /// has come loose.  Switch the router off, drag the loose cable into its empty port, switch it back on, then wait while
    /// it starts up: the Wi-Fi light comes on after 15 s, the internet light turns amber at 30 s, and like a real router it
    /// is back online after two minutes.  Switching on before the repair just brings the error lights back.  The router
    /// art is the web chore's own; logical space 1100 x 825 (the web scene).  SH-068: once it is starting up the player can
    /// leave it running (like the washer); the start time is saved, and back at the board the note counts down and
    /// "Collect" finishes the chore when the router is online.</summary>
    public sealed class ChoreWifi : ChoreGame
    {
        const float SW = 1100, SH = 825, BootWifi = 15, BootAmber = 30;
        public const float BootOnline = 120;
        static readonly (string id, string kind, string label, float x, float y)[] Ports = { ("power", "power", "Power", 24, 60), ("wan", "internet", "Internet", 41, 60), ("lan1", "lan", "LAN 1", 55, 60), ("lan2", "lan", "LAN 2", 69, 60) };
        static readonly Dictionary<string, Color> PortColor = new Dictionary<string, Color> { { "power", SidUI.Hex("#4a4f57") }, { "internet", SidUI.Hex("#f2b441") }, { "lan", SidUI.Hex("#5b9bd5") } };
        static readonly Vector2 Anchor = new Vector2(92, 106), Rest = new Vector2(86, 84);
        // the port labels (captured from the web scene; they sit over the plugs)
        static readonly float[] LabelX = { 0.2103f, 0.3747f, 0.5221f, 0.6613f }, LabelW = { 0.0593f, 0.0706f, 0.0559f, 0.0574f };
        const float LabelY = 0.6335f, LabelH = 0.032f;

        string phase = "fault";      // fault | poweredOff | cableConnected | booting | online
        int loose; bool triedEarly;
        float bootT, powerHint, wrongT; int wrongPort = -1;
        long bootUtc;            // real time the router was switched back on (it keeps starting up while the player is away)
        Vector2 cable = Rest; bool dragging; Vector2 dragStart, dragStartPos; Vector2 tweenFrom, tweenTo; float tweenT = 1, tweenDur;
        Image swOn, swOff, wifiOff, wifiFault, wifiOnline;
        readonly Image[] leds = new Image[3];
        RectTransform cableLayer, looseLayer, connector, bubble, target;
        Image connectorImg, pluggedPlug;
        readonly List<Image> looseSegs = new List<Image>();
        readonly List<Image> labels = new List<Image>();

        static Vector2 P(float xPct, float yPct) => new Vector2(xPct / 100 * SW, yPct / 100 * SH);

        public override void Build()
        {
            View(SW, SH, ChoreArt.Get("Wifi/scene"));
            loose = 1 + Random.Range(0, 3);
            // a router left starting up carries on where it is now
            bool resumed = SidChores.WifiStartedUtc > 0;
            if (resumed)
            {
                loose = Mathf.Clamp(SidChores.WifiPort, 1, 3);
                phase = "booting"; bootUtc = SidChores.WifiStartedUtc;
                bootT = (float)((System.DateTime.UtcNow.Ticks - bootUtc) / (double)System.TimeSpan.TicksPerSecond);
                cable = new Vector2(Ports[loose].x, Ports[loose].y);
            }
            cableLayer = ArcUI.Box(Scene, "Cables", 0, 0, SW, SH);
            // the cables that stay plugged in, and their plugs
            for (int i = 0; i < Ports.Length; i++)
            {
                if (i == loose) continue;
                var pt = Ports[i];
                Curve(cableLayer, P(pt.x, pt.y + 3), P(pt.x, pt.y + 22), P(pt.x - 4, pt.y + 28), P(pt.x - 6, 104), PortColor[pt.kind], null);
            }
            for (int i = 0; i < Ports.Length; i++)
            {
                if (i == loose) continue;
                var pt = Ports[i];
                Pic(Scene, ChoreArt.Get("Wifi/plug-" + pt.kind), pt.x / 100 * SW, (0.5717f + 0.03925f) * SH, 0.0614f * SW, 0.0785f * SH, 0, null, false, "Plug " + pt.id);
            }
            for (int i = 0; i < Ports.Length; i++)
            {
                var pt = Ports[i];
                labels.Add(Pic(Scene, ChoreArt.Get("Wifi/label-" + pt.id), (LabelX[i] + LabelW[i] / 2) * SW, (LabelY + LabelH / 2) * SH, LabelW[i] * SW, LabelH * SH, 0, null, false, "Label " + pt.id));
            }
            var lp = Ports[loose];
            target = Pic(Scene, ChoreArt.Ring(0.12f), lp.x / 100 * SW, lp.y / 100 * SH, 0.085f * SW, 0.085f * SW, 0, new Color(1, 0.85f, 0.4f, 0.9f), false, "Target").rectTransform;
            pluggedPlug = Pic(Scene, ChoreArt.Get("Wifi/plug-" + lp.kind), lp.x / 100 * SW, (0.5717f + 0.03925f) * SH, 0.0614f * SW, 0.0785f * SH, 0, null, false, "Fixed plug");
            pluggedPlug.enabled = false;

            float[] ledX = { 0.2191f, 0.3191f, 0.4191f };
            for (int i = 0; i < 3; i++) leds[i] = Pic(Scene, ChoreArt.Disc(), (ledX[i] + 0.0109f) * SW, (0.3814f + 0.0145f) * SH, 0.0218f * SW, 0.0218f * SW, 0, Color.gray, false, "Light");
            Vector2 sc = new Vector2((0.5915f + 0.0985f) * SW, (0.3515f + 0.04845f) * SH), sz = new Vector2(0.197f * SW, 0.0969f * SH);
            swOn = Pic(Scene, ChoreArt.Get("Wifi/switch-on"), sc.x, sc.y, sz.x, sz.y, 0, null, false, "Switch on");
            swOff = Pic(Scene, ChoreArt.Get("Wifi/switch-off"), sc.x, sc.y, sz.x, sz.y, 0, null, false, "Switch off");
            bubble = ArcUI.Panel(Scene, SidUI.Hex("#3d3229"), 0, 0, 170, 36, SidUI.Pill, "Bubble").rectTransform;
            ArcUI.Txt(bubble, "Turn off first", 17, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 170, 36);
            bubble.CC(sc.x, sc.y - 64, 170, 36); bubble.gameObject.SetActive(false);
            wifiOff = Pic(Scene, ChoreArt.Get("Wifi/wifi-off"), (0.4429f + 0.0571f) * SW, (0.0824f + 0.0676f) * SH, 0.1142f * SW, 0.1352f * SH, 0, null, false, "Wifi off");
            wifiFault = Pic(Scene, ChoreArt.Get("Wifi/wifi-fault"), (0.4429f + 0.0591f) * SW, (0.0824f + 0.0676f) * SH, 0.1182f * SW, 0.1352f * SH, 0, null, false, "Wifi fault");
            wifiOnline = Pic(Scene, ChoreArt.Get("Wifi/wifi-online"), (0.4429f + 0.0571f) * SW, (0.0824f + 0.0676f) * SH, 0.1142f * SW, 0.1352f * SH, 0, null, false, "Wifi online");

            looseLayer = ArcUI.Box(Scene, "Loose cable", 0, 0, SW, SH);
            connector = ArcUI.Box(Scene, "Connector", 0, 0, 0.1131f * SW, 0.1511f * SH);
            connectorImg = ArcUI.Img(connector, ChoreArt.Get("Wifi/connector-" + (lp.kind == "internet" ? "internet" : "lan")), Color.white, 0, 0, 0.1131f * SW, 0.1511f * SH, false);
            Refresh();
        }

        /// <summary>A thick round-capped cable along a cubic curve, made of short overlapping pieces.</summary>
        void Curve(RectTransform parent, Vector2 a, Vector2 c1, Vector2 c2, Vector2 b, Color col, List<Image> reuse)
        {
            const int N = 28;
            float w = 0.019f * SW;
            Vector2 prev = a;
            for (int i = 1; i <= N; i++)
            {
                float t = i / (float)N, u = 1 - t;
                var q = u * u * u * a + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * b;
                var mid = (prev + q) / 2; float len = Vector2.Distance(prev, q) + w;
                Image seg;
                if (reuse != null && i - 1 < reuse.Count) seg = reuse[i - 1];
                else
                {
                    seg = ArcUI.Img(parent, SidUI.Pill, col, 0, 0, len, w, false); seg.type = Image.Type.Sliced; seg.name = "Cable";
                    reuse?.Add(seg);
                }
                seg.color = col;
                seg.rectTransform.CC(mid.x, mid.y, len, w);
                seg.rectTransform.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(q.y - prev.y, q.x - prev.x) * Mathf.Rad2Deg);
                prev = q;
            }
        }

        bool Plugged => phase == "cableConnected" || phase == "booting" || phase == "online";

        void Refresh()
        {
            bool powered = phase == "fault" || phase == "booting" || phase == "online";
            swOn.enabled = powered; swOff.enabled = !powered;
            wifiOnline.enabled = phase == "online"; wifiFault.enabled = powered && phase != "online"; wifiOff.enabled = !powered;
            Color off = SidUI.Hex("#c9ced6"), red = SidUI.Hex("#e25b4b"), amber = SidUI.Hex("#f2b441"), green = SidUI.Hex("#56c26a");
            Color[] c;
            if (phase == "fault") c = new[] { green, green, red };
            else if (phase == "booting") c = new[] { green, bootT >= BootWifi ? green : off, bootT >= BootAmber ? amber : off };
            else if (phase == "online") c = new[] { green, green, green };
            else c = new[] { off, off, off };
            for (int i = 0; i < 3; i++) leds[i].color = c[i];
            var lp = Ports[loose];
            pluggedPlug.enabled = Plugged;
            connector.gameObject.SetActive(!Plugged);
            var end = Plugged ? P(lp.x, lp.y + 3) : cable / 100 * new Vector2(SW, SH);
            var cv = cable;
            Curve(looseLayer, P(Anchor.x, Anchor.y), P(Anchor.x, Anchor.y - 14), Plugged ? P(lp.x, lp.y + 22) : P(cv.x, cv.y + 20), end, PortColor[lp.kind], looseSegs);
            connector.CC(cv.x / 100 * SW, cv.y / 100 * SH, 0.1131f * SW, 0.1511f * SH);
            connector.localScale = Vector3.one * (dragging ? 1.1f : 1);
            connectorImg.color = phase == "fault" ? new Color(1, 1, 1, 0.9f) : Color.white;
            target.gameObject.SetActive(phase == "poweredOff");
            pluggedPlug.transform.SetAsLastSibling();
            foreach (var l in labels) l.transform.SetAsLastSibling();
            looseLayer.SetAsLastSibling(); connector.SetAsLastSibling();

            string step, hint;
            switch (phase)
            {
                case "fault": step = "1"; hint = triedEarly ? "Still no internet. Switch it off and fix the cable first." : "The internet is down. Switch the router off first."; break;
                case "poweredOff": step = "2"; hint = "Drag the loose cable into its empty port."; break;
                case "cableConnected": step = "3"; hint = "Cable fixed! Switch the router back on."; break;
                case "booting":
                {
                    step = "3"; int left = Mathf.Max(0, Mathf.CeilToInt(BootOnline - bootT));
                    hint = (bootT >= BootAmber ? "Reconnecting to the internet" : "Starting up") + "... " + left / 60 + ":" + (left % 60).ToString("00")
                        + "  ·  you can leave it running and collect later";
                    break;
                }
                default: step = "OK"; hint = "Back online!"; break;
            }
            Step(step); Hint(hint);
            Meter(phase == "fault" ? 0 : phase == "poweredOff" ? 0.25f : phase == "cableConnected" ? 0.5f : phase == "booting" ? 0.5f + 0.5f * bootT / BootOnline : 1);
        }

        bool OnSwitch(Vector2 p) => new Rect(0.5915f * SW, 0.3515f * SH, 0.197f * SW, 0.0969f * SH).Contains(p);

        protected override void OnDown(Vector2 p)
        {
            if (OnSwitch(p)) { TogglePower(); return; }
            var cv = cable / 100 * new Vector2(SW, SH);
            if (!Plugged && Vector2.Distance(p, cv) < 70)
            {
                if (phase == "fault") { powerHint = 1.4f; Sfx("ui_error", 0.4f); return; }
                if (phase != "poweredOff") return;
                dragging = true; tweenT = 1; dragStart = p; dragStartPos = cable; Sfx("pickup", 0.5f);
            }
        }

        protected override void OnHold(Vector2 p, Vector2 delta, float dt)
        {
            if (!dragging) return;
            var d = (p - dragStart) / new Vector2(SW, SH) * 100;
            cable = new Vector2(Mathf.Clamp(dragStartPos.x + d.x, 3, 97), Mathf.Clamp(dragStartPos.y + d.y, 4, 96));
            Refresh();
        }

        protected override void OnUp(Vector2 p)
        {
            if (!dragging) return;
            dragging = false;
            // which socket is under the plug (within 1.4 socket widths)
            int hit = -1; float best = float.MaxValue;
            var cp = cable / 100 * new Vector2(SW, SH);
            for (int i = 0; i < Ports.Length; i++)
            {
                float d = Vector2.Distance(cp, P(Ports[i].x, Ports[i].y));
                if (d <= 0.0616f * SW * 1.4f && d < best) { best = d; hit = i; }
            }
            if (phase == "poweredOff" && hit == loose)
            {
                phase = "cableConnected"; Tween(new Vector2(Ports[loose].x, Ports[loose].y), 0.13f);
                Sfx("place", 0.8f); Sparkles(Ports[loose].x / 100 * SW, Ports[loose].y / 100 * SH, 40, 5);
                Refresh(); return;
            }
            if (hit >= 0) { wrongPort = hit; wrongT = 0.4f; Sfx("ui_error", 0.5f); }
            Tween(Rest, 0.28f);
        }

        void Tween(Vector2 to, float dur) { tweenFrom = cable; tweenTo = to; tweenT = 0; tweenDur = dur; }

        void TogglePower()
        {
            switch (phase)
            {
                case "fault": phase = "poweredOff"; powerHint = 0; Sfx("tick", 0.7f); break;
                case "poweredOff": phase = "fault"; triedEarly = true; Sfx("tick", 0.7f); Sfx("ui_error", 0.5f); break;
                case "cableConnected": phase = "booting"; bootT = 0; bootUtc = System.DateTime.UtcNow.Ticks; Sfx("tick", 0.7f); break;
                default: return;
            }
            Refresh();
        }

        protected override void Tick(float dt)
        {
            if (tweenT < 1)
            {
                tweenT = Mathf.Min(1, tweenT + dt / tweenDur);
                float e = 1 - Mathf.Pow(1 - tweenT, 3);
                cable = Vector2.Lerp(tweenFrom, tweenTo, e);
                Refresh();
            }
            if (phase == "booting")
            {
                float before = bootT; bootT = (float)((System.DateTime.UtcNow.Ticks - bootUtc) / (double)System.TimeSpan.TicksPerSecond);
                if (before < BootWifi && bootT >= BootWifi) Sfx("ui_chime", 0.5f);
                if (before < BootAmber && bootT >= BootAmber) Sfx("ui_chime", 0.5f);
                if (bootT >= BootOnline) { phase = "online"; SidChores.ClearWifi(); Sfx("success", 0.7f); Sparkles(0.5f * SW, 0.15f * SH, 80, 7); Later(0.9f, Complete); }
                if (Mathf.FloorToInt(before) != Mathf.FloorToInt(bootT) || phase == "online") Refresh();
            }
            powerHint -= dt; wrongT -= dt;
            bubble.gameObject.SetActive(powerHint > 0);
            float pulse = 1 + Mathf.Sin(Time.unscaledTime * 6) * 0.05f;
            bool next = phase == "fault" || phase == "cableConnected";
            swOn.rectTransform.localScale = swOff.rectTransform.localScale = Vector3.one * (next || powerHint > 0 ? pulse : 1);
            target.localScale = Vector3.one * (1 + Mathf.Sin(Time.unscaledTime * 5) * 0.08f);
            if (phase == "poweredOff" && !dragging && tweenT >= 1) connector.localScale = Vector3.one * pulse;
            var tc = target.GetComponent<Image>(); tc.color = wrongT > 0 && wrongPort >= 0 ? ArcUI.Bad : new Color(1, 0.85f, 0.4f, 0.9f);
        }

        public override bool KeepsRunning => phase == "booting";
        public override string LeaveNote => "The router keeps starting up while you're away. Come back to the board when it's online to collect your coins.";
        public override void LeaveRunning() { if (phase == "booting") SidChores.StartWifi(loose, bootUtc); }
        public override void Dispose() { if (!IsCompleted && phase == "booting") LeaveRunning(); }

        /// <summary>Audits: switch off, plug the loose cable in, switch on (it is starting up).</summary>
        internal bool TestBoot()
        {
            if (phase == "fault") TogglePower();
            if (phase == "poweredOff") { phase = "cableConnected"; cable = new Vector2(Ports[loose].x, Ports[loose].y); }
            if (phase == "cableConnected") TogglePower();
            return phase == "booting";
        }

        public override string AutoPlay()
        {
            SidChores.ClearWifi();
            phase = "online"; bootT = BootOnline; cable = new Vector2(Ports[loose].x, Ports[loose].y);
            Refresh(); Later(0.3f, Complete);
            return "fixed the " + Ports[loose].label + " cable and rebooted";
        }
    }
}
