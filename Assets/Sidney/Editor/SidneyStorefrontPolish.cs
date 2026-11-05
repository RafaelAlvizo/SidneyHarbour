using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    public static partial class SidneyPolish
    {
        sealed class Frontage
        {
            public string id;
            public Matrix4x4 frame, inverse;
            public float width, depth, glassDepth, glassArea;
            public Bounds sign;
            public bool hasSign;
        }

        static readonly Dictionary<string, Frontage> frontages = new Dictionary<string, Frontage>();
        static Material doorGlazing;

        [MenuItem("Sidney Harbor/Refresh shop presentation")]
        public static void RefreshShopPresentation()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
            var town = GameObject.Find("Sidney (town)").transform;
            var pois = SidneyTownBuilder.LoadLayout().L("pois").Cast<Dictionary<string, object>>()
                .Where(p => p.S("kind") == "shop" && p.S("id") != "fishmarket" && p.Has("inside") && !p.Has("venue")).ToList();
            ClearShopSignBunting(town, pois);
            int markers = 0;
            foreach (var store in UnityEngine.Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!store.outside || store.kind == SidStore.Kind.Home || store.kind == SidStore.Kind.Counter) continue;
                var f = store.outside.forward;
                var front = store.outside.position - f * 1.7f - Vector3.up * 0.05f;
                var marker = store.GetComponentsInChildren<SidDoorMarker>(true).FirstOrDefault();
                if (!marker) continue;
                marker.transform.position = front + Vector3.up * 3.15f + f * 2.4f;
                marker.transform.localScale = Vector3.one * marker.size;
                markers++;
            }
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Debug.Log("SIDNEY_SHOP_PRESENTATION refreshed " + markers + " entrance markers; fascia bunting removed.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static void ClearShopSignBunting(Transform town, List<Dictionary<string, object>> pois)
        {
            // The original facade flags are twelve M_Canvas triangles, 1.7 m in front of the sign.
            // Remove that narrow strip only; street-spanning festival bunting and the awnings stay intact.
            var fronts = pois.Select(p => (frame: Matrix4x4.TRS(p.V3("inside"), Quaternion.Euler(0, p.F("yaw") + 180, 0), Vector3.one).inverse,
                width: (float)(double)p.L("size")[0], depth: (float)(double)p.L("size")[1])).ToList();
            int removed = 0;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Buildings_")))
            {
                var src = mf.sharedMesh; var renderer = mf.GetComponent<MeshRenderer>();
                if (!src || !src.isReadable || !renderer) continue;
                var mats = renderer.sharedMaterials; var vertices = src.vertices; var world = mf.transform.localToWorldMatrix; Mesh clean = null;
                for (int sm = 0; sm < src.subMeshCount && sm < mats.Length; sm++)
                {
                    if (!mats[sm] || !mats[sm].name.StartsWith("M_Canvas")) continue;
                    var tris = src.GetTriangles(sm); var keep = new List<int>(tris.Length);
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        var centre = world.MultiplyPoint3x4((vertices[tris[t]] + vertices[tris[t + 1]] + vertices[tris[t + 2]]) / 3f);
                        bool flag = fronts.Any(f => { var q = f.frame.MultiplyPoint3x4(centre); return Mathf.Abs(q.x) < f.width / 2 + 0.25f && q.y > 3.45f && q.y < 5.1f && q.z > f.depth / 2 + 0.6f && q.z < f.depth / 2 + 3.8f; });
                        if (flag) { removed++; continue; }
                        keep.Add(tris[t]); keep.Add(tris[t + 1]); keep.Add(tris[t + 2]);
                    }
                    if (keep.Count == tris.Length) continue;
                    if (!clean) clean = UnityEngine.Object.Instantiate(src);
                    clean.SetTriangles(keep, sm);
                }
                if (!clean) continue;
                string path = GenDir + "/ShopPresentation_" + San(mf.name) + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing) { EditorUtility.CopySerialized(clean, existing); UnityEngine.Object.DestroyImmediate(clean); clean = existing; }
                else AssetDatabase.CreateAsset(clean, path);
                mf.sharedMesh = clean;
                var collider = mf.GetComponent<MeshCollider>(); if (collider) collider.sharedMesh = clean;
                EditorUtility.SetDirty(clean);
            }
            Debug.Log("SIDNEY_SHOP_PRESENTATION removed " + removed + " sign-obscuring flag triangles.");
        }

        static Material DoorGlazing()
        {
            if (!doorGlazing)
                doorGlazing = SidneyCozyTown.StdMat("M_DoorGlazing", H("#9DBCC1"), new Color(0.12f, 0.17f, 0.16f));
            return doorGlazing;
        }

        static float FrontageDepth(string id, float fallback)
            => frontages.TryGetValue(id, out var f) && f.glassArea > 0 ? f.glassDepth / f.glassArea : fallback;

        /// <summary>Only the seven enterable shop fronts receive clear glass; their real displays sit behind it.
        /// Split their triangles from merged town meshes so other windows and neighbouring buildings retain their material.</summary>
        static void PrepareStorefronts(List<Dictionary<string, object>> pois)
        {
            frontages.Clear();
            foreach (var p in pois)
            {
                var f = new Frontage { id = p.S("id"), width = (float)(double)p.L("size")[0], depth = (float)(double)p.L("size")[1] };
                f.frame = Matrix4x4.TRS(p.V3("inside"), Quaternion.Euler(0, p.F("yaw") + 180f, 0), Vector3.one);
                f.inverse = f.frame.inverse;
                frontages.Add(f.id, f);
            }

            var clear = new Material(Shader.Find("Sidney/Glass")) { name = "M_StorefrontClear" };
            clear.SetColor("_Color", new Color(0.67f, 0.82f, 0.85f, 0.065f));
            clear.SetFloat("_Glossiness", 0.48f);
            AssetDatabase.CreateAsset(clear, GenDir + "/M_StorefrontClear.mat");
            int glazingTriangles = 0, signTriangles = 0;
            foreach (var mf in SidneyTownBuilder.Root.GetComponentsInChildren<MeshFilter>(true)
                .Where(m => m.name.StartsWith("Buildings_")))
            {
                var src = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                if (!src || !src.isReadable || !mr) continue;
                var materials = mr.sharedMaterials;
                var vertices = src.vertices;
                var world = mf.transform.localToWorldMatrix;
                Mesh edited = null;
                var panes = new List<int>();
                for (int sm = 0; sm < src.subMeshCount && sm < materials.Length; sm++)
                {
                    if (!materials[sm]) continue;
                    bool isGlass = materials[sm].name == "M_ShopWindow";
                    bool isSign = materials[sm].name == "M_Sign";
                    if (!isGlass && !isSign) continue;
                    var tris = src.GetTriangles(sm);
                    var keep = new List<int>(tris.Length);
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        var a = world.MultiplyPoint3x4(vertices[tris[i]]);
                        var b = world.MultiplyPoint3x4(vertices[tris[i + 1]]);
                        var c = world.MultiplyPoint3x4(vertices[tris[i + 2]]);
                        var centre = (a + b + c) / 3f;
                        var cross = Vector3.Cross(b - a, c - a);
                        Frontage match = null; Vector3 local = default;
                        foreach (var f in frontages.Values)
                        {
                            var q = f.inverse.MultiplyPoint3x4(centre);
                            var normal = f.inverse.MultiplyVector(cross.normalized);
                            if (Mathf.Abs(q.x) > f.width / 2 + 0.12f || q.z < f.depth / 2 - 1.4f || q.z > f.depth / 2 + 1.1f || Mathf.Abs(normal.z) < 0.85f) continue;
                            if (isGlass && (q.y < 0.1f || q.y > 3.5f)) continue;
                            if (isSign && (q.y < 3.0f || q.y > 5.6f)) continue;
                            match = f; local = q; break;
                        }
                        if (match == null) { keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]); continue; }
                        if (isGlass)
                        {
                            panes.Add(tris[i]); panes.Add(tris[i + 1]); panes.Add(tris[i + 2]);
                            float area = cross.magnitude * 0.5f;
                            match.glassDepth += local.z * area; match.glassArea += area;
                            glazingTriangles++;
                        }
                        else
                        {
                            if (!match.hasSign) { match.sign = new Bounds(local, Vector3.zero); match.hasSign = true; }
                            match.sign.Encapsulate(match.inverse.MultiplyPoint3x4(a));
                            match.sign.Encapsulate(match.inverse.MultiplyPoint3x4(b));
                            match.sign.Encapsulate(match.inverse.MultiplyPoint3x4(c));
                            signTriangles++;
                        }
                    }
                    if (keep.Count != tris.Length)
                    {
                        if (!edited) edited = UnityEngine.Object.Instantiate(src);
                        edited.SetTriangles(keep, sm);
                    }
                }
                if (!edited) continue;
                edited.name = src.name + "_storefronts";
                AssetDatabase.CreateAsset(edited, GenDir + "/" + meshCount++ + "_StorefrontSource.asset");
                mf.sharedMesh = edited;
                if (panes.Count == 0) continue;
                // One compact mesh per town chunk keeps transparent sorting separate from the opaque walls.
                var paneMesh = new Mesh { name = "Clear storefront panes", indexFormat = IndexFormat.UInt32 };
                var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pu = new List<Vector2>(); var pt = new List<int>(); var tangents = new List<Vector4>();
                var normals = src.normals; var uv = src.uv; var sourceTangents = src.tangents;
                foreach (int old in panes)
                {
                    pt.Add(pv.Count); pv.Add(vertices[old]);
                    pn.Add(normals.Length == vertices.Length ? normals[old] : Vector3.forward);
                    pu.Add(uv.Length == vertices.Length ? uv[old] : Vector2.zero);
                    tangents.Add(sourceTangents.Length == vertices.Length ? sourceTangents[old] : new Vector4(1, 0, 0, 1));
                }
                paneMesh.SetVertices(pv); paneMesh.SetNormals(pn); paneMesh.SetTangents(tangents); paneMesh.SetUVs(0, pu); paneMesh.SetTriangles(pt, 0); paneMesh.RecalculateBounds();
                AssetDatabase.CreateAsset(paneMesh, GenDir + "/" + meshCount++ + "_StorefrontPanes.asset");
                var go = new GameObject("Clear storefront glazing"); go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = paneMesh;
                var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = clear;
                renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            foreach (var f in frontages.Values)
                Log.Add("storefront " + f.id + ": glass area " + f.glassArea.ToString("F2") + ", fascia " + f.hasSign);
            Log.Add("storefronts: " + glazingTriangles + " glass triangles replaced, " + signTriangles + " unreadable sign triangles replaced");
        }

        static void StorefrontSign(Transform parent, Dictionary<string, object> p, Vector3 origin, Quaternion rotation, float width, float depth)
        {
            string id = p.S("id");
            var f = frontages[id];
            var pal = Palette[id];
            var centre = f.hasSign ? f.sign.center : new Vector3(0, 3.95f, depth);
            float boardWidth = f.hasSign ? f.sign.size.x + 0.08f : width - 0.24f;
            float boardHeight = f.hasSign ? Mathf.Clamp(f.sign.size.y + 0.06f, 0.58f, 1.15f) : 0.8f;
            centre.z = Mathf.Max(centre.z, depth) + 0.075f;
            var frame = Matrix4x4.TRS(origin, rotation, Vector3.one);
            var board = new MB();
            Color dark = Color.Lerp(H(pal.lower), H("#142D3C"), 0.68f), cream = H("#FFF3D7");
            board.Box(centre, new Vector3(boardWidth, boardHeight, 0.10f), dark);
            foreach (float y in new[] { -1f, 1f }) board.Box(centre + new Vector3(0, y * (boardHeight / 2 - 0.035f), 0.06f), new Vector3(boardWidth - 0.06f, 0.035f, 0.025f), H("#CDB385"));
            Emit(board, "Readable shop fascia", parent, frame);
            float mainSize = Mathf.Clamp(boardHeight * 0.47f, 0.28f, 0.42f);
            FacadeText(parent, p.S("label"), frame.MultiplyPoint3x4(centre + new Vector3(0, boardHeight * 0.105f, 0.068f)), rotation * Quaternion.Euler(0, 180, 0), mainSize, cream, boardWidth - 0.42f);
            string sub = id == "wardrobe" ? "CLOTHING & ACCESSORIES" : id == "books" ? "BOOKS & LOCAL STORIES" : id == "flowers" ? "FLOWERS & PLANTS" : id == "cafe" ? "BREAD, PASTRIES & COFFEE" : id == "supplies" ? "FABRIC & HABERDASHERY" : id == "market" ? "FRESH LOCAL PRODUCE" : "FURNITURE & HOMEWARE";
            FacadeText(parent, sub, frame.MultiplyPoint3x4(centre + new Vector3(0, -boardHeight * 0.26f, 0.07f)), rotation * Quaternion.Euler(0, 180, 0), boardHeight * 0.14f, H("#E8D9B8"), boardWidth - 0.5f);
        }

        static void FacadeText(Transform parent, string words, Vector3 position, Quaternion rotation, float height, Color ink, float maxWidth)
        {
            if (!signFont) return;
            var go = new GameObject("Fascia lettering " + words); go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(position, rotation);
            var text = go.AddComponent<TextMesh>(); text.font = signFont; text.fontSize = 112; text.characterSize = height / 11.2f;
            text.text = words; text.color = ink; text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = signFont.material; renderer.shadowCastingMode = ShadowCastingMode.Off;
            // Measuring glyph advances avoids long names spilling past the board after a font atlas rebuild.
            signFont.RequestCharactersInTexture(words, text.fontSize);
            float advance = 0;
            foreach (char c in words) if (signFont.GetCharacterInfo(c, out var glyph, text.fontSize)) advance += glyph.advance;
            float actualWidth = advance * text.characterSize / 10f;
            if (actualWidth > maxWidth) text.characterSize *= maxWidth / actualWidth;
            go.AddComponent<SidSignText>();
        }

        static void DisplayLamp(MB mb, Vector3 at, Color shade)
        {
            mb.Cyl(at, 0.12f, 0.035f, H("#82603C"), 10);
            mb.Cyl(at + Vector3.up * 0.035f, 0.025f, 0.3f, H("#AD8855"), 8);
            mb.Cyl(at + Vector3.up * 0.3f, 0.18f, 0.22f, shade, 10, null, 0.10f);
        }

        static void DisplayBackdrop(MB mb, string fn, float hw, float back, float doorX, Color wood)
        {
            foreach (var side in new[] { -1f, 1f })
            {
                float x0 = side < 0 ? -hw + 0.18f : doorX + 1.18f, x1 = side < 0 ? doorX - 1.18f : hw - 0.18f;
                float length = x1 - x0; if (length < 0.65f) continue;
                var centre = new Vector3((x0 + x1) / 2, 1.05f, back + 0.25f);
                if (fn == "wardrobe")
                {
                    mb.Box(centre + Vector3.up * 1.15f, new Vector3(length, 0.045f, 0.045f), H("#C5A269"));
                    for (float x = -length / 2 + 0.23f; x < length / 2 - 0.15f; x += 0.5f)
                    {
                        Color cloth = H(FabricCols[Ix(x * 7 + 10, FabricCols.Length)]);
                        var at = centre + new Vector3(x, 0.75f, 0.10f);
                        mb.Box(at, new Vector3(0.30f, 0.58f, 0.09f), cloth);
                        mb.Box(at + new Vector3(-0.20f, 0.17f, 0), new Vector3(0.16f, 0.24f, 0.08f), cloth, Quaternion.Euler(0, 0, -28));
                        mb.Box(at + new Vector3(0.20f, 0.17f, 0), new Vector3(0.16f, 0.24f, 0.08f), cloth, Quaternion.Euler(0, 0, 28));
                        mb.Box(at + Vector3.up * 0.36f, new Vector3(0.02f, 0.10f, 0.025f), H("#C5A269"));
                    }
                    continue;
                }
                Action<MB, Vector3, float, float> stock = (m, at, len, space) =>
                {
                    for (float x = -len / 2 + 0.25f; x < len / 2 - 0.15f; x += 0.55f)
                    {
                        var item = at + new Vector3(x, 0, 0);
                        if (fn == "flowers") FlowerBucket(m, item, H(FruitCols[Ix(x * 5 + 7, FruitCols.Length)]));
                        else if (fn == "market") Crate(m, item, Quaternion.identity, H(FruitCols[Ix(x * 9 + 7, FruitCols.Length)]));
                        else if (fn == "furniture") DisplayLamp(m, item, H("#E8D8B7"));
                        else if (fn == "cafe")
                        {
                            m.Cyl(item, 0.21f, 0.025f, H("#FFF3D7"), 12);
                            m.Sphere(item + Vector3.up * 0.09f, 0.15f, H("#C99253"), 10, new Vector3(1.2f, 0.55f, 0.7f));
                        }
                        else m.Cyl(item, 0.10f, 0.38f, H(FabricCols[Ix(x * 7 + 9, FabricCols.Length)]), 10);
                    }
                };
                Shelving(mb, centre, length, 1.65f, 0.4f, wood, fn == "books" ? Books(Quaternion.identity) : stock, 2);
            }
        }
    }
}
