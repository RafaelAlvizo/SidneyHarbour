using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    internal static class SidStreetFrontage
    {
        static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        static Material concrete, pavers, wire;
        static readonly string[] Siding = { "AmherstRanch", "HarbourCraftsman", "CedarRanch", "RoseCraftsman",
            "SalalRanch", "FifthCraftsman", "ButtercupRanch", "SpruceCraftsman" };
        internal static uint Hash(string text)
        {
            uint hash = 2166136261;
            unchecked { foreach (char ch in text) hash = (hash ^ ch) * 16777619; }
            return hash;
        }
        internal static GameObject Prop(string name, Transform parent, Vector3 local)
        {
            if (!models.TryGetValue(name, out var prefab)) models[name] = prefab = Resources.Load<GameObject>("SidneyStreet/" + name);
            var go = Object.Instantiate(prefab, parent, false);
            go.name = name; go.transform.localPosition = local;
            return go;
        }
        internal static Material Surface(ref Material material, Color colour)
        {
            if (!material) material = new Material(Shader.Find("Standard")) { color = colour, enableInstancing = true };
            return material;
        }
        internal static Material CableMaterial => Surface(ref wire, new Color(.13f, .15f, .16f));

        static BoxCollider Wall(Transform parent, Vector3 centre, Vector3 size)
        {
            var box = parent.gameObject.AddComponent<BoxCollider>();
            box.center = centre; box.size = size;
            return box;
        }

        static void Pave(Transform layout, Vector3 centre, Vector3 size, Material finish)
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Surface_Driveway";
            slab.transform.SetParent(layout, false);
            slab.transform.localPosition = centre;
            slab.transform.localScale = size;
            slab.GetComponent<Renderer>().sharedMaterial = finish;
        }

        internal static uint Seed(SidNeighbourHome lot) =>
            Hash(lot.street + "/" + Mathf.RoundToInt(lot.lotCenter.x * 10) + "/" + Mathf.RoundToInt(lot.lotCenter.y * 10));

        internal static float FrontageWidth(SidNeighbourHome lot, uint seed)
        {
            if (lot.lotSize.x < 7.4f || lot.lotSize.y < 8) return 0;
            bool compact = SidResidentialBlocks.Compact(lot.lotCenter);
            return Mathf.Min(compact ? 16.8f : 13f, lot.lotSize.x - (compact ? .64f : 1.5f));
        }

        internal static bool CanInfill(SidHousePlot site) => site.size.x >= 7.4f && site.size.y >= 8f;

        internal static Transform Infill(Transform owner, SidHousePlot site)
        {
            float span = site.size.x;
            if (SidResidentialBlocks.Compact(site.center) && SidHousing.I && SidHousing.I.plots.Contains(site))
            {
                // Give street-front houses half the free space to the next plot. Saved
                // lot IDs and the clear build envelope for a future owner stay intact.
                float spare=2.55f;
                foreach (var other in SidHousing.I.plots)
                {
                    if (other==site) continue;
                    var delta=site.Local(other.World(0,0));
                    float halfX=(Mathf.Abs(Vector3.Dot(site.Right,other.Right))*other.size.x+
                        Mathf.Abs(Vector3.Dot(site.Right,other.Forward))*other.size.y)*.5f;
                    if (Mathf.Abs(delta.y) < (site.size.y+Mathf.Max(other.size.x,other.size.y))*.5f)
                        spare=Mathf.Min(spare,Mathf.Max(0,(Mathf.Abs(delta.x)-halfX-span*.5f)*.48f));
                }
                float wider = span + spare * 2;
                if (SidResidentialBlocks.ClearOfStreets(site.World(0,0), new Vector2(wider,site.size.y), site.Rotation))
                    span = wider;
            }
            var house = new GameObject("Coastal neighbour").AddComponent<SidNeighbourHome>();
            house.transform.SetParent(owner, false);
            house.transform.SetPositionAndRotation(site.World(0, site.size.y / 2 - Mathf.Min(4.4f, 3.05f + (Hash(site.id) % 7) * .19f)), site.Rotation);
            // A retained cottage can have a scaled FBX root. All lot dimensions are metres.
            var scale = owner.lossyScale;
            house.transform.localScale = new Vector3(1f/scale.x, 1f/scale.y, 1f/scale.z);
            house.street = site.street; house.lotCenter = site.center; house.lotSize = new Vector2(span,site.size.y); house.lotYaw = site.yaw;
            house.gate = site.World(0, site.size.y / 2); house.steps = house.transform.position;
            var obstacle = house.gameObject.AddComponent<NavMeshObstacle>(); obstacle.shape = NavMeshObstacleShape.Box; obstacle.carving = true;
            return house.transform;
        }

        internal static void DressBackdrop(GameObject home)
        {
            if (!home || home.transform.Find("Residential garden") || home.GetComponentInChildren<SidNeighbourHome>(true)) return;
            var root = home.transform; var bounds = SidVehiclePlacement.Measure(root);
            var middle = root.TransformPoint(bounds.center); var size = Vector3.Scale(bounds.size, root.lossyScale);
            var frontage = root.forward; frontage.y = 0; frontage.Normalize();
            float facade = Mathf.Abs(size.z) * .5f;
            float yard = 2.4f;
            foreach (var edge in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[edge.a]; var d = SidCozyData.Nodes[edge.b] - a;
                var curb = a + d * Mathf.Clamp01(Vector3.Dot(middle - a, d) / Mathf.Max(.01f, d.sqrMagnitude)) - middle; curb.y = 0;
                if (Vector3.Dot(curb.normalized, frontage) < .88f) continue;
                float gap = Vector3.Dot(curb, frontage) - SidTraffic.HalfWidth(edge.a,edge.b) - 2.3f - facade;
                yard = Mathf.Min(yard, Mathf.Max(0,gap));
            }
            var centre = middle + frontage * yard * .5f;
            DressResident(root, new SidHousePlot { id = home.name + "/" + Mathf.RoundToInt(centre.x) + "/" + Mathf.RoundToInt(centre.z),
                center = new Vector2(centre.x,centre.z), size = new Vector2(Mathf.Abs(size.x) + 2.3f, facade * 2 + yard),
                yaw = root.eulerAngles.y, groundY = SidVehiclePlacement.Ground(centre,out var soil) ? soil : root.position.y });
        }

        internal static void DressResident(Transform owner, SidHousePlot site)
        {
            if (owner.GetComponentInChildren<SidNeighbourHome>(true) || owner.Find("Residential garden")) return;
            if (CanInfill(site) && SidResidentialBlocks.Compact(site.center) &&
                !owner.GetComponentInChildren<SidStore>(true) && !owner.GetComponentInChildren<SidNPC>(true))
            {
                foreach (var renderer in owner.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                foreach (var collider in owner.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var obstacle in owner.GetComponentsInChildren<NavMeshObstacle>(true)) obstacle.enabled = false;
                Infill(owner, site);
            }
            else DressPlot(owner, site, null, true);
        }

        // Plot-space dressing also follows a house when its plot is claimed, rebuilt or restored.
        internal static void DressPlot(Transform owner, SidHousePlot site, SidHouseType type, bool resident)
        {
            if (!owner || owner.Find("Residential garden") || owner.GetComponentInChildren<SidNeighbourHome>(true)) return;
            uint seed = Hash(site.id); float half = site.size.x / 2, depth = site.size.y / 2;
            if (half < 2 || depth < 3) return;
            var yard = new GameObject("Residential garden").transform;
            yard.SetParent(owner, false); yard.SetPositionAndRotation(site.World(0, 0), site.Rotation);
            float side = (seed & 1) == 0 ? 1 : -1;
            if (type != null && type.HasDrive) side = type.drive.x + type.drive.y < 0 ? 1 : -1;
            float edge = side * (half - .82f), front = depth - 1.24f;
            bool Clear(Vector3 local, float radius)
            {
                var point = yard.TransformPoint(local);
                return !SidVehiclePlacement.RoadAt(point) && !Physics.CheckCapsule(point + Vector3.up * .5f,
                    point + Vector3.up * 2, radius, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore);
            }
            Vector3 At(float x, float z) => new Vector3(x, .04f, z);
            var bin = At(edge, front - 1);
            if (!Clear(bin, .35f)) bin = At(edge, front);
            if (Clear(bin, .35f))
            {
                Pave(yard, bin - Vector3.up * .032f, new Vector3(1.22f, .035f, 1.45f),
                    Surface(ref pavers, new Color(.57f, .55f, .51f)));
                Prop("WheelieBin", yard, bin);
            }
            var boxes = At(edge - side * .93f, front - .23f);
            if (seed % 4 != 0 && Clear(boxes, .36f)) Prop("Parcels", yard, boxes);
            if (type == null || !type.HasDrive)
            {
                float width = Mathf.Min(3.25f, half - .9f);
                float apronDepth = type == null ? Mathf.Min(depth * .56f, 3.4f) : Mathf.Clamp(depth - site.FrontZ(type) - .35f, 1f, 4.5f);
                var apron = At(-side * (half - .45f - width / 2), depth - apronDepth / 2);
                if (!SidVehiclePlacement.RoadAt(yard.TransformPoint(apron)))
                    Pave(yard, apron + Vector3.up * .08f, new Vector3(width, .044f, apronDepth), Surface(ref concrete, new Color(.66f,.65f,.61f)));
                var walk = At(side * half * .12f, depth - apronDepth * .5f);
                if (!SidVehiclePlacement.RoadAt(yard.TransformPoint(walk)))
                    Pave(yard, walk + Vector3.up * .085f, new Vector3(1.12f,.04f,apronDepth), Surface(ref pavers,new Color(.57f,.55f,.51f)));
            }
            for (int i = 0; i < 3; i++)
            {
                float bank = i == 1 ? -side : side;
                var local = At(bank * (half - 1.42f), i == 0 ? -depth + 1.9f : i == 1 ? front - 1.8f : -depth * .27f);
                if (i == 2 && (site.size.y < 17 || seed % 3 == 0)) continue;
                if (Clear(local, .7f))
                    SidGardenTrees.Plant(yard, yard.TransformPoint(local), seed + (uint)(719 * i), Mathf.Clamp(half - (type?.Width ?? 7) * .5f + .8f, 1.7f, 4.3f));
            }
            if (resident) SidResidentialWildlife.Yard(yard,site,seed);
            if (resident && seed % 4 != 0)
            {
                var spot = At(edge - side * 1.25f, front - 1.7f);
                if (!Clear(spot, .38f)) spot = At(-edge + side * 1.2f, front);
                SidNeighbourLife.Home(yard, yard.TransformPoint(spot), yard.TransformPoint(bin), seed, site);
            }
        }

        internal static void Dress(SidNeighbourHome lot)
        {
            var root = lot.transform;
            uint seed = Seed(lot);
            float width = FrontageWidth(lot, seed);
            var layout = new GameObject("Residential frontage").transform;
            layout.SetParent(root, false);
            if (width > 0)
            {
                // The baked kit may carry detailed collision as well as its build-time box.
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true)) renderer.enabled = false;
                foreach (var collider in root.GetComponentsInChildren<MeshCollider>(true)) collider.enabled = false;
                float sx = width / 11.38f;
                bool compact = SidResidentialBlocks.Compact(lot.lotCenter);
                bool garageFront = compact || (seed >> 4) % 3 != 0;
                float rear = Mathf.Max(4.2f, lot.lotSize.y - root.InverseTransformPoint(lot.gate).z);
                float sz = Mathf.Min(1, (rear - .2f) / 7.65f);
                layout.localScale = new Vector3(sx, 1, sz);
                if (garageFront) Prop(Siding[(seed >> 10) % (uint)Siding.Length], layout, Vector3.zero);
                if (!root.TryGetComponent(out BoxCollider walls)) walls = root.gameObject.AddComponent<BoxCollider>();
                walls.center = new Vector3(-2 * sx, 1.65f, -3.82f * sz);
                walls.size = new Vector3(7.4f * sx, 3.3f, 7.64f * sz);
                if (!garageFront)
                {
                    var design = SidResidentialModels.Pick(seed);
                    var model = Object.Instantiate(design.model, layout, false);
                    model.name = design.model.name;
                    float frontEdge = layout.InverseTransformPoint(lot.gate).z;
                    float scale = Mathf.Min(1.08f, width / (design.width + .65f),
                        (lot.lotSize.y - 1.15f) / (design.depth + design.porch));
                    float front = Mathf.Min(frontEdge - design.porch * scale - .7f,
                        (lot.lotSize.y - design.depth * scale) * .5f);
                    model.transform.localPosition = Vector3.forward * front;
                    model.transform.localScale = new Vector3(scale/sx,scale,scale);
                    walls.center = new Vector3(0,1.8f,front - design.depth * scale * .5f);
                    walls.size = new Vector3(design.width * scale,3.6f,design.depth * scale);
                }
                walls.enabled = true;
                var obstacle = root.GetComponent<NavMeshObstacle>();
                if (obstacle) { obstacle.center = walls.center; obstacle.size = walls.size; }
                if (garageFront)
                {
                    bool open = seed % 4 < 2;
                    const float bayX = 3.56f;
                    var garage = Prop(open ? "OpenGarage" : "ClosedGarage", layout, new Vector3(bayX, 0, .40f)).transform;
                    garage.localScale = new Vector3(1, 1, 1.18f);
                    Wall(garage, new Vector3(-1.75f, 1.2f, -2.25f), new Vector3(.14f, 2.4f, 4.5f));
                    Wall(garage, new Vector3(1.75f, 1.2f, -2.25f), new Vector3(.14f, 2.4f, 4.5f));
                    Wall(garage, new Vector3(0, 1.2f, -4.46f), new Vector3(3.55f, 2.4f, .14f));
                    if (!open) Wall(garage, new Vector3(0, 1.2f, 0), new Vector3(3.45f, 2.4f, .14f));
                    float curb = layout.InverseTransformPoint(lot.gate).z;
                    float length = Mathf.Max(5, curb + 4.9f);
                    // The original raised lawns stand 12 cm above the surveyed ground.
                    const float slabY = .144f;
                    var cement = Surface(ref concrete, new Color(.66f, .65f, .61f));
                    Pave(layout, new Vector3(bayX, slabY, curb - length / 2), new Vector3(3.55f, .045f, length), cement);
                    float courtyard = curb - 1.2f;
                    if (seed % 3 != 1 && courtyard > .55f)
                    {
                        var stone = Surface(ref pavers, new Color(.56f, .53f, .50f));
                        float apron = seed % 3 == 0 ? 4.1f : 2.5f;
                        Pave(layout, new Vector3(bayX - 1.775f - apron / 2, slabY, curb - courtyard / 2),
                            new Vector3(apron, .045f, courtyard), stone);
                    }
                    if (curb > 4.6f && seed % 3 != 0)
                    {
                        var tree = Prop("OrnamentalPlum", layout, new Vector3(-4.25f, .13f, Mathf.Lerp(2.5f, curb, .53f)));
                        tree.transform.localScale = new Vector3(1 / sx, 1, 1);
                        tree.transform.Rotate(0, seed % 180, 0);
                        var trunk = tree.AddComponent<CapsuleCollider>();
                        trunk.radius = .14f; trunk.height = 1.9f; trunk.center = Vector3.up * .95f;
                    }
                    // A vehicle can cross the pavement through its own opening in the front hedge.
                    var drive = SidDriveway.Add(layout,bayX,.4f,curb,3.55f);
                    if ((open || curb > 4.8f) && sx > .92f && sz > .90f && SidTraffic.I && SidTraffic.I.carPrefabs.Length > 0)
                    {
                        ulong number = (1UL << 32) | seed;
                        if (!SidTownCar.Find(SidTownCar.TownBit | number))
                        {
                            int model = SidTownCar.ModelFor((int)(seed % 997), SidTraffic.I.carPrefabs.Length);
                            var prefab = SidTownCar.Prefab(model);
                            var bounds = SidVehiclePlacement.Measure(prefab.transform);
                            bool apron = drive.TryBay(prefab.transform,bounds,out var pos,out var rot);
                            var stall = layout.TransformPoint(new Vector3(bayX,slabY,-2.15f));
                            if (apron || (open && SidVehiclePlacement.TryPose(prefab.transform,bounds,stall,root.eulerAngles.y,out pos,out rot,false)))
                            {
                                var go = Object.Instantiate(prefab,pos,rot);
                                go.transform.SetParent(layout, true);
                                SidTownCar.Attach(go, number, model);
                            }
                        }
                    }
                }
                else
                {
                    float curb = layout.InverseTransformPoint(lot.gate).z;
                    float pavingDepth = Mathf.Max(.8f,curb);
                    Pave(layout, new Vector3(0,.144f,curb-pavingDepth*.5f), new Vector3(1.4f,.04f,pavingDepth),
                        Surface(ref pavers,new Color(.57f,.55f,.51f)));
                    SidDriveway.Add(layout,3.4f,curb-pavingDepth,curb,3.05f);
                    Pave(layout, new Vector3(3.4f,.14f,curb-pavingDepth*.5f), new Vector3(3.05f,.04f,pavingDepth),
                        Surface(ref concrete,new Color(.66f,.65f,.61f)));
                }
                float gate = layout.InverseTransformPoint(lot.gate).z;
                Prop("WheelieBin", layout, new Vector3(-5.05f, .13f, Mathf.Clamp(gate - 1.3f, .8f, 2.4f)));
                if (seed % 5 != 2) Prop("Parcels", layout, new Vector3(-3.6f, .13f, 1.05f));
                if ((seed >> 5) % 3 != 0) Prop("PorchBroom", layout, new Vector3(-4.85f,.13f,.45f));
                if ((seed >> 7) % 3 == 0) Prop("HerbPots", layout, new Vector3(-2.25f,.13f,.68f));
            }
            else
            {
                if (seed % 6 != 1) Prop("WheelieBin", layout, new Vector3(lot.lotSize.x * .36f, .04f, .48f));
                if (seed % 3 != 1) Prop("Parcels", layout, new Vector3(-1.72f, .04f, .58f));
            }
            var site = new SidHousePlot { id = lot.street, street = lot.street, center = lot.lotCenter, size = lot.lotSize,
                yaw = lot.lotYaw, groundY = root.position.y + .14f };
            bool newGarden = string.IsNullOrEmpty(lot.was) && SidResidentialBlocks.Compact(site.center);
            if (newGarden)
            {
                float side = site.size.x*.5f-.32f, front = site.size.y*.5f-.34f;
                // Leave separate openings for the front walk and the garage. The rest of
                // the street edge and one party boundary read as a continuous planted row.
                if (side>3) SidGardenTrees.Boundary(root,site.World(-side,front),site.World(-1.5f,front));
                if (side>3.8f) SidGardenTrees.Boundary(root,site.World(.15f,front),site.World(1.3f,front));
                SidGardenTrees.Boundary(root,site.World(-side,front-.3f),site.World(-side,-front+.5f));
                float rear=-front+.85f;
                var tree=site.World(side-1.12f,rear);
                if (!lot.UsesFrontageAt(tree) && !Physics.CheckSphere(tree+Vector3.up, .56f,SidTraffic.WorldMask,QueryTriggerInteraction.Ignore))
                    SidGardenTrees.Plant(root,tree,seed^0xc3221u,4.4f);
            }
            for (int i = 0; i < 2; i++)
            {
                var tree = site.World((i == 0 ? -1 : 1) * (site.size.x * .5f - 1.3f),
                    i == 0 ? site.size.y * .5f - 1.75f : -site.size.y * .5f + 1.65f);
                if (lot.UsesFrontageAt(tree) || Physics.CheckSphere(tree + Vector3.up * 1.3f, .62f, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                SidGardenTrees.Plant(root, tree, seed + (uint)(i * 829), i == 0 ? 3.25f : 4.3f);
            }
            var curbPoint = layout.InverseTransformPoint(lot.gate);
            var host = layout.TransformPoint(new Vector3(-2.8f, .14f, Mathf.Max(1.25f, curbPoint.z - 1.65f)));
            SidResidentialWildlife.Yard(root, site, seed);
            if (seed % 5 != 2) SidNeighbourLife.Home(root, host, layout.TransformPoint(new Vector3(-4.7f, .14f, 1f)), seed, site);
        }
    }
}
