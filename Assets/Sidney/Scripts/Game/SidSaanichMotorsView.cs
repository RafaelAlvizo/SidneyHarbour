using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SidneyHarbor.Game
{
    /// <summary>Saanich Motors (the car showroom on Beacon Avenue, store id "dealership") seen from one fixed camera (the
    /// Current Sitemap's "Saanich Motors" location): the whole showroom in one picture, a camera nobody can turn, zoom or
    /// move, and an Exit button back out to the street (<see cref="SidFixedRoomView"/>).  The showroom, its cars and its
    /// sales desk have action pins, including the salesperson shift.  The showroom has no script of its own in the scene,
    /// so the view joins its store when the town loads.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class SidSaanichMotorsView : SidFixedRoomView
    {
        public const string StoreId = "dealership";
        public static SidSaanichMotorsView I;
        /// <summary>The showroom's shell without its ceiling and front wall (cut by SidneySaanichOpenRoom).</summary>
        public const string OpenRoom = "SaanichMotors/showroom_open";

        SidStore store;
        public override SidStore Store => store ? store : (store = GetComponent<SidStore>());
        protected override string OpenRoomMesh => OpenRoom;
        public override string Hint => "Click to walk · Click people and things to use them · Exit to leave · M map · B actions · Esc menu";

        protected override void OnEnable() { I = this; base.OnEnable(); }
        protected override void OnDisable() { base.OnDisable(); if (I == this) I = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded;
            Attach();
        }
        static void Loaded(Scene scene, LoadSceneMode mode) => Attach();

        /// <summary>Join the showroom's store (there is one in the town scene, none on a bare test scene).</summary>
        static void Attach()
        {
            var showroom = FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(s => s && s.id == StoreId && s.room);
            if (showroom && !showroom.GetComponent<SidSaanichMotorsView>()) showroom.gameObject.AddComponent<SidSaanichMotorsView>();
        }
    }
}
