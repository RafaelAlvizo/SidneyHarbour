using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Discover the Code (StitchingGame "html" pack): guess the sewing word a letter at a time.  Right
    /// letters stitch the embroidery in the hoop; wrong ones unpick a little, and six wrong letters unravel it.
    /// Three levels (a heart, a daisy, an ocean garden) of five words each; type on the keyboard or click the tiles.</summary>
    public sealed class ArcDiscoverCode : ArcGame
    {
        struct Shape { public string d; public float cx, cy, r; public Color color; public float sw; public bool circle; }
        sealed class Level { public string name, design; public string[] words; public Shape[] guide, stitches; }

        static Shape Pa(string d, string col = null, float sw = 5) => new Shape { d = d, color = col != null ? SidUI.Hex(col) : SidUI.Hex("#789480"), sw = sw };
        static Shape Ci(float cx, float cy, float r, string fill = null) => new Shape { circle = true, cx = cx, cy = cy, r = r, color = fill != null ? SidUI.Hex(fill) : SidUI.Hex("#e2b15d") };

        static readonly Level[] Levels =
        {
            new Level { name = "Beginner", design = "Simple Heart Stitch", words = new[] { "HOOP", "THREAD", "NEEDLE", "FLOSS", "SPOOL" },
                guide = new[] { Pa("M150 235 L150 145"), Pa("M150 145 C126 112 104 95 104 72 C104 56 116 46 130 46 C141 46 147 52 150 59 C153 52 159 46 170 46 C184 46 196 56 196 72 C196 95 174 112 150 145"), Pa("M150 185 C135 172 118 167 103 171"), Pa("M150 200 C165 186 183 181 197 185") },
                stitches = new[] {
                    Pa("M150 235 L150 214", "#6c9172", 5), Pa("M150 214 L150 193", "#6c9172", 5), Pa("M150 193 L150 172", "#6c9172", 5), Pa("M150 172 L150 151", "#6c9172", 5),
                    Pa("M150 151 C137 131 121 117 111 104", "#d8889c", 6), Pa("M111 104 C102 91 98 82 98 72", "#d8889c", 6), Pa("M98 72 C98 56 110 45 127 45", "#d8889c", 6), Pa("M127 45 C140 45 147 52 150 61", "#d8889c", 6),
                    Pa("M150 61 C153 52 160 45 173 45", "#d8889c", 6), Pa("M173 45 C190 45 202 56 202 72", "#d8889c", 6), Pa("M202 72 C202 82 198 91 189 104", "#d8889c", 6), Pa("M189 104 C179 117 163 131 150 151", "#d8889c", 6),
                    Pa("M146 185 C134 175 121 170 106 172", "#799e7f", 4.6f), Pa("M146 191 C131 194 118 192 106 184", "#799e7f", 4.6f), Pa("M154 200 C166 189 180 184 194 186", "#799e7f", 4.6f), Pa("M154 206 C169 209 181 206 194 198", "#799e7f", 4.6f),
                    Ci(150, 151, 5.6f, "#f1c267"), Ci(150, 151, 2.8f, "#e2a84c") } },
            new Level { name = "Intermediate", design = "Floral Daisy Stitch", words = new[] { "FABRIC", "SAMPLER", "PATTERN", "SCISSORS", "BOBBIN" },
                guide = new[] { Pa("M150 235 C150 198 150 170 150 132"), Pa("M150 182 C132 167 113 160 96 164"), Pa("M150 167 C171 153 189 141 201 122"), Pa("M112 120 C122 97 143 90 150 90"), Ci(150, 94, 34) },
                stitches = new[] {
                    Pa("M150 235 L150 216", "#698d71", 5), Pa("M150 216 L150 197", "#698d71", 5), Pa("M150 197 L150 178", "#698d71", 5), Pa("M150 178 L150 159", "#698d71", 5), Pa("M150 159 L150 140", "#698d71", 5),
                    Pa("M148 188 C133 173 118 166 101 169", "#7da081", 4.6f), Pa("M146 193 C128 196 114 194 101 185", "#7da081", 4.6f), Pa("M152 171 C171 158 188 146 198 130", "#7da081", 4.6f), Pa("M157 176 C179 180 192 174 204 162", "#7da081", 4.6f),
                    Pa("M137 140 C121 132 113 116 112 99", "#6f9879", 4.6f), Pa("M132 147 C113 150 100 145 91 134", "#6f9879", 4.6f), Pa("M163 136 C180 126 190 111 192 96", "#6f9879", 4.6f), Pa("M168 143 C187 144 201 138 210 126", "#6f9879", 4.6f),
                    Pa("M150 59 Q138 39 150 29 Q162 39 150 59", "#f5f0e7", 7), Pa("M174 67 Q193 53 202 66 Q192 81 170 82", "#f5f0e7", 7), Pa("M186 92 Q211 89 212 103 Q197 113 178 102", "#f5f0e7", 7), Pa("M178 117 Q194 135 182 145 Q165 138 166 115", "#f5f0e7", 7),
                    Pa("M150 127 Q162 148 150 159 Q138 148 150 127", "#f5f0e7", 7), Pa("M122 117 Q106 135 118 145 Q135 138 134 115", "#f5f0e7", 7), Pa("M114 92 Q89 89 88 103 Q103 113 122 102", "#f5f0e7", 7), Pa("M126 67 Q107 53 98 66 Q108 81 130 82", "#f5f0e7", 7),
                    Ci(150, 94, 14, "#e1b457"), Ci(144, 88, 2.4f, "#c8923e"), Ci(154, 86, 2.2f, "#c8923e"), Ci(160, 95, 2.6f, "#c8923e"), Ci(147, 101, 2.4f, "#c8923e"), Ci(156, 103, 2.2f, "#c8923e"), Ci(140, 95, 2.2f, "#c8923e") } },
            new Level { name = "Advanced", design = "Ocean Garden Stitch", words = new[] { "EMBROIDERY", "NEEDLEWORK", "THREADWORK", "WILDFLOWER", "STITCHING" },
                guide = new[] { Pa("M35 140 Q70 122 109 137 Q139 149 169 133 Q205 116 265 142"), Pa("M32 165 Q70 149 109 162 Q141 173 176 158 Q212 142 269 167"), Pa("M51 214 Q60 177 77 150"), Pa("M238 214 Q230 181 215 156"), Ci(230, 80, 20) },
                stitches = new[] {
                    Pa("M31 140 Q72 118 109 132 Q137 143 168 128 Q206 110 269 139", "#4ea7bf", 6), Pa("M31 152 Q72 130 109 145 Q140 156 168 141 Q206 124 269 151", "#2f8cab", 6),
                    Pa("M31 166 Q72 145 109 157 Q140 169 171 154 Q210 137 269 165", "#61bed0", 6), Pa("M42 176 Q83 160 118 173 Q146 183 179 171 Q214 159 260 177", "#2c84a4", 6),
                    Pa("M50 126 Q64 111 79 121", "#ffffff", 4), Pa("M78 122 Q92 111 108 123", "#ffffff", 4), Pa("M103 123 Q118 112 131 124", "#ffffff", 4), Pa("M126 124 Q142 111 157 124", "#ffffff", 4),
                    Pa("M151 124 Q166 112 180 125", "#ffffff", 4), Pa("M175 126 Q190 113 205 125", "#ffffff", 4), Pa("M199 127 Q214 113 228 126", "#ffffff", 4), Pa("M225 127 Q240 116 252 128", "#ffffff", 4),
                    Pa("M55 215 Q58 182 72 156", "#6c996e", 5), Pa("M67 217 Q75 191 88 171", "#6c996e", 5), Pa("M82 220 Q92 192 106 175", "#6c996e", 5),
                    Pa("M70 182 Q55 176 49 161", "#7aac78", 4.5f), Pa("M88 192 Q101 185 108 172", "#7aac78", 4.5f), Pa("M103 184 Q118 180 127 166", "#7aac78", 4.5f),
                    Pa("M245 216 Q239 187 225 162", "#6c996e", 5), Pa("M232 218 Q223 193 211 176", "#6c996e", 5), Pa("M217 220 Q207 193 194 176", "#6c996e", 5),
                    Pa("M226 186 Q242 179 248 165", "#7aac78", 4.5f), Pa("M210 193 Q198 187 190 174", "#7aac78", 4.5f), Pa("M194 184 Q180 180 171 167", "#7aac78", 4.5f),
                    Ci(229, 79, 18, "#f4c76c"), Pa("M222 72 Q229 63 236 72", "#f5f0e6", 5), Pa("M236 80 Q246 81 248 90", "#f5f0e6", 5), Pa("M230 88 Q228 98 218 99", "#f5f0e6", 5), Pa("M220 80 Q211 79 210 70", "#f5f0e6", 5),
                    Pa("M145 216 C151 201 164 193 177 197 C171 211 159 218 145 216", "#ea8b6e", 5), Pa("M158 206 L166 214", "#f3d5bf", 3.5f), Pa("M160 211 L170 211", "#f3d5bf", 3.5f),
                    Ci(101, 214, 11, "#efb56c"), Ci(101, 214, 7, "#f8e4be"), Ci(113, 221, 5, "#d3d0c7"), Ci(128, 219, 4, "#f7e9d6"), Ci(87, 225, 5, "#d6caba"), Ci(157, 228, 5, "#d8ccb6"),
                    Pa("M247 120 Q258 108 270 117", "#31597e", 3.8f), Pa("M263 108 Q272 100 281 106", "#31597e", 3.8f), Pa("M205 98 L225 98", "#85593c", 3.6f), Pa("M215 97 L215 76", "#85593c", 3.6f),
                    Pa("M216 78 L205 96 L216 96", "#f7f3ee", 4.8f), Pa("M216 80 L226 96 L216 96", "#f7f3ee", 4.8f), Pa("M226 96 L228 88", "#d44e4e", 3.2f) } },
        };
        const int MaxWrong = 6;
        const float HoopSize = 700;

        int level, wordIndex, wrong, score, progress;
        readonly HashSet<char> guessed = new HashSet<char>();
        bool over, won;
        string feedback = "Choose a letter.";
        bool reported;
        Texture2D stitchTex; Image stitchImg; Image progressBar;
        Text levelT, scoreT, attemptsT, feedbackT, infoT;
        RectTransform slots, keys;
        readonly Dictionary<char, Button> keyButtons = new Dictionary<char, Button>();
        readonly List<Button> levelButtons = new List<Button>();
        int drawnProgress = -1, drawnLevel = -1;

        Level L => Levels[level];
        string Word => L.words[wordIndex];

        public override void Build()
        {
            level = 0; wordIndex = 0; score = 0;
            Backdrop(SidUI.Hex("#F6FBF8"), SidUI.Hex("#E4EEE6"));
            var hud = ArcUI.Hud(Stage);
            ArcUI.Txt(hud, "Discover the Code", 36, ArcUI.Heading, ArcUI.Ink, TextAnchor.MiddleLeft, 26, 2, 600, 50);
            levelT = ArcUI.Txt(hud, "", 20, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleLeft, 28, 46, 800, 30);
            scoreT = ArcUI.Chip(hud, "star", "", ArcGame.W - 560, 14, 230, 56);
            attemptsT = ArcUI.Chip(hud, "heart", "", ArcGame.W - 310, 14, 250, 56, ArcUI.Bad);

            // the hoop
            var hoopBg = ArcUI.Img(Stage, SidArcadeArt.Scene("code_hoop"), Color.white, 50, 100, HoopSize, HoopSize);
            hoopBg.name = "Hoop";
            stitchTex = new Texture2D(700, 700, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Stitches" };
            stitchImg = ArcUI.Img(Stage, Sprite.Create(stitchTex, new Rect(0, 0, 700, 700), new Vector2(0.5f, 0.5f), 100), Color.white, 50, 100, HoopSize, HoopSize, false);
            stitchImg.name = "Stitches";
            progressBar = ArcUI.Bar(Stage, 90, 818, HoopSize - 80, 26, SidUI.Hex("#6C9172"));

            // the letters
            var panel = ArcUI.CardPanel(Stage, 800, 108, 1000, 780);
            var p = panel.transform;
            levelButtons.Clear();
            for (int i = 0; i < Levels.Length; i++)
            {
                int k = i;
                levelButtons.Add(ArcUI.Btn(p, Levels[i].name, () => { level = k; wordIndex = 0; NewWord(); }, ArcUI.Look.Cream, 60 + i * 300, 30, 280, 64, 24));
            }
            slots = ArcUI.Box(p, "Word", 40, 130, 920, 120);
            keys = ArcUI.Box(p, "Keys", 40, 290, 920, 250);
            keyButtons.Clear();
            for (int i = 0; i < 26; i++)
            {
                char ch = (char)('A' + i);
                int row = i / 9, col = i % 9; float rowW = row < 2 ? 9 : 8;
                float x = (920 - rowW * 96 + 10) / 2 + col * 96;
                var b = ArcUI.Btn(keys, ch.ToString(), () => Choose(ch), ArcUI.Look.Cream, x, row * 82, 86, 72, 32, null, null, false);
                keyButtons[ch] = b;
            }
            feedbackT = ArcUI.Txt(p, "", 27, ArcUI.Heavy, ArcUI.Ink, TextAnchor.MiddleCenter, 40, 556, 920, 44, "Feedback");
            infoT = ArcUI.Txt(p, "", 21, ArcUI.Bold, ArcUI.InkSoft, TextAnchor.MiddleCenter, 40, 600, 920, 34, "Info");
            ArcUI.Btn(p, "Restart word", RestartWord, ArcUI.Look.Cream, 230, 664, 260, 72, 25, "restart");
            ArcUI.Btn(p, "Next word", NextWord, ArcUI.Look.Cream, 510, 664, 260, 72, 25, "right");
            NewWord();
        }

        void NewWord()
        {
            CloseOverlays();
            guessed.Clear(); wrong = 0; progress = 0; over = false; won = false;
            feedback = "Choose a letter.";
            Refresh();
        }

        void RestartWord() { Sfx("paper", 0.4f); NewWord(); }

        void NextWord()
        {
            if (wordIndex + 1 >= L.words.Length) { wordIndex = 0; level = (level + 1) % Levels.Length; }
            else wordIndex++;
            NewWord();
        }

        void Choose(char letter)
        {
            if (over || guessed.Contains(letter)) return;
            guessed.Add(letter);
            int n = L.stitches.Length;
            if (Word.Contains(letter))
            {
                int count = Word.Count(c => c == letter);
                Progress();
                score += 10 * count;
                progress = Mathf.Clamp(progress + Mathf.Max(2, Mathf.CeilToInt(n / (float)Word.Length) * count), 0, n);
                feedback = "Correct! The embroidery is growing.";
                Sfx("stitch", 0.7f);
                if (Word.All(c => guessed.Contains(c)))
                {
                    progress = n; score += 25; feedback = "Word complete!"; over = true; won = true;
                    if (!reported) { reported = true; Complete(); }
                    Refresh();
                    Later(0.5f, () =>
                    {
                        ArcUI.Confetti(Stage);
                        ArcUI.Result(Stage, null, "Beautiful stitching!", -1, "sparkles", "You discovered the word: " + Word, null, out var r,
                            ("Next word", NextWord, ArcUI.Look.Sage, "right"));
                        Push(r, false);
                    });
                    return;
                }
            }
            else
            {
                wrong++;
                score = Mathf.Max(0, score - 3);
                progress = Mathf.Clamp(progress - Mathf.Max(1, Mathf.CeilToInt(n / 14f)), 0, n);
                feedback = "Wrong letter. Some threads unraveled.";
                Sfx("ui_error", 0.5f);
                ArcFx.Shake(slots, 0.3f);
                if (wrong >= MaxWrong)
                {
                    over = true;
                    Refresh();
                    Later(0.4f, () =>
                    {
                        ArcUI.Result(Stage, null, "The threads unraveled!", -1, "thread", "The word was: " + Word, null, out var r,
                            ("Try again", NewWord, ArcUI.Look.Sage, "restart"), ("Next word", NextWord, ArcUI.Look.Cream, "right"));
                        Push(r, false);
                    });
                    return;
                }
            }
            Refresh();
        }

        void Refresh()
        {
            levelT.text = "Level " + (level + 1) + " · " + L.name + " · " + L.design;
            scoreT.text = "Score " + score;
            attemptsT.text = "Attempts " + (MaxWrong - wrong);
            for (int i = 0; i < levelButtons.Count; i++) ArcUI.Restyle(levelButtons[i], i == level ? ArcUI.Look.Sage : ArcUI.Look.Cream);
            // the word
            SidUI.Clear(slots);
            float sw = Mathf.Min(84, (920 - (Word.Length - 1) * 10) / Word.Length), x0 = (920 - (sw * Word.Length + (Word.Length - 1) * 10)) / 2;
            for (int i = 0; i < Word.Length; i++)
            {
                char c = Word[i]; bool show = guessed.Contains(c) || (over && !won);
                var slot = ArcUI.Panel(slots, show ? (guessed.Contains(c) ? SidUI.Hex("#E4F5EC") : SidUI.Hex("#FBE3E0")) : SidUI.Hex("#F3E8D6"), x0 + i * (sw + 10), 10, sw, 100, SidUI.Round, "Slot");
                ArcUI.Panel(slot.transform, SidUI.Hex("#C9B08C"), 10, 88, sw - 20, 5, SidUI.Pill, "Line");
                if (show) ArcUI.Txt(slot.transform, c.ToString(), 54, ArcUI.Display, guessed.Contains(c) ? ArcUI.SageDark : ArcUI.Bad, TextAnchor.MiddleCenter, 0, 0, sw, 92);
            }
            foreach (var kv in keyButtons)
            {
                bool used = guessed.Contains(kv.Key), good = used && Word.Contains(kv.Key);
                ArcUI.Restyle(kv.Value, good ? ArcUI.Look.Sage : used ? ArcUI.Look.Coral : ArcUI.Look.Cream);
                kv.Value.interactable = !used && !over;
            }
            feedbackT.text = feedback;
            feedbackT.color = feedback.StartsWith("Wrong") ? ArcUI.Bad : feedback.StartsWith("Correct") || feedback.StartsWith("Word") ? ArcUI.SageDark : ArcUI.Ink;
            infoT.text = new HashSet<char>(Word).Count + " distinct letters · type on your keyboard or click a tile.";
            ArcUI.SetBar(progressBar, progress / (float)L.stitches.Length);
            DrawStitches();
        }

        void DrawStitches()
        {
            if (drawnProgress == progress && drawnLevel == level) return;
            drawnProgress = progress; drawnLevel = level;
            var v = new SidVector(700, 700, 300, 300);
            var guideC = new Color(90 / 255f, 110 / 255f, 100 / 255f, 0.22f);
            foreach (var g in L.guide) { if (g.circle) v.Circle(g.cx, g.cy, g.r, null, guideC, 3); else v.Stroke(g.d, guideC, 3); }
            for (int i = 0; i < L.stitches.Length && i < progress; i++)
            {
                var s = L.stitches[i];
                if (s.circle) v.Circle(s.cx, s.cy, s.r, s.color);
                else
                {
                    // a soft shadow under each thread so it sits on the fabric
                    v.transform = SidVector.Aff.T(0.6f, 0.9f); v.Stroke(s.d, new Color(0, 0, 0, 0.16f), s.sw);
                    v.transform = SidVector.Aff.I; v.Stroke(s.d, s.color, s.sw);
                }
            }
            v.WriteTo(stitchTex);
        }

        public override void Tick(float dt)
        {
            if (HasOverlay) return;
            foreach (char c in ArcInput.Letters()) Choose(c);
        }

        public override void Dispose() { if (stitchTex) Object.Destroy(stitchTex); }

        public override string AutoPlay()
        {
            foreach (char c in Word.Distinct().ToList()) Choose(c);
            return "spelled " + Word;
        }

        public static void Cover(RectTransform r, float w, float h)
        {
            ArcUI.Img(r, SidArcadeArt.Gradient(SidUI.Hex("#D9ECF5"), SidUI.Hex("#9CC7DC"), "code-cover"), Color.white, 0, 0, w, h, false);
            ArcUI.Img(r, SidArcadeArt.Scene("code_hoop"), Color.white, w * 0.04f, h * 0.06f, h * 0.88f, h * 0.88f);
            string word = "SEW";
            for (int i = 0; i < 3; i++) SidArcadeCatalog.LetterTile(r, word[i].ToString(), w * 0.52f + i * h * 0.3f, h * (i % 2 == 0 ? 0.42f : 0.56f), h * 0.3f, i * 7 - 7);
        }
    }
}
