using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    internal static class SidResidentialBlocks
    {
        static Material asphalt, pavement;
        static readonly List<(Rect bounds, bool roomy)> districts = new List<(Rect,bool)>();
        static readonly List<SidHousePlot> additions = new List<SidHousePlot>();
        internal static int GardenHomes { get; private set; }
        internal static int GardenBlocks { get; private set; }

        static void ReadDistricts()
        {
            if (districts.Count > 0) return;
            var rows = SidCozyData.ResidentialPlan?.L("districts");
            if (rows == null) return;
            foreach (Dictionary<string,object> row in rows)
            {
                var low = Point(row,"min"); var high = Point(row,"max");
                districts.Add((Rect.MinMaxRect(low.x,low.z,high.x,high.z),(bool)row["roomy"]));
            }
        }

        internal static bool Compact(Vector2 point)
        {
            ReadDistricts();
            foreach (var district in districts)
                if (district.bounds.Contains(point)) return !district.roomy;
            return true;
        }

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

            // Share the street and footway textures and their world-space UVs with the town.
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!asphalt && renderer.name.StartsWith("Surface_1_")) asphalt=renderer.sharedMaterial;
                if (!pavement && renderer.name.StartsWith("Surface_3_")) pavement=renderer.sharedMaterial;
                if (asphalt && pavement) break;
            }
            var road=SidStreetFrontage.Surface(ref asphalt,new Color(.53f,.53f,.59f));
            var walk=SidStreetFrontage.Surface(ref pavement,new Color(.81f,.78f,.69f));
            foreach (Dictionary<string,object> court in plan.L("courts"))
            {
                var tip=Point(court,"tip");
                int sign=(int)court.F("direction");
                var contour=new List<Vector3>();
                var rim=new List<Vector3>();
                for (int i=0;i<=24;i++)
                {
                    float angle=Mathf.PI*i/24;
                    var radial=new Vector3(-Mathf.Cos(angle),0,sign*Mathf.Sin(angle));
                    var centre=tip+Vector3.forward*(sign*1.7f);
                    contour.Add(centre+radial*6.05f);
                    rim.Add(centre+radial*7.46f);
                }
                var footway=new List<List<Vector3>>();
                for(int i=0;i<contour.Count-1;i++)
                    if (!lanes.Exists(l=>l.outer && Along(l.a,l.b,(rim[i]+rim[i+1])*.5f)<2.45f))
                        footway.Add(new List<Vector3>{contour[i],rim[i],rim[i+1],contour[i+1]});
                float half=SidTraffic.HalfWidth(court.S("source"),court.S("node"));
                var mouth=tip-Vector3.forward*(sign*.06f);
                contour.Insert(0,mouth-Vector3.right*half);
                contour.Add(mouth+Vector3.right*half);
                // Ease from the original asphalt height into the turning head on the raised lawn.
                var lip=tip-Vector3.forward*(sign*1.35f)-Vector3.up*.116f;
                Surface(root,"Surface_ResidentialCourtEntrance",new List<Vector3>{
                    lip-Vector3.right*half,mouth-Vector3.right*half,mouth+Vector3.right*half,lip+Vector3.right*half},.184f,road);
                for(int bank=-1;bank<=1;bank+=2)
                {
                    int n=bank==-1 ? 0 : rim.Count-1;
                    var inner=tip+new Vector3(bank*half,0,-sign*.55f);
                    var outer=inner+Vector3.right*(bank*1.45f);
                    footway.Add(new List<Vector3>{inner,outer,rim[n],contour[n+1]});
                }
                Surfaces(root,"Surface_CourtFootpath",footway,.203f,walk);
                Surface(root,"Surface_ResidentialCourt",contour,.184f,road);
            }
            foreach(var l in lanes)
            {
                if (!l.outer && !Passable(l.a,l.b)) continue;
                var direction=(l.b-l.a).normalized;
                var a=l.a+(l.outer ? direction*5.65f : Vector3.zero);
                var b=l.b-(l.outer ? direction*5.65f : Vector3.zero);
                Strip(root,"Surface_ResidentialAlley",a,b,1.82f,.189f,road);
                var side=Vector3.Cross(Vector3.up,direction)*1.99f;
                Strip(root,"Surface_AlleyEdging",a+side,b+side,.17f,.199f,walk);
                Strip(root,"Surface_AlleyEdging",a-side,b-side,.17f,.199f,walk);
            }
            Physics.SyncTransforms();
            plots.RemoveAll(plot => !ClearOfStreets(plot.World(0,0), plot.size, plot.Rotation));
            // Original woodland gives way to the surveyed house footprints and lane beds.
            // Keep the trees between homes and around the court as a green street edge.
            foreach (var plant in Object.FindObjectsByType<SidFoliage>(FindObjectsSortMode.None))
            {
                var p=plant.transform.position; p.y=0;
                if (plots.Exists(s=>s.Contains(p,.4f)) || tips.Exists(t=>(t-p).sqrMagnitude<6.8f*6.8f)
                    || lanes.Exists(l=>Along(l.a,l.b,p)<2.08f)) plant.gameObject.SetActive(false);
            }

            additions.Clear(); additions.AddRange(plots);
            foreach(var plot in plots) SidStreetFrontage.Infill(root,plot);
            BuildGardenLanes(root, walk);
        }

        static void Strip(Transform root,string name,Vector3 a,Vector3 b,float half,float y,Material material)
        {
            var right=Vector3.Cross(Vector3.up,(b-a).normalized)*half;
            Surface(root,name,new List<Vector3>{a-right,b-right,b+right,a+right},y,material);
        }

        static Rect Envelope(Vector3 at,Vector3 right,Vector3 forward,float width,float depth)
        {
            float x=(Mathf.Abs(right.x)*width+Mathf.Abs(forward.x)*depth)*.5f;
            float z=(Mathf.Abs(right.z)*width+Mathf.Abs(forward.z)*depth)*.5f;
            return Rect.MinMaxRect(at.x-x,at.z-z,at.x+x,at.z+z);
        }
        static Rect Envelope(SidHousePlot lot) => Envelope(lot.World(0,0),lot.Right,lot.Forward,lot.size.x,lot.size.y);

        // Fit a shared pedestrian drive in an actual gap between street-front houses. The
        // small homes beside it get their own door and planted frontage along the drive.
        static void BuildGardenLanes(Transform root,Material walk)
        {
            GardenHomes=GardenBlocks=0; ReadDistricts();
            if (!SidHousing.I) return;
            var reserved=new List<SidHousePlot>(SidHousing.I.plots); reserved.AddRange(additions);
            foreach (var home in SidNeighbourHome.All)
                reserved.Add(new SidHousePlot {center=home.lotCenter,size=home.lotSize,yaw=home.lotYaw});
            var envelopes=reserved.ConvertAll(Envelope);
            var parks=SidWorld.I ? SidWorld.I.layout?.L("parks") : null;
            if(parks!=null) foreach(Dictionary<string,object> park in parks)
            {
                var size=Point(park,"size");envelopes.Add(Envelope(Point(park,"center"),Vector3.right,Vector3.forward,size.x,size.z));
            }
            // a shop with a lot of its own off Beacon Avenue
            var shops=SidWorld.I ? SidWorld.I.layout?.L("pois") : null;
            if(shops!=null) foreach(var row in shops) if(row is Dictionary<string,object> shop && shop.D("lot") is Dictionary<string,object> ground)
            {
                var at=SidneyJson.ToV2(ground.L("c"));var size=SidneyJson.ToV2(ground.L("s"));var turn=Quaternion.Euler(0,ground.F("yaw"),0);
                envelopes.Add(Envelope(new Vector3(at.x,0,at.y),turn*Vector3.right,turn*Vector3.forward,size.x,size.y));
            }
            Physics.SyncTransforms();
            foreach (var district in districts)
            {
                var bounds=district.bounds;
                if (district.roomy || !reserved.Exists(p=>bounds.Contains(p.center))) continue;
                int before=GardenHomes;
                for (int drive=0;drive<2;drive++)
                {
                    var best=new List<SidHousePlot>();
                    Vector3 entry=default,end=default;
                    foreach (var (a,b) in SidCozyData.Edges)
                    {
                        var start=SidCozyData.Nodes[a]; var finish=SidCozyData.Nodes[b];
                        var along=(finish-start).normalized; var normal=Vector3.Cross(Vector3.up,along);
                        var centre=new Vector3(bounds.center.x,0,bounds.center.y);
                        if (Vector3.Dot(centre-start,normal)<0) normal=-normal;
                        float limit=Mathf.Abs(normal.x)>.5f?bounds.width:bounds.height;
                        float distance=Vector3.Dot(centre-start,normal);
                        if (Mathf.Abs(distance-limit*.5f)>2) continue;
                        float length=Vector3.Distance(start,finish);
                        for(float m=12;m<length-10;m+=3)
                        {
                            var mouth=start+along*m+normal*(SidTraffic.HalfWidth(a,b)+1.3f);
                            if (!bounds.Contains(new Vector2(mouth.x,mouth.z))) continue;
                            var found=new List<SidHousePlot>();
                            float far=0;
                            for(float offset=14;offset<limit-13;offset+=11.9f)
                            {
                                var point=mouth+normal*offset;
                                if (Blocked(envelopes,(mouth+point)*.5f,along,normal,1.65f,offset)) break;
                                var walkEnd = point + normal * 3;
                                // The apron meets the pavement. Its continuation must stay inside the block.
                                var walkStart = mouth + normal * 1.8f;
                                if (!ClearOfStreets((walkStart + walkEnd) * .5f,
                                        new Vector2(1.94f, Vector3.Distance(walkStart, walkEnd)), Quaternion.LookRotation(normal))
                                    || !Passable(mouth,walkEnd,.97f)) break;
                                foreach(int side in BothSides)
                                {
                                    var at=point+along*(side*7.05f);
                                    var face=-side*along; float yaw=Quaternion.LookRotation(face).eulerAngles.y;
                                    const float width=10.55f, depth=11.85f;
                                    if (Blocked(envelopes,at,normal,face,width+.35f,depth+.28f)) continue;
                                    var footprint = Envelope(at, normal, face, width, depth);
                                    if (footprint.xMin < bounds.xMin || footprint.xMax > bounds.xMax ||
                                        footprint.yMin < bounds.yMin || footprint.yMax > bounds.yMax) continue;
                                    if (!ClearOfStreets(at, new Vector2(width,depth), Quaternion.Euler(0,yaw,0)) ||
                                        !FreeBuilding(at,new Vector3(width,.01f,depth),yaw)) continue;
                                    found.Add(new SidHousePlot {id="garden/"+Mathf.RoundToInt(at.x*10)+"/"+Mathf.RoundToInt(at.z*10),
                                        street="Garden Walk",center=new Vector2(at.x,at.z),size=new Vector2(width,depth),yaw=yaw,groundY=.15f});
                                    far=offset;
                                }
                            }
                            if(found.Count<=best.Count) continue;
                            best=found; entry=mouth; end=mouth+normal*(far+3);
                        }
                    }
                    if(best.Count==0) break;
                    Strip(root,"Surface_GardenWalk",entry,end,.97f,.197f,walk);
                    var mid=(entry+end)*.5f;
                    var direction=(end-entry).normalized;
                    envelopes.Add(Envelope(mid,Vector3.Cross(Vector3.up,direction),direction,2,Vector3.Distance(entry,end)));
                    foreach(var plot in best)
                    {
                        envelopes.Add(Envelope(plot)); GardenHomes++;
                        foreach (var col in Physics.OverlapBox(plot.World(0,0)+Vector3.up*1.25f,
                            new Vector3(plot.size.x*.5f,1.25f,plot.size.y*.5f),plot.Rotation,SidTraffic.WorldMask,QueryTriggerInteraction.Ignore))
                        {
                            var plant=col.GetComponentInParent<SidFoliage>();
                            if(plant && plot.Contains(plant.transform.position,.15f)) plant.gameObject.SetActive(false);
                        }
                        SidStreetFrontage.Infill(root,plot);
                    }
                }
                if (GardenHomes>before) GardenBlocks++;
            }
        }
        static readonly int[] BothSides={-1,1};
        static bool Blocked(List<Rect> lots,Vector3 at,Vector3 right,Vector3 forward,float w,float d)
        {
            var test=Envelope(at,right,forward,w,d);
            foreach(var lot in lots) if(test.Overlaps(lot)) return true;
            return false;
        }
        // Street and footway mesh colliders are thin and sit below building walls.
        // Check the whole oriented lot at grade, including garages and frontage.
        static readonly Collider[] groundHits = new Collider[64];
        internal static bool ClearOfStreets(Vector3 centre, Vector2 size, Quaternion rotation)
        {
            centre.y = .14f;
            var half = new Vector3(size.x * .5f, .50f, size.y * .5f);
            int count = Physics.OverlapBoxNonAlloc(centre, half, groundHits, rotation, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore);
            var hits = groundHits;
            if (count == groundHits.Length)
            {
                hits = Physics.OverlapBox(centre, half, rotation, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var name = hits[i].name;
                if (name.StartsWith("Surface_1_", System.StringComparison.Ordinal) ||
                    name.StartsWith("Surface_2_", System.StringComparison.Ordinal) ||
                    name.StartsWith("Surface_3_", System.StringComparison.Ordinal) ||
                    name.StartsWith("Surface_ResidentialCourt", System.StringComparison.Ordinal) ||
                    name.StartsWith("Roundabout_", System.StringComparison.Ordinal) ||
                    name == "Surface_Roundabout_Approach_Seam" || name == "Surface_CourtFootpath" ||
                    name == "Surface_ResidentialAlley" || name == "Surface_AlleyEdging" ||
                    name == "Surface_GardenWalk") return false;
            }
            return true;
        }

        static bool FreeBuilding(Vector3 at,Vector3 size,float yaw)
        {
            foreach(var col in Physics.OverlapBox(at+Vector3.up*1.8f,new Vector3(size.x*.5f,1.3f,size.z*.5f),
                Quaternion.Euler(0,yaw,0),SidTraffic.WorldMask,QueryTriggerInteraction.Ignore))
                if(!SidVehiclePlacement.IsGround(col) && !col.GetComponentInParent<SidFoliage>()) return false;
            return true;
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

        static bool Passable(Vector3 a,Vector3 b,float half=1.56f)
        {
            var line=b-a;
            foreach(var col in Physics.OverlapBox((a+b)*.5f+Vector3.up*1.35f, new Vector3(half,.95f,line.magnitude*.5f),
                Quaternion.LookRotation(line),SidTraffic.WorldMask,QueryTriggerInteraction.Ignore))
                if (!SidVehiclePlacement.IsGround(col) && !col.GetComponentInParent<SidVehicle>() && !col.GetComponentInParent<SidTownCar>())
                    return false;
            return true;
        }

        static void Surface(Transform parent,string name,List<Vector3> outline,float y,Material material)
            => Surfaces(parent,name,new List<List<Vector3>>{outline},y,material);

        static void Surfaces(Transform parent,string name,List<List<Vector3>> outlines,float y,Material material)
        {
            var origin=outlines[0][0]; origin.y=0;
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var colours=new List<Color32>();
            var indices=new List<int>();
            void Vertex(Vector3 p)
            {
                vertices.Add(p-origin);uv.Add(new Vector2(p.x,p.z)*.25f);colours.Add(Color.white);
            }
            foreach(var outline in outlines)
            {
                var middle=Vector3.zero;
                foreach(var point in outline) middle+=point;
                middle/=outline.Count;
                int first=vertices.Count;Vertex(middle);
                foreach(var point in outline) Vertex(point);
                for(int i=0;i<outline.Count;i++)
                {
                    int next=(i+1)%outline.Count;
                    bool up=Vector3.Cross(outline[i]-middle,outline[next]-middle).y>0;
                    indices.Add(first);indices.Add(first+1+(up?i:next));indices.Add(first+1+(up?next:i));
                }
            }
            var mesh=new Mesh{name=name};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetColors(colours);mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            var obj=new GameObject(name);obj.transform.SetParent(parent,false);
            obj.transform.position=origin+Vector3.up*y;
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
            obj.AddComponent<MeshCollider>().sharedMesh=mesh;
        }
    }
}
