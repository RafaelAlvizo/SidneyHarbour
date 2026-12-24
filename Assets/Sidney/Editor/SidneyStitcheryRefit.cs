using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    public static partial class SidneyPolish
    {
        /// <summary>The Stitchery's furnishings in the saved scene, laid out again as SidneyStitcheryRoom has them now (SH-077:
        /// the checkout sideways on the right, next to the exit).  The room itself (shell, windows, walls, door) and the
        /// building stay as they are, so the fixed view's open copy of the shell does too.  Can be run again safely.</summary>
        [MenuItem("Sidney Harbor/The Stitchery/Refit the saved room (SH-077)")]
        public static void RefitStitchery()
        {
            var log = new List<string>(); bool ok = false; StLog.Clear();
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                SidneyCozyTown.LoadData();
                toy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Town/Generated/M_InteriorToy.mat");
                signFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sidney/Resources/Fonts/Nunito-ExtraBold.ttf");
                if (!toy || !signFont) throw new InvalidOperationException("interior material or sign font missing");
                // (the furniture's shared materials as they are: a full build makes them, this only uses them)
                cafeProps = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(CafeModels + "cafe_props.json"));
                cafeFurn = (Dictionary<string, object>)SidneyJson.Parse(File.ReadAllText(CafeModels + "cafe_furniture.json"));
                cafeMeshyMats.Clear();
                Material Made(string name)
                {
                    var path = AssetDatabase.FindAssets(name + " t:Material", new[] { "Assets/Sidney" }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name);
                    return path != null ? AssetDatabase.LoadAssetAtPath<Material>(path) : throw new Exception("no material " + name);
                }
                cafeHalo = Made("M_CafeHalo"); bkGlow = Made("M_BankGlow"); stUphLav = Made("M_StitcheryUpholsteryLavender");
                var store = Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(s => s.id == SidStitchery.StoreId && s.room);
                var room = store.room.transform;
                var r = new Room { frame = Matrix4x4.TRS(room.position, room.rotation, Vector3.one), hw = StHW, hd = StHD, height = StH, doorX = 0 };

                // 1. the old furnishings go; what is left must be the room itself
                var shellParts = new HashSet<string> { "Floor", "Ceiling", "Wall", "Arrive", "Stitchery shell", "Stitchery window frames", "Window view" };
                var meshes = new HashSet<string> { "Stitchery walls", "Stitchery woodwork", "Stitchery counter", "Stitchery rugs", "Stitchery merchandise", "Stitchery decor", "Stitchery lamp glow" };
                var solids = new HashSet<string> { "Checkout counter", "Shelf", "Thread wall", "Pattern shelf", "Fabric rack", "Fabric basket", "Folded fabrics", "Notions shelves", "Workshop table", "Easel", "Display table", "Display platform",
                    "SeatPoint", "Sconce glow", "Pendant light", "Fill light", "Text The Stitchery" };
                var exit = room.GetComponentsInChildren<SidInteractable>(true).First(i => i.kind == SidKind.Door && i.target == store.outside);
                var gone = new List<Transform>(); var unknown = new List<string>(); var reuse = new List<Transform>();
                foreach (Transform t in room)
                {
                    var it = t.GetComponent<SidInteractable>();
                    if (shellParts.Contains(t.name) || t.name.StartsWith("Window daylight") || (it && it.kind == SidKind.Door)) continue;
                    if (meshes.Contains(t.name)) reuse.Add(t);
                    else if (solids.Contains(t.name) || (it && it.kind == SidKind.Stitchery) || t.GetComponent<SidStitcheryZone>() || t.GetComponent<SidExtra>() || t.name.StartsWith("cafe_") || t.name == "Workshop chair") gone.Add(t);
                    else unknown.Add(t.name);
                }
                if (unknown.Count > 0) throw new Exception("not known in the room: " + string.Join(", ", unknown.Distinct()));
                if (reuse.Count != meshes.Count) throw new Exception("the room's meshes: " + string.Join(", ", reuse.Select(t => t.name)));
                var parts = new HashSet<Object>(gone.SelectMany(t => t.GetComponentsInChildren<Component>(true)).Where(c => c).SelectMany(c => new Object[] { c, c.gameObject }));
                foreach (var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!c || parts.Contains(c)) continue;
                    var p = new SerializedObject(c).GetIterator();
                    while (p.Next(true)) if (p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceValue && parts.Contains(p.objectReferenceValue)) { log.Add("NOTE " + c.name + "." + c.GetType().Name + "." + p.propertyPath + " points to " + p.objectReferenceValue.name); }
                }
                log.Add("removed " + gone.Count + " furnishings");
                foreach (var t in gone) Object.DestroyImmediate(t.gameObject);

                // 2. the furnishings again (their meshes refill the same assets: the shell is 7, the window frames 8)
                Release(reuse); emitDir = StGen; meshCount = 9;
                StFurnish(room, r);
                DropUnreused();
                foreach (var z in room.GetComponentsInChildren<SidStitcheryZone>(true).Where(z => z.kind == SidStitcheryZone.Kind.Entrance)) z.points = new[] { exit };
                foreach (var m in room.Cast<Transform>().Where(t => meshes.Contains(t.name))) log.Add(m.name + ": " + AssetDatabase.GetAssetPath(m.GetComponent<MeshFilter>().sharedMesh));
                if (room.Cast<Transform>().Count(t => meshes.Contains(t.name)) != meshes.Count) throw new Exception("not all the room's meshes are there");
                log.AddRange(StLog);

                // 3. where people can walk
                Physics.SyncTransforms();
                var nav = Object.FindAnyObjectByType<SidNavMesh>();
                if (!nav) throw new Exception("no navigation loader in the saved scene");
                var hidden = SidneyHousing.PrepareNavBake();
                try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
                finally { SidneyHousing.RestoreNavBake(hidden); }
                EditorUtility.SetDirty(nav);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                log.Add("OK, scene saved"); ok = true;
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            finally { emitDir = GenDir; reusable.Clear(); }
            Directory.CreateDirectory("Reports/Sidney/Stitchery");
            File.WriteAllLines("Reports/Sidney/Stitchery/refit.txt", log);
            RefitDone(ok);
        }

        static bool refitMore, refitFailed;
        /// <summary>A refit run on its own from the command line ends the editor; one of several leaves that to the last.</summary>
        static void RefitDone(bool ok)
        {
            refitFailed |= !ok;
            if (Application.isBatchMode && !refitMore) EditorApplication.Exit(refitFailed ? 1 : 0);
        }

        /// <summary>Both shops in one go (the command line).</summary>
        public static void RefitShops()
        {
            refitFailed = false; refitMore = true; RefitBookstore();
            refitMore = false;
            if (refitFailed) RefitDone(false); else RefitStitchery();
        }
    }
}
