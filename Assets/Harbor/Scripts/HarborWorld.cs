using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor
{
    public enum InteractionKind { Mail, Board, Supplies, Furniture, Sewing, Chore, Sleep, Home, Neighbor, Market, Kitchen, Venue, Activity, Wardrobe, Seat, Discovery }
    public class HarborWorld:MonoBehaviour
    {
        public static readonly Rect HomeArea=new Rect(-20.6f,-12.05f,9.2f,8.1f);
        public static readonly Vector3 Spawn=new Vector3(-16,.35f,4);
        public Material cream,sage,teal,wood,oak,roof,iron,brass,glass,linen,terracotta,leaf,paper,coral,stone,paving,water,brick;
        public Font worldFont;
        public Material lettering;
        Transform root;
        void OnEnable(){Font.textureRebuilt+=RefreshFont;}
        void OnDisable(){Font.textureRebuilt-=RefreshFont;}
        void Start(){if(worldFont){foreach(var sign in GetComponentsInChildren<TextMesh>())worldFont.RequestCharactersInTexture(sign.text,60);RefreshFont(worldFont);}}
        void RefreshFont(Font font){if(font==worldFont&&lettering)lettering.mainTexture=worldFont.material.mainTexture;}
        public void Build()
        {
            root=transform;
            Box("Harbor foundation",new Vector3(0,-.4f,0),new Vector3(92,.8f,42),stone);
            Box("Quay stone",new Vector3(0,.015f,12),new Vector3(88,.03f,16),paving);
            Box("Lane",new Vector3(0,.012f,1),new Vector3(88,.024f,6),paving);
            Box("Raised footpath",new Vector3(0,.085f,-3),new Vector3(86,.17f,2),stone);
            Box("Quay curb",new Vector3(0,.07f,4.1f),new Vector3(86,.14f,.25f),cream);
            Box("Waterfront coping",new Vector3(0,.06f,20.1f),new Vector3(90,.12f,.9f),cream);
            // Leave the pier entry flush with the promenade.
            Box("Pier threshold",new Vector3(3,.06f,20.1f),new Vector3(4,.12f,1.2f),wood);
            Box("Sea wall",new Vector3(0,-1.2f,21),new Vector3(92,3,1),stone);
            Box("Sea",new Vector3(0,-1.7f,400),new Vector3(2000,.05f,1000),water,false);
            Cottage();Shop(0,"NEEDLE & THREAD","FABRICS  /  NOTIONS",sage,InteractionKind.Supplies);
            Shop(14,"WOODS & CO.","FURNITURE  /  HOME",coral,InteractionKind.Furniture);
            Shop(-32,"THE HARBOR PANTRY","CLOSED FOR THE AFTERNOON",cream,InteractionKind.Home);
            Shop(29,"SIDNEY POST", "LETTERS FROM NEAR & FAR",teal,InteractionKind.Home);
            // Enclose the finished neighborhood with landscaping and low walls.
            Box("Back garden wall",new Vector3(0,1,-18),new Vector3(88,2,.4f),stone);
            Box("West boundary",new Vector3(-43,1.0f,0),new Vector3(.4f,2,42),stone);
            Box("East boundary",new Vector3(43,1.0f,0),new Vector3(.4f,2,42),stone);
            for(int i=0;i<15;i++)
            {
                float x=-42+i*6;
                if(x>0&&x<6)continue;
                Model("bollard",new Vector3(x,0,19.9f));
                if(i<14){Box("Quayside rail",new Vector3(x+3,.83f,20),new Vector3(5.9f,.04f,.04f),iron);Box("Quayside rail",new Vector3(x+3,.43f,20),new Vector3(5.9f,.035f,.035f),iron);}
            }
            // Safe solid boundary behind the rail, with an opening onto the pier.
            Box("Water guard west",new Vector3(-21,1,20.5f),new Vector3(44,2,.25f),null);
            Box("Water guard east",new Vector3(25,1,20.5f),new Vector3(39,2,.25f),null);
            Pier();
            var board=Model("commission_board",new Vector3(8,0,13),180);
            Interact(board,InteractionKind.Board,"board","Harbor commissions",new Vector3(0,1.55f,0),new Vector3(1.8f,2.3f,.4f));
            Sign("HARBOR COMMISSIONS",new Vector3(8,2.17f,13.13f),0,.12f,paper.color);
            Sign("HARBOR COMMISSIONS",new Vector3(8,2.17f,12.87f),180,.12f,paper.color);
            for(int i=0;i<8;i++)
            {
                float x=-36+i*10;
                Model("street_lamp",new Vector3(x,0,16));
                if(i%2==0)Model("painted_wooden_bench",new Vector3(x+3,0,17),180,1);
            }
            foreach(float x in new[]{-29f,-9f,21f,37f})
            {
                Box("Promenade planter",new Vector3(x,.27f,10),new Vector3(2.3f,.54f,1.05f),stone);
                Box("Planter soil",new Vector3(x,.56f,10),new Vector3(2.14f,.035f,.91f),wood,false);
                for(int j=0;j<4;j++)Model("lavender_pot",new Vector3(x-.8f+j*.53f,.37f,10),j*73,.95f);
            }
            for(int i=0;i<11;i++)
            {
                float x=-40+i*8;
                Tree(new Vector3(x,0,-16),.65f+(i%3)*.12f);
                if(i%2==0)Tree(new Vector3(x,0,8),.5f);
            }
            for(int i=0;i<4;i++)
            {
                var b=Model("sailing_dinghy",new Vector3(-14+i*11,-1.50f,27+i%2*6),25+i*21);
                if(b)b.AddComponent<HarborFloat>();
            }
            for(int i=0;i<9;i++)DistantLand(new Vector3(-250+i*64,-10,175+(i%2)*50),new Vector3(100,35+i%3*12,85));
            Chore("litter", "Tidy the harbor",new Vector3(17,.05f,15),false);
            Chore("flowers","Water the cottage flowers",new Vector3(-22,.3f,-1.7f),true);
            Chore("sweep","Sweep the cottage porch",new Vector3(-13,.2f,-2.2f),false);
            LightEnvironment();
        }
        void Cottage()
        {
            float x=-16,z=-8;
            Box("Cottage oak floor",new Vector3(x,.09f,z),new Vector3(10,.18f,9),oak);
            // Actual openings for the front door and windows.
            Box("Rear wall",new Vector3(x,1.8f,z-4.5f),new Vector3(10,3.6f,.22f),cream);
            Box("Left wall",new Vector3(x-5,1.8f,z),new Vector3(.22f,3.6f,9),cream);
            Box("Right wall",new Vector3(x+5,1.8f,z),new Vector3(.22f,3.6f,9),cream);
            foreach(float side in new[]{-3f,3f})
            {
                Box("Window wall foot",new Vector3(x+side,.45f,z+4.5f),new Vector3(4,.9f,.22f),sage);
                Box("Window wall lintel",new Vector3(x+side,3.23f,z+4.5f),new Vector3(4,.74f,.22f),sage);
                foreach(int edge in new[]{-1,1})Box("Window wall pier",new Vector3(x+side+edge*1.51f,1.88f,z+4.5f),new Vector3(.98f,1.96f,.22f),sage);
            }
            Box("Door lintel",new Vector3(x,3.1f,z+4.5f),new Vector3(2,1,.22f),sage);
            // Recessed sash windows with raised frames.
            Window(new Vector3(x-3,1.88f,z+4.66f),2.0f,1.85f);
            Window(new Vector3(x+3,1.88f,z+4.66f),2.0f,1.85f);
            for(int i=0;i<17;i++)
            {
                float y=.3f+i*.19f;
                foreach(float side in new[]{-3f,3f})
                {
                    if(y<.93f||y>2.84f)Box("Weatherboard",new Vector3(x+side,y,z+4.625f),new Vector3(3.94f,.018f,.022f),sage,false);
                    else foreach(int edge in new[]{-1,1})Box("Weatherboard",new Vector3(x+side+edge*1.51f,y,z+4.625f),new Vector3(.95f,.018f,.022f),sage,false);
                }
            }
            for(float xx=-1;xx<=1;xx+=2)Box("Door frame",new Vector3(x+xx*1.04f,1.4f,z+4.7f),new Vector3(.13f,2.8f,.19f),cream);
            Box("Door frame cap",new Vector3(x,2.77f,z+4.7f),new Vector3(2.22f,.16f,.2f),cream);
            // Open inward door and detailed insets.
            var door=Box("Open front door",new Vector3(x-.94f,1.42f,z+3.60f),new Vector3(.09f,2.55f,1.75f),teal);
            Box("Porch",new Vector3(x,.08f,z+5.2f),new Vector3(10.6f,.16f,1.65f),oak);
            foreach(float xx in new[]{-4.8f,-1.45f,4.8f})
            {
                Box("Porch post",new Vector3(x+xx,1.9f,z+5.75f),new Vector3(.16f,3.8f,.16f),cream);
                Box("Post foot",new Vector3(x+xx,.25f,z+5.75f),new Vector3(.25f,.5f,.25f),cream);
            }
            Box("Eaves",new Vector3(x,3.7f,z+.4f),new Vector3(10.8f,.18f,10.9f),cream);
            Roof(new Vector3(x,3.82f,z+.35f),11,11,1.8f);
            Box("Ceiling",new Vector3(x,3.54f,z),new Vector3(9.8f,.12f,8.8f),cream);
            for(int j=0;j<4;j++)Box("Ceiling beam",new Vector3(x,3.43f,z-3.6f+j*2.4f),new Vector3(9.8f,.18f,.14f),wood);
            for(float xx=-4.85f;xx<5;xx+=9.7f)Box("Skirting",new Vector3(x+xx,.27f,z),new Vector3(.07f,.18f,8.8f),wood);
            Box("Back skirting",new Vector3(x,.27f,z-4.33f),new Vector3(9.7f,.18f,.07f),wood);
            var desk=Model("sewing_desk",new Vector3(-19,.18f,-10.7f),180);
            Interact(desk,InteractionKind.Sewing,"sewing","Work at the sewing table",new Vector3(0,1.05f,0),new Vector3(1.85f,1.4f,.85f));
            Box("Sewing plaque",new Vector3(-19,2.0f,-12.32f),new Vector3(1.8f,.32f,.04f),wood,false);
            Sign("MADE BY HAND",new Vector3(-19,2.0f,-12.287f),0,.13f,paper.color);
            Box("Studio shelf",new Vector3(-19,2.6f,-12.12f),new Vector3(2.55f,.08f,.4f),oak,false);
            Model("lavender_pot",new Vector3(-20,2.64f,-12.1f),0,.5f);
            for(int i=0;i<6;i++)Box("Folded fabric",new Vector3(-18.6f,2.69f+i*.075f,-12.1f),new Vector3(.72f,.07f,.3f),i%2==0?linen:sage,false);
            Box("Framed quilt",new Vector3(-16,2.12f,-12.31f),new Vector3(1.84f,1.84f,.08f),wood,false);
            for(int row=0;row<5;row++)for(int col=0;col<5;col++)Box("Wall quilt patch",new Vector3(-16.68f+col*.34f,2.8f-row*.34f,-12.25f),new Vector3(.325f,.325f,.022f),new[]{teal,coral,linen,sage}[QuiltRules.ColorAt(col,row,0)],false);
            Model("potted_plant_02",new Vector3(-20,.18f,-5.1f),0,.7f);
            Model("side_table",new Vector3(-12,.18f,-11.7f));
            Model("floor_lamp",new Vector3(-11.7f,.18f,-9),0);
            Box("Bed frame",new Vector3(-13,.42f,-10.3f),new Vector3(1.55f,.5f,2.25f),wood);
            Box("Mattress",new Vector3(-13,.73f,-10.3f),new Vector3(1.48f,.26f,2.15f),linen);
            Box("Headboard",new Vector3(-13,.95f,-11.45f),new Vector3(1.65f,1.25f,.12f),teal);
            Box("Quilt",new Vector3(-13,.88f,-10.0f),new Vector3(1.49f,.09f,1.55f),sage);
            for(int i=0;i<2;i++)Box("Pillow",new Vector3(-13.38f+i*.76f,.94f,-11),new Vector3(.62f,.18f,.40f),linen);
            var bed=new GameObject("Rest");bed.transform.SetParent(root);bed.transform.position=new Vector3(-13,1,-10);
            Interact(bed,InteractionKind.Sleep,"bed","Rest until tomorrow",Vector3.zero,new Vector3(1.7f,1,2.3f));
            Box("Kitchen base",new Vector3(-11.6f,.62f,-6.5f),new Vector3(.9f,.9f,2.2f),sage);
            Box("Countertop",new Vector3(-11.6f,1.12f,-6.5f),new Vector3(1,.10f,2.3f),cream);
            for(int i=0;i<3;i++){Box("Cabinet panel",new Vector3(-12.08f,.68f,-7.2f+i*.7f),new Vector3(.03f,.69f,.62f),cream);Box("Pull",new Vector3(-12.12f,.88f,-7.2f+i*.7f),new Vector3(.05f,.025f,.15f),brass);}
            Model("lavender_pot",new Vector3(-11.7f,1.18f,-6));
            // An empty living area is deliberately reserved for player furniture.
            var mail=Model("mailbox",new Vector3(-19.2f,.15f,-1.5f),0);
            Interact(mail,InteractionKind.Mail,"mail","Read your welcome letter",new Vector3(0,1.15f,0),new Vector3(.6f,1.4f,.7f));
            Sign("16",new Vector3(-17.35f,2.1f,-3.30f),0,.22f,cream.color);
            for(int i=0;i<5;i++)Model("lavender_pot",new Vector3(-22,.15f,-4+i*.7f));
            PointLight(new Vector3(-16,2.8f,-8),new Color(1,.91f,.77f),2.4f,11);
            PointLight(new Vector3(-19,2.2f,-10),new Color(1,.94f,.82f),1.4f,5);
        }
        void Shop(float x,string name,string sub,Material paint,InteractionKind kind)
        {
            float z=-8;
            Box(name+" upper storey",new Vector3(x,5.1f,z),new Vector3(10,3.4f,9),paint);
            Box("Shop floor",new Vector3(x,.09f,z),new Vector3(10,.18f,9),oak);
            Box("Shop back wall",new Vector3(x,1.7f,-12.5f),new Vector3(10,3.4f,.22f),cream);
            foreach(float side in new[]{-1f,1f}){
                Box("Shop side wall",new Vector3(x+side*4.9f,1.7f,z),new Vector3(.2f,3.4f,9),cream);
                Box("Shop window base",new Vector3(x+side*3.05f,.40f,-3.5f),new Vector3(3.9f,.8f,.22f),paint);
                Box("Shop window lintel",new Vector3(x+side*3.05f,3.16f,-3.5f),new Vector3(3.9f,.5f,.22f),paint);
                foreach(float edge in new[]{1.1f,4.9f})Box("Shop front frame",new Vector3(x+side*edge,1.65f,-3.5f),new Vector3(.14f,3.3f,.22f),cream);
            }
            Box("Entrance transom",new Vector3(x,3.06f,-3.5f),new Vector3(2.2f,.72f,.22f),paint);
            for(int i=0;i<4;i++)Window(new Vector3(x-3.6f+i*2.4f,5.1f,-3.43f),1.35f,1.6f);
            Window(new Vector3(x-2.9f,1.8f,-3.37f),3.3f,2.1f);
            Window(new Vector3(x+2.9f,1.8f,-3.37f),3.3f,2.1f);
            Box("Open shop door",new Vector3(x-1.06f,1.47f,-4.08f),new Vector3(.07f,2.65f,1.25f),glass);
            
            Box("Brass handle",new Vector3(x-.99f,1.2f,-4.45f),new Vector3(.04f,.24f,.04f),brass,false);
            Box("Shop sign",new Vector3(x,3.6f,-3.29f),new Vector3(9.4f,.87f,.18f),teal);
            Sign(name,new Vector3(x,3.74f,-3.18f),0,.46f,cream.color);
            Sign(sub,new Vector3(x,3.36f,-3.17f),0,.14f,cream.color);
            for(int i=0;i<16;i++){var aw=Box("Canvas awning",new Vector3(x-4.65f+i*.62f,2.96f,-2.7f),new Vector3(.61f,.06f,1.55f),i%2==0?linen:paint,false);aw.transform.rotation=Quaternion.Euler(-12,0,0);Box("Awning valance",new Vector3(x-4.65f+i*.62f,2.71f,-1.94f),new Vector3(.61f,.22f,.045f),i%2==0?linen:paint,false);}
            Box("Cornice",new Vector3(x,6.9f,z),new Vector3(10.5f,.22f,9.5f),cream);
            Roof(new Vector3(x,7,z),10.7f,9.7f,2.1f);
            for(float xx=-4.9f;xx<5;xx+=9.8f)Box("Pilaster",new Vector3(x+xx,3.5f,-3.30f),new Vector3(.21f,7,.25f),cream);
            var target=new GameObject(name+" entrance");target.transform.SetParent(root);target.transform.position=new Vector3(x,1.35f,-3.08f);
            Interact(target,kind,name,name,Vector3.zero,new Vector3(1.5f,2.6f,.35f));
            Model("lavender_pot",new Vector3(x-4.1f,.17f,-1.95f));Model("lavender_pot",new Vector3(x+4.1f,.17f,-1.95f));
        }
        void Window(Vector3 p,float width,float height)
        {
            Box("Recessed sash",p,new Vector3(width,height,.025f),glass,true);
            for(int a=-1;a<=1;a+=2)Box("Window jamb",p+Vector3.right*a*(width/2+.04f),new Vector3(.09f,height+.2f,.15f),cream,false);
            for(int a=-1;a<=1;a+=2)Box("Window sill",p+Vector3.up*a*(height/2+.06f),new Vector3(width+.25f,.1f,.22f),cream,false);
            Box("Mullion",p+Vector3.forward*.06f,new Vector3(.048f,height,.045f),cream,false);
            Box("Sash bar",p+Vector3.forward*.07f,new Vector3(width,.045f,.04f),cream,false);
            for(float a=-.33f;a<.5f;a+=.66f)Box("Glazing bar",p+new Vector3(0,height*a,.07f),new Vector3(width,.025f,.03f),cream,false);
        }
        void Roof(Vector3 p,float w,float d,float h)
        {
            foreach(int side in new[]{-1,1})
            {
                var gable=new GameObject("Gable");gable.transform.SetParent(root);gable.transform.position=p;
                var mesh=new Mesh();mesh.vertices=new[]{new Vector3(-w*.5f,0,side*d*.49f),new Vector3(w*.5f,0,side*d*.49f),new Vector3(0,h,side*d*.49f)};
                mesh.vertices=new[]{new Vector3(-w*.5f,0,side*d*.49f),new Vector3(w*.5f,0,side*d*.49f),new Vector3(0,h,side*d*.49f),new Vector3(-w*.5f,0,side*d*.49f),new Vector3(w*.5f,0,side*d*.49f),new Vector3(0,h,side*d*.49f)};
                mesh.triangles=new[]{0,1,2,5,4,3};mesh.RecalculateNormals();mesh.RecalculateBounds();gable.AddComponent<MeshFilter>().sharedMesh=mesh;gable.AddComponent<MeshRenderer>().sharedMaterial=cream;
                #if UNITY_EDITOR
                if(!Application.isPlaying){string folder="Assets/Harbor/Meshes";System.IO.Directory.CreateDirectory(folder);UnityEditor.AssetDatabase.CreateAsset(mesh,UnityEditor.AssetDatabase.GenerateUniqueAssetPath(folder+"/Gable.asset"));}
                #endif
            }
            float a=Mathf.Atan2(h,w*.5f)*Mathf.Rad2Deg,len=Mathf.Sqrt(w*w*.25f+h*h);
            for(int side=-1;side<=1;side+=2){var o=Box("Slate roof",p+new Vector3(side*w*.25f,h*.5f,0),new Vector3(len,.16f,d),roof);o.transform.rotation=Quaternion.Euler(0,0,-side*a);
            for(int j=0;j<9;j++){float t=(j+.5f)/9;var r=Box("Slate seam",p+new Vector3(side*w*.5f*t,h*(1-t)+.10f,0),new Vector3(.027f,.025f,d),iron,false);r.transform.rotation=o.transform.rotation;}}
            Box("Ridge",p+Vector3.up*(h+.07f),new Vector3(.16f,.13f,d+.15f),roof,false);
            Box("Chimney",p+new Vector3(w*.28f,h+.3f,-d*.28f),new Vector3(.6f,1.9f,.7f),brick);
            Box("Chimney cap",p+new Vector3(w*.28f,h+1.3f,-d*.28f),new Vector3(.76f,.16f,.86f),stone);
        }
        void Pier()
        {
            Box("Pier deck",new Vector3(3,-.03f,26),new Vector3(4,.2f,14),wood);
            for(int i=0;i<37;i++)Box("Deck boards",new Vector3(3,.08f,19+i*.38f),new Vector3(4,.08f,.35f),oak,false);
            for(int i=0;i<5;i++)for(int s=-1;s<=1;s+=2)
            {
                Box("Pier pile",new Vector3(3+s*2.05f,-.5f,20+i*3),new Vector3(.25f,3.2f,.25f),wood);
                if(i<4)Box("Pier handrail",new Vector3(3+s*2.05f,.9f,21.5f+i*3),new Vector3(.07f,.08f,3),wood);
            }
            Box("Pier end railing",new Vector3(3,.9f,33),new Vector3(4,.08f,.08f),wood);
            Box("Pier guard left",new Vector3(.8f,.8f,27),new Vector3(.2f,2,14),null);
            Box("Pier guard right",new Vector3(5.2f,.8f,27),new Vector3(.2f,2,14),null);
            Box("Pier guard end",new Vector3(3,.8f,33.2f),new Vector3(4.5f,2,.2f),null);
        }
        void Chore(string id,string text,Vector3 p,bool plant)
        {
            var o=new GameObject(text);o.transform.SetParent(root);o.transform.position=p;
            Interact(o,InteractionKind.Chore,id,text,new Vector3(0,.35f,0),new Vector3(1.4f,1.1f,1.4f),3);
            if(!plant)for(int i=0;i<5;i++){var trash=Box("Loose leaves",p+new Vector3((i%3)*.15f,.02f,(i/3)*.3f),new Vector3(.16f,.013f,.22f),i%2==0?linen:coral,false);trash.transform.SetParent(o.transform,true);trash.transform.rotation=Quaternion.Euler(0,i*55,0);}
        }
        void Tree(Vector3 p,float scale)
        {
            var o=Model("jacaranda_tree",p, UnityEngine.Random.Range(0,360),scale);
            if(o){var col=o.AddComponent<CapsuleCollider>();col.radius=.35f/scale;col.height=4/scale;col.center=Vector3.up*2/scale;}
            Box("Tree bed",p+Vector3.down*.02f,new Vector3(2.4f,.1f,2.4f),wood,false);
        }
        void DistantLand(Vector3 p,Vector3 s){var o=GameObject.CreatePrimitive(PrimitiveType.Sphere);o.name="Distant headland";o.transform.SetParent(root);o.transform.position=p;o.transform.localScale=s;o.GetComponent<Renderer>().sharedMaterial=sage;Remove(o.GetComponent<Collider>());}
        void LightEnvironment()
        {
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.65f,.72f,.77f);RenderSettings.ambientEquatorColor=new Color(.56f,.59f,.56f);RenderSettings.ambientGroundColor=new Color(.35f,.33f,.28f);
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogDensity=.0045f;RenderSettings.fogColor=new Color(.72f,.79f,.78f);
            var sun=new GameObject("Late afternoon sun");sun.transform.SetParent(root);sun.transform.rotation=Quaternion.Euler(38,-38,0);var l=sun.AddComponent<Light>();l.type=LightType.Directional;l.color=new Color(1,.88f,.7f);l.intensity=1.25f;l.shadows=LightShadows.Soft;l.shadowBias=.03f;l.shadowNormalBias=.3f;RenderSettings.sun=l;
            var sky=new Material(Shader.Find("Skybox/Procedural"));sky.SetColor("_SkyTint",new Color(.52f,.62f,.7f));sky.SetColor("_GroundColor",new Color(.47f,.51f,.48f));sky.SetFloat("_AtmosphereThickness",.9f);sky.SetFloat("_Exposure",1.1f);RenderSettings.skybox=sky;
        }
        public GameObject Model(string name,Vector3 p,float yaw=0,float scale=1)
        {
            var prefab=Resources.Load<GameObject>("Models/"+name);
            if(!prefab){Debug.LogError("Missing model: "+name);return null;}
            var o=Instantiate(prefab,p,Quaternion.Euler(0,yaw,0),root);o.name=name;o.transform.localScale*=scale;
            if(name=="painted_wooden_bench"||name=="side_table"||name=="lavender_pot"||name=="floor_lamp"||name=="potted_plant_02")
            {
                var rs=o.GetComponentsInChildren<Renderer>();if(rs.Length>0){var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);var c=o.AddComponent<BoxCollider>();c.center=o.transform.InverseTransformPoint(b.center);c.size=new Vector3(b.size.x/scale,b.size.y/scale,b.size.z/scale);}
            }
            if(name=="street_lamp"||name=="bollard"){var c=o.AddComponent<CapsuleCollider>();c.radius=.14f;c.height=name=="street_lamp"?3.5f:1;c.center=Vector3.up*c.height*.5f;}
            return o;
        }
        public GameObject Box(string name,Vector3 p,Vector3 scale,Material m,bool solid=true)
        {
            var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=name;o.transform.SetParent(root);o.transform.position=p;o.transform.localScale=scale;
            if(m)o.GetComponent<Renderer>().sharedMaterial=m;else o.GetComponent<Renderer>().enabled=false;
            if(!solid)Remove(o.GetComponent<Collider>());o.isStatic=true;return o;
        }
        public void Sign(string text,Vector3 p,float yaw,float size,Color color)
        {
            var o=new GameObject(text);o.transform.SetParent(root);o.transform.position=p;o.transform.rotation=Quaternion.Euler(0,yaw+180,0);
            var tm=o.AddComponent<TextMesh>();tm.text=text;tm.anchor=TextAnchor.MiddleCenter;tm.alignment=TextAlignment.Center;tm.fontSize=60;tm.characterSize=size/6;tm.color=color;
            if(worldFont){tm.font=worldFont;tm.GetComponent<MeshRenderer>().sharedMaterial=lettering?lettering:worldFont.material;}
        }
        public static HarborInteractable Interact(GameObject o,InteractionKind kind,string id,string label,Vector3 center,Vector3 size,float seconds=0)
        {
            if(!o)return null;var c=o.AddComponent<BoxCollider>();c.center=center;c.size=size;
            var it=o.AddComponent<HarborInteractable>();it.kind=kind;it.id=id;it.label=label;it.seconds=seconds;return it;
        }
        void PointLight(Vector3 p,Color c,float intensity,float range){var o=new GameObject("Warm interior light");o.transform.SetParent(root);o.transform.position=p;var l=o.AddComponent<Light>();l.type=LightType.Point;l.renderMode=LightRenderMode.ForcePixel;l.color=c;l.intensity=intensity;l.range=range;l.shadows=range>6?LightShadows.Soft:LightShadows.None;l.shadowResolution=UnityEngine.Rendering.LightShadowResolution.Medium;l.shadowBias=.025f;}
        static void Remove(UnityEngine.Object o){if(Application.isPlaying)Destroy(o);else DestroyImmediate(o);}
    }
}
