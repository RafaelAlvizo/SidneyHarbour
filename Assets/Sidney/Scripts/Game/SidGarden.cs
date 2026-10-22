using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The community garden's raised beds on Bevan Avenue: plant seeds, water them each day, watch them
    /// grow overnight, harvest and sell or gift.  Rain waters everything for you.</summary>
    public static class SidGarden
    {
        public static readonly Dictionary<string, (string seed, string crop, int days, Color color)> Crops = new Dictionary<string, (string, string, int, Color)>
        {
            { "seeds_sweetpea", ("seeds_sweetpea", "sweetpea", 3, new Color(0.85f, 0.55f, 0.8f)) },
            { "seeds_lettuce", ("seeds_lettuce", "lettuce", 3, new Color(0.55f, 0.82f, 0.42f)) },
            { "seeds_tomato", ("seeds_tomato", "tomato", 5, new Color(0.9f, 0.3f, 0.22f)) },
            { "seeds_dahlia", ("seeds_dahlia", "dahlia", 6, new Color(0.95f, 0.45f, 0.42f)) },
        };
        static readonly List<(SidInteractable it, Transform vis)> plots = new List<(SidInteractable, Transform)>();
        public static GameObject plantPrefab;   // assigned by the builder (a shrub)

        public static void Spawn()
        {
            foreach (var p in plots) if (p.it) Object.Destroy(p.it.gameObject);
            plots.Clear();
            var w = SidWorld.I; var s = SidSave.State;
            var beds = w.Pois("garden_bed").OrderBy(p => p.S("id")).ToList();
            if (beds.Count == 0) return;
            for (int i = 0; i < beds.Count * 2; i++)
            {
                var bc = beds[i / 2].V3("pos");
                var pos = bc + new Vector3(i % 2 == 0 ? -0.6f : 0.6f, 0, 0);
                var go = new GameObject("Garden plot " + i); go.transform.position = pos;
                var it = go.AddComponent<SidInteractable>(); it.kind = SidKind.Garden; it.id = i.ToString(); it.label = "Garden bed"; it.radius = 1.3f;
                var vis = new GameObject("Plant").transform; vis.SetParent(go.transform, false);
                plots.Add((it, vis));
                if (s.garden.All(x => x.index != i)) s.garden.Add(new SidPlot { index = i });
                Refresh(i);
            }
        }

        static SidPlot Plot(int i) => SidSave.State.garden.FirstOrDefault(p => p.index == i);

        static void Refresh(int i)
        {
            var (it, vis) = plots[i]; var p = Plot(i);
            foreach (Transform c in vis) Object.Destroy(c.gameObject);
            if (p == null || string.IsNullOrEmpty(p.crop)) { it.label = "Empty garden bed"; it.verb = "Plant"; return; }
            var info = Crops[p.crop];
            int days = info.days;
            float grow = Mathf.Clamp01(p.growth / (float)days);
            bool ready = p.growth >= days;
            bool watered = p.watered == SidSave.State.day || (SidWorld.I && SidWorld.I.rain > 0.2f);
            it.label = SidCatalog.Name(info.crop) + (ready ? " (ready!)" : " · day " + p.growth + "/" + days + (watered ? " · watered" : " · thirsty"));
            it.verb = ready ? "Harvest" : watered ? "Check" : "Water";
            // simple procedural plant: leaves + flowers/fruit when grown
            int n = 3 + Mathf.RoundToInt(grow * 6);
            for (int k = 0; k < n; k++)
            {
                GameObject leaf = plantPrefab ? Object.Instantiate(plantPrefab, vis) : GameObject.CreatePrimitive(PrimitiveType.Sphere);
                leaf.transform.SetParent(vis, false);
                var a = k * 2.399f;
                leaf.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.18f * grow, 0, Mathf.Sin(a) * 0.1f);
                leaf.transform.localScale = Vector3.one * (0.12f + 0.35f * grow);
                foreach (var col in leaf.GetComponentsInChildren<Collider>()) Object.Destroy(col);
            }
            if (ready)
            {
                for (int k = 0; k < 6; k++)
                {
                    var fl = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(fl.GetComponent<Collider>());
                    fl.transform.SetParent(vis, false);
                    fl.transform.localPosition = new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(0.18f, 0.4f), Random.Range(-0.12f, 0.12f));
                    fl.transform.localScale = Vector3.one * 0.07f;
                    var r = fl.GetComponent<Renderer>(); r.material.color = info.color;
                }
            }
        }

        public static void Use(SidInteractable it)
        {
            int i = int.Parse(it.id); var p = Plot(i); var s = SidSave.State;
            var player = SidPlayer.I;
            if (string.IsNullOrEmpty(p.crop))
            {
                var seed = Crops.Keys.FirstOrDefault(k => s.Count(k) > 0);
                if (seed == null) { SidHUD.I.Toast("You have no seeds. Seaside Florist and Fresh Market sell them.", SidUI.Coral); return; }
                s.Add(seed, -1); p.crop = seed; p.planted = s.day; p.growth = 0; p.watered = s.day;
                s.SetFlag("planted");
                player.body.Kneel(true); player.StartCoroutine(Unkneel(player));
                SidAudio.Play("dig", 0.6f);
                SidHUD.I.Toast("Planted " + SidCatalog.Name(seed).Replace(" seeds", "").Replace(" tubers", "") + ". Water it every day!", SidUI.Sage);
            }
            else if (p.growth >= Crops[p.crop].days)
            {
                var crop = Crops[p.crop].crop;
                int amount = 2 + (p.growth > Crops[p.crop].days ? 0 : 1);
                s.Add(crop, amount); p.crop = ""; p.growth = 0;
                player.body.Do(SidCharacter.Action.PickUp);
                SidAudio.Play("pickup", 0.7f);
                SidHUD.I.Toast("Harvested " + amount + " × " + SidCatalog.Name(crop), SidUI.Gold);
            }
            else if (p.watered != s.day)
            {
                p.watered = s.day;
                player.body.Do(SidCharacter.Action.Interact);
                SidAudio.Play("water", 0.7f);
                SidHUD.I.Toast("Watered. It'll grow overnight.", SidUI.Sea, 2.5f);
            }
            else SidHUD.I.Toast("Growing nicely. Come back tomorrow.", SidUI.Sage, 2.5f);
            Refresh(i);
        }

        static System.Collections.IEnumerator Unkneel(SidPlayer p) { yield return new WaitForSeconds(2.2f); p.body.Kneel(false); }

        /// <summary>Overnight growth: watered (or rained-on) plants grow one day.</summary>
        public static void GrowAll()
        {
            var s = SidSave.State;
            foreach (var p in s.garden)
            {
                if (string.IsNullOrEmpty(p.crop)) continue;
                bool watered = p.watered >= s.day - 1 || s.weather == 2;
                if (watered) p.growth++;
            }
            for (int i = 0; i < plots.Count; i++) Refresh(i);
        }
    }

    /// <summary>Maggie's five lost thimbles, hidden at landmarks around town. They glint.</summary>
    public static class SidThimbles
    {
        public static GameObject prefab;
        static readonly Vector3[] Spots = {
            new Vector3(-26.5f, 0.75f, 2.6f), new Vector3(30f, 0.95f, -1.2f), new Vector3(-6f, 0.5f, 52f), new Vector3(-150f, 0.2f, 11.5f), new Vector3(-11f, 0.1f, -36f),
            new Vector3(-95f, 0.2f, 82f), new Vector3(152f, 0.7f, -79f), new Vector3(-60f, 0.2f, -12f) };
        public static void Scatter()
        {
            var rng = new System.Random(SidSave.State.day);
            foreach (var p in Spots.OrderBy(_ => rng.Next()).Take(5))
            {
                var go = new GameObject("Thimble");
                go.transform.position = p;
                var mesh = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.Destroy(mesh.GetComponent<Collider>());
                mesh.transform.SetParent(go.transform, false); mesh.transform.localScale = new Vector3(0.05f, 0.03f, 0.05f);
                var m = new Material(Shader.Find("Standard")); m.color = new Color(0.85f, 0.86f, 0.9f); m.SetFloat("_Metallic", 1); m.SetFloat("_Glossiness", 0.85f);
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.6f, 0.6f, 0.55f));
                mesh.GetComponent<Renderer>().sharedMaterial = m;
                go.AddComponent<SidGlint>();
                var it = go.AddComponent<SidInteractable>(); it.kind = SidKind.Thimble; it.id = "thimble"; it.label = "Something shiny"; it.verb = "Pick up"; it.radius = 1.6f;
            }
        }
    }

}
