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
    /// loads and before every player build.  Rejects malformed config before packaging it (see Docs/ACCOUNTS.md).</summary>
    [InitializeOnLoad]
    public class SidneyFirebaseConfig : IPreprocessBuildWithReport
    {
        const string Env = "env.local.txt", Out = "Assets/Sidney/Resources/Account/firebase.json";
        public int callbackOrder => 0;

        static SidneyFirebaseConfig() { EditorApplication.delayCall += () => Write(); }
        public void OnPreprocessBuild(BuildReport report)
        {
            if (!Write() && (File.Exists(Env) || File.Exists(Out)))
                throw new BuildFailedException("Invalid Firebase account config. See the accounts warning for the file and field to fix.");
        }

        [MenuItem("Sidney Harbor/Accounts/Write Firebase config")]
        static void Menu() { if (Write()) Debug.Log("accounts: " + Out + " is up to date"); }

        /// <summary>True when the config is in place.</summary>
        public static bool Write()
        {
            string source = File.Exists(Env) ? Env : Out;
            if (!File.Exists(source))
            {
                Debug.LogWarning("accounts: no " + Env + " beside the project, so this build can't sign anyone in (Docs/ACCOUNTS.md)");
                return false;
            }
            var c = SidFirebase.Parse(File.ReadAllText(source));
            var problem = SidFirebase.ConfigError(c);
            if (problem != null)
            {
                Debug.LogWarning("accounts: " + source + " " + problem);
                return false;
            }
            if (source == Out) return true;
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
