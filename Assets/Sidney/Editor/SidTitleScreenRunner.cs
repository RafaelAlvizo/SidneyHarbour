using UnityEditor;
using UnityEditor.SceneManagement;

namespace SidneyHarbor.Editor
{
    /// <summary>Batch mode: an empty scene in Play Mode, so the title audit (-sidneyTitleScreenAudit ... -sidneyTitleStandalone) can
    /// check the UI Toolkit title without loading the town (Tools: see Docs/TITLE_SCREEN.md).</summary>
    public static class SidTitleScreenRunner
    {
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
    }
}
