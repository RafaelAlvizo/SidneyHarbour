using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Automated check of the dev-mode Houses view (dev houses test, flag -sidneyPlannerHousesTest): every house
    /// shows outside and inside (screenshots), prices and free can be set, the houses-only export reads back, an edited
    /// file and a chat answer load, writing the game data works on a copy, and the real data file is never touched.
    /// Report: Reports/Sidney/TownPlanner/Houses/SelfTest/report.txt (+ screenshots).</summary>
    public static class SidPlannerHousesTest
    {
        static readonly List<string> lines = new List<string>();
        static int fails;
        static string folder;

        static void Check(string what, bool ok, string detail = "")
        {
            if (!ok) fails++;
            lines.Add((ok ? "PASS " : "FAIL ") + what + (string.IsNullOrEmpty(detail) ? "" : "  (" + detail + ")"));
            Debug.Log("TOWN_PLANNER_HOUSES_TEST " + lines[lines.Count - 1]);
        }
        static void Info(string s) { lines.Add("INFO " + s); Debug.Log("TOWN_PLANNER_HOUSES_TEST INFO " + s); }

        public static IEnumerator Run(SidPlanner planner)
        {
            folder = Path.Combine(SidPlanner.HousesDir, "SelfTest"); Directory.CreateDirectory(folder);
            foreach (var f in Directory.GetFiles(folder)) try { File.Delete(f); } catch { }
            lines.Clear(); fails = 0;
            lines.Add("Houses view self test " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + (Application.isEditor ? " (editor play mode)" : " (player)"));
            yield return null;
            Exception crash = null;
            var steps = Steps(planner);
            while (true)
            {
                object cur;
                try { if (!steps.MoveNext()) break; cur = steps.Current; }
                catch (Exception e) { crash = e; break; }
                yield return cur;
            }
            if (crash != null) { fails++; lines.Add("FAIL exception: " + crash); Debug.LogException(crash); }
            lines.Add("RESULT " + (fails == 0 ? "PASS" : "FAIL") + " (" + fails + " failed checks)");
            File.WriteAllLines(Path.Combine(folder, "report.txt"), lines);
            Debug.Log("TOWN_PLANNER_HOUSES_TEST RESULT " + (fails == 0 ? "PASS" : "FAIL"));
            if (!Application.isEditor) { yield return new WaitForSecondsRealtime(0.5f); Application.Quit(fails == 0 ? 0 : 1); }
        }

        static IEnumerable Shot(string name)
        {
            for (int i = 0; i < 6; i++) yield return null;
            yield return new WaitForEndOfFrame();
            Texture2D tex = null;
            try { tex = ScreenCapture.CaptureScreenshotAsTexture(); if (tex) File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG()); Info("screenshot " + name + ".png"); }
            catch (Exception e) { Info("screenshot " + name + " skipped: " + e.Message); }
            finally { if (tex) UnityEngine.Object.Destroy(tex); }
        }

        static string FileHash(string path) => File.Exists(path) ? SidPlannerMath.Hex(SidPlannerMath.Fnv(File.ReadAllBytes(path))) : "missing";

        static IEnumerator Steps(SidPlanner P)
        {
            var hs = SidHousing.I;
            Check("housing is installed", hs && hs.Ready, hs ? hs.types.Count + " types, " + hs.plots.Count + " plots" : "no SidHousing");
            if (!hs || !hs.Ready) yield break;
            string dataHash = FileHash(SidPlanner.HouseDataFile);
            Check("the project's sidney_plots.json is found", dataHash != "missing", SidPlanner.HouseDataFile);
            var roomBefore = SidRoom.Current;

            P.EnterHouses();
            yield return null;
            Check("F6 view opens", P.CurrentView == SidPlanner.View.Houses);
            Check("every house type is listed", P.HouseRows.Count == hs.types.Count(t => t != null) && P.HouseRows.Count > 0, string.Join(", ", P.HouseRows.Select(r => r.type.id + " " + SidHousePrices.Describe(r.type.price, r.type.free))));
            var original = P.HouseRows.ToDictionary(r => r.type.id, r => (r.type.price, r.type.free));

            // ---- two views per house
            for (int i = 0; i < P.HouseRows.Count; i++)
            {
                var row = P.HouseRows[i];
                P.ShowHouse(i, false);
                foreach (var x in Shot(string.Format("{0:00}-{1}-exterior", i * 2 + 1, row.type.id))) yield return x;
                Check(row.type.id + ": exterior on the stage", !P.HouseInterior && P.StageCount == 1 && P.ShowSelected != null && P.ShowSelected.house == row.type);
                P.ShowHouse(i, true);
                foreach (var x in Shot(string.Format("{0:00}-{1}-interior", i * 2 + 2, row.type.id))) yield return x;
                var plot = P.HouseInteriorPlot;
                Check(row.type.id + ": interior room is loaded and lit as an interior", P.HouseInterior && plot != null && plot.room && plot.room.gameObject.activeInHierarchy && SidRoom.Current == plot.room,
                    plot == null ? "no plot" : plot.id + " room y " + plot.room.transform.position.y.ToString("0.0"));
            }
            P.ShowHouse(0, false);
            yield return null;
            Check("going back outside unloads the room", SidRoom.Current == roomBefore && P.HouseInteriorPlot == null);

            // ---- prices
            var a = P.HouseRows[0]; var b = P.HouseRows.Count > 1 ? P.HouseRows[1] : P.HouseRows[0];
            P.SetHousePrice(a, 777);
            Check("a price can be set and the game uses it", a.type.price == 777 && a.type.Cost == 777 && a.Changed);
            P.SetHouseFree(b, true);
            Check("a house can be made free", b.type.free && b.type.Cost == 0);
            Check("a free house is free as a first home", hs.Owned == null ? hs.CostFor(b.type) == 0 : P.FirstHomeCost(b.type) == 0);
            P.SetHousePrice(a, -5);
            Check("a price never goes below zero", a.type.price == 0);
            P.SetHousePrice(a, 640); a.note = "test note \"quoted\"";

            // ---- export (to a test file, not the user's)
            string exp = Path.Combine(folder, "house-prices.test.json");
            Check("export writes the houses-only file", P.ExportHouses(exp) && File.Exists(exp), exp);
            string json = File.ReadAllText(exp);
            var back = SidHousePrices.Read(json, "houses", out var problem);
            Check("the export reads back with the same prices", problem == null && P.HouseRows.All(r => back.TryGetValue(r.type.id, out var e) && e.price == r.type.price && e.free == r.type.free), problem ?? json.Length + " chars");
            Check("the export holds only houses (no town or proposal data)", json.Contains("\"schema\": \"sidney-house-prices\"") && !json.Contains("\"changes\"") && !json.Contains("\"plots\""));
            Check("notes survive the export", back.TryGetValue(a.type.id, out var ea) && ea.note == a.note);

            // ---- an edited file (what the AI sends back) and a chat answer from the clipboard
            string edited = json.Replace("\"price\": 640", "\"price\": 655").Replace("\"free\": true", "\"free\": false");
            edited = edited.Replace("\"houses\": [", "\"houses\": [\n    { \"id\": \"no_such_house\", \"price\": 5 },");
            File.WriteAllText(exp, edited);
            P.ResetAllHouses();
            Check("reset all returns to the game data", P.HouseRows.All(r => !r.Changed));
            bool loaded = P.LoadHousesFile(exp);
            Check("an edited file loads by id", loaded && a.type.price == 655 && !b.type.free, P.HousesMessage);
            Check("unknown ids are reported, not applied", P.HousesMessage.Contains("no_such_house"));
            P.ResetAllHouses();
            GUIUtility.systemCopyBuffer = "Here are the new prices:\n```json\n" + json + "```\nEnjoy!";
            Check("a chat answer pasted from the clipboard loads", P.PasteHouses() && a.type.price == 640 && b.type.free, P.HousesMessage);
            Check("rubbish is refused without changes", !P.ImportHouses("no json here", "a test") && a.type.price == 640);

            // ---- writing the game data, on a copy
            string copy = Path.Combine(folder, "sidney_plots.copy.json");
            File.Copy(SidPlanner.HouseDataFile, copy, true);
            string before = File.ReadAllText(copy);
            Check("price / free are written into a copy of sidney_plots.json", P.WriteHousesToGameData(copy), P.HousesMessage);
            string after = File.ReadAllText(copy);
            var written = SidHousePrices.ReadTypes(after, out var wp);
            Check("the copy holds the new values", wp == null && P.HouseRows.All(r => written.TryGetValue(r.type.id, out var e) && e.price == r.type.price && (e.hasFree && e.free) == r.type.free));
            var o1 = SidneyJson.Parse(before) as Dictionary<string, object>; var o2 = SidneyJson.Parse(after) as Dictionary<string, object>;
            Check("nothing else in the copy changed", o1 != null && o2 != null && o1.Keys.SequenceEqual(o2.Keys) && o1.L("plots").Count == o2.L("plots").Count
                && before.Replace("\r", "").Split('\n').Length == after.Replace("\r", "").Split('\n').Length);
            Check("writing again back to the original values restores the copy", RestoreCopy(P, original, copy) && File.ReadAllText(copy) == before.Replace(", \"free\": false", ""));

            // ---- leave
            P.ResetAllHouses();
            P.ShowHouse(0, true); yield return null;
            P.EnterPlanning(SidPlanner.View.Fly); yield return null;
            Check("leaving puts the room and camera back", P.CurrentView == SidPlanner.View.Fly && SidRoom.Current == roomBefore && P.StageCount == 0);
            Check("the real sidney_plots.json was not touched", FileHash(SidPlanner.HouseDataFile) == dataHash);
        }

        static bool RestoreCopy(SidPlanner P, Dictionary<string, (int price, bool free)> original, string copy)
        {
            foreach (var r in P.HouseRows) if (original.TryGetValue(r.type.id, out var o)) { r.type.price = o.price; r.type.free = o.free; }
            return P.WriteHousesToGameData(copy);
        }
    }
}
