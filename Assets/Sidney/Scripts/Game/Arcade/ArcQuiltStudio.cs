using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static SidneyHarbor.Game.ArcQuiltRules;

namespace SidneyHarbor.Game
{
    /// <summary>Cozy Quilt Studio (StitchingGame "stitcher" pack): design a quilt of your own.  Pick a fabric, then click
    /// or drag across the quilt to stitch; mix patch shapes (triangles, halves, hourglass, four-patch) and symmetry
    /// (mirror, pinwheel, kaleidoscope...), fill with the bucket, swap a fabric everywhere, and finish whenever you love
    /// it.  Finishing gives gentle design notes and keeps the quilt in your chest (the last six).</summary>
    public sealed class ArcQuiltStudio : ArcGame
    {
        const string Game = "cozy-quilt-studio";
        static readonly (string id, string name, string emoji)[] Tools = { ("stitch", "Stitch", "needle"), ("bucket", "Bucket", "bucket"), ("recolour", "Swap", "swap"), ("picker", "Pick", "droplet"), ("erase", "Unpick", "sponge") };

        int size = 6; string binding = DefaultBinding; Patch[] quilt;
        string fabric, tool = "stitch", shape = "square", symmetry = "none";
        readonly List<Patch[]> undo = new List<Patch[]>(), redo = new List<Patch[]>();
        Patch[] strokeStart; int lastIndex = -1, lastPart = -1; bool stroking; int changes;
        Texture2D tex; Image quiltImg, bindingImg; Text needleT, edgeT; Image needleSw; Image fillBar; Text fillT;
        readonly Dictionary<string, Button> toolB = new Dictionary<string, Button>(), shapeB = new Dictionary<string, Button>(), symB = new Dictionary<string, Button>(), shelfB = new Dictionary<string, Button>();
        Button undoB, redoB; ArcToast toast; GameObject helpCard; bool inStudio;
        const float BoardPx = 720, BoardX = 450, BoardY = 132;

        public override void Build() { size = SidArcadeRecords.Int(Game, "size", 6); Menu(); }

        // ================================================================== drawing a quilt into a texture
        static readonly Color EmptyA = SidUI.Hex("#FBF6EC"), EmptyB = SidUI.Hex("#EFE5D3");

        public static Texture2D Render(Patch[] q, int n, int px, Texture2D into = null, IEnumerable<int> only = null)
        {
            int P = px / n, S = P * n;
            var t = into ?? new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Quilt" };
            var block = new Color[P * P];
            foreach (int i in only ?? Enumerable.Range(0, q.Length))
            {
                int cx = i % n, cy = i / n; var p = q[i];
                for (int y = 0; y < P; y++)
                    for (int x = 0; x < P; x++)
                    {
                        float u = (x + 0.5f) / P, v = (y + 0.5f) / P;          // v from the top of the patch
                        int part = p.split != null ? HitPart(p.split, u, v) : 0;
                        string f = p.parts[part];
                        int gx = cx * P + x, gy = cy * P + y;
                        Color c;
                        if (f != null) c = Pixels(f)[((S - 1 - gy) & 63) * 64 + (gx & 63)];
                        else c = ((gx / 8 + gy / 8) & 1) == 0 ? EmptyA : EmptyB;
                        // seams between parts and around the patch
                        if (p.split != null)
                        {
                            float du = 1.2f / P;
                            if (HitPart(p.split, Mathf.Min(1, u + du), v) != part || HitPart(p.split, u, Mathf.Min(1, v + du)) != part) c = Color.Lerp(c, new Color(0.25f, 0.18f, 0.14f), 0.45f);
                        }
                        if (x == P - 1 || y == P - 1 || x == 0 || y == 0) c = Color.Lerp(c, new Color(0.3f, 0.22f, 0.16f), f != null ? 0.3f : 0.12f);
                        block[(P - 1 - y) * P + x] = c;
                    }
                t.SetPixels(cx * P, S - (cy + 1) * P, P, P, block);
            }
            t.Apply(false);
            return t;
        }

        static Sprite Sprite(Texture2D t) => UnityEngine.Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100);

        /// <summary>A finished quilt with its binding, for the menu, the chest and the cover.</summary>
        static void Picture(Transform parent, Patch[] q, int n, string bind, float x, float y, float s, int px = 240)
        {
            var b = ArcUI.Img(parent, Swatch(bind), Color.white, x, y, s, s, false); b.type = Image.Type.Tiled; b.pixelsPerUnitMultiplier = 2;
            var t = Render(q, n, px);
            ArcUI.Img(b.transform, Sprite(t), Color.white, s * 0.05f, s * 0.05f, s * 0.9f, s * 0.9f, false);
        }

        // ================================================================== menu
        List<(int size, string binding, Patch[] quilt, string name)> Chest()
        {
            var list = new List<(int, string, Patch[], string)>();
            for (int i = 0; i < 6; i++)
            {
                var d = Decode(SidArcadeRecords.Str(Game, "chest-" + i));
                if (d.HasValue) list.Add((d.Value.size, d.Value.binding, d.Value.quilt, SidArcadeRecords.Str(Game, "chest-name-" + i)));
            }
            return list;
        }

        void Menu()
        {
            ClearStage(); inStudio = false;
            Backdrop(SidUI.Hex("#FFF4F7"), SidUI.Hex("#F3DCE3"));
            ArcUI.TitleScreen(Stage, "Cozy Quilt Studio", "Design a quilt of your own. There's no wrong answer.", out var hero, out var content, ShowHelp);
            var sample = Sample();
            ArcUI.Panel(hero, SidUI.Hex("#8B6342"), 230, 6, 300, 14, SidUI.Pill, "Dowel");
            var q = ArcUI.Box(hero, "Sample", 270, 18, 220, 220);
            Picture(q, sample.quilt, sample.size, sample.binding, 0, 0, 220);
            q.pivot = new Vector2(0.5f, 1); q.anchoredPosition += new Vector2(110, 0);
            var sway = ArcFx.Bob(q, 3, 0.4f);
            var chest = Chest();
            float cw = 190, gap = 16, x0 = (1100 - (Sizes.Length * cw + (Sizes.Length - 1) * gap)) / 2;
            var cards = new List<Button>();
            for (int i = 0; i < Sizes.Length; i++)
            {
                var o = Sizes[i];
                var b = ArcUI.Btn(content, null, () => { size = o.size; SidArcadeRecords.SetInt(Game, "size", size); foreach (var c in cards) Pick(c, c.name == "Size " + size); Sfx("ui_hover", 0.5f); }, ArcUI.Look.Cream, x0 + i * (cw + gap), 0, cw, 140, 22, null, null, false);
                b.name = "Size " + o.size;
                var f = b.transform.Find("Face"); UnityEngine.Object.Destroy(f.Find("HStack").gameObject);
                ArcUI.Emoji(f, o.emoji, cw / 2, 38, 54);
                ArcUI.Txt(f, o.size + " x " + o.size, 26, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 0, 70, cw, 34);
                ArcUI.Fit(ArcUI.Txt(f, o.name, 18, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleCenter, 6, 100, cw - 12, 26), 12);
                cards.Add(b);
            }
            foreach (var c in cards) Pick(c, c.name == "Size " + size);
            ArcUI.Btn(content, "Start", StartQuilt, ArcUI.Look.Neon, 350, 162, 400, 92, 36, "play");
            if (chest.Count > 0)
            {
                ArcUI.Txt(Stage, "Your quilts", 22, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 60, 760, 300, 30);
                for (int i = 0; i < chest.Count; i++) { var c = chest[i]; Picture(Stage, c.quilt, c.size, c.binding, 60 + i * 112, 794, 96, 96); }
            }
        }

        static void Pick(Button b, bool on)
        {
            b.GetComponent<Image>().color = on ? ArcUI.NeonDark : ArcUI.Line;
            b.targetGraphic.color = on ? SidUI.Hex("#FFE9F2") : ArcUI.Card;
            b.transform.localScale = Vector3.one * (on ? 1.04f : 1);
        }

        void ShowHelp()
        {
            if (helpCard) UnityEngine.Object.Destroy(helpCard);
            helpCard = ArcUI.Help(Stage, "How to play", new[] { ("thread", "Pick a fabric from the shelf"), ("needle", "Click or drag across the quilt to stitch"), ("sparkles", "Mix shapes, symmetry, bucket and swap"), ("heart", "Finish whenever you love it") },
                () => { if (helpCard) UnityEngine.Object.Destroy(helpCard); });
            Push(helpCard);
        }

        void StartQuilt()
        {
            quilt = Create(size); binding = DefaultBinding; fabric = null; tool = "stitch"; shape = "square"; symmetry = "none";
            undo.Clear(); redo.Clear(); changes = 0;
            Sfx("fabric", 0.6f);
            Studio();
        }

        // ================================================================== the studio
        void Studio()
        {
            ClearStage(); inStudio = true;
            Backdrop(SidUI.Hex("#FFF4F7"), SidUI.Hex("#F3DCE3"));
            var hud = ArcUI.Hud(Stage);
            ArcUI.Badge(hud, Sizes.First(s => s.size == size).emoji, Sizes.First(s => s.size == size).name + " · " + size + " x " + size, 16, 14, 360);
            fillBar = ArcUI.Bar(hud, 400, 31, 520, 22, ArcUI.Neon);
            fillT = ArcUI.Txt(hud, "", 22, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 936, 0, 300, 84);
            ArcUI.Btn(hud, null, ShowHelp, ArcUI.Look.Cream, ArcGame.W - 560, 12, 96, 60, 22, "question");
            ArcUI.Btn(hud, "Finish quilt", Finish, ArcUI.Look.Neon, ArcGame.W - 440, 10, 380, 64, 26, "check");

            // the shelf
            var shelf = ArcUI.CardPanel(Stage, 24, 112, 390, 780);
            ArcUI.Txt(shelf.transform, "Fabric shelf", 28, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 26, 18, 340, 44);
            shelfB.Clear();
            for (int i = 0; i < Fabrics.Length; i++)
            {
                var f = Fabrics[i]; string id = f.id;
                var b = ArcUI.Btn(shelf.transform, null, () => PickFabric(id), ArcUI.Look.Cream, 24 + (i % 4) * 88, 74 + (i / 4) * 88, 80, 80, 20, null, null, false);
                var face = b.transform.Find("Face"); UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                var sw = ArcUI.Img(face, Swatch(id), Color.white, 8, 8, 64, 64, false); sw.type = Image.Type.Tiled; sw.pixelsPerUnitMultiplier = 1.4f;
                shelfB[id] = b;
            }
            var needle = ArcUI.Panel(shelf.transform, SidUI.Hex("#FBF1E0"), 24, 440, 342, 96, SidUI.RoundLg, "Needle");
            needleSw = ArcUI.Img(needle.transform, Swatch("muslin"), Color.white, 14, 14, 68, 68, false); needleSw.type = Image.Type.Tiled;
            ArcUI.Txt(needle.transform, "ON YOUR NEEDLE", 16, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 96, 14, 240, 26);
            needleT = ArcUI.Txt(needle.transform, "", 23, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 96, 40, 240, 40);
            var edge = ArcUI.Panel(shelf.transform, SidUI.Hex("#FBF1E0"), 24, 552, 342, 70, SidUI.RoundLg, "Edge");
            ArcUI.Txt(edge.transform, "EDGE", 16, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 18, 0, 70, 70);
            edgeT = ArcUI.Txt(edge.transform, "", 22, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 80, 0, 160, 70);
            ArcUI.Btn(edge.transform, "Change", NextBinding, ArcUI.Look.Cream, 222, 10, 110, 50, 20);
            ArcUI.Txt(shelf.transform, "Pick a fabric, then click or drag across the quilt.", 20, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.UpperLeft, 26, 640, 340, 120);

            // the quilt, with its binding
            bindingImg = ArcUI.Img(Stage, Swatch(binding), Color.white, BoardX - 26, BoardY - 26, BoardPx + 52, BoardPx + 52, false);
            bindingImg.type = Image.Type.Tiled; bindingImg.pixelsPerUnitMultiplier = 1.2f;
            ArcUI.Shadow(Stage, BoardX - 26, BoardY - 26, BoardPx + 52, BoardPx + 52, 0.25f, 16).transform.SetSiblingIndex(bindingImg.transform.GetSiblingIndex());
            tex = Render(quilt, size, (int)BoardPx);
            quiltImg = ArcUI.Img(Stage, Sprite(tex), Color.white, BoardX, BoardY, BoardPx, BoardPx, false);
            quiltImg.name = "Quilt"; quiltImg.raycastTarget = true;
            var ptr = ArcPointer.On(quiltImg);
            ptr.down = uv => { stroking = true; strokeStart = quilt; lastIndex = lastPart = -1; PaintAt(uv, true); };
            ptr.drag = uv => { if (stroking) PaintAt(uv, false); };
            ptr.up = _ => EndStroke();

            // the tools
            var panel = ArcUI.CardPanel(Stage, 1210, 112, 606, 780).transform;
            float y = 18;
            ArcUI.Txt(panel, "TOOLS", 17, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 26, y, 300, 26); y += 30;
            toolB.Clear();
            for (int i = 0; i < Tools.Length; i++) { var t = Tools[i]; toolB[t.id] = IconTile(panel, 24 + i * 112, y, 104, 100, t.name, () => ChooseTool(t.id), emoji: t.emoji); }
            y += 116;
            ArcUI.Txt(panel, "PATCH SHAPE", 17, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 26, y, 300, 26); y += 30;
            shapeB.Clear();
            for (int i = 0; i < Shapes.Length; i++) { var s = Shapes[i]; shapeB[s.id] = IconTile(panel, 24 + i * 80, y, 72, 90, null, () => ChooseShape(s.id), sprite: ShapeIcon(s.id)); }
            y += 106;
            ArcUI.Txt(panel, "SYMMETRY", 17, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 26, y, 300, 26); y += 30;
            symB.Clear();
            for (int i = 0; i < Symmetries.Length; i++) { var s = Symmetries[i]; symB[s.id] = IconTile(panel, 24 + (i % 3) * 188, y + (i / 3) * 74, 180, 64, s.name, () => ChooseSymmetry(s.id), icon: s.icon); }
            y += 160;
            ArcUI.Txt(panel, "HELPERS", 17, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 26, y, 300, 26); y += 30;
            undoB = ArcUI.Btn(panel, "Undo", Undo, ArcUI.Look.Cream, 24, y, 180, 62, 22, "undo");
            redoB = ArcUI.Btn(panel, "Redo", Redo, ArcUI.Look.Cream, 212, y, 180, 62, 22, "redo");
            ArcUI.ConfirmBtn(panel, "Clear", "Click again", ClearQuilt, 400, y - 3, 180, "cross");
            y += 74;
            ArcUI.Btn(panel, "Fill gaps", FillGaps, ArcUI.Look.Cream, 24, y, 270, 62, 22, null, "thread");
            ArcUI.Btn(panel, "Surprise", SurpriseMe, ArcUI.Look.Hint, 310, y, 270, 62, 22, null, "dice");
            toast = new ArcToast(Stage, 850);
            Refresh();
        }

        Button IconTile(Transform parent, float x, float y, float w, float h, string label, Action onClick, string emoji = null, string icon = null, Sprite sprite = null)
        {
            var b = ArcUI.Btn(parent, null, onClick, ArcUI.Look.Cream, x, y, w, h, 18, null, null, false);
            var f = b.transform.Find("Face"); UnityEngine.Object.Destroy(f.Find("HStack").gameObject);
            bool wide = w > h * 1.6f;
            float isz = wide ? h * 0.6f : Mathf.Min(w, h) * (label != null ? 0.5f : 0.66f);
            float icx = wide ? h * 0.55f : w / 2, icy = wide ? (h - 5) / 2 : label != null ? h * 0.38f : (h - 5) / 2;
            if (emoji != null) ArcUI.Emoji(f, emoji, icx, icy, isz * 1.1f);
            if (icon != null) ArcUI.Icon(f, icon, ArcUI.Ink, icx, icy, isz * 0.9f).name = "Glyph";
            if (sprite != null) { var i = ArcUI.Img(f, sprite, Color.white, 0, 0, isz, isz); i.rectTransform.CC(icx, icy, isz, isz); }
            if (label != null)
            {
                if (wide) ArcUI.Fit(ArcUI.Txt(f, label, 21, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, h * 1.05f, 0, w - h * 1.1f, h - 5, "Name"), 12);
                else ArcUI.Fit(ArcUI.Txt(f, label, 17, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 2, h * 0.66f, w - 4, h * 0.28f, "Name"), 11);
            }
            return b;
        }

        static readonly Dictionary<string, Sprite> shapeIcons = new Dictionary<string, Sprite>();
        static Sprite ShapeIcon(string id)
        {
            if (shapeIcons.TryGetValue(id, out var s) && s) return s;
            var v = new SidVector(96, 96, 24, 24);
            Color a = SidUI.Hex("#D9909E"), b = SidUI.Hex("#93A67E"), line = SidUI.Hex("#4A3B36");
            string box = "M3 3H21V21H3Z";
            switch (id)
            {
                case "square": v.Fill(box, a); break;
                case "back": v.Fill("M3 3H21V21Z", a); v.Fill("M3 3V21H21Z", b); break;
                case "fwd": v.Fill("M3 3H21L3 21Z", a); v.Fill("M21 3V21H3Z", b); break;
                case "h": v.Fill("M3 3H21V12H3Z", a); v.Fill("M3 12H21V21H3Z", b); break;
                case "v": v.Fill("M3 3H12V21H3Z", a); v.Fill("M12 3H21V21H12Z", b); break;
                case "x": v.Fill("M3 3H21L12 12Z", a); v.Fill("M21 3V21L12 12Z", b); v.Fill("M21 21H3L12 12Z", a); v.Fill("M3 21V3L12 12Z", b); break;
                default: v.Fill("M3 3H12V12H3Z", a); v.Fill("M12 3H21V12H12Z", b); v.Fill("M12 12H21V21H12Z", a); v.Fill("M3 12H12V21H3Z", b); break;
            }
            v.Stroke(box, line, 1.4f);
            return shapeIcons[id] = v.ToSprite("Shape " + id);
        }

        void Refresh()
        {
            foreach (var kv in toolB) Pick(kv.Value, kv.Key == tool);
            foreach (var kv in shapeB) Pick(kv.Value, kv.Key == shape);
            foreach (var kv in symB) Pick(kv.Value, kv.Key == symmetry);
            foreach (var kv in shelfB) Pick(kv.Value, kv.Key == fabric && tool != "erase");
            needleT.text = fabric != null ? ById[fabric].name : "Pick a fabric";
            needleSw.sprite = Swatch(fabric ?? "muslin"); needleSw.color = fabric != null ? Color.white : new Color(1, 1, 1, 0.35f);
            edgeT.text = ById[binding].name;
            bindingImg.sprite = Swatch(binding);
            int filled = CountComplete(quilt);
            ArcUI.SetBar(fillBar, filled / (float)quilt.Length);
            fillT.text = filled + " / " + quilt.Length + " patches";
            ArcUI.Enable(undoB, undo.Count > 0); ArcUI.Enable(redoB, redo.Count > 0);
        }

        // ================================================================== editing
        void Commit(Patch[] next, IEnumerable<int> changed)
        {
            quilt = next;
            Render(quilt, size, (int)BoardPx, tex, changed);
        }
        void Remember(Patch[] before) { undo.Add(before); if (undo.Count > 60) undo.RemoveAt(0); redo.Clear(); }

        void PickFabric(string id)
        {
            fabric = id;
            if (tool == "erase" || tool == "picker") tool = "stitch";
            Sfx("fabric", 0.45f);
            Refresh();
        }

        void ChooseTool(string id) { tool = tool == id && id != "stitch" ? "stitch" : id; Sfx("ui_hover", 0.5f); Refresh(); }
        void ChooseShape(string id) { shape = id; if (tool != "stitch" && tool != "erase") tool = "stitch"; Sfx("ui_hover", 0.5f); Refresh(); }
        void ChooseSymmetry(string id) { symmetry = id; Sfx("ui_hover", 0.5f); toast.Show(Symmetries.First(s => s.id == id).name + (id == "none" ? ": one patch at a time" : " symmetry on")); Refresh(); }

        void PaintAt(Vector2 uv, bool first)
        {
            if (uv.x < 0 || uv.y < 0 || uv.x >= 1 || uv.y >= 1) return;
            int cx = Mathf.Clamp((int)(uv.x * size), 0, size - 1), cy = Mathf.Clamp((int)(uv.y * size), 0, size - 1), index = cy * size + cx;
            float u = uv.x * size - cx, v = uv.y * size - cy;
            bool single = tool == "bucket" || tool == "recolour" || tool == "picker";
            if (single && !first) return;
            if (tool == "picker")
            {
                var p = quilt[index]; var f = PartFabric(p, p.split != null ? HitPart(p.split, u, v) : 0);
                if (f == null) { toast.Show("Nothing stitched there yet"); return; }
                fabric = f; tool = "stitch"; Sfx("pop", 0.5f); toast.Show("Picked up " + ById[f].name); Refresh(); return;
            }
            if (fabric == null && tool != "erase") { toast.Show("Pick a fabric from the shelf first"); return; }
            if (tool == "bucket" || tool == "recolour")
            {
                var p = quilt[index]; int part = p.split != null ? HitPart(p.split, u, v) : 0;
                var res = tool == "bucket" ? Flood(quilt, size, index, part, fabric) : Recolour(quilt, index, part, fabric);
                if (res.changed.Count == 0) { toast.Show(tool == "recolour" && PartFabric(p, part) == null ? "Swap changes a stitched fabric" : "Already that fabric"); return; }
                Remember(quilt); Commit(res.quilt, res.changed); changes++;
                Sfx("pour", 0.5f); Refresh(); return;
            }
            int pt = shape == "square" ? 0 : HitPart(shape, u, v);
            if (index == lastIndex && pt == lastPart) return;
            lastIndex = index; lastPart = pt;
            var r = Paint(quilt, size, index, shape, pt, tool == "erase" ? null : fabric, symmetry);
            if (r.changed.Count == 0) return;
            Commit(r.quilt, r.changed);
            Sfx(tool == "erase" ? "scrub" : "stitch", 0.35f);
            Refresh();
        }

        void EndStroke()
        {
            if (!stroking) return;
            stroking = false;
            if (strokeStart != null && !ReferenceEquals(strokeStart, quilt) && (tool == "stitch" || tool == "erase"))
            {
                Remember(strokeStart); changes++;
                int before = CountComplete(strokeStart), after = CountComplete(quilt);
                if (after > before) Progress(after - before);
            }
            strokeStart = null; Refresh();
        }

        void Undo() { if (undo.Count == 0) return; redo.Add(quilt); var q = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1); Commit(q, null); Sfx("paper", 0.4f); Refresh(); }
        void Redo() { if (redo.Count == 0) return; undo.Add(quilt); var q = redo[redo.Count - 1]; redo.RemoveAt(redo.Count - 1); Commit(q, null); Sfx("paper", 0.4f); Refresh(); }

        void FillGaps()
        {
            if (fabric == null) { toast.Show("Pick a fabric to fill the gaps with"); return; }
            var r = FillEmpty(quilt, fabric);
            if (r.changed.Count == 0) { toast.Show("No gaps left"); return; }
            Remember(quilt); Commit(r.quilt, r.changed); changes++; Sfx("pour", 0.5f); toast.Good("Every gap filled"); Refresh();
        }

        void SurpriseMe()
        {
            var palette = Usage(quilt).Keys.ToList();
            if (fabric != null && !palette.Contains(fabric)) palette.Add(fabric);
            if (palette.Count == 0) palette = Fabrics.OrderBy(_ => UnityEngine.Random.value).Take(3).Select(f => f.id).ToList();
            var r = Surprise(quilt, size, palette, symmetry);
            if (r.changed.Count == 0) { toast.Show("No empty patches to surprise"); return; }
            Remember(quilt); Commit(r.quilt, r.changed); changes++; Sfx("success", 0.4f); toast.Hint("A little surprise!"); Refresh();
        }

        void ClearQuilt() { if (quilt.All(p => p.IsEmpty)) return; Remember(quilt); Commit(Create(size), null); Sfx("scrub", 0.5f); Refresh(); }

        void NextBinding()
        {
            int i = Array.FindIndex(Fabrics, f => f.id == binding);
            binding = Fabrics[(i + 1) % Fabrics.Length].id; Sfx("fabric", 0.4f); Refresh();
        }

        // ================================================================== finishing
        void Finish()
        {
            if (quilt.All(p => p.IsEmpty)) { toast.Show("Stitch a few patches first"); return; }
            Complete();
            var notes = Evaluate(quilt, size);
            // keep it in the chest (newest first, six at most)
            for (int i = 5; i > 0; i--) { SidArcadeRecords.SetStr(Game, "chest-" + i, SidArcadeRecords.Str(Game, "chest-" + (i - 1))); SidArcadeRecords.SetStr(Game, "chest-name-" + i, SidArcadeRecords.Str(Game, "chest-name-" + (i - 1))); }
            SidArcadeRecords.SetStr(Game, "chest-0", Encode(size, binding, quilt));
            SidArcadeRecords.SetStr(Game, "chest-name-0", notes.title + " Quilt");
            Results(notes);
        }

        void Results(Notes notes)
        {
            ClearStage(); inStudio = false;
            Backdrop(SidUI.Hex("#FFF4F7"), SidUI.Hex("#F3DCE3"));
            ArcUI.Confetti(Stage);
            Sfx("success", 0.6f);
            Picture(Stage, quilt, size, binding, 70, 90, 640, 720);
            var card = ArcUI.CardPanel(Stage, 760, 40, 1050, 820).transform;
            ArcUI.Emoji(card, notes.emoji, 90, 86, 100);
            ArcUI.Txt(card, "YOUR QUILT'S PERSONALITY", 18, ArcUI.Heavy, ArcUI.NeonDark, TextAnchor.MiddleLeft, 160, 36, 600, 28);
            ArcUI.Fit(ArcUI.Txt(card, notes.title, 52, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleLeft, 160, 62, 860, 70), 24);
            ArcUI.Txt(card, notes.description, 23, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperLeft, 160, 136, 860, 64);
            var dims = new[] { ("harmony", "Colour", "palette"), ("variety", "Variety", "basket"), ("balance", "Balance", "target"), ("patternPlay", "Pattern", "sparkles") };
            for (int i = 0; i < dims.Length; i++)
            {
                var (key, label, emoji) = dims[i];
                float y = 214 + i * 104;
                var row = ArcUI.Panel(card, SidUI.Hex("#FBF1E0"), 40, y, 970, 94, SidUI.RoundLg, "Meter " + key);
                ArcUI.Emoji(row.transform, emoji, 44, 47, 54);
                ArcUI.Txt(row.transform, label, 24, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 84, 6, 170, 40);
                for (int k = 0; k < 5; k++)
                {
                    var sp = ArcUI.Img(row.transform, SidArcadeArt.Spool(k < notes.meters[key] ? SidUI.Hex("#D9909E") : SidUI.Hex("#E3D6C3")), Color.white, 84 + k * 34, 46, 34, 40);
                    if (k < notes.meters[key]) ArcFx.Pop(sp, 0.3f, 0.3f + i * 0.15f + k * 0.06f);
                }
                ArcUI.Txt(row.transform, notes.notes[key], 21, ArcUI.Body, ArcUI.InkSoft, TextAnchor.MiddleLeft, 270, 0, 690, 94);
            }
            var idea = ArcUI.Panel(card, SidUI.Hex("#F4EDFF"), 40, 632, 970, 64, SidUI.RoundLg, "Idea");
            ArcUI.Emoji(idea.transform, "bulb", 36, 32, 40);
            ArcUI.Fit(ArcUI.Txt(idea.transform, notes.idea, 21, ArcUI.Bold, SidUI.Hex("#5B3BA8"), TextAnchor.MiddleLeft, 70, 0, 890, 64), 12);
            // the name
            var field = ArcUI.Panel(card, Color.white, 40, 716, 420, 70, SidUI.Round, "Name");
            field.raycastTarget = true;
            var o = field.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.Line; o.effectDistance = new Vector2(2, -2);
            var input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 25, SidUI.Bold, SidUI.Ink); it.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16, 4), new Vector2(-16, -4));
            var ph = SidUI.Label(field.transform, "Name your quilt", 25, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ph.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16, 4), new Vector2(-16, -4));
            it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow; it.verticalOverflow = ph.verticalOverflow = VerticalWrapMode.Truncate; it.supportRichText = false;
            input.textComponent = it; input.placeholder = ph; input.characterLimit = 28;
            input.text = SidArcadeRecords.Str(Game, "chest-name-0");
            input.onEndEdit.AddListener(s => SidArcadeRecords.SetStr(Game, "chest-name-0", string.IsNullOrWhiteSpace(s) ? notes.title + " Quilt" : s.Trim()));
            ArcUI.Btn(card, "Keep editing", () => { Studio(); }, ArcUI.Look.Cream, 476, 716, 250, 72, 23, null, "pencil");
            ArcUI.Btn(card, "Make another", Menu, ArcUI.Look.Neon, 740, 716, 270, 72, 23, null, "sparkles");
        }

        public override bool Escape()
        {
            if (helpCard) { UnityEngine.Object.Destroy(helpCard); helpCard = null; return true; }
            if (inStudio) { Menu(); return true; }
            return false;
        }

        public override void Tick(float dt)
        {
            if (!inStudio || HasOverlay) return;
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.Z)) Undo();
            if (ctrl && Input.GetKeyDown(KeyCode.Y)) Redo();
            if (!ctrl && Input.GetKeyDown(KeyCode.B)) ChooseTool("bucket");
            if (!ctrl && Input.GetKeyDown(KeyCode.I)) ChooseTool("picker");
            if (!ctrl && Input.GetKeyDown(KeyCode.E)) ChooseTool("erase");
            if (stroking && !Input.GetMouseButton(0)) EndStroke();
        }

        public override void Dispose() { if (tex) UnityEngine.Object.Destroy(tex); }

        public override string AutoPlay()
        {
            if (!inStudio) StartQuilt();
            PickFabric("rosy"); ChooseSymmetry("pinwheel");
            ChooseShape("back"); PaintAt(new Vector2(0.05f, 0.02f), true); EndStroke();
            PickFabric("sage"); PaintAt(new Vector2(0.02f, 0.05f), true); EndStroke();
            PickFabric("butter"); ChooseShape("square"); FillGaps();
            Finish();
            return "designed and finished a quilt";
        }

        public static void Cover(RectTransform r, float w, float h)
        {
            ArcUI.Img(r, SidArcadeArt.Gradient(SidUI.Hex("#FFD6E4"), SidUI.Hex("#E84A8A"), "quilt-cover"), Color.white, 0, 0, w, h, false);
            var s = Sample();
            float q = h * 0.82f;
            var box = ArcUI.Box(r, "Quilt", (w - q) / 2, h * 0.08f, q, q);
            box.localRotation = Quaternion.Euler(0, 0, 5);
            Picture(box, s.quilt, s.size, s.binding, 0, 0, q, 160);
            ArcUI.Emoji(r, "palette", w - h * 0.25f, h * 0.72f, h * 0.38f);
        }
    }
}
