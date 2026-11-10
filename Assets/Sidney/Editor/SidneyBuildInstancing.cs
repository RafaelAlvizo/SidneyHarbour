using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SidneyHarbor.EditorTools
{
    // Static batching duplicates every instance's vertices. Keep large repeated
    // props on their existing instanced materials to bound build and player memory.
    public sealed class SidneyBuildInstancing : IProcessSceneWithReport
    {
        public int callbackOrder => -100;
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || scene.path != "Assets/Sidney/Scenes/Sidney.unity") return;
            var renderers=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>(true)).ToArray();
            // The town's merged chunk meshes (buildings, ground, white boundaries) stay unbatched: SidYardClear cuts the sheds and raised beds
            // out of them when the game starts, which needs each chunk's own mesh (a static batch replaces it with a combined copy).
            foreach (var chunk in renderers.Where(r=>r.name.StartsWith("Buildings_")||r.name.StartsWith("Ground_")))
                GameObjectUtility.SetStaticEditorFlags(chunk.gameObject,GameObjectUtility.GetStaticEditorFlags(chunk.gameObject)&~StaticEditorFlags.BatchingStatic);
            if (System.Environment.GetCommandLineArgs().Contains("-sidneyLowMemoryBuild"))
            {
                // An opt-in build-only fallback for machines with little commit memory.
                // Keep shared source meshes instead of allocating combined copies.
                foreach (var renderer in renderers)
                    GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,
                        GameObjectUtility.GetStaticEditorFlags(renderer.gameObject) & ~StaticEditorFlags.BatchingStatic);
                Debug.Log("SIDNEY_BUILD_INSTANCING low-memory build keeps shared meshes throughout the town.");
                return;
            }
            var eligible=renderers.Where(r=>r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh &&
                (GameObjectUtility.GetStaticEditorFlags(r.gameObject)&StaticEditorFlags.BatchingStatic)!=0 &&
                r.sharedMaterials.Length>0 && r.sharedMaterials.All(m=>m && m.enableInstancing));
            var notes=new List<string>(); long saved=0;
            foreach(var group in eligible.GroupBy(r=>r.GetComponent<MeshFilter>().sharedMesh))
            {
                var instances=group.ToArray(); long vertices=(long)group.Key.vertexCount*instances.Length;
                if(instances.Length<8 || vertices<100000) continue;
                foreach(var r in instances) GameObjectUtility.SetStaticEditorFlags(r.gameObject,GameObjectUtility.GetStaticEditorFlags(r.gameObject)&~StaticEditorFlags.BatchingStatic);
                saved+=vertices; notes.Add(group.Key.name+": "+instances.Length+" instances, "+vertices+" vertices use shared instancing");
            }
            notes.Add("Avoided static vertex copies: "+saved);
            Directory.CreateDirectory("Reports/Sidney"); File.WriteAllLines("Reports/Sidney/build-instancing.txt",notes);
            Debug.Log("SIDNEY_BUILD_INSTANCING avoided "+saved+" duplicated static vertices.");
        }
    }
}
