using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Missing Thimble (StitchingGame "stitcher" pack): word cases of four puzzles each — unscramble a
    /// word, fill the missing letters, or find the link word that ends one word and starts the next.  Click or type
    /// the letter tiles, then Check (Enter).  Wrong tries and hints cost stars; every hint ladder ends in "Show answer"
    /// so nobody gets stuck.</summary>
    public sealed class ArcMissingThimble : ArcGame
    {
        const string Game = "missing-thimble";
        sealed class Round { public string type, answer, pattern, clue, nudge, before, after, decoys = ""; public string[] alt = new string[0]; public string[] hints; public string id; }
        sealed class Case { public string emoji, id; public Round[] rounds; }
        sealed class Difficulty { public string id, name, emoji; public bool showPositions; public string[] plan; public Case[] cases; }

        static Round An(string answer, string clue, string nudge, params string[] alt) => new Round { type = "anagram", answer = answer, clue = clue, nudge = nudge, alt = alt };
        static Round Mi(string answer, string pattern, string decoys, string clue, string nudge) => new Round { type = "missing", answer = answer, pattern = pattern, decoys = decoys, clue = clue, nudge = nudge };
        static Round Li(string answer, string before, string after, string nudge, string decoys = "") => new Round { type = "link", answer = answer, before = before, after = after, nudge = nudge, decoys = decoys };
        static Case C(string emoji, params Round[] r) => new Case { emoji = emoji, rounds = r };

        static Difficulty[] all;
        static Difficulty[] All
        {
            get
            {
                if (all != null) return all;
                all = new[]
                {
                    new Difficulty { id = "easy", name = "Easy", emoji = "yarn", showPositions = true, plan = new[] { "letter", "decoys", "letter" }, cases = new[] {
                        C("basket", An("YARN", "Soft spun wool, wound into a ball", "Rhymes with “barn”", "NARY"), An("PIN", "Small and sharp, it holds fabric together", "Rhymes with “thin”", "NIP"), Mi("BUTTON", "B_TT_N", "E", "A small round fastener", "You'll find a row down a cardigan"), Li("CUP", "TEA", "CAKE", "You drink from it")),
                        C("couch", An("KNIT", "Make a scarf with two needles", "The K is silent"), An("SEAM", "Where two pieces of fabric are sewn", "Sounds like “seem”", "SAME", "MESA"), Mi("THREAD", "TH_EA_", "O", "Pass it through a needle's eye", "It comes on a spool"), Li("BOW", "RAIN", "TIE", "Tie one in a ribbon")),
                        C("socks", An("FELT", "Thick fabric made of pressed wool", "Also the past tense of “feel”", "LEFT"), An("LACE", "Delicate fabric full of pretty holes", "It also ties your shoes"), Mi("POCKET", "P_CK_T", "A", "A pouch sewn into trousers", "Keep your keys in it"), Li("CHAIR", "ARM", "LIFT", "Something you sit on")),
                        C("scissors", An("SNIP", "A quick little cut with scissors", "Rhymes with “trip”", "SPIN", "PINS", "NIPS"), An("WOOL", "A sheep's fluffy coat", "Baa!"), Mi("APRON", "A_RO_", "E", "Tie it on to keep your clothes clean", "Worn in the kitchen, too"), Li("NOTE", "FOOT", "BOOK", "A short written message")),
                        C("yarn", An("HOOP", "A ring that holds embroidery tight", "Spin one round your waist"), An("BEAD", "A tiny ball strung on a necklace", "Rhymes with “need”", "BADE"), Mi("QUILT", "Q_IL_", "A", "A warm patchwork blanket", "It covers a bed"), Li("BAND", "HEAD", "STAND", "A strip of fabric, or a group making music")),
                    } },
                    new Difficulty { id = "medium", name = "Medium", emoji = "needle", showPositions = false, plan = new[] { "decoys", "letter" }, cases = new[] {
                        C("thread", An("SPOOL", "A little reel for thread", "Rhymes with “pool”", "LOOPS", "POLOS", "SLOOP"), Mi("RIBBON", "R_BB__", "AE", "A satin strip tied in a bow", "Wrap a present with it"), Li("POINT", "NEEDLE", "LESS", "The sharp end", "ES"), An("STITCH", "One loop of thread through fabric", "A ___ in time saves nine")),
                        C("sparkles", An("SATIN", "A smooth, shiny fabric", "It gleams like a ribbon", "STAIN", "SAINT", "ANTIS"), Mi("VELVET", "V_LV__", "AO", "Soft fabric with a plush pile", "Royal robes are made of it"), Li("WORK", "PATCH", "SHOP", "The opposite of play", "AE"), An("PLEAT", "A neat fold pressed into a skirt", "Rhymes with “neat”", "PETAL", "LEAPT", "PLATE", "PALET")),
                        C("scissors", An("SHEARS", "Big scissors for fabric", "Also used on sheep", "SHARES", "RASHES"), Mi("COTTON", "C__TON", "AI", "Soft fabric from a fluffy plant", "Most T-shirts are made of it"), Li("BOARD", "CUP", "WALK", "A plank of wood", "ER"), An("TAILOR", "Someone who makes suits to measure", "Rhymes with “sailor”")),
                        C("button", An("DENIM", "Sturdy blue cotton", "Jeans are made of it", "MINED"), Mi("BOBBIN", "BO_B__", "EU", "A tiny spool inside a sewing machine", "Rhymes with “robin”"), Li("PRINT", "FINGER", "OUT", "Detectives dust for these", "AE"), An("ZIPPER", "Metal teeth that close a jacket", "It goes zzzip!")),
                        C("gift", An("BRAID", "Three strands woven together", "You can wear your hair in one", "RABID"), Mi("FLEECE", "F_EE_E", "AI", "A cosy, fuzzy fabric", "A sheep's coat has one"), Li("STEP", "DOOR", "LADDER", "One stair", "AO"), An("MITTEN", "A glove without fingers", "Three little kittens lost theirs")),
                    } },
                    new Difficulty { id = "hard", name = "Hard", emoji = "magnifier", showPositions = false, plan = new[] { "letter" }, cases = new[] {
                        C("magnifier", An("PINCUSHION", "A plump pillow bristling with pins", "Often shaped like a tomato"), Mi("EMBROIDERY", "EMBR__D_R_", "AUO", "Stitching that paints pictures", "Think hoops, floss and satin stitch"), Li("BARE", "THREAD", "FOOT", "Worn so thin you can see through it", "LDO"), An("THIMBLE", "A metal cap for your fingertip", "The missing object itself!")),
                        C("star", An("MEASURE", "Check the length with a tape", "Tape ___"), Mi("TAPESTRY", "T_P_ST_Y", "IOU", "A woven wall hanging", "It tells a story in thread"), Li("LIGHT", "MOON", "HOUSE", "The opposite of dark", "AER"), An("CROCHET", "Make lace with one hooked needle", "Sounds like “crow-shay”")),
                        C("sunflower", An("PATCHWORK", "Small pieces sewn into one design", "Patches that work together"), Mi("BUTTONHOLE", "B_TT_NH_L_", "AIR", "The slit a button slips through", "A hole for a button"), Li("FLOWER", "SUN", "POT", "It blooms in the garden", "AIS"), An("CASHMERE", "Very soft wool from a goat", "Named after a Himalayan region")),
                        C("triangle_ruler", An("SCISSORS", "Two blades joined in the middle", "Rock, paper, ___"), Mi("CORDUROY", "C_RD_R_Y", "AEI", "A ridged cotton fabric", "Soft stripes you can feel"), Li("WHEEL", "PIN", "BARROW", "Round, and it turns", "ALO"), An("NEEDLEWORK", "Sewing and embroidery, all together", "Work done with a needle")),
                        C("trophy", An("UPHOLSTERY", "The padding and fabric on a sofa", "Cushions and covers on furniture"), Mi("SEAMSTRESS", "S_AMST_E_S", "OIU", "A woman who sews for a living", "She sews seams"), Li("PLACE", "FIRE", "MAT", "A spot or location", "IOR"), An("DRESSMAKER", "Someone who sews gowns", "A maker of dresses")),
                    } },
                };
                foreach (var d in all)
                    for (int c = 0; c < d.cases.Length; c++)
                    {
                        d.cases[c].id = d.id + "-" + (c + 1);
                        for (int r = 0; r < d.cases[c].rounds.Length; r++)
                        {
                            var rd = d.cases[c].rounds[r];
                            rd.id = d.cases[c].id + "-" + (r + 1);
                            rd.hints = new[] { "nudge" }.Concat(d.plan).ToArray();
                        }
                    }
                return all;
            }
        }
        static readonly string[] Praise = { "Untangled!", "Sharp as a needle!", "Sew clever!", "Case cracked!", "Brilliant!", "Spot on!" };
        static readonly (string type, string name, string emoji)[] Types = { ("anagram", "Unscramble", "shuffle"), ("missing", "Missing letters", "thread"), ("link", "Link word", "knot") };
        static readonly (float min, string title, string emoji, string note)[] Ranks =
        {
            (0.9f, "Master Sleuth", "magnifier", "Not a single thread out of place. The whole village is talking about you."),
            (0.7f, "Sharp-eyed Detective", "glasses", "Quick thinking and a way with words. Grandma Maple is very impressed."),
            (0.4f, "Clever Apprentice", "thread", "You untangled the tricky ones. A few more cases and you'll be head sleuth."),
            (0f, "Curious Beginner", "yarn", "Every great detective starts somewhere. Try again and see how many stars you can stitch."),
        };

        // ================================================================== state
        int diffIndex; Difficulty diff; Case kase; int caseIndex, roundIndex;
        readonly List<(Round round, int stars, bool revealed, float time, int wrong, int hints)> results = new List<(Round, int, bool, float, int, int)>();
        // the round
        Round round; List<(char letter, bool decoy)> tiles; List<int> order; int?[] placed; bool[] locked; bool decoysRemoved;
        Dictionary<int, bool> marks = new Dictionary<int, bool>();
        int hintStep, wrongTries, hintsUsed; List<string> nudges = new List<string>(); string lastWrong;
        bool solved, revealed, paused; float roundTime, caseTime; string status; Color statusC;
        RectTransform card, slotsBox, bankBox, actionsBox, solvedBox; Text statusT, timeT, starsT; GameObject pauseCard, helpCard;

        public override void Build() { diffIndex = Mathf.Clamp(SidArcadeRecords.Int(Game, "difficulty"), 0, 2); Menu(); }

        // ================================================================== menu
        void Menu()
        {
            ClearStage(); diff = null; round = null;
            Backdrop(SidUI.Hex("#FFF8EA"), SidUI.Hex("#F2E0BE"));
            ArcUI.TitleScreen(Stage, "The Missing Thimble", "Crack each word case to find Grandma Maple's thimble.", out var hero, out var content, ShowHelp);
            string t = "THIMBLE";
            for (int i = 0; i < t.Length; i++) { var tile = SidArcadeCatalog.LetterTile(hero, t[i].ToString(), 380 - 3 * 96 + i * 96, 150 + (i % 2) * 22, 84, i * 4 - 12); ArcFx.Pop(tile, 0.4f, 0.1f + i * 0.07f); }
            var items = All.Select(d => (d.name, d.emoji, SidArcadeRecords.Int(Game, "cases-" + d.id))).ToArray();
            List<Button> tabs = null;
            tabs = ArcUI.Tabs(content, 150, 0, 800, items, diffIndex, i => { diffIndex = i; SidArcadeRecords.SetInt(Game, "difficulty", i); ArcUI.SelectTab(tabs, i); Sfx("ui_hover", 0.5f); });
            ArcUI.Btn(content, "Play", () => PlayNew(diffIndex), ArcUI.Look.Neon, 350, 170, 400, 96, 38, "play");
            ArcUI.Txt(content, "Each case is four word puzzles. Type or click letters, Enter checks.", 22, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 0, 290, 1100, 40);
        }

        void ShowHelp()
        {
            if (helpCard) UnityEngine.Object.Destroy(helpCard);
            helpCard = ArcUI.Help(Stage, "How to play", new[] { ("pencil", "Click or type letters to spell the answer"), ("knot", "Link word: it ends the first word and starts the second"), ("sparkles", "Press Check (or Enter)"), ("star", "Wrong tries and hints cost a star") },
                () => { if (helpCard) UnityEngine.Object.Destroy(helpCard); });
            Push(helpCard);
        }

        void PlayNew(int di)
        {
            var d = All[di];
            var q = SidArcadeRecords.Str(Game, "deck-" + d.id).Split(',').Where(s => s.Length > 0).Select(int.Parse).Where(i => i < d.cases.Length).ToList();
            int last = SidArcadeRecords.Int(Game, "last-" + d.id, -1);
            if (q.Count == 0) { q = Enumerable.Range(0, d.cases.Length).OrderBy(_ => UnityEngine.Random.value).ToList(); if (q.Count > 1 && q[0] == last) { q.Add(q[0]); q.RemoveAt(0); } }
            int idx = q[0]; q.RemoveAt(0);
            SidArcadeRecords.SetStr(Game, "deck-" + d.id, string.Join(",", q)); SidArcadeRecords.SetInt(Game, "last-" + d.id, idx);
            StartCase(di, idx);
        }

        void StartCase(int di, int ci)
        {
            diffIndex = di; diff = All[di]; caseIndex = ci; kase = diff.cases[ci];
            results.Clear(); roundIndex = 0; caseTime = 0; paused = false;
            Sfx("paper", 0.5f);
            StartRound();
        }

        // ================================================================== a round
        static string Given(Round r, int i) => r.type != "missing" || r.pattern[i] == '_' ? null : r.pattern[i].ToString();
        static List<int> Open(Round r) => Enumerable.Range(0, r.answer.Length).Where(i => Given(r, i) == null).ToList();

        void StartRound()
        {
            round = kase.rounds[roundIndex];
            var open = Open(round);
            tiles = open.Select(i => (round.answer[i], false)).Concat(round.decoys.Select(c => (c, true))).ToList();
            order = ShuffleOrder(Enumerable.Range(0, tiles.Count).ToList());
            placed = new int?[round.answer.Length]; locked = new bool[round.answer.Length];
            decoysRemoved = false; marks.Clear(); hintStep = 0; wrongTries = 0; hintsUsed = 0; nudges.Clear(); lastWrong = null;
            solved = false; revealed = false; roundTime = 0; status = null;
            BuildRound();
        }

        // the basket order must never spell the answer (or an accepted real word) by accident
        List<int> ShuffleOrder(List<int> current)
        {
            var next = current;
            for (int attempt = 0; attempt < 30; attempt++)
            {
                next = current.OrderBy(_ => UnityEngine.Random.value).ToList();
                string letters = new string(next.Where(id => !tiles[id].decoy).Select(id => tiles[id].letter).ToArray());
                string blanks = new string(Open(round).Select(i => round.answer[i]).ToArray());
                bool spells = letters == blanks || round.alt.Contains(letters);
                bool unchanged = next.SequenceEqual(current);
                if (!spells && (!unchanged || current.Count < 2)) break;
            }
            return next;
        }

        bool Available(int id) => !placed.Contains(id) && !(decoysRemoved && tiles[id].decoy);
        int? NextSlot => solved ? (int?)null : Open(round).Where(i => placed[i] == null && !locked[i]).Select(i => (int?)i).FirstOrDefault();
        string Word => new string(Enumerable.Range(0, round.answer.Length).Select(i => Given(round, i)?[0] ?? (placed[i] == null ? ' ' : tiles[placed[i].Value].letter)).ToArray());
        bool HintUsable(string h) => h == "letter" ? Open(round).Count(i => !locked[i]) >= 2 : h == "decoys" ? !decoysRemoved && tiles.Any(t => t.decoy) : true;
        int NextHintIndex { get { for (int i = hintStep; i < round.hints.Length; i++) if (HintUsable(round.hints[i])) return i; return -1; } }
        int HintsLeft => Enumerable.Range(hintStep, Math.Max(0, round.hints.Length - hintStep)).Count(i => HintUsable(round.hints[i]));
        static int ScoreRound(int wrong, int hints, bool revealed) { if (revealed) return 0; int p = wrong + hints; return p == 0 ? 3 : p <= 2 ? 2 : 1; }

        void BuildRound()
        {
            ClearStage();
            Backdrop(SidUI.Hex("#FFF8EA"), SidUI.Hex("#F2E0BE"));
            var hud = ArcUI.Hud(Stage);
            ArcUI.Badge(hud, diff.emoji, diff.name, 16, 14, 220);
            for (int i = 0; i < kase.rounds.Length; i++)
            {
                var dot = ArcUI.Panel(hud, i < results.Count ? ArcUI.Good : i == roundIndex ? ArcUI.Gold : ArcUI.Line, 820 + i * 52, 30, 30, 30, SidUI.Pill, "Dot");
                if (i == roundIndex) ArcFx.Pulse(dot, 0.12f, 5);
            }
            starsT = ArcUI.Chip(hud, "star", "", ArcGame.W - 560, 14, 150, 56);
            timeT = ArcUI.Chip(hud, "stopwatch", "0:00", ArcGame.W - 396, 14, 170, 56, null, true);
            ArcUI.Btn(hud, null, () => SetPaused(true), ArcUI.Look.Cream, ArcGame.W - 210, 12, 150, 60, 22, "pause");

            card = (RectTransform)ArcUI.CardPanel(Stage, 200, 106, 1440, 784).transform;
            var type = Types.First(t => t.type == round.type);
            var chip = ArcUI.Panel(card, SidUI.Hex("#F6EBD8"), 34, 28, 300, 52, SidUI.Pill, "Type");
            ArcUI.Emoji(chip.transform, type.emoji, 34, 26, 40);
            ArcUI.Txt(chip.transform, type.name, 23, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleLeft, 64, 0, 230, 52);
            ArcUI.Txt(card, "Word " + (roundIndex + 1) + " of " + kase.rounds.Length, 22, ArcUI.Heavy, ArcUI.InkSoft, TextAnchor.MiddleRight, 1000, 28, 400, 52);
            if (round.clue != null) ArcUI.Txt(card, round.clue, 36, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleCenter, 60, 92, 1320, 60, "Clue");
            else ArcUI.Txt(card, "Find the word that finishes the first word and starts the second.", 30, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleCenter, 60, 92, 1320, 60, "Clue");
            slotsBox = ArcUI.Box(card, "Slots", 40, 168, 1360, 130);
            statusT = ArcUI.Txt(card, "", 26, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 60, 304, 1320, 44, "Status");
            bankBox = ArcUI.Box(card, "Bank", 40, 420, 1360, 130);
            actionsBox = ArcUI.Box(card, "Actions", 40, 650, 1360, 100);
            solvedBox = ArcUI.Box(card, "Solved", 40, 380, 1360, 380);
            RefreshRound();
        }

        void RefreshRound()
        {
            int total = results.Sum(r => r.stars);
            starsT.text = total.ToString();
            // the answer row (with link words around it)
            SidUI.Clear(slotsBox);
            int n = round.answer.Length;
            float extra = round.type == "link" ? 2 : 0;
            float size = Mathf.Min(104, (1360 - 40 - extra * 260) / n - 10);
            float rowW = n * (size + 10) - 10 + (round.type == "link" ? 2 * (240 + 40) : 0), x = (1360 - rowW) / 2;
            if (round.type == "link") { LinkWord(round.before, x, 240, true); x += 280; }
            for (int i = 0; i < n; i++)
            {
                string given = Given(round, i); int? t = placed[i];
                Color face = given != null ? SidUI.Hex("#EDE3D0") : t != null ? SidUI.Hex("#FFF1CC") : SidUI.Hex("#FBF6EC");
                if (marks.TryGetValue(i, out var right)) face = right ? SidUI.Hex("#D6F0E1") : SidUI.Hex("#FBD9D4");
                if (locked[i]) face = SidUI.Hex("#FFE6A6");
                int k = i;
                var b = ArcUI.Btn(slotsBox, null, () => LiftAt(k), ArcUI.Look.Cream, x, (130 - size) / 2, size, size, 22, null, null, false);
                b.targetGraphic.color = face;
                var faceT = b.transform.Find("Face"); UnityEngine.Object.Destroy(faceT.Find("HStack").gameObject);
                string letter = given ?? (t != null ? tiles[t.Value].letter.ToString() : "");
                if (letter == "") { var d = ArcUI.Img(faceT, SidArcadeArt.DashedBox(), ArcUI.A(ArcUI.InkSoft, 0.4f), 6, 6, size - 12, size - 12, false); if (k == NextSlot) ArcFx.Pulse(d, 0.05f, 6); }
                else ArcUI.Txt(faceT, letter, (int)(size * 0.58f), ArcUI.Display, given != null ? ArcUI.InkSoft : locked[i] ? SidUI.Hex("#9A6A10") : SidUI.Hex("#476B63"), TextAnchor.MiddleCenter, 0, 0, size, size - 6);
                x += size + 10;
            }
            if (round.type == "link") { x += 30; LinkWord(round.after, x, 240, false); }

            statusT.text = status ?? ""; statusT.color = statusC;
            // nudges pinned under the status
            var old = card.Find("Nudges"); if (old) UnityEngine.Object.Destroy(old.gameObject);
            if (nudges.Count > 0 && !solved)
            {
                var nb = ArcUI.Box(card, "Nudges", 60, 350, 1320, 56);
                var pin = ArcUI.Panel(nb, SidUI.Hex("#F4EDFF"), (1320 - Mathf.Min(1320, 80 + nudges.Last().Length * 13)) / 2, 0, Mathf.Min(1320, 80 + nudges.Last().Length * 13), 52, SidUI.Pill, "Nudge");
                ArcUI.Emoji(pin.transform, "bulb", 30, 26, 36);
                ArcUI.Txt(pin.transform, nudges.Last(), 22, ArcUI.Bold, SidUI.Hex("#5B3BA8"), TextAnchor.MiddleLeft, 56, 0, pin.rectTransform.sizeDelta.x - 70, 52);
            }

            SidUI.Clear(bankBox); SidUI.Clear(actionsBox); SidUI.Clear(solvedBox);
            bankBox.gameObject.SetActive(!solved); actionsBox.gameObject.SetActive(!solved); solvedBox.gameObject.SetActive(solved);
            if (!solved)
            {
                float ts = 100, bw = order.Count * (ts + 14) - 14, bx = (1360 - bw) / 2;
                foreach (int id in order)
                {
                    bool av = Available(id);
                    if (av)
                    {
                        int tid = id;
                        var b = ArcUI.Btn(bankBox, null, () => PlaceTile(tid), ArcUI.Look.Cream, bx, 10, ts, ts, 22, null, null, false);
                        var f = b.transform.Find("Face"); UnityEngine.Object.Destroy(f.Find("HStack").gameObject);
                        b.targetGraphic.color = SidUI.Hex("#FFF1CC"); b.GetComponent<Image>().color = SidUI.Hex("#9A683D");
                        ArcUI.Txt(f, tiles[id].letter.ToString(), 58, ArcUI.Display, SidUI.Hex("#476B63"), TextAnchor.MiddleCenter, 0, 0, ts, ts - 6);
                    }
                    else ArcUI.Img(bankBox, SidArcadeArt.DashedBox(), ArcUI.A(ArcUI.InkSoft, 0.25f), bx, 10, ts, ts, false);
                    bx += ts + 14;
                }
                float ax = (1360 - (4 * 250 + 3 * 20)) / 2;
                ArcUI.Btn(actionsBox, "Shuffle", Shuffle, ArcUI.Look.Cream, ax, 10, 250, 76, 25, "shuffle");
                ArcUI.Btn(actionsBox, "Clear", ClearAnswer, ArcUI.Look.Cream, ax + 270, 10, 250, 76, 25, "backspace");
                int left = HintsLeft;
                var hb = ArcUI.Btn(actionsBox, NextHintIndex < 0 ? "Show answer" : "Hint (" + left + ")", TakeHint, ArcUI.Look.Hint, ax + 540, 10, 250, 76, 25, null, "bulb");
                ArcUI.Btn(actionsBox, "Check", Check, ArcUI.Look.Sage, ax + 810, 10, 250, 76, 27, "check");
            }
            else
            {
                var last = results.Last();
                ArcUI.Txt(solvedBox, revealed ? "It was “" + round.answer + "”" : Praise[roundIndex % Praise.Length], 54, ArcUI.Display, revealed ? ArcUI.InkSoft : ArcUI.SageDark, TextAnchor.MiddleCenter, 0, 20, 1360, 74);
                if (round.type == "link") ArcUI.Txt(solvedBox, round.before + round.answer + " · " + round.answer + round.after, 30, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleCenter, 0, 96, 1360, 44);
                ArcUI.Stars(solvedBox, last.stars, 3, 680, 186, 76, true);
                bool lastRound = roundIndex == kase.rounds.Length - 1;
                ArcUI.Btn(solvedBox, lastRound ? "Close the case" : "Next word", NextRound, ArcUI.Look.Sage, 530, 268, 300, 80, 28, "right");
            }
        }

        void LinkWord(string w, float x, float width, bool before)
        {
            var p = ArcUI.Panel(slotsBox, SidUI.Hex("#E9F2EC"), x, 25, width, 80, SidUI.RoundLg, "Link " + w);
            ArcUI.Fit(ArcUI.Txt(p.transform, w, 40, ArcUI.Display, ArcUI.SageDark, TextAnchor.MiddleCenter, 8, 0, width - 16, 80), 16);
            var j = ArcUI.Icon(slotsBox, "plus", ArcUI.InkSoft, before ? x + width + 20 : x - 20, 65, 26);
        }

        void Say(string text, Color c) { status = text; statusC = c; }

        void PlaceTile(int id)
        {
            if (solved || paused || !Available(id)) return;
            var slot = NextSlot;
            if (slot == null) { Say("All filled, click Check", ArcUI.Ink); RefreshRound(); return; }
            placed[slot.Value] = id; marks.Remove(slot.Value);
            Sfx("place", 0.55f);
            RefreshRound();
        }

        void TypeLetter(char letter)
        {
            var id = order.Where(i => tiles[i].letter == letter && Available(i)).Select(i => (int?)i).FirstOrDefault();
            if (id == null) { Say("No spare “" + letter + "”", ArcUI.Ink); RefreshRound(); return; }
            PlaceTile(id.Value);
        }

        void LiftAt(int i)
        {
            if (solved || paused || locked[i] || placed[i] == null) return;
            placed[i] = null; marks.Remove(i);
            Sfx("pop", 0.4f);
            RefreshRound();
        }

        void Backspace()
        {
            var open = Open(round); for (int k = open.Count - 1; k >= 0; k--) { int i = open[k]; if (placed[i] != null && !locked[i]) { LiftAt(i); return; } }
        }

        void ClearAnswer()
        {
            if (solved) return;
            for (int i = 0; i < placed.Length; i++) if (!locked[i]) placed[i] = null;
            marks.Clear(); Sfx("pop", 0.4f); RefreshRound();
        }

        void Shuffle() { if (solved) return; order = ShuffleOrder(order); Sfx("fabric", 0.5f); RefreshRound(); }

        void Check()
        {
            if (solved || paused) return;
            var open = Open(round);
            int filled = open.Count(i => placed[i] != null);
            if (filled < open.Count) { Say((open.Count - filled) + " to go", ArcUI.Ink); RefreshRound(); return; }
            string word = Word;
            if (word == round.answer) { Finish(false); return; }
            if (round.alt.Contains(word)) { Sfx("chime_soft", 0.5f); Say("“" + word + "” is a word, but not this one", ArcUI.Warn); ArcFx.Shake(slotsBox, 0.3f); RefreshRound(); return; }
            if (word == lastWrong) { Sfx("ui_error", 0.5f); Say("Already tried that", ArcUI.Bad); ArcFx.Shake(slotsBox, 0.3f); RefreshRound(); return; }
            wrongTries++; lastWrong = word;
            Sfx("ui_error", 0.6f);
            var free = open.Where(i => !locked[i]).ToList();
            int right = free.Count(i => word[i] == round.answer[i]);
            if (diff.showPositions)
            {
                marks = free.ToDictionary(i => i, i => word[i] == round.answer[i]);
                Say(right > 0 ? "Not quite: green ones are right" : "Not quite: none in place", ArcUI.Bad);
            }
            else Say("Not quite: " + right + "/" + free.Count + " in place", ArcUI.Bad);
            ArcFx.Shake(slotsBox, 0.35f);
            RefreshRound();
        }

        void Finish(bool reveal)
        {
            if (reveal)
            {
                var spare = Enumerable.Range(0, tiles.Count).Where(id => !tiles[id].decoy).ToList();
                foreach (int i in Open(round)) { int t = spare.First(id => tiles[id].letter == round.answer[i]); spare.Remove(t); placed[i] = t; }
            }
            solved = true; revealed = reveal; marks.Clear();
            int stars = ScoreRound(wrongTries, hintsUsed, reveal);
            results.Add((round, stars, reveal, roundTime, wrongTries, hintsUsed));
            if (!reveal) { Progress(); Sfx("ui_chime", 0.8f); ArcUI.PlayStars(stars, 0.8f); }
            else Sfx("paper", 0.5f);
            status = null;
            RefreshRound();
        }

        void NextRound()
        {
            if (roundIndex < kase.rounds.Length - 1) { roundIndex++; Sfx("paper", 0.5f); StartRound(); return; }
            // case closed
            SidArcadeRecords.SetInt(Game, "cases-" + diff.id, SidArcadeRecords.Int(Game, "cases-" + diff.id) + 1);
            Complete();
            int stars = results.Sum(r => r.stars), max = results.Count * 3;
            float share = max > 0 ? stars / (float)max : 0;
            int caseStars = share >= 0.9f ? 3 : share >= 0.6f ? 2 : share > 0 ? 1 : 0;
            var rank = Ranks.First(r => share >= r.min);
            ArcUI.Confetti(Stage);
            int n = results.Count;
            ArcUI.ResultEx(Stage, diff.name + " · Case closed", rank.title, caseStars, rank.emoji, rank.note,
                new[] { ("stopwatch", "Time", Clock(caseTime)), ("cross", "Wrong tries", results.Sum(r => r.wrong).ToString()), ("bulb", "Hints", results.Sum(r => r.hints).ToString()) },
                110, (c, y) =>
                {
                    // the recap: every answer with its stars
                    float rw = (c.sizeDelta.x - 80) / n;
                    for (int i = 0; i < n; i++)
                    {
                        var r = results[i];
                        var cell = ArcUI.Panel(c, r.revealed ? SidUI.Hex("#F3E8D6") : SidUI.Hex("#E4F5EC"), 40 + i * rw + 6, y, rw - 12, 96, SidUI.RoundLg, "Recap");
                        ArcUI.Fit(ArcUI.Txt(cell.transform, r.round.answer, 24, ArcUI.Display, ArcUI.Ink, TextAnchor.MiddleCenter, 6, 8, rw - 24, 40), 12);
                        ArcUI.Stars(cell.transform, r.stars, 3, (rw - 12) / 2, 70, 26);
                    }
                }, out var root,
                ("Play again", () => PlayNew(diffIndex), ArcUI.Look.Neon, "play"), ("Menu", Menu, ArcUI.Look.Cream, "menu"));
            Push(root, false);
        }

        static string Clock(float s) { int t = Mathf.FloorToInt(s); return (t / 60) + ":" + (t % 60).ToString("00"); }

        void TakeHint()
        {
            if (solved || paused) return;
            int hi = NextHintIndex;
            if (hi < 0) { Finish(true); return; }
            string h = round.hints[hi];
            var open = Open(round);
            if (h == "letter")
            {
                var free = open.Where(i => !locked[i]).ToList();
                int target = free.Where(i => placed[i] == null || tiles[placed[i].Value].letter != round.answer[i]).DefaultIfEmpty(free[0]).First();
                char letter = round.answer[target];
                if (placed[target] == null || tiles[placed[target].Value].letter != letter)
                {
                    int? tid = order.Where(id => tiles[id].letter == letter && Available(id)).Select(id => (int?)id).FirstOrDefault();
                    if (tid == null)
                    {
                        var donors = free.Where(i => i != target && placed[i] != null && tiles[placed[i].Value].letter == letter).ToList();
                        if (donors.Count == 0) return;
                        int donor = donors.Where(i => round.answer[i] != letter).DefaultIfEmpty(donors[0]).First();
                        tid = placed[donor]; placed[donor] = null; marks.Remove(donor);
                    }
                    placed[target] = tid;
                }
                locked[target] = true; marks.Remove(target);
                Say("“" + letter + "” stitched in", ArcUI.Hint);
            }
            else if (h == "decoys")
            {
                decoysRemoved = true;
                for (int i = 0; i < placed.Length; i++) if (placed[i] != null && tiles[placed[i].Value].decoy) placed[i] = null;
                Say("Extra letters removed", ArcUI.Hint);
            }
            else { nudges.Add(round.nudge); Say("New clue pinned", ArcUI.Hint); }
            hintStep = hi + 1; hintsUsed++;
            Sfx("chime_soft", 0.6f);
            RefreshRound();
        }

        void SetPaused(bool p)
        {
            if (round == null || solved && p) return;
            paused = p;
            if (pauseCard) UnityEngine.Object.Destroy(pauseCard);
            if (p) { pauseCard = ArcUI.Pause(Stage, () => SetPaused(false), () => StartCase(diffIndex, caseIndex), ShowHelp, Menu); Sfx("ui_open", 0.5f); }
        }

        public override void Tick(float dt)
        {
            if (round == null || paused || (helpCard && helpCard.activeInHierarchy) || HasOverlay) return;
            if (!solved) { roundTime += dt; caseTime += dt; if (timeT) timeT.text = Clock(caseTime); }
            if (ArcInput.Enter) { if (solved) NextRound(); else Check(); return; }
            if (solved) return;
            foreach (char c in ArcInput.Letters()) TypeLetter(c);
            if (Input.GetKeyDown(KeyCode.Backspace)) Backspace();
        }

        public override bool Escape()
        {
            if (helpCard) { UnityEngine.Object.Destroy(helpCard); helpCard = null; return true; }
            if (round == null) return false;
            if (paused) { SetPaused(false); return true; }
            if (HasOverlay) return false;
            if (solved) return false;
            SetPaused(true); return true;
        }

        public override string AutoPlay()
        {
            if (round == null) PlayNew(0);
            for (int guard = 0; guard < 8 && !HasOverlay; guard++)
            {
                if (!solved)
                {
                    ClearAnswer();
                    foreach (int i in Open(round)) TypeLetter(round.answer[i]);
                    Check();
                }
                NextRound();
            }
            return "closed case " + kase.id;
        }

        public static void Cover(RectTransform r, float w, float h)
        {
            ArcUI.Img(r, SidArcadeArt.Gradient(SidUI.Hex("#FFE7A8"), SidUI.Hex("#F2B632"), "thimble-cover"), Color.white, 0, 0, w, h, false);
            string t = "THIMBLE"; float s = Mathf.Min(h * 0.36f, (w - 20) / 7.6f);
            for (int i = 0; i < t.Length; i++) SidArcadeCatalog.LetterTile(r, t[i].ToString(), w / 2 - 3 * s * 1.08f + i * s * 1.08f, h / 2 + (i % 2 == 0 ? -s * 0.15f : s * 0.15f), s, i * 4 - 12);
        }
    }
}
