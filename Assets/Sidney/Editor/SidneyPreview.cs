using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Batch renders of the assembled town for visual review (Reports/Sidney/town).</summary>
    public static class SidneyPreview
    {
        [MenuItem("Sidney Harbor/Render town preview shots")]
        public static void TownShots()
        {
            var log = new List<string>();
            try
            {
                Directory.CreateDirectory("Reports/Sidney/town");
                SidneyDeploy.UnpackIfPresent();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cam = SidneyLook.Setup(null);
                SidneyTownBuilder.Build();
                var shots = new (Vector3 pos, Vector3 look, string name, float fov, float hour)[]
                {
                    (new Vector3(-60, 1.7f, -6), new Vector3(-20, 4, 3), "01-beacon-to-roundabout", 62, 14.5f),
                    (new Vector3(-150, 1.7f, 6.5f), new Vector3(-110, 4, -1), "02-beacon-mid", 62, 11f),
                    (new Vector3(40, 18, -40), new Vector3(-10, 0, 30), "03-waterfront-aerial", 55, 15.5f),
                    (new Vector3(-30, 1.7f, -20), new Vector3(10, 2, 20), "13-plaza-night", 62, 23f),
                    (new Vector3(-2, 1.9f, 3), new Vector3(60, 2, 0), "04-wharf-walk", 62, 16f),
                    (new Vector3(14, 2, 46), new Vector3(-4, 3, 30), "05-park-bandshell", 62, 17.5f),
                    (new Vector3(-17, 1.8f, -60), new Vector3(-12, 1, -20), "06-promenade-cove", 62, 10f),
                    (new Vector3(-120, 1.7f, -78), new Vector3(-150, 3, -100), "07-bevan-houses", 62, 13f),
                    (new Vector3(120, 30, -200), new Vector3(-60, 0, 0), "08-from-sea", 50, 18.6f),
                    (new Vector3(-60, 1.7f, -6), new Vector3(-20, 4, 3), "09-beacon-dusk", 62, 19.8f),
                    (new Vector3(-60, 1.7f, -6), new Vector3(-20, 4, 3), "10-beacon-night", 62, 22.5f),
                    (new Vector3(10, 2, 150), new Vector3(60, 2, 180), "11-marina", 62, 12f),
                    (new Vector3(-200, 120, -260), new Vector3(-120, 0, 0), "12-town-aerial", 50, 13f),
                    (new Vector3(-121, 1.7f, -74), new Vector3(-112, 2.4f, -95), "14-home-front", 55, 10.5f),
                    (new Vector3(-104, 1.7f, -74.5f), new Vector3(-140, 2.5f, -86), "15-bevan-street", 60, 16.5f),
                };
                foreach (var s in shots)
                {
                    SidneyLook.SetTime(s.hour, s.pos);
                    SidneyPipelineTest.Shot(cam, s.pos, s.look, Path.Combine("town", s.name + ".png"), s.fov);
                    log.Add("shot " + s.name);
                }
                log.Add("OK");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/town/preview-log.txt", log);
        }
    }
}
