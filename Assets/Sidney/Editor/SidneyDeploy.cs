using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEditor;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Applies an asset bundle (Reports/Sidney/deploy.zip) produced by the art pipeline:
    /// FBX, textures and data files are extracted over the project before a build or preview.</summary>
    public static class SidneyDeploy
    {
        public static bool UnpackIfPresent()
        {
            if (!Directory.Exists("Reports/Sidney")) return false;
            var zips = Directory.GetFiles("Reports/Sidney", "deploy*.zip");
            if (zips.Length == 0) return false;
            System.Array.Sort(zips);
            int n = 0;
            foreach (var Zip in zips)
            {
            using (var archive = ZipFile.OpenRead(Zip))
            {
                foreach (var e in archive.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name)) continue;
                    string dest = Path.GetFullPath(e.FullName);
                    if (!dest.StartsWith(Path.GetFullPath("Assets")) && !dest.StartsWith(Path.GetFullPath("Tools"))) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                    n++;
                }
            }
            File.Delete(Zip);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("SIDNEY_DEPLOY unpacked " + n + " files");
            return true;
        }

        [MenuItem("Sidney Harbor/Apply art update (deploy.zip)")]
        public static void Apply() { UnpackIfPresent(); }
    }
}
