using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using SidneyHarbor;

public static partial class HarborCityAuthoring
{
    static void PrepareBrightMaterials()
    {
        Mat("CoastalBlue",new Color(.22f,.58f,.80f));Mat("CoastalMint",new Color(.44f,.74f,.61f));Mat("CoastalCoral",new Color(.91f,.43f,.32f));Mat("CoastalYellow",new Color(.99f,.76f,.28f));
        Mat("FlowerPink",new Color(.96f,.18f,.48f));Mat("FlowerCream",new Color(1,.94f,.70f));Mat("FlowerPurple",new Color(.60f,.28f,.80f));Mat("FlowerLeaf",new Color(.29f,.57f,.18f));
        Mat("Cedar",new Color(.78f,.58f,.35f),"wood_floor_deck",.8f);Mat("BookBlue",new Color(.20f,.44f,.67f));Mat("Coffee",new Color(.16f,.07f,.035f));Mat("FlagRed",new Color(.9f,.035f,.055f));
        Mat("CityStucco",new Color(.95f,.91f,.81f),"white_plaster_02",.7f);Mat("CityBrick",new Color(.84f,.54f,.38f),"brick_wall_04",.7f);
        Mat("CityTrim",new Color(.98f,.96f,.88f));Mat("CityWood",new Color(.81f,.67f,.44f),"wood_floor_deck",.6f);Mat("CityRoof",new Color(.30f,.41f,.47f),"grey_roof_tiles",.65f);
        Mat("CityPavement",new Color(.95f,.93f,.85f),"concrete_pavement",.42f);Mat("CityGrass",new Color(.66f,.86f,.40f),"grass_ground",.32f);
        Mat("CityAsphalt",new Color(.48f,.51f,.53f),"asphalt_02",.32f);Mat("CitySandstone",new Color(.93f,.87f,.72f),"sandstone_brick_wall_01",.7f);
        Mat("CityGlass",new Color(.16f,.28f,.34f),null,1,.92f,.40f);Mat("PromenadeBrick",new Color(.70f,.42f,.32f),"brick_wall_04",.65f);
        for(int i=0;i<paints.Length;i++)Mat("CityFacade"+i,paints[i],"white_plaster_02",.7f);
        foreach(var pair in materials)
        {
            var m=pair.Value;if(m.shader.name=="Harbor/Surface")
            {
                m.SetFloat("_TextureStrength",pair.Key.Contains("Asphalt")?.82f:pair.Key.Contains("Grass")?.68f:pair.Key.Contains("Brick")?.62f:.35f);
                m.SetFloat("_Saturation",1);m.SetFloat("_BumpStrength",.20f);
            }
        }
        var glass=Mat("ShopGlazing",new Color(.68f,.85f,.88f,.12f),null,1,.65f,.1f);
        glass.SetFloat("_Mode",2);glass.DisableKeyword("_ALPHAPREMULTIPLY_ON");glass.DisableKeyword("_ALPHATEST_ON");glass.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);glass.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);glass.SetInt("_ZWrite",0);glass.EnableKeyword("_ALPHABLEND_ON");glass.renderQueue=3000;
        for(int i=0;i<8;i++)Mat("ResidentShirtStyle"+i,HarborAppearance.Colors[i],"denim_fabric",2).SetFloat("_TextureStrength",.22f);
        for(int i=0;i<4;i++)Mat("ResidentTrousersStyle"+i,new[]{new Color(.20f,.28f,.38f),new Color(.52f,.45f,.34f),new Color(.84f,.80f,.67f),new Color(.30f,.34f,.39f)}[i],"denim_fabric",2).SetFloat("_TextureStrength",.25f);
        for(int i=0;i<4;i++)foreach(string sex in new[]{"Male","Female"})
        {
            var skin=Mat("ResidentSkin"+sex+"Style"+i,new[]{Color.white,new Color(.88f,.69f,.53f),new Color(.69f,.49f,.35f),new Color(.46f,.30f,.21f)}[i],null,1,.22f);
            skin.mainTexture=Tex(sex=="Male"?(i>=2?"T_Superhero_Male_Dark":"T_Superhero_Male_Ligh"):(i>=2?"T_Superhero_Female_Dark_BaseColor":"T_Superhero_Female_Light_BaseColor"));
            skin.SetTexture("_BumpMap",Tex("T_Superhero_"+sex+"_Normal"));skin.EnableKeyword("_NORMALMAP");skin.SetFloat("_BumpScale",.35f);
        }
        for(int i=0;i<6;i++){var hair=Mat("ResidentHairStyle"+i,new[]{new Color(.43f,.28f,.15f),new Color(.20f,.12f,.09f),new Color(.16f,.13f,.10f),new Color(.70f,.48f,.23f),new Color(.60f,.58f,.52f),new Color(.65f,.31f,.16f)}[i]);hair.mainTexture=Tex("T_Hair_1_BaseColor");}
    }
    static void BuildStyleLibrary()
    {
        string p=Root+"Resources/HarborStyles.asset";var l=AssetDatabase.LoadAssetAtPath<HarborStyleLibrary>(p);if(!l){if(System.IO.File.Exists(p))AssetDatabase.DeleteAsset(p);l=ScriptableObject.CreateInstance<HarborStyleLibrary>();AssetDatabase.CreateAsset(l,p);}
        l.characters=HarborAppearance.Keys.Select(k=>Resources.Load<GameObject>("Characters/Resident"+k)).ToArray();l.controllers=HarborAppearance.Keys.Select(k=>Resources.Load<RuntimeAnimatorController>("Residents"+k)).ToArray();
        l.shirts=Enumerable.Range(0,8).Select(i=>materials["ResidentShirtStyle"+i]).ToArray();l.trousers=Enumerable.Range(0,4).Select(i=>materials["ResidentTrousersStyle"+i]).ToArray();
        l.maleSkin=Enumerable.Range(0,4).Select(i=>materials["ResidentSkinMaleStyle"+i]).ToArray();l.femaleSkin=Enumerable.Range(0,4).Select(i=>materials["ResidentSkinFemaleStyle"+i]).ToArray();l.hair=Enumerable.Range(0,6).Select(i=>materials["ResidentHairStyle"+i]).ToArray();EditorUtility.SetDirty(l);AssetDatabase.SaveAssets();
    }
    static void ShopCollision(GameObject o)
    {
        Action<Vector3,Vector3> c=(p,s)=>{var b=o.AddComponent<BoxCollider>();b.center=p;b.size=s;};
        c(new Vector3(0,.08f,0),new Vector3(12,.16f,10));c(new Vector3(0,5,0),new Vector3(12,3.2f,10));
        c(new Vector3(0,1.75f,-5),new Vector3(12,3.5f,.24f));
        foreach(float s in new[]{-1f,1f}){c(new Vector3(s*5.87f,1.75f,0),new Vector3(.26f,3.5f,10));c(new Vector3(s*3.58f,1.75f,5),new Vector3(4.85f,3.5f,.24f));}
        c(new Vector3(0,3.1f,5),new Vector3(2.3f,.8f,.2f));
    }
    static HarborInteractable Target(string name,Vector3 p,InteractionKind kind,string id,Vector3? size=null)
    {
        var o=new GameObject(name);o.transform.SetParent(w.transform);o.transform.position=p;
        return HarborWorld.Interact(o,kind,id,name,Vector3.zero,size??new Vector3(.85f,1,.55f));
    }
    static HarborVenue Venue(string title,string type,Vector3 center,float yaw,float width=12,float depth=10)
    {
        var root=new GameObject(title+" / Interior");root.transform.SetParent(w.transform);root.transform.SetPositionAndRotation(center,Quaternion.Euler(0,yaw,0));
        var venue=root.AddComponent<HarborVenue>();venue.title=title;venue.kind=type;venue.size=new Vector3(width,3.5f,depth);
        Func<Vector3,Vector3> P=p=>root.transform.TransformPoint(p);
        string shelf=type=="supplies"?"cozy_fabric_shelf":type=="market"?"cozy_grocer_shelf":type=="cafe"?"cozy_cafe_shelf":type=="wardrobe"?"cozy_clothes_rail":"cozy_bookcase";
        foreach(float x in new[]{-width*.31f,width*.31f})Model(shelf,P(new Vector3(x,.14f,-depth*.44f)),yaw,1,true).transform.SetParent(root.transform,true);
        if(type=="flowers"){var florist=Model("cozy_florist_counter",P(new Vector3(0,.15f,-1.8f)),yaw,1,true);florist.transform.SetParent(root.transform,true);var flowerInteraction=florist.AddComponent<HarborInteractable>();flowerInteraction.kind=InteractionKind.Venue;flowerInteraction.id="flowers";flowerInteraction.label="Arrange a bouquet";}
        else Model(type=="cafe"?"cozy_cafe_counter":"cozy_retail_counter",P(new Vector3(0,.15f,-2.3f)),yaw,1,true).transform.SetParent(root.transform,true);
        var interact=Target(type=="cafe"?"Order or help at the café":type=="flowers"?"Arrange a bouquet":type=="games"?"Sewing club activities":type=="wardrobe"?"Try a new look":"Browse "+title,P(new Vector3(0,1.25f,-1.69f)),InteractionKind.Venue,type,new Vector3(3.2f,1.3f,.18f));interact.transform.rotation=root.transform.rotation;interact.transform.SetParent(root.transform,true);
        Model("cozy_bistro_set",P(new Vector3(-width*.30f,.15f,1.0f)),yaw+90,1,true).transform.SetParent(root.transform,true);
        if(type=="furniture")
        {
            w.Model("side_table",P(new Vector3(width*.28f,.15f,1.4f)),yaw);w.Model("floor_lamp",P(new Vector3(width*.33f,.15f,.3f)),yaw);
        }
        else if(type=="cafe")Model("cozy_bistro_set",P(new Vector3(width*.30f,.15f,1.0f)),yaw-90,1,true).transform.SetParent(root.transform,true);
        else if(type=="flowers")
        {
            foreach(float x in new[]{-width*.32f,width*.32f}){Model("sidney_flower_bed",P(new Vector3(x,.15f,1)),yaw+90,.60f,true).transform.SetParent(root.transform,true);Model("sidney_potted_flowers",P(new Vector3(x,.15f,2.7f)),yaw,1.4f,true).transform.SetParent(root.transform,true);}
        }
        else Model(type=="market"?"cozy_grocer_shelf":type=="wardrobe"?"cozy_clothes_rail":"cozy_fabric_shelf",P(new Vector3(width*.34f,.15f,.8f)),yaw-90,.8f,true).transform.SetParent(root.transform,true);
        for(int j=-1;j<=1;j+=2)
        {
            var light=new GameObject("Shop pendant");light.transform.SetParent(root.transform,false);light.transform.localPosition=new Vector3(j*2.3f,2.9f,-.5f);var l=light.AddComponent<Light>();l.type=LightType.Point;l.range=6;l.intensity=2.5f;l.color=new Color(1,.92f,.76f);l.shadows=LightShadows.None;
        }
        w.Sign("WELCOME IN",P(new Vector3(0,2.5f,-depth*.48f)),yaw,.28f,materials["CoastalBlue"].color);
        Model("sidney_a_board",P(new Vector3(1.7f,.15f,depth*.5f+1.1f)),yaw,.82f,true);w.Sign("OPEN\nCOME ON IN",P(new Vector3(1.7f,.92f,depth*.5f+1.15f)),yaw,.19f,Color.white);
        string[] shopkeepers={"Avery","Poppy","Callum","Zoe","Wren","Kit","Luca","Ivy","Robin","Mae","Tess","Jasper","Will","Freya","Asha","Oliver","Fern"};
        int idx=venueIndex++;var keeper=Resident(shopkeepers[idx%shopkeepers.Length],idx%6,P(new Vector3(.7f,.17f,-3.3f)),yaw,1);keeper.transform.SetParent(root.transform,true);keeper.walkingSpeed=1.05f;
        return venue;
    }
    static int venueIndex;
    static void BuildBright(HarborGame game)
    {
        venueIndex=0;BuildStyleLibrary();
        // Reuse the small-tree mesh for the central promenade as well as the city.
        foreach(var old in w.GetComponentsInChildren<Transform>().Where(t=>t.name=="jacaranda_tree").ToArray())
        {var p=old.position;float scale=old.localScale.x;UnityEngine.Object.DestroyImmediate(old.gameObject);Tree(p.x,p.z,scale);}
        foreach(var old in w.GetComponentsInChildren<Transform>().Where(t=>t.name=="lavender_pot").ToArray())
        {var p=old.position;float scale=old.localScale.x;float yaw=old.eulerAngles.y;UnityEngine.Object.DestroyImmediate(old.gameObject);Model("sidney_potted_flowers",p,yaw,scale,true);}
        foreach(var r in w.GetComponentsInChildren<Renderer>())
        {
            if(r.name=="Quay stone"||r.name=="Extended quay"||r.name=="Lane")r.sharedMaterial=materials["PromenadeBrick"];
        }
        // Replace the foreign museum ship with a blue market cottage and a small marina.
        foreach(var old in w.GetComponentsInChildren<Transform>().Where(t=>t.name=="dutch_ship_medium"||t.name=="Quay handrail"||t.name=="Quayside rail"||t.name=="bollard"||t.name=="market_stall"||t.name=="Fresh market counter").ToArray())if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);
        Box("Blue wharf platform",new Vector3(128,-.02f,41),new Vector3(18,.24f,12),"Cedar");
        var fishMarket=Model("sidney_fish_market",new Vector3(131,.11f,41),180,1,false);
        Action<Vector3,Vector3> wharfWall=(p,s)=>{var c=fishMarket.AddComponent<BoxCollider>();c.center=p;c.size=s;};
        wharfWall(new Vector3(0,.08f,0),new Vector3(8,.16f,8));wharfWall(new Vector3(0,4,0),new Vector3(8,.3f,8));wharfWall(new Vector3(0,2,-4),new Vector3(8,4,.22f));
        foreach(float side in new[]{-1f,1f}){wharfWall(new Vector3(side*3.9f,2,0),new Vector3(.2f,4,8));wharfWall(new Vector3(side*2.43f,2,4),new Vector3(3.14f,4,.22f));}
        wharfWall(new Vector3(0,3.42f,4),new Vector3(1.75f,1.16f,.22f));
        w.Sign("BLUE WHARF MARKET",new Vector3(131,3.67f,36.69f),180,.36f,materials["CoastalBlue"].color);
        for(int i=0;i<4;i++){var boat=w.Model("sailing_dinghy",new Vector3(97+i*9,-1.47f,57+i%2*6),15+i*12,1.2f);boat.AddComponent<HarborFloat>();}
        for(int i=0;i<7;i++)for(int s=-1;s<=1;s+=2)Box("Wharf pile",new Vector3(120+i*2.6f,-1,41+s*5.9f),new Vector3(.24f,2.4f,.24f),"Cedar");
        w.Box("Wharf back guard",new Vector3(128,.9f,47),new Vector3(18,1.8f,.2f),null);w.Box("Wharf east guard",new Vector3(137,.9f,41),new Vector3(.2f,1.8f,12),null);
        Box("Wharf back handrail",new Vector3(128,1.02f,46.8f),new Vector3(18,.12f,.12f),"Cedar");Box("Wharf east handrail",new Vector3(136.8f,1.02f,41),new Vector3(.12f,.12f,12),"Cedar");
        foreach(var rail in w.GetComponentsInChildren<Transform>().Where(t=>(t.name=="Dock rail"||t.name=="Dock safety"||t.name=="Dock pile")&&t.position.x>123&&t.position.x<124&&(t.name!="Dock pile"||t.position.z>34)).ToArray())UnityEngine.Object.DestroyImmediate(rail.gameObject);
        Box("Dock approach rail",new Vector3(123.5f,1.03f,27.5f),new Vector3(.10f,.12f,15),"Cedar");w.Box("Dock approach guard",new Vector3(123.6f,.9f,27.5f),new Vector3(.2f,1.8f,15),null);
        for(int x=-172;x<=170;x+=6)
        {
            if(x>-2&&x<6||x>115&&x<125)continue;
            Model("sidney_bollard",new Vector3(x,.015f,20),0,1);if(x<164&&!(x<0&&x+6>0)&&!(x<117&&x+6>117))Model("sidney_rope",new Vector3(x,.015f,20));
        }
        for(int x=-160;x<=160;x+=16)
        {
            if(Mathf.Abs(x-8)<6)continue;Model("sidney_flower_bed",new Vector3(x,.02f,10),0,1,true);
            Model("sidney_hanging_basket",new Vector3(x+.27f,2.15f,17),0,1);
        }
        for(int x=-144;x<165;x+=28){Model("sidney_flower_bed",new Vector3(x,.16f,-19),0,.85f,true);Model("sidney_bicycle",new Vector3(x+2.3f,.15f,-18.7f),80,1,true);}
        // A long view down the quay ends at the Beacon Park-inspired bandshell.
        Box("Beacon waterfront lawn",new Vector3(-130,.055f,4),new Vector3(60,.11f,8),"CityGrass");
        Model("sidney_bandshell",new Vector3(-132,.08f,3),0,1,true);Model("sidney_canada_flag",new Vector3(-125,0,5));Model("sidney_canada_flag",new Vector3(117,0,18));
        w.Sign("SIDNEY BY THE SEA",new Vector3(-131,1.25f,10),0,.60f,materials["CoastalBlue"].color);
        for(int i=0;i<3;i++){Model("cozy_bistro_set",new Vector3(-120+i*4,0,4),90,1,true);Model("sidney_flower_bed",new Vector3(-117+i*5,.1f,-53),90,.8f,true);}
        // Named commercial interiors all have open entrances; homes remain private.
        string[] names={"THE GREEN GROCER","BEACON BAKERY","FRESH MARKET","SALISH BOOKS & COFFEE","COAST & COTTON","BLOOM ON BEACON"};
        string[] types={"market","cafe","market","games","wardrobe","flowers"};
        foreach(var t in w.GetComponentsInChildren<TextMesh>().Where(t=>t.transform.position.z>-35&&t.transform.position.z<-33).ToArray())UnityEngine.Object.DestroyImmediate(t.gameObject);
        for(int i=0;i<6;i++)
        {
            float x=83+i*13;Venue(names[i],types[i],new Vector3(x,.08f,-40),0);
            w.Sign(names[i],new Vector3(x,4.03f,-34.80f),0,.40f,new Color(.07f,.23f,.26f));
        }
        string[] westNames={"BEACON COFFEE","ISLAND PAPER","SEASIDE HOME","THE KNITTING NOOK","COASTAL BLOOMS","CORNER PANTRY"};
        string[] westTypes={"cafe","games","furniture","supplies","flowers","market"};
        for(int i=0;i<6;i++){float x=-148+i*14;Venue(westNames[i],westTypes[i],new Vector3(x,.08f,-9),180);w.Sign(westNames[i],new Vector3(x,4.03f,-14.20f),180,.40f,new Color(.07f,.23f,.26f));}
        foreach(var it in w.GetComponentsInChildren<HarborInteractable>().Where(it=>it.name.EndsWith(" entrance")).ToArray())UnityEngine.Object.DestroyImmediate(it.gameObject);
        Venue("Needle & Thread","supplies",new Vector3(0,.02f,-8),0,10,9);Venue("Woods & Co.","furniture",new Vector3(14,.02f,-8),0,10,9);
        Venue("The Harbor Pantry","market",new Vector3(-32,.02f,-8),0,10,9);Venue("Sidney Social Club","games",new Vector3(29,.02f,-8),0,10,9);
        Venue("Blue Wharf Market","market",new Vector3(131,.11f,41),180,8,8);
        foreach(var text in w.GetComponentsInChildren<TextMesh>())
        {
            if(text.text=="SIDNEY POST")text.text="SIDNEY SOCIAL CLUB";
            if(text.text=="LETTERS FROM NEAR & FAR")text.text="GAMES / CONVERSATION / GOOD COMPANY";
            if(text.text.Contains("JACARANDA"))text.text=text.text.Replace("JACARANDA","BEACON");
        }
        Target("Try catch-and-release fishing",new Vector3(3,1,31.5f),InteractionKind.Activity,"fishing");Model("sidney_fishing_rod",new Vector3(4,.08f,31),-15);
        Target("Sewing club games",new Vector3(27,1,-7),InteractionKind.Activity,"patterns");Target("Change your style",new Vector3(-11.65f,1.3f,-9.7f),InteractionKind.Wardrobe,"wardrobe");
        // A small walking collection connects the useful destinations.
        var spots=new[]{new Vector3(-130,1,9),new Vector3(116,1,18),new Vector3(-112,1,-48),new Vector3(112,1,-112),new Vector3(150,1,-31)};
        string[] titles={"Beacon music lawn","Blue wharf","Garden fountain","Mariner Gardens","Flowers on Beacon"};
        for(int i=0;i<spots.Length;i++){var target=Target("Collect postcard: "+titles[i],spots[i],InteractionKind.Discovery,i.ToString(),new Vector3(.55f,1,.18f));Model("sidney_a_board",spots[i]-Vector3.up,0,.62f);w.Sign("SIDNEY\nPOSTCARDS",spots[i]+new Vector3(0,-.40f,.045f),0,.16f,Color.white);}
        // Unoccupied seats can be used by the player.
        foreach(float x in new[]{-55f,52f,80f})
        {
            var bench=Model("public_bench",new Vector3(x,.02f,16.5f),180,1,true);var it=bench.AddComponent<HarborInteractable>();it.kind=InteractionKind.Seat;it.label="Sit and enjoy the view";it.id="seat";
        }
        for(int i=0;i<8;i++){var bird=Model("sidney_gull",new Vector3(-50+i*19,9+i%3*2,43),0,1);var flight=bird.AddComponent<HarborBird>();flight.phase=i*.83f;flight.radius=14+i%3*6;}
        game.gameObject.AddComponent<HarborLife>();
        var sunrise=materials["CityWater"];sunrise.color=new Color(.13f,.52f,.64f);
    }
}
