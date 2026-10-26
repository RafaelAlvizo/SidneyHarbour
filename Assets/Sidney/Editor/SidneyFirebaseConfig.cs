using System.IO;
using SidneyHarbor.Game;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Player accounts: copies the Firebase web config from env.local.txt (project root, git-ignored) into
    /// Assets/Sidney/Resources/Account/firebase.json (git-ignored too) so player builds carry it.  Runs when the editor
    /// loads and before every player build.  A build without it starts, but nobody can sign in (see Docs/ACCOUNTS.md).</summary>
    [InitializeOnLoad]
    public class SidneyFirebaseConfig : IPreprocessBuildWithReport
    {
        const string Env = "env.local.txt", Out = "Assets/Sidney/Resources/Account/firebase.json";
        public int callbackOrder => 0;

        static SidneyFirebaseConfig() { EditorApplication.delayCall += () => Write(); }
        public void OnPreprocessBuild(BuildReport report) => Write();

        [MenuItem("Sidney Harbor/Accounts/Write Firebase config")]
        static void Menu() { if (Write()) Debug.Log("accounts: " + Out + " is up to date"); }

        /// <summary>True when the config is in place.</summary>
        public static bool Write()
        {
            if (!File.Exists(Env))
            {
                if (File.Exists(Out)) return true;
                Debug.LogWarning("accounts: no " + Env + " beside the project, so this build can't sign anyone in (Docs/ACCOUNTS.md)");
                return false;
            }
            var c = SidFirebase.Parse(File.ReadAllText(Env));
            if (string.IsNullOrEmpty(c.apiKey) || string.IsNullOrEmpty(c.databaseURL))
            {
                Debug.LogWarning("accounts: " + Env + " has no apiKey / databaseURL (paste the Firebase web config into it)");
                return File.Exists(Out);
            }
            string json = JsonUtility.ToJson(c, true);
            if (File.Exists(Out) && File.ReadAllText(Out) == json) return true;
            Directory.CreateDirectory(Path.GetDirectoryName(Out));
            File.WriteAllText(Out, json);
            AssetDatabase.ImportAsset(Out);
            Debug.Log("accounts: wrote " + Out + " from " + Env + " (project " + c.projectId + ")");
            return true;
        }
    }
}
