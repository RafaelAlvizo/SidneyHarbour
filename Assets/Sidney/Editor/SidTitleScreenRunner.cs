using UnityEditor;
using UnityEditor.SceneManagement;

namespace SidneyHarbor.Editor
{
    /// <summary>Batch mode: an empty scene in Play Mode, so the title audit (-sidneyTitleScreenAudit ... -sidneyTitleStandalone) can
    /// check the UI Toolkit title without loading the town (Tools: see Docs/TITLE_SCREEN.md).</summary>
    public static class SidTitleScreenRunner
    {
        /// <summary>Batch mode: the real town scene in Play Mode (for the login audit's integration checks, run with -sidneyRequireAccount).</summary>
        public static void RunInGame()
        {
            EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
    }
}
