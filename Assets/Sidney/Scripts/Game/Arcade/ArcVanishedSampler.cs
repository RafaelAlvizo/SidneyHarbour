using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Vanished Sampler Case (StitchingGame "four" pack).  Stage 1: search the stitching room and collect
    /// six clues (ordinary objects only say something about themselves).  Stage 2: read the four suspects' statements
    /// against the evidence and name the one who isn't telling the truth.</summary>
    public sealed class ArcVanishedSampler : ArcGame
    {
        sealed class Clue { public string id, title, shortTitle, icon, location, description, hint; public float x, y, w, h; }
        sealed class Thing { public string id, label, message; public float x, y, w, h; }
        sealed class Suspect { public string id, name, initials, role, detail, statement; public Color color; }

        static readonly Clue[] Evidence =
        {
            new Clue { id = "blue-thread", title = "Loose Blue Thread", shortTitle = "Blue Thread", icon = "thread", location = "sampler wall", description = "A short piece of blue embroidery thread is caught on the nail beneath the empty sampler hook.", hint = "Take another look near the empty place on the wall.", x = 12, y = 16, w = 12, h = 21 },
            new Clue { id = "window-latch", title = "Scratched Window Latch", shortTitle = "Window Latch", icon = "window", location = "window", description = "There is a fresh scratch beside the window latch, as though the window was opened recently.", hint = "The window may be worth examining.", x = 48, y = 23, w = 10, h = 22 },
            new Clue { id = "footprint", title = "Muddy Footprint", shortTitle = "Footprint", icon = "footprints", location = "rug", description = "A small muddy footprint is partly hidden beneath the edge of the rug.", hint = "Something around the rug may deserve a closer look.", x = 54, y = 89, w = 16, h = 11 },
            new Clue { id = "torn-note", title = "Torn Note", shortTitle = "Torn Note", icon = "note", location = "wastebasket", description = "A torn scrap of paper reads: “…bring the sampler before four…”", hint = "Not everything in the basket is rubbish.", x = 5, y = 77, w = 16, h = 18 },
            new Clue { id = "envelope", title = "Empty Sampler Envelope", shortTitle = "Empty Envelope", icon = "envelope", location = "sewing cabinet", description = "An old protective envelope labeled “Rose Cottage Sampler” is empty.", hint = "Check the room's storage carefully.", x = 53, y = 48, w = 14, h = 14 },
            new Clue { id = "broken-button", title = "Broken Pearl Button", shortTitle = "Pearl Button", icon = "button", location = "stitching chair", description = "A pearl button with a short piece of dark green thread attached is lying behind the stitching chair.", hint = "Take another look near the stitching chair.", x = 31, y = 82, w = 12, h = 13 },
        };
        static readonly Thing[] Objects =
        {
            new Thing { id = "tea", label = "Tea cup", message = "Just a half-finished cup of tea.", x = 7, y = 60, w = 10, h = 13 },
            new Thing { id = "lamp", label = "Reading lamp", message = "Nothing unusual here, only a warm reading lamp.", x = 8, y = 28, w = 13, h = 20 },
            new Thing { id = "books", label = "Bookshelves", message = "Embroidery books, old magazines, and a few well-loved novels.", x = 0, y = 7, w = 12, h = 39 },
            new Thing { id = "hoop", label = "Embroidery hoop", message = "A carefully stitched floral design, still in progress.", x = 27, y = 46, w = 16, h = 21 },
            new Thing { id = "yarn", label = "Yarn basket", message = "Soft yarn and folded cloth. No clue here.", x = 0, y = 80, w = 12, h = 18 },
            new Thing { id = "clock", label = "Clock", message = "It is ticking quietly and appears to be working.", x = 85, y = 37, w = 8, h = 12 },
            new Thing { id = "cushion", label = "Chair cushion", message = "A hand-stitched cushion with a familiar floral design.", x = 13, y = 47, w = 18, h = 18 },
            new Thing { id = "flowers", label = "Flower vase", message = "Fresh cottage flowers scent the room.", x = 55, y = 35, w = 12, h = 16 },
        };
        static readonly Suspect[] Suspects =
        {
            new Suspect { id = "clara", name = "Clara Bennett", initials = "CB", role = "Stitching circle host", color = SidUI.Hex("#C9798A"), detail = "Wearing a soft rose house dress and cream apron.", statement = "“I was in the kitchen preparing tea when the sampler disappeared. I didn't go near the window or the sampler wall.”" },
            new Suspect { id = "margaret", name = "Margaret Hill", initials = "MH", role = "Quilter", color = SidUI.Hex("#B5653F"), detail = "Wearing a russet blouse and carrying her patchwork bag.", statement = "“I stayed near the window working on my quilt. I did open the window for a moment because the room was warm, but I never touched the sampler.”" },
            new Suspect { id = "rose", name = "Rose Carter", initials = "RC", role = "Embroidery teacher", color = SidUI.Hex("#6F8FB3"), detail = "Wearing a faded blue blouse with a floral brooch.", statement = "“Earlier that afternoon I took the sampler out of its protective envelope so everyone could see the stitching more clearly. I left the empty envelope in the sewing cabinet.”" },
            new Suspect { id = "eleanor", name = "Eleanor Price", initials = "EP", role = "Cross-stitcher", color = SidUI.Hex("#4F7A55"), detail = "Wearing a dark green cardigan with matching pearl buttons.", statement = "“I never went near the stitching chair that afternoon. I stayed on the other side of the room, and I certainly didn't lose anything there.”" },
        };
        static readonly string[] Hints = { "Look for a statement that physical evidence directly contradicts.", "One clue was found behind the stitching chair.", "Look closely at Eleanor's clothing and the broken button you collected." };
        const string Solution = "eleanor";

        readonly HashSet<string> collected = new HashSet<string>();
        int stage = 1, hintLevel;
        string hinted; float hintLeft;
        Text countT; Image bar; Button hintB; RectTransform room, marks; RectTransform tray; Text wrongT; RectTransform hintBox;
        ArcToast toast;
        const float RoomW = 1040, RoomH = 780;

        public static Sprite ClueIcon(string icon) => icon == "button" ? SidArcadeArt.SewingButton(SidUI.Hex("#EFE6D6")) : SidArcadeArt.Emoji(icon);

        public override void Build() { collected.Clear(); stage = 1; hintLevel = 0; StageOne(); }

        // ================================================================== stage 1: the room
        void StageOne()
        {
            ClearStage(); hinted = null;
            Backdrop();
            var hud = ArcUI.Hud(Stage);
            ArcUI.Badge(hud, "magnifier", "Stage 1 · Search for evidence", 16, 14, 420);
            countT = ArcUI.Txt(hud, "", 26, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleRight, 640, 0, 420, 84);
            bar = ArcUI.Bar(hud, 1080, 31, 300, 22, ArcUI.Violet);
            hintB = ArcUI.Btn(hud, "Give me a hint", Hint, ArcUI.Look.Hint, ArcGame.W - 340, 8, 284, 66, 23, null, "sparkles");

            var frame = ArcUI.Panel(Stage, SidUI.Hex("#8B6342"), 30, 106, RoomW + 20, RoomH + 14, SidUI.Round, "Frame");
            var pic = ArcUI.Img(frame.transform, SidArcadeArt.Scene("sampler_room"), Color.white, 10, 7, RoomW, RoomH, false);
            pic.name = "Room";
            room = pic.rectTransform;
            ArcPointer.On(pic).click = uv => Ripple(uv);
            foreach (var t in Objects) { var th = t; ArcUI.Hit(room, () => Inspect(th), t.x / 100 * RoomW, t.y / 100 * RoomH, t.w / 100 * RoomW, t.h / 100 * RoomH, "Object " + t.id); }
            foreach (var c in Evidence) { var cl = c; ArcUI.Hit(room, () => OpenClue(cl, false), c.x / 100 * RoomW, c.y / 100 * RoomH, c.w / 100 * RoomW, c.h / 100 * RoomH, "Clue " + c.id); }
            marks = ArcUI.Box(room, "Marks", 0, 0, RoomW, RoomH);

            var trayCard = ArcUI.CardPanel(Stage, 1110, 106, 700, RoomH + 14);
            tray = (RectTransform)trayCard.transform;
            toast = new ArcToast(Stage, 845);
            Refresh();
        }

        void Refresh()
        {
            countT.text = "Clues found " + collected.Count + " / " + Evidence.Length;
            ArcUI.SetBar(bar, collected.Count / (float)Evidence.Length);
            ArcUI.Enable(hintB, collected.Count < Evidence.Length);
            SidUI.Clear(marks);
            foreach (var c in Evidence)
            {
                bool got = collected.Contains(c.id), hint = hinted == c.id;
                if (!got && !hint) continue;
                float x = c.x / 100 * RoomW, y = c.y / 100 * RoomH, w = c.w / 100 * RoomW, h = c.h / 100 * RoomH;
                var ring = ArcUI.Img(marks, SidArcadeArt.Outline(40, 5), got ? SidUI.Hex("#FFF0B5") : ArcUI.Gold, x, y, w, h, false); ring.type = Image.Type.Sliced;
                var sh = ring.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.27f, 0.19f, 0.15f, 0.8f); sh.effectDistance = new Vector2(0, -2);
                var tick = ArcUI.Panel(marks, got ? ArcUI.Good : ArcUI.Gold, x + w - 18, y - 12, 34, 34, SidUI.Pill, "Mark");
                ArcUI.Icon(tick.transform, got ? "check" : "sparkle", Color.white, 17, 17, 22);
                if (hint && !got) ArcFx.Pulse(ring, 0.07f, 9);
            }
            // the evidence tray
            SidUI.Clear(tray);
            ArcUI.Txt(tray, "CASE EVIDENCE", 18, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 34, 26, 400, 26);
            ArcUI.Txt(tray, "Evidence Tray", 38, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 34, 50, 460, 52);
            ArcUI.Txt(tray, collected.Count + " / " + Evidence.Length, 30, ArcUI.Display, ArcUI.Violet, TextAnchor.MiddleRight, 460, 50, 206, 52);
            ArcUI.Txt(tray, "Collected clues are kept here. Click one to examine it again.", 22, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperLeft, 34, 108, 640, 60);
            for (int i = 0; i < Evidence.Length; i++)
            {
                var c = Evidence[i]; bool got = collected.Contains(c.id);
                float x = 30 + (i % 2) * 324, y = 168 + (i / 2) * 140;
                if (got)
                {
                    var b = ArcUI.Btn(tray, null, () => OpenClue(c, true), ArcUI.Look.Cream, x, y, 312, 126, 22, null, null, false);
                    var face = b.transform.Find("Face"); UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                    ArcUI.Img(face, ClueIcon(c.icon), Color.white, 14, 24, 74, 74);
                    ArcUI.Txt(face, "CLUE " + (i + 1), 16, ArcUI.Heavy, ArcUI.Violet, TextAnchor.MiddleLeft, 100, 22, 190, 24);
                    ArcUI.Fit(ArcUI.Txt(face, c.shortTitle, 24, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 100, 48, 196, 50), 14);
                }
                else
                {
                    var slot = ArcUI.Panel(tray, SidUI.Hex("#F3E8D6"), x, y, 312, 126, SidUI.RoundLg, "Unknown");
                    var q = ArcUI.Panel(slot.transform, SidUI.Hex("#E2D3BC"), 16, 26, 74, 74, SidUI.Pill, "Mark");
                    ArcUI.Icon(q.transform, "question", ArcUI.InkSoft, 37, 37, 46);
                    ArcUI.Txt(slot.transform, "CLUE " + (i + 1), 16, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 104, 26, 190, 24);
                    ArcUI.Txt(slot.transform, "Undiscovered", 23, ArcUI.Bold, ArcUI.A(ArcUI.InkSoft, 0.8f), TextAnchor.MiddleLeft, 104, 52, 196, 44);
                }
            }
            var note = ArcUI.Panel(tray, SidUI.Hex("#EDF0E7"), 30, 600, 640, 170, SidUI.RoundLg, "Note");
            ArcUI.Emoji(note.transform, "sparkles", 52, 60, 54);
            ArcUI.Txt(note.transform, "Investigator's note", 24, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 100, 22, 520, 34);
            ArcUI.Txt(note.transform, "Look carefully. Useful evidence may be tucked behind ordinary things.", 22, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperLeft, 100, 60, 520, 90);
        }

        void Ripple(Vector2 uv)
        {
            if (HasOverlay) return;
            var r = ArcUI.Img(marks, SidArcadeArt.Icon("ring"), new Color(1, 0.97f, 0.85f, 0.9f), 0, 0, 60, 60, false);
            r.rectTransform.CC(uv.x * RoomW, uv.y * RoomH, 60, 60);
            ArcFx.Pop(r, 0.5f); ArcFx.Life(r, 0.65f, 0.4f);
        }

        void Inspect(Thing t) { toast.Show(t.message, ArcUI.A(SidUI.Hex("#5A4636"), 0.95f), 2.3f); Sfx("paper", 0.4f); }

        void OpenClue(Clue c, bool review)
        {
            bool got = collected.Contains(c.id);
            GameObject root = null;
            var card = ArcUI.Modal(Stage, 760, 600, out root, () => { if (root) UnityEngine.Object.Destroy(root); }, "Clue");
            Push(root);
            ArcUI.Txt(card, got ? "COLLECTED EVIDENCE" : "SOMETHING INTERESTING...", 20, ArcUI.Heavy, ArcUI.Violet, TextAnchor.MiddleCenter, 40, 40, 680, 30);
            var ic = ArcUI.Img(card, ClueIcon(c.icon), Color.white, 330, 84, 100, 100); ArcFx.Pop(ic, 0.4f, 0.1f);
            ArcUI.Txt(card, "Found near the " + c.location, 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 40, 196, 680, 32);
            ArcUI.Txt(card, c.title, 44, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 40, 230, 680, 62);
            ArcUI.Txt(card, c.description, 26, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperCenter, 70, 304, 620, 130);
            if (got) ArcUI.Btn(card, review && stage == 2 ? "Close" : "Return to room", () => UnityEngine.Object.Destroy(root), ArcUI.Look.Cream, 200, 486, 360, 76, 26);
            else ArcUI.Btn(card, "Collect evidence", () => { UnityEngine.Object.Destroy(root); Collect(c.id); }, ArcUI.Look.Sage, 200, 486, 360, 76, 26, "plus");
            var x = SidUI.CloseButton(card, () => UnityEngine.Object.Destroy(root), 56); ((RectTransform)x.transform).TL(680, 24, 56, 56);
            Sfx("paper", 0.5f);
        }

        void Collect(string id)
        {
            if (collected.Contains(id)) return;
            collected.Add(id);
            if (hinted == id) hinted = null;
            Progress();
            Sfx("ui_chime", 0.7f);
            Refresh();
            if (collected.Count == Evidence.Length)
                Later(0.5f, () =>
                {
                    ArcUI.Dialog(Stage, null, "All evidence collected", "It's time to question the suspects.", out var r,
                        ("Question the suspects", () => { stage = 2; StageTwo(); }, ArcUI.Look.Sage, "right"));
                    Push(r, false);
                });
        }

        void Hint()
        {
            var left = Evidence.Where(c => !collected.Contains(c.id)).ToList();
            if (left.Count == 0) return;
            var c = left[UnityEngine.Random.Range(0, left.Count)];
            hinted = c.id; hintLeft = 1.9f;
            toast.Hint(c.hint);
            Sfx("chime_soft", 0.6f);
            Refresh();
        }

        public override void Tick(float dt)
        {
            if (stage == 1 && hinted != null && (hintLeft -= dt) <= 0) { hinted = null; Refresh(); }
        }

        // ================================================================== stage 2: find the lie
        void StageTwo()
        {
            ClearStage();
            Backdrop();
            var hud = ArcUI.Hud(Stage);
            ArcUI.Badge(hud, "magnifier", "Stage 2 · Find the lie", 16, 14, 360);
            ArcUI.Txt(hud, "Read each statement against the evidence. Who isn't telling the truth?", 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 400, 0, 900, 84);
            hintB = ArcUI.Btn(hud, "Give me a hint", () => { hintLevel = Mathf.Min(hintLevel + 1, Hints.Length); Sfx("chime_soft", 0.6f); ShowHints(); }, ArcUI.Look.Hint, ArcGame.W - 340, 8, 284, 66, 23, null, "sparkles");

            ArcUI.Txt(Stage, "Suspects", 36, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 44, 104, 400, 50);
            ArcUI.Txt(Stage, "4 statements", 20, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleRight, 640, 104, 260, 50);
            for (int i = 0; i < Suspects.Length; i++)
            {
                var s = Suspects[i];
                var b = ArcUI.Btn(Stage, null, () => Statement(s), ArcUI.Look.Cream, 40, 158 + i * 152, 870, 140, 22, null, null, false);
                var face = b.transform.Find("Face"); UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                Portrait(face, s, 70, 66, 92);
                ArcUI.Txt(face, s.name, 28, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 136, 10, 400, 38);
                ArcUI.Txt(face, s.role.ToUpperInvariant(), 17, ArcUI.Heavy, s.color, TextAnchor.MiddleLeft, 540, 14, 300, 30);
                ArcUI.Txt(face, s.detail, 19, ArcUI.Body, ArcUI.InkSoft, TextAnchor.MiddleLeft, 136, 44, 700, 28);
                var q = ArcUI.Txt(face, s.statement.Trim('“', '”'), 20, ArcUI.Body, ArcUI.Ink, TextAnchor.UpperLeft, 136, 74, 700, 56);
                q.fontStyle = FontStyle.Italic; q.verticalOverflow = VerticalWrapMode.Truncate;
            }

            ArcUI.Txt(Stage, "Evidence you collected", 36, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 954, 104, 600, 50);
            ArcUI.Txt(Stage, collected.Count + " clues", 20, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleRight, 1540, 104, 260, 50);
            var list = Evidence.Where(c => collected.Contains(c.id)).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                var b = ArcUI.Btn(Stage, null, () => OpenClue(c, true), ArcUI.Look.Cream, 950 + (i % 2) * 430, 158 + (i / 2) * 104, 416, 92, 22, null, null, false);
                var face = b.transform.Find("Face"); UnityEngine.Object.Destroy(face.Find("HStack").gameObject);
                ArcUI.Img(face, ClueIcon(c.icon), Color.white, 14, 12, 62, 62);
                ArcUI.Txt(face, c.location.ToUpperInvariant(), 15, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleLeft, 88, 8, 300, 24);
                ArcUI.Fit(ArcUI.Txt(face, c.title, 23, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 88, 32, 310, 40), 14);
            }
            hintBox = ArcUI.Box(Stage, "Hints", 950, 476, 846, 300);
            ShowHints();

            // who is lying?
            var ans = ArcUI.CardPanel(Stage, 40, 774, 1760, 112, null, false, "Answer");
            ArcUI.Txt(ans.transform, "Who is lying?", 34, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 30, 0, 300, 112);
            for (int i = 0; i < Suspects.Length; i++)
            {
                var s = Suspects[i];
                ArcUI.Btn(ans.transform, s.name, () => Confirm(s), ArcUI.Look.Cream, 330 + i * 320, 20, 300, 72, 25);
            }
            wrongT = ArcUI.Txt(Stage, "", 22, ArcUI.Bold, ArcUI.Bad, TextAnchor.MiddleCenter, 0, 732, ArcGame.W, 36, "Wrong");
        }

        void ShowHints()
        {
            if (!hintBox) return;
            SidUI.Clear(hintBox);
            if (hintLevel == 0) return;
            var p = ArcUI.Panel(hintBox, SidUI.Hex("#F4EDFF"), 0, 0, 846, 50 + hintLevel * 62, SidUI.RoundLg, "Hint box");
            ArcUI.Txt(p.transform, "HINTS", 18, ArcUI.Heavy, ArcUI.Hint, TextAnchor.MiddleLeft, 24, 10, 300, 30);
            for (int i = 0; i < hintLevel; i++)
                ArcUI.Txt(p.transform, (i + 1) + ".  " + Hints[i], 22, ArcUI.Bold, SidUI.Hex("#5B3BA8"), TextAnchor.UpperLeft, 24, 44 + i * 62, 800, 58);
            ArcUI.Enable(hintB, hintLevel < Hints.Length);
            if (hintLevel >= Hints.Length) ArcUI.SetText(hintB, "All hints revealed");
        }

        static void Portrait(Transform parent, Suspect s, float cx, float cy, float size)
        {
            var disc = ArcUI.Img(parent, SidUI.Circle, s.color, 0, 0, size, size); disc.rectTransform.CC(cx, cy, size, size);
            var ring = ArcUI.Img(disc.transform, SidUI.Ring, new Color(1, 1, 1, 0.6f), 0, 0, size, size);
            ArcUI.Txt(disc.transform, s.initials, (int)(size * 0.38f), ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, size, size);
        }

        void Statement(Suspect s)
        {
            GameObject root = null;
            var card = ArcUI.Modal(Stage, 820, 560, out root, () => UnityEngine.Object.Destroy(root), "Statement");
            Push(root);
            Portrait(card, s, 410, 100, 120);
            ArcUI.Txt(card, "SUSPECT STATEMENT", 18, ArcUI.Heavy, s.color, TextAnchor.MiddleCenter, 40, 170, 740, 28);
            ArcUI.Txt(card, s.name, 42, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 40, 198, 740, 58);
            ArcUI.Txt(card, s.role + " · " + s.detail, 21, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 40, 256, 740, 36);
            var quote = ArcUI.Panel(card, SidUI.Hex("#F6EBD8"), 60, 306, 700, 160, SidUI.RoundLg, "Quote");
            var t = ArcUI.Txt(quote.transform, s.statement, 25, ArcUI.Body, ArcUI.Ink, TextAnchor.MiddleCenter, 24, 10, 652, 140); t.fontStyle = FontStyle.Italic;
            ArcUI.Btn(card, "Close", () => UnityEngine.Object.Destroy(root), ArcUI.Look.Cream, 290, 478, 240, 64, 24);
        }

        void Confirm(Suspect s)
        {
            if (wrongT) wrongT.text = "";
            GameObject r = null;
            ArcUI.Dialog(Stage, null, "Are you sure?", "Are you sure " + s.name + " is the person who isn't telling the truth?", out var made,
                ("No", () => UnityEngine.Object.Destroy(r), ArcUI.Look.Cream, null),
                ("Yes", () => { UnityEngine.Object.Destroy(r); Answer(s); }, ArcUI.Look.Sage, "check"));
            r = made;
            Push(r);
        }

        void Answer(Suspect s)
        {
            if (s.id != Solution)
            {
                Sfx("ui_error", 0.6f);
                wrongT.text = "Not quite. Something in the evidence doesn't support that conclusion. Take another look.";
                ArcFx.Shake(wrongT, 0.4f);
                return;
            }
            Complete();
            ArcUI.Confetti(Stage);
            GameObject root;
            var card = ArcUI.Modal(Stage, 1000, 720, out root, null, "Solved");
            Push(root, false);
            var seal = ArcUI.Panel(card, ArcUI.Good, 460, 34, 80, 80, SidUI.Pill, "Seal"); ArcUI.Icon(seal.transform, "check", Color.white, 40, 40, 50); ArcFx.Pop(seal, 0.4f, 0.1f);
            ArcUI.Txt(card, "CASE STAGE COMPLETE", 20, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleCenter, 40, 124, 920, 30);
            ArcUI.Txt(card, "You found the lie!", 52, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 40, 154, 920, 70);
            ArcUI.Txt(card, "Eleanor said she never went near the stitching chair. But you found a pearl button with dark green thread behind that chair, and Eleanor's dark green cardigan has matching pearl buttons. The evidence shows that Eleanor was near the chair, so that part of her statement cannot be true.",
                23, ArcUI.Body, ArcUI.InkSoft, TextAnchor.UpperCenter, 70, 234, 860, 150);
            var note = ArcUI.Panel(card, SidUI.Hex("#EDF0E7"), 90, 394, 820, 90, SidUI.Round, "Note");
            var nt = ArcUI.Txt(note.transform, "That doesn't prove Eleanor took the sampler. It only proves that part of her story isn't true.", 22, ArcUI.Body, ArcUI.Ink, TextAnchor.MiddleCenter, 20, 0, 780, 90); nt.fontStyle = FontStyle.Italic;
            ArcUI.Txt(card, "You searched the room, collected the evidence, and found the statement that didn't match the facts.", 22, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 70, 494, 860, 70);
            ArcUI.Btn(card, "Play again", () => Build(), ArcUI.Look.Sage, 220, 600, 270, 76, 26, "restart");
            ArcUI.Btn(card, "All games", BackToMenu, ArcUI.Look.Cream, 510, 600, 270, 76, 26, "left");
        }

        public override string AutoPlay()
        {
            if (stage == 1) { foreach (var c in Evidence) Collect(c.id); return "collected all " + Evidence.Length + " clues"; }
            CloseOverlays(); Answer(Suspects.First(s => s.id == Solution)); return "named Eleanor";
        }
    }
}
