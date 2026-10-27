using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Quilt Studio: colour a patchwork pattern with your fabrics, then stitch it.</summary>
    public class SidQuilt : SidMini
    {
        const int N = 6;
        int[,] slot = new int[N, N];     // 0 = A, 1 = B, 2 = C (pattern roles)
        int[,] other = new int[N, N];    // second role for half-square triangles (-1 = solid)
        int[,] turn = new int[N, N];
        string[,] fabric = new string[N, N];
        string[,] fabric2 = new string[N, N];
        Image[,] cellA, cellB;
        string brush; RectTransform swatchRow; Text info;
        SidQuest commission; string patternName;
        int stitchHits, stitchTotal; bool stitching;

        public static void Open()
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Other, Open)) return;
            var s = SidSave.State;
            int fabrics = 0; foreach (var i in s.inventory) if (i.id.StartsWith("fabric")) fabrics += i.count;
            if (s.Count("thread") < 1 || fabrics < 2)
            {
                SidHUD.I.Toast("You need at least 2 fabric bundles and a spool of thread. Needle & Thread on Beacon Avenue has everything.", SidUI.Coral, 5);
                return;
            }
            var go = new GameObject("Quilt Studio"); go.AddComponent<SidQuilt>().Begin();
        }

        void Begin()
        {
            var s = SidSave.State;
            commission = s.Quest("commission");
            int pi = commission != null && !commission.done ? commission.stage : s.day % 8;
            patternName = commission != null && !commission.done ? commission.data : "A quilt of your own";
            Frame("Quilt studio", patternName + (commission != null && !commission.done ? " · for " + SidCast.Get(commission.target)?.first : ""), SidUI.Hex("#B5747A"));
            Pattern(pi);
            // left: the quilt top
            var board = SidUI.Panel(stage, SidUI.Hex("#E8DCC8"), SidUI.RoundLg, "Board", true);
            var br = ((RectTransform)board.transform).Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0), new Vector2(760, 0));
            var grid = SidUI.New("Grid", br); grid.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(660, 660));
            cellA = new Image[N, N]; cellB = new Image[N, N];
            float c = 660f / N;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int cx = x, cy = y;
                    var cell = SidUI.New("Cell", grid); cell.anchorMin = cell.anchorMax = new Vector2(0, 1); cell.pivot = new Vector2(0, 1);
                    cell.anchoredPosition = new Vector2(x * c, -y * c); cell.sizeDelta = new Vector2(c - 3, c - 3);
                    var a = cell.gameObject.AddComponent<Image>(); a.color = Shade(slot[y, x]);
                    var bt = cell.gameObject.AddComponent<Button>(); bt.transition = Selectable.Transition.None;
                    bt.onClick.AddListener(() => Paint(cx, cy, false));
                    cellA[y, x] = a;
                    if (other[y, x] >= 0)
                    {
                        var t = SidUI.New("Tri", cell); t.Fill();
                        var ti = t.gameObject.AddComponent<Image>(); ti.sprite = Triangle(); ti.color = Shade(other[y, x]);
                        t.localRotation = Quaternion.Euler(0, 0, 90 * turn[y, x]);
                        var tb = t.gameObject.AddComponent<Button>(); tb.transition = Selectable.Transition.None;
                        ti.alphaHitTestMinimumThreshold = 0.5f;
                        tb.onClick.AddListener(() => Paint(cx, cy, true));
                        cellB[y, x] = ti;
                    }
                }
            // right: instructions, fabrics, finish
            var side = SidUI.VStack(stage, 18); side.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(800, 0), new Vector2(0, 0));
            var how = SidUI.Label(side, "Pick a fabric, then click the patches. Patches of the same shade belong together — give each shade one fabric." + (commission != null && !commission.done ? "\n\nRequested colours: " + string.Join(", ", SidQuests.PaletteFor(commission).Select2(SidCatalog.Name)) : ""), 25, SidUI.Body, SidUI.InkSoft);
            ((RectTransform)how.transform).Size(0, 190);
            var sl = SidUI.Label(side, "Your fabrics", 20, SidUI.Heavy, SidUI.Sage); ((RectTransform)sl.transform).Size(0, 30);
            swatchRow = SidUI.Grid(side, new Vector2(150, 150), new Vector2(14, 14), 5); swatchRow.Size(0, 330);
            foreach (var st in s.inventory)
            {
                if (!st.id.StartsWith("fabric")) continue;
                var id = st.id; var it = SidCatalog.Get(id);
                var b = SidUI.Button(swatchRow, "", () => { brush = id; info.text = "Painting with <b>" + it.name + "</b>"; }, SidUI.Style.Tile);
                var sw = SidUI.Panel(b.transform, it.color, SidUI.Round, "Swatch"); ((RectTransform)sw.transform).Place(new Vector2(0, 0.3f), Vector2.one, new Vector2(12, 0), new Vector2(-12, -12));
                var nm = SidUI.Label(b.transform, it.name.Split(' ')[0] + " ×" + st.count, 18, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter); ((RectTransform)nm.transform).Place(Vector2.zero, new Vector2(1, 0.3f), Vector2.zero, Vector2.zero);
                if (brush == null) brush = id;
            }
            info = SidUI.Label(side, "Painting with <b>" + SidCatalog.Name(brush) + "</b>", 24, SidUI.Body, SidUI.Ink); ((RectTransform)info.transform).Size(0, 40);
            var row = SidUI.HStack(side, 16); row.Size(0, 70);
            SidUI.Button(row, "Fill the rest", FillRest, SidUI.Style.Secondary, 24, 220, 64);
            SidUI.Button(row, "Start stitching", () => StartCoroutine(Stitch()), SidUI.Style.Primary, 24, 260, 64);
        }

        void Pattern(int pi)
        {
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    other[y, x] = -1; turn[y, x] = 0;
                    int cx = Mathf.Min(x, N - 1 - x), cy = Mathf.Min(y, N - 1 - y), ring = Mathf.Min(cx, cy);
                    switch (pi % 8)
                    {
                        case 0: // sea-glass stars: star points from HSTs around a centre
                            slot[y, x] = ring == 2 ? 1 : ring == 1 ? 0 : 2;
                            if (ring == 1 && (cx == 1 && cy == 1)) { other[y, x] = 1; turn[y, x] = (x < 3 ? 0 : 1) + (y < 3 ? 0 : 2) == 3 ? 2 : (x < 3 ? (y < 3 ? 0 : 3) : (y < 3 ? 1 : 2)); }
                            break;
                        case 1: slot[y, x] = (x / 2 + y / 2) % 2 == 0 ? ((x + y) % 2 == 0 ? 0 : 2) : 1; break;                      // nine-patch
                        case 2: slot[y, x] = Mathf.Max(Mathf.Abs(x - 2.5f), Mathf.Abs(y - 2.5f)) < 1 ? 2 : (Mathf.FloorToInt(Mathf.Max(Mathf.Abs(x - 2.5f), Mathf.Abs(y - 2.5f))) % 2 == 0 ? 0 : 1); break;  // log cabin
                        case 3: slot[y, x] = x >= y ? 0 : 1; if (x == y) { other[y, x] = 1; turn[y, x] = 1; } break;               // lighthouse steps
                        case 4: slot[y, x] = (x % 2 == 0) && (y % 2 == 0) ? 0 : (x % 2 == 0 || y % 2 == 0) ? 1 : 2; break;           // gingham
                        case 5: slot[y, x] = 0; other[y, x] = (y % 2 == 0) ? 1 : 2; turn[y, x] = y % 2 == 0 ? 0 : 2; break;          // flying geese
                        case 6: slot[y, x] = 2; if ((x + y) % 3 == 0) { slot[y, x] = 0; other[y, x] = 1; turn[y, x] = 1; } break;  // leaves
                        default: slot[y, x] = ring % 2; if (ring == 0 && (x + y) % 2 == 0) slot[y, x] = 2; break;                    // baskets
                    }
                }
        }

        static Color Shade(int s) => s == 0 ? SidUI.Hex("#C9BBA8") : s == 1 ? SidUI.Hex("#9C8E7E") : SidUI.Hex("#E9E1D3");

        void Paint(int x, int y, bool tri)
        {
            if (!running || stitching || brush == null) return;
            var it = SidCatalog.Get(brush);
            if (tri) { fabric2[y, x] = brush; cellB[y, x].color = it.color; }
            else { fabric[y, x] = brush; cellA[y, x].color = it.color; }
            SidAudio.Play("fabric", 0.35f, true);
        }

        void FillRest()
        {
            // apply the most-used fabric for each role to unpainted patches (a gentle helper)
            for (int role = 0; role < 3; role++)
            {
                string best = Majority(role); if (best == null) continue;
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    if (slot[y, x] == role && fabric[y, x] == null) { fabric[y, x] = best; cellA[y, x].color = SidCatalog.Get(best).color; }
                    if (other[y, x] == role && fabric2[y, x] == null) { fabric2[y, x] = best; cellB[y, x].color = SidCatalog.Get(best).color; }
                }
            }
        }

        string Majority(int role)
        {
            var count = new System.Collections.Generic.Dictionary<string, int>();
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                if (slot[y, x] == role && fabric[y, x] != null) count[fabric[y, x]] = count.TryGetValue(fabric[y, x], out var a) ? a + 1 : 1;
                if (other[y, x] == role && fabric2[y, x] != null) count[fabric2[y, x]] = count.TryGetValue(fabric2[y, x], out var b) ? b + 1 : 1;
            }
            string best = null; int bc = 0; foreach (var kv in count) if (kv.Value > bc) { bc = kv.Value; best = kv.Key; }
            return best;
        }

        float Score(out string notes)
        {
            int total = 0, good = 0, empty = 0;
            var maj = new[] { Majority(0), Majority(1), Majority(2) };
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                total++; if (fabric[y, x] == null) empty++; else if (fabric[y, x] == maj[slot[y, x]]) good++;
                if (other[y, x] >= 0) { total++; if (fabric2[y, x] == null) empty++; else if (fabric2[y, x] == maj[other[y, x]]) good++; }
            }
            float consistency = good / (float)total;
            bool distinct = maj[0] != maj[1] && maj[1] != maj[2] && maj[0] != maj[2];
            float palette = 0.5f;
            if (commission != null && !commission.done)
            {
                var want = SidQuests.PaletteFor(commission);
                palette = maj.Count(m => m != null && System.Array.IndexOf(want, m) >= 0) / 3f;
            }
            notes = (empty > 0 ? empty + " patches left empty. " : "") + (distinct ? "Lovely contrast between the shades. " : "Try a different fabric for each shade. ") + (palette > 0.6f ? "The colours are just what was asked for." : palette > 0.3f ? "The colours are close to the request." : "");
            return consistency * 0.55f + (distinct ? 0.15f : 0) + palette * 0.3f;
        }

        IEnumerator Stitch()
        {
            if (stitching) yield break;
            stitching = true;
            // stitching round: a needle runs along the seam; tap Space / click as it passes each mark
            var dim = SidUI.Panel(root, new Color(0, 0, 0, 0.35f), null, "StitchDim"); dim.sprite = null; ((RectTransform)dim.transform).Fill();
            var strip = SidUI.Panel(dim.transform, SidUI.Cream, SidUI.RoundLg, "Seam", true);
            var sr = ((RectTransform)strip.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1300, 300));
            var label = SidUI.Label(sr, "Stitch the binding: press Space (or click) as the needle crosses each mark", 26, SidUI.Bold, SidUI.Ink, TextAnchor.UpperCenter);
            ((RectTransform)label.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -70), new Vector2(-20, -20));
            var line = SidUI.Panel(sr, SidUI.Hex("#B5747A"), null, "Line"); line.sprite = null; ((RectTransform)line.transform).Place(new Vector2(0, 0.4f), new Vector2(1, 0.4f), new Vector2(60, -3), new Vector2(-60, 3));
            stitchTotal = 8; stitchHits = 0;
            var marks = new float[stitchTotal]; var markImgs = new Image[stitchTotal];
            for (int i = 0; i < stitchTotal; i++)
            {
                marks[i] = 0.12f + i * 0.105f + UnityEngine.Random.Range(-0.02f, 0.02f);
                var m = SidUI.Icon(sr, SidUI.Ring, SidUI.InkSoft, 40);
                var mr = (RectTransform)m.transform; mr.anchorMin = mr.anchorMax = new Vector2(marks[i], 0.4f); mr.anchoredPosition = Vector2.zero; mr.sizeDelta = new Vector2(40, 40);
                markImgs[i] = m;
            }
            var needle = SidUI.Icon(sr, SidUI.Circle, SidUI.Ink, 22); var nr = (RectTransform)needle.transform;
            float pos = 0.05f; int next = 0; float speed = 0.16f;
            while (pos < 0.98f)
            {
                pos += Time.unscaledDeltaTime * speed;
                nr.anchorMin = nr.anchorMax = new Vector2(pos, 0.4f); nr.anchoredPosition = Vector2.zero;
                if (next < stitchTotal && pos > marks[next] + 0.035f) { markImgs[next].color = SidUI.Coral; next++; }
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0))
                {
                    if (next < stitchTotal && Mathf.Abs(pos - marks[next]) < 0.03f) { markImgs[next].color = SidUI.Sage; markImgs[next].sprite = SidUI.Circle; stitchHits++; next++; SidAudio.Play("stitch", 0.6f, true); }
                    else SidAudio.Play("ui_hover", 0.3f, true);
                }
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.4f);
            Finish();
        }

        void Finish()
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Other, Finish)) return;
            var s = SidSave.State;
            float score = Score(out var notes) * 0.75f + (stitchHits / (float)stitchTotal) * 0.25f;
            int stars = score > 0.8f ? 3 : score > 0.55f ? 2 : 1;
            // consume materials: thread + up to 3 fabric bundles of the colours used
            s.Add("thread", -1);
            var used = new System.Collections.Generic.HashSet<string>();
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { if (fabric[y, x] != null) used.Add(fabric[y, x]); if (fabric2[y, x] != null) used.Add(fabric2[y, x]); }
            foreach (var f in used) s.Add(f, -1);
            s.Add("quilt", 1); s.quiltsMade++;
            s.SetFlag("sewed_quilt");
            if (commission != null && !commission.done) commission.reward += stars * 20;
            Results(stars == 3 ? "A treasure!" : stars == 2 ? "Beautifully made" : "Made with love", stars,
                notes + "\nStitches: " + stitchHits + "/" + stitchTotal + (commission != null && !commission.done ? "\n\nTake it to " + SidCast.Get(commission.target)?.first + " (+" + stars * 20 + " bonus coins)." : "\n\nYou can gift it, or keep it for a rainy day."));
        }
    }
}
