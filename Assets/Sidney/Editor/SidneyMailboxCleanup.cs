using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyMailboxCleanup
    {
        // The decorative Bevan Avenue post outside the fence, not the runtime garden mailbox.
        static readonly Vector3 SidewalkPost = new Vector3(-128.7f, .18f, -87.6f);

        public static void RemoveAndBuild()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity");
            var props = GameObject.Find("Sidney (town)").transform.Find("Props");
            var posts = props.Cast<Transform>().Where(t => t.name == "mailbox_post").ToArray();
            var matches = posts.Where(t => Vector3.Distance(t.position, SidewalkPost) < .1f).ToArray();
            if (matches.Length > 1) throw new Exception("Ambiguous sidewalk mailbox; scene was not changed.");
            foreach (var post in matches)
            {
                if (post.GetComponentInChildren<SidInteractable>(true))
                    throw new Exception("Refusing to remove an interactive mailbox.");
                UnityEngine.Object.DestroyImmediate(post.gameObject);
            }
            var housing = UnityEngine.Object.FindFirstObjectByType<SidHousing>();
            if (!housing || !housing.mailboxPrefab || housing.Plot("R_-13000_-9528") == null)
                throw new Exception("The home's functional mailbox configuration must remain available.");
            EditorSceneManager.SaveScene(scene);
            Directory.CreateDirectory("Reports/Sidney/MailboxCleanup");
            File.WriteAllText("Reports/Sidney/MailboxCleanup/scene.txt",
                "Removed sidewalk posts: " + matches.Length + "\nOther authored posts retained: " + (posts.Length - matches.Length)
                + "\nFunctional housing mailbox prefab and Bevan home plot retained.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildUpdate();
        }

        public static void BuildUpdate()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorUtility.UnloadUnusedAssetsImmediate();
            GC.Collect();
            string output = SidSave.Arg("-sidneyPlayerOutput") ?? "Build/Sidney Harbour.exe";
            Directory.CreateDirectory("Reports/Sidney/MailboxCreation");
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/Sidney/Scenes/Sidney.unity" },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            File.WriteAllText("Reports/Sidney/MailboxCreation/build.txt", result.summary.result
                + " errors=" + result.summary.totalErrors + " time=" + result.summary.totalTime);
            if (result.summary.result != BuildResult.Succeeded) throw new Exception("Mailbox cleanup build failed.");
        }
    }
}
