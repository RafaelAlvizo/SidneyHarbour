using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Coffee shop work: views of the Beacon Avenue cafe lot (Reports/Sidney/CoffeeShop/inspect/*.png) and a text
    /// dump of everything around it (inspect.txt).  Never saves the scene.</summary>
    public static class SidneyCafeInspect
    {
        static string P(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
            string dir = "Reports/Sidney/CoffeeShop/inspect"; Directory.CreateDirectory(dir);
            string tag = SidSave.Arg("-sidneyShotsTag") ?? "now";
            var rows = new List<string>();
            var area = new Bounds(new Vector3(-119.8f, 5, -18f), new Vector3(16, 24, 28));
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var r = t.GetComponent<Renderer>(); var c = t.GetComponent<Collider>();
                Bounds b;
                if (r) b = r.bounds; else if (c) b = c.bounds; else if (t.GetComponent<SidInteractable>() || t.GetComponent<SidStore>()) b = new Bounds(t.position, Vector3.zero); else continue;
                if (!area.Intersects(b)) continue;
                var mf = t.GetComponent<MeshFilter>();
                rows.Add((t.gameObject.activeInHierarchy ? "" : "(off) ") + P(t) + " b=" + b.center.ToString("F2") + " s=" + b.size.ToString("F2")
                    + (r ? " R" : "") + (c ? " C:" + c.GetType().Name + (c.isTrigger ? "T" : "") : "") + (mf && mf.sharedMesh ? " mesh=" + AssetDatabase.GetAssetPath(mf.sharedMesh) + "#" + mf.sharedMesh.name : ""));
            }
            foreach (var st in Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                rows.Add("store " + st.id + " " + st.label + " " + P(st.transform) + " out=" + (st.outside ? st.outside.position.ToString("F1") : "-") + " room=" + (st.room ? st.room.transform.position.ToString("F1") : "-"));
            foreach (var it in Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (it.id == "cafe" || (it.label ?? "").Contains("Bakery") || (it.label ?? "").Contains("Cafe")) rows.Add("interactable " + it.kind + " " + it.id + " " + it.label + " " + P(it.transform) + " @" + it.transform.position.ToString("F1"));
            File.WriteAllLines(dir + "/inspect-" + tag + ".txt", rows);

            var cam = Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>();
            SidneyLook.Setup(cam); cam.nearClipPlane = 0.2f;
            var door = new Vector3(-119.8f, 0.15f, -12.5f);
            foreach (var (name, pos, look) in new[] {
                ("street", new Vector3(-118.5f, 1.7f, 0.5f), new Vector3(-119.8f, 3.6f, -13f)),
                ("street-wide", new Vector3(-104f, 2.2f, 2.5f), new Vector3(-121f, 4f, -14f)),
                ("street-west", new Vector3(-134f, 2.2f, 1.5f), new Vector3(-118f, 4f, -14f)),
                ("above", new Vector3(-108f, 26f, 8f), new Vector3(-120f, 2f, -20f)),
                ("door", door + new Vector3(0.4f, 1.6f, 5.5f), door + new Vector3(0, 1.4f, 0)),
                ("front", new Vector3(-119.8f, 2.4f, 1.5f), new Vector3(-119.8f, 4.0f, -12.5f)),
                ("night-front", new Vector3(-119.8f, 2.4f, 1.6f), new Vector3(-119.8f, 4.0f, -12.4f)) })
            {
                SidneyLook.SetTime(name.StartsWith("night") ? 21.5f : 14, pos);
                SidneyPipelineTest.Shot(cam, pos, look, "CoffeeShop/inspect/" + tag + "-" + name + ".png", 60, 1280, 720);
            }
            // the room below
            var store = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(s => s.id == "cafe");
            if (store && store.room)
            {
                var room = store.room.transform; room.gameObject.SetActive(true);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.62f, 0.55f, 0.48f);
                Vector3 L(float x, float y, float z) => room.TransformPoint(new Vector3(x, y, z));
                foreach (var (name, pos, look, fov) in new[] {
                    ("room-door", L(0, 2.6f, 4.6f), L(0, 0.9f, -3f), 72f),
                    ("room-left", L(5.4f, 2.4f, 4.4f), L(-2.5f, 0.8f, -2.5f), 70f),
                    ("room-right", L(-5.4f, 2.4f, 4.4f), L(2.5f, 0.8f, -2.5f), 70f),
                    ("room-counter", L(-0.4f, 1.7f, -0.6f), L(-0.4f, 1.3f, -4.6f), 62f),
                    ("room-case", L(2.2f, 1.6f, -1.6f), L(2.4f, 1.2f, -3.8f), 55f),
                    ("room-lounge", L(-1.4f, 1.6f, 1.6f), L(-5f, 0.6f, -0.6f), 62f),
                    ("room-back", L(0.5f, 2.2f, -3.0f), L(0.5f, 1.0f, 4.5f), 72f),
                    ("room-menu", L(-1.2f, 1.9f, -2.0f), L(-1.2f, 2.5f, -4.9f), 50f) })
                {
                    SidneyPipelineTest.Shot(cam, pos, look, "CoffeeShop/inspect/" + tag + "-" + name + ".png", fov, 1280, 720);
                }
            }
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
