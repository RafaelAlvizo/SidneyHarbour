using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    // The raster supplies the new road, kerbs and pavement. The same surveyed width
    // replaces the old ground and garden boundaries beneath them, including collision.
    internal static partial class SidneyInfillStreets
    {
        internal static List<Rect> Footprints(Dictionary<string, object> layout)
        {
            var streets = layout.L("infillStreets") ?? new List<object>();
            return streets.OfType<Dictionary<string, object>>().Select(s =>
            {
                var avenues = s.L("avenues");
                float x = s.F("x"), reach = s.F("roadHalf") + s.F("sidewalk");
                return Rect.MinMaxRect(x - reach, Convert.ToSingle(avenues.First()), x + reach, Convert.ToSingle(avenues.Last()));
            }).ToList();
        }

        internal static Vector3 Pavement(Vector3 point, List<Rect> streets)
        {
            foreach (var r in streets)
            {
                if (!r.Contains(new Vector2(point.x, point.z))) continue;
                float distance = point.x - r.center.x;
                if (Mathf.Abs(distance) < r.width / 2 - SidneySurface.SidewalkWidth)
                    point.x = r.center.x + (distance < 0 ? -1 : 1) * (r.width - SidneySurface.SidewalkWidth) / 2;
            }
            return point;
        }

        internal static byte[] ApplyPlan(byte[] scanned, float x0, float z0, float cell, int width)
        {
            var layout = SidneyTownBuilder.Layout ?? SidneyTownBuilder.LoadLayout();
            var plan = (byte[])scanned.Clone();
            int height = plan.Length / width;
            (int x, int z) Cell(float x, float z) => (Mathf.Clamp(Mathf.FloorToInt((x - x0) / cell), 0, width - 1),
                Mathf.Clamp(Mathf.FloorToInt((z - z0) / cell), 0, height - 1));
            foreach (var park in (layout.L("parks") ?? new List<object>()).OfType<Dictionary<string, object>>())
            {
                var c = SidneyJson.ToV2(park.L("center")); var half = SidneyJson.ToV2(park.L("size")) / 2;
                var a = Cell(c.x - half.x, c.y - half.y); var b = Cell(c.x + half.x, c.y + half.y);
                for (int j = a.z; j <= b.z; j++)
                    for (int i = a.x; i <= b.x; i++) plan[j * width + i] = SidneySurface.Pave;
            }
            foreach (var s in (layout.L("infillStreets") ?? new List<object>()).OfType<Dictionary<string, object>>())
            {
                float x = s.F("x"), halfRoad = s.F("roadHalf"), reach = halfRoad + s.F("sidewalk");
                var avenues = s.L("avenues");
                float start = Convert.ToSingle(avenues.First()), end = Convert.ToSingle(avenues.Last());
                var a = Cell(x - reach, start); var b = Cell(x + reach - cell / 2, end - cell / 2);
                bool Road(int i, int j)
                {
                    if (i < 0 || i >= width || j < 0 || j >= height) return false;
                    byte old = scanned[j * width + i];
                    return old == SidneySurface.Road || old == SidneySurface.Kerb ||
                        j >= a.z && j <= b.z && Mathf.Abs(x0 + (i + 0.5f) * cell - x) < halfRoad;
                }
                for (int j = a.z; j <= b.z; j++)
                    for (int i = a.x; i <= b.x; i++)
                    {
                        bool road = Road(i, j);
                        bool edge = road && (!Road(i-1,j) || !Road(i+1,j) || !Road(i,j-1) || !Road(i,j+1));
                        plan[j * width + i] = edge ? SidneySurface.Kerb : road ? SidneySurface.Road : SidneySurface.Pave;
                    }
            }
            return plan;
        }

        internal static void Grade(Transform town)
        {
            var footprints = Footprints(SidneyTownBuilder.Layout);
            if (footprints.Count == 0) return;
            var pieces = footprints.Select(r => new[] { r.min, new Vector2(r.xMax, r.yMin), r.max, new Vector2(r.xMin, r.yMax) }).ToList();
            var clipped = new Dictionary<(Mesh, Matrix4x4), Mesh>();
            const string folder = "Assets/Sidney/Town/Generated/InfillStreets";
            bool IsGround(Transform t) => t.name.StartsWith("Ground", StringComparison.Ordinal) ||
                t.name.Contains("WhiteBoundar") || t.parent && t.parent.name == "White residential boundaries" ||
                t.name.StartsWith("Two-lot divider ", StringComparison.Ordinal);

            Mesh GradeMesh(Transform t, Mesh src)
            {
                if (!src) return src;
                var frame = t.localToWorldMatrix;
                if (clipped.TryGetValue((src, frame), out var existing)) return existing;
                var b = src.bounds;
                var world = GeometryUtility.CalculateBounds(new[] { b.min, b.max, new Vector3(b.min.x, b.center.y, b.max.z),
                    new Vector3(b.max.x, b.center.y, b.min.z) }, frame);
                var rect = Rect.MinMaxRect(world.min.x, world.min.z, world.max.x, world.max.z);
                if (!footprints.Any(r => r.Overlaps(rect))) return src;
                var result = SidneySeaAreas.Clip(src, frame, pieces, out int removed);
                if (removed == 0) { Object.DestroyImmediate(result); return src; }

                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(src, out string guid, out long fileId);
                var path = AssetDatabase.GetAssetPath(src);
                if (!path.StartsWith(folder + "/", StringComparison.Ordinal))
                    path = folder + "/" + t.name + "_" + guid + "_" + fileId + ".asset";
                Directory.CreateDirectory(folder);
                result.name = t.name + " (street grading)";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(result, saved); Object.DestroyImmediate(result); }
                else { AssetDatabase.CreateAsset(result, path); saved = result; }
                clipped[(src, frame)] = saved;
                return saved;
            }

            var ground = town.GetComponentsInChildren<MeshFilter>(true).Where(f => IsGround(f.transform));
            var meadow = GameObject.Find("Meadow tufts");
            if (meadow) ground = ground.Concat(meadow.GetComponentsInChildren<MeshFilter>(true));
            foreach (var f in ground)
                f.sharedMesh = GradeMesh(f.transform, f.sharedMesh);
            foreach (var c in town.GetComponentsInChildren<MeshCollider>(true).Where(c => IsGround(c.transform)))
            {
                var mesh = GradeMesh(c.transform, c.sharedMesh);
                c.sharedMesh = mesh && mesh.vertexCount > 0 ? mesh : null;
            }
        }
    }
}
