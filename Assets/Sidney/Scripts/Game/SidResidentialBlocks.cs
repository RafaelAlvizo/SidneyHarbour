using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    internal static class SidResidentialBlocks
    {
        static Material asphalt, gravel, border;
        static Vector3 Point(Dictionary<string,object> row, string key)
        {
            var pair = row.L(key);
            return new Vector3(System.Convert.ToSingle(pair[0]),0,System.Convert.ToSingle(pair[1]));
        }

        // The physical surfaces stop at the real kerb. An alley mouth joins the asphalt
        // on its own side, so a driveway or a piece of pavement never spans a travel lane.
        internal static void Build(Transform root)
        {
            var plan = SidCozyData.ResidentialPlan;
            if (plan == null) return;
            var plots = new List<SidHousePlot>();
            foreach (Dictionary<string,object> row in plan.L("homes"))
            {
                var at = Point(row,"center"); var size = Point(row,"size");
                if (row.ContainsKey("infill") && !ClearLot(at,size,row.F("yaw"))) continue;
                plots.Add(new SidHousePlot { id = row.S("street")+"/"+at.x+"/"+at.z, street=row.S("street"),
                    center=new Vector2(at.x,at.z), size=new Vector2(size.x,size.z),
                    yaw=row.F("yaw"), groundY=.15f });
            }
            var lanes = new List<(Vector3 a, Vector3 b, bool outer)>();
            foreach (Dictionary<string,object> lane in plan.L("alleys"))
                lanes.Add((Point(lane,"a"),Point(lane,"b"),(bool)lane["outer"]));
            var tips = new List<Vector3>();
            foreach (Dictionary<string,object> court in plan.L("courts"))
                tips.Add(Point(court,"tip"));

            // Original woodland gives way to the surveyed house footprints and lane beds.
            // Keep the trees between homes and around the court as a green street edge.
            foreach (var plant in Object.FindObjectsByType<SidFoliage>(FindObjectsSortMode.None))
            {
                var p=plant.transform.position; p.y=0;
                if (plots.Exists(s=>s.Contains(p,.4f)) || tips.Exists(t=>(t-p).sqrMagnitude<6.8f*6.8f)
                    || lanes.Exists(l=>Along(l.a,l.b,p)<2.08f)) plant.gameObject.SetActive(false);
            }

            var road=SidStreetFrontage.Surface(ref asphalt,new Color(.49f,.49f,.51f));
            var stone=SidStreetFrontage.Surface(ref gravel,new Color(.53f,.50f,.46f));
            var edge=SidStreetFrontage.Surface(ref border,new Color(.76f,.73f,.65f));
            foreach (Dictionary<string,object> court in plan.L("courts"))
            {
                var tip=Point(court,"tip");
                int sign=(int)court.F("direction");
                var contour=new List<Vector3>();
                // A flared entrance and a semicircular turning head, with a footway around its outside edge.
                contour.Add(tip + new Vector3(-4.8f,0,-sign*.06f));
                for(int i=0;i<=16;i++)
                {
                    float angle=Mathf.PI*i/16;
                    contour.Add(tip + new Vector3(-Mathf.Cos(angle)*6.1f,0,sign*(.75f+Mathf.Sin(angle)*5.5f)));
                }
                contour.Add(tip + new Vector3(4.8f,0,-sign*.06f));
                var outer=new List<Vector3>();
                foreach(var v in contour) outer.Add(tip+(v-tip)*1.15f);
                Surface(root,"Surface_CourtFootpath",outer,.18f,edge);
                Surface(root,"Surface_ResidentialCourt",contour,.196f,road);
            }
            foreach(var l in lanes)
            {
                // Interior routes are approved against the survey and the finished scene.
                // A reserved garden fence or a house built on a live plot keeps its right of way.
                if (!l.outer && !Passable(l.a,l.b)) continue;
                var right=Vector3.Cross(Vector3.up,(l.b-l.a).normalized)*1.82f;
                Surface(root,"Surface_ResidentialAlley",new List<Vector3>{l.a-right,l.b-right,l.b+right,l.a+right},.205f,stone);
            }
            foreach(var plot in plots)
                SidStreetFrontage.Infill(root,plot);
        }

        static bool ClearLot(Vector3 at,Vector3 size,float yaw)
        {
            var facing=Quaternion.Euler(0,yaw,0);
            var half=new Vector3(size.x*.5f,1.45f,size.z*.5f);
            // The fitted claim envelopes include houses that may only appear on a later login.
            if (SidHousing.I) foreach(var p in SidHousing.I.plots)
            {
                var local=p.Local(at);
                var right=p.Rotation*Vector3.right;
                float extraX=Mathf.Abs(Vector3.Dot(right,facing*Vector3.right))*half.x+Mathf.Abs(Vector3.Dot(right,facing*Vector3.forward))*half.z;
                float extraZ=Mathf.Abs(Vector3.Dot(p.Forward,facing*Vector3.right))*half.x+Mathf.Abs(Vector3.Dot(p.Forward,facing*Vector3.forward))*half.z;
                if(Mathf.Abs(local.x)<p.size.x*.5f+extraX && Mathf.Abs(local.y)<p.size.y*.5f+extraZ) return false;
            }
            foreach(var col in Physics.OverlapBox(at+Vector3.up*1.85f,half,facing,SidTraffic.WorldMask,QueryTriggerInteraction.Ignore))
                if (!SidVehiclePlacement.IsGround(col) && !col.GetComponentInParent<SidFoliage>()) return false;
            return true;
        }

        static float Along(Vector3 a,Vector3 b,Vector3 point)
        {
            var line=b-a;
            return Vector3.Distance(point,a+line*Mathf.Clamp01(Vector3.Dot(point-a,line)/line.sqrMagnitude));
        }

        static bool Passable(Vector3 a,Vector3 b)
        {
            var line=b-a;
            foreach(var col in Physics.OverlapBox((a+b)*.5f+Vector3.up*1.35f, new Vector3(1.56f,.82f,line.magnitude*.5f),
                Quaternion.LookRotation(line),SidTraffic.WorldMask,QueryTriggerInteraction.Ignore))
                if (!SidVehiclePlacement.IsGround(col) && !col.GetComponentInParent<SidVehicle>() && !col.GetComponentInParent<SidTownCar>())
                    return false;
            return true;
        }

        static void Surface(Transform parent,string name,List<Vector3> outline,float y,Material material)
        {
            var centre=Vector3.zero;
            foreach(var v in outline) centre+=v;
            centre/=outline.Count;
            var verts=new Vector3[outline.Count+1];
            var triangles=new int[outline.Count*3];
            for(int i=0;i<outline.Count;i++) verts[i+1]=outline[i]-centre;
            for(int i=0;i<outline.Count;i++)
            {
                int a=i+1,b=(i+1)%outline.Count+1;
                bool up=Vector3.Cross(verts[a],verts[b]).y>0;
                triangles[i*3+1]=up?a:b;
                triangles[i*3+2]=up?b:a;
            }
            var mesh=new Mesh{name=name,vertices=verts,triangles=triangles};
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            var obj=new GameObject(name);obj.transform.SetParent(parent,false);
            obj.transform.position=centre+Vector3.up*y;
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
            obj.AddComponent<MeshCollider>().sharedMesh=mesh;
        }
    }
}
