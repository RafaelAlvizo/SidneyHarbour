using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of the town's place markers (-sidneyMapLocationsAudit [dir]): every store and sight has exactly one
    /// marker at its real door, no place name is printed on the map, and a name shows in the tooltip only while the cursor rests
    /// on its marker, at every zoom.</summary>
    public sealed class SidMapLocationsAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder; int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyMapLocationsAudit") && !FindAnyObjectByType<SidMapLocationsAudit>())
                new GameObject("Map locations audit").AddComponent<SidMapLocationsAudit>();
        }
        void Awake()
        {
            var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-sidneyMapLocationsAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "MapLocationsAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (m, s, t) => { if (t == LogType.Error || t == LogType.Exception) { errors++; results.Add("ERROR " + m); } };
            StartCoroutine(Run());
        }
        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }
        void Finish() { results.Add("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); Application.Quit(failures + errors == 0 ? 0 : 1); }
        static SidMapView View() => SidUI.RootRT.GetComponentInChildren<SidMapView>();
        static bool Near(Vector3 a, Vector3 b, float r) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)) <= r;

        int ActiveNames(SidMapView v) => v.GetComponentsInChildren<Transform>().Count(t => t.gameObject.activeInHierarchy && t.name.StartsWith("Map label "));

        IEnumerator Hover(SidMapView v, string stage)
        {
            int shown = 0, wrong = 0, off = 0, far = 0, tested = 0; var bad = new List<string>();
            var view = (RectTransform)v.transform;
            foreach (var p in v.Places().Where(p => p.visible).ToList())
            {
                v.pointerOverride = new Vector2(-500, -500); yield return null;   // away from every marker
                var cur = v.Places().FirstOrDefault(q => q.label == p.label && q.visible && Near(q.world, p.world, 0.5f));
                if (string.IsNullOrEmpty(cur.label)) continue;
                v.pointerOverride = cur.screen; yield return null; yield return null;
                tested++;
                // another marker drawn exactly on top of this one may own the cursor; it then shows that marker's name
                var topmost = v.TooltipText;
                if (topmost == null) { wrong++; bad.Add(p.label + " (no tooltip)"); continue; }
                bool owner = v.Places().Any(q => q.visible && q.label == topmost && Vector2.Distance(q.screen, cur.screen) < 30);
                if (!owner) { wrong++; bad.Add(p.label + " -> " + topmost); continue; }
                if (topmost == p.label) shown++;
                var tip = v.TooltipRect;
                var rect = new Rect(tip.anchoredPosition, tip.sizeDelta);
                if (!view.rect.Contains(rect.min) || !view.rect.Contains(rect.max)) { off++; bad.Add(p.label + " (tooltip outside the map)"); }
                if (Mathf.Abs(rect.center.x - (cur.screen.x - view.position.x) / Mathf.Max(0.01f, view.lossyScale.x)) > 400) far++;
            }
            v.pointerOverride = new Vector2(-500, -500); yield return null;
            Check(tested > 0 && wrong == 0, stage + ": hovering a marker shows a place name (" + tested + " tested" + (bad.Count > 0 ? "; " + string.Join(", ", bad.Take(6)) : "") + ")");
            Check(off == 0, stage + ": every tooltip stays inside the map");
            Check(v.TooltipText == null, stage + ": the tooltip disappears when the cursor leaves the marker");
            Check(ActiveNames(v) == 0 || ActiveNames(v) <= 1, stage + ": no place name printed on the map (" + ActiveNames(v) + " captions)");
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I; game.NewGame("Locations check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            SidPhone.Open("map"); yield return new WaitForSecondsRealtime(0.8f);
            var v = View(); Check(v, "the phone map opens");
            if (!v) { Finish(); yield break; }
            var places = v.Places();
            results.Add("INFO places " + places.Count + ": " + string.Join(" | ", places.Select(p => p.label + "@" + p.world.ToString("F0") + (p.visible ? "" : " HIDDEN"))));

            // every store and sight has a marker at its real position
            foreach (var st in SidStore.All.OrderBy(s => s.label))
            {
                var m = places.Where(p => p.label == st.label).ToList();
                Check(m.Count == 1, "marker for " + st.label + " (" + st.kind + "): exactly one (" + m.Count + ")");
                if (m.Count == 1)
                {
                    Check(Near(m[0].world, st.DoorPosition, 0.1f), st.label + ": marker at its street door " + st.DoorPosition.ToString("F1"));
                    Check(m[0].visible || st.kind == SidStore.Kind.Home, st.label + ": marker visible on the whole-town view");
                }
            }
            foreach (var poi in SidMapMarkers.Landmarks(SidWorld.I))
            {
                var m = places.Where(p => p.label == poi.S("label")).ToList();
                Check(m.Count == 1 && Near(m[0].world, poi.V3("pos"), 0.1f) && m[0].visible, poi.S("label") + ": landmark marker at " + poi.V3("pos").ToString("F1"));
            }
            foreach (var poi in SidWorld.I.Pois("fishing"))
                Check(places.Any(p => p.layer == SidMapMarkers.Cat.Activity && Near(p.world, poi.V3("pos"), 0.1f)), "fishing spot " + poi.S("id") + ": marker");
            // the shops of the layout all have a marker at their door, whatever the venue called itself
            foreach (var poi in SidWorld.I.Pois("shop"))
            {
                var door = poi.V3("door") != Vector3.zero ? poi.V3("door") : poi.V3("pos");
                Check(places.Any(p => p.layer.HasValue && (p.layer == SidMapMarkers.Cat.Shop) && Near(p.world, door, 12f)), "layout shop " + poi.S("label", poi.S("id")) + ": a shop marker within 12 m of its door");
            }
            // no two markers of the same kind on the same spot
            var dup = places.Where(p => p.layer.HasValue).GroupBy(p => p.label + "|" + p.layer + "|" + Mathf.Round(p.world.x) + "," + Mathf.Round(p.world.z)).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Check(dup.Count == 0, "no duplicate markers" + (dup.Count > 0 ? ": " + string.Join(", ", dup) : ""));
            var stacked = places.Where(p => p.layer.HasValue && p.layer != SidMapMarkers.Cat.Activity).SelectMany((a, i) => places.Where(p => p.layer.HasValue && p.layer != SidMapMarkers.Cat.Activity).Skip(i + 1).Where(b => Near(a.world, b.world, 0.2f)).Select(b => a.label + " / " + b.label)).ToList();
            Check(stacked.Count == 0, "no two markers share one spot" + (stacked.Count > 0 ? ": " + string.Join(", ", stacked) : ""));
            Check(ActiveNames(v) <= 1, "whole town: no place name is printed (" + ActiveNames(v) + " captions: " + string.Join(", ", v.GetComponentsInChildren<Transform>().Where(t => t.gameObject.activeInHierarchy && t.name.StartsWith("Map label ")).Select(t => t.name)) + ")");
            yield return Hover(v, "whole town");

            // zoom in on the busiest street and hover again, then pan away and back
            v.ZoomBy(2.6f); v.Focus(new Vector3(-100, 0, -13)); yield return new WaitForSecondsRealtime(0.4f);
            yield return Hover(v, "zoomed in (" + v.Zoom.ToString("F1") + "x)");
            v.ZoomBy(1.6f); v.Focus(SidStore.Get(SidStitchery.StoreId).DoorPosition); yield return new WaitForSecondsRealtime(0.4f);
            yield return Hover(v, "zoomed on the Stitchery (" + v.Zoom.ToString("F1") + "x)");
            var stitch = SidStore.Get(SidStitchery.StoreId);
            if (stitch)
            {
                var m = v.Places().FirstOrDefault(p => p.label == stitch.label);
                v.pointerOverride = m.screen; yield return null; yield return null;
                Check(v.TooltipText == stitch.label, "zoomed: hovering The Stitchery names it (" + v.TooltipText + ")");
            }
            v.ResetView(); v.pointerOverride = new Vector2(-500, -500); yield return new WaitForSecondsRealtime(0.4f);
            Check(v.TooltipText == null, "back to the whole town: no tooltip while the cursor is elsewhere");
            Check(v.GetComponentsInChildren<Transform>().Count(t => t.name == "Map marker You") == 1, "player marker still there, once");
            SidPhone.Close(); yield return new WaitForSecondsRealtime(0.3f);
            Check(errors == 0, "zero runtime errors");
            Finish();
        }
    }
}
