using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Recover the fig leaf's solid silhouette from its vein-only atlas alpha.
    /// The source atlas and every RGB texel remain unchanged.</summary>
    public static class SidneyIndoorLeafMask
    {
        public const string TexturePath = "Assets/Sidney/Resources/StableFurniture/T_LeafFig_D.png";
        public const string MaterialPath = "Assets/Sidney/Resources/StableFurniture/M_IndoorFig.mat";
        const int Size = 512;

        public static void Build()
        {
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var tile = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(source, File.ReadAllBytes("Assets/Sidney/Textures/T_LeafAtlas_D.png")) ||
                    source.width != 2048 || source.height != 2048)
                    throw new InvalidOperationException("Fig atlas layout changed");
                var atlas = source.GetPixels32();
                var pixels = new Color32[Size * Size];
                for (int y = 0; y < Size; y++)
                    Array.Copy(atlas, y * source.width + 1024, pixels, y * Size, Size);

                // Close the small vertical gaps between rows of veins. This keeps the
                // leaf contour, then fills only the interior between its two edges.
                const int radius = 4;
                var dilated = new byte[pixels.Length];
                var closed = new byte[pixels.Length];
                for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
                {
                    byte value = 0;
                    for (int d = -radius; d <= radius; d++)
                        value = Math.Max(value, pixels[Mathf.Clamp(y + d, 0, Size - 1) * Size + x].a);
                    dilated[y * Size + x] = value;
                }
                for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
                {
                    byte value = 255;
                    for (int d = -radius; d <= radius; d++)
                        value = Math.Min(value, dilated[Mathf.Clamp(y + d, 0, Size - 1) * Size + x]);
                    closed[y * Size + x] = value;
                }
                for (int y = 0; y < Size; y++)
                {
                    int left = Size, right = -1;
                    for (int x = 0; x < Size; x++) if (closed[y * Size + x] >= 115)
                    { left = Math.Min(left, x); right = Math.Max(right, x); }
                    for (int x = 0; x < Size; x++)
                        pixels[y * Size + x].a = x > left && x < right ? (byte)255 : closed[y * Size + x];
                }
                tile.SetPixels32(pixels); tile.Apply();
                byte[] png = ImageConversion.EncodeToPNG(tile);
                Directory.CreateDirectory(Path.GetDirectoryName(TexturePath));
                if (!File.Exists(TexturePath) || !File.ReadAllBytes(TexturePath).SequenceEqual(png))
                {
                    File.WriteAllBytes(TexturePath, png);
                    AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceSynchronousImport);
                }
                var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
                importer.mipmapEnabled = true; importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = .45f; importer.alphaIsTransparency = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.filterMode = FilterMode.Trilinear; importer.anisoLevel = 8;
                importer.wrapMode = TextureWrapMode.Clamp; importer.maxTextureSize = Size;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
                var original = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_Leaves.mat");
                if (!original) throw new InvalidOperationException("Original fig leaf material missing");
                var material = new Material(original) { name = "M_IndoorFig" };
                material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
                material.mainTextureScale = Vector2.one; material.mainTextureOffset = Vector2.zero;
                var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
                if (existing)
                {
                    EditorUtility.CopySerialized(material, existing); EditorUtility.SetDirty(existing);
                    UnityEngine.Object.DestroyImmediate(material);
                }
                else AssetDatabase.CreateAsset(material, MaterialPath);
                AssetDatabase.SaveAssets();
                Debug.Log("Fig leaf mask: solid silhouette recovered; source atlas RGB preserved at 512x512");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(tile);
            }
        }
    }
}
