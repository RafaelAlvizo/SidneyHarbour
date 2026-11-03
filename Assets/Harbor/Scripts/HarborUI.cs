using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor
{
    public partial class HarborUI:MonoBehaviour
    {
        public bool Modal{get;private set;}
        public string Page{get;private set;}
        HarborGame game;Canvas canvas;RectTransform hud,overlay;Text coinText,locationText,objectiveText,promptText,toastText,dayText,waypointText;
        RectTransform prompt,toast,workBar,needle,waypoint;Image workFill;Text stitchText;
        Vector3? navigationTarget;string navigationLabel="";
        Font sans,serif;float toastUntil;Image[] quiltCells;Image[] palette;Text[] quiltMarks;
        static readonly Color Ink=new Color(.07f,.25f,.27f),Cream=new Color(.98f,.96f,.89f),Muted=new Color(.61f,.65f,.59f),Gold=new Color(.80f,.64f,.37f),Border=new Color(.72f,.72f,.64f);
        static readonly Color[] Fabric={new Color(.18f,.37f,.36f),new Color(.72f,.39f,.29f),new Color(.85f,.76f,.57f),new Color(.44f,.53f,.39f)};
        readonly Dictionary<string,Texture2D> thumbnails=new Dictionary<string,Texture2D>();
        readonly Dictionary<string,List<RawImage>> thumbnailWaiters=new Dictionary<string,List<RawImage>>();
        public void Initialize(HarborGame g)
        {
            game=g;sans=Resources.Load<Font>("Fonts/dmsans");serif=Resources.Load<Font>("Fonts/cormorantgaramond");
            if(!sans)sans=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");if(!serif)serif=sans;
            var o=new GameObject("Harbor interface");canvas=o.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=o.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1600,900);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;o.AddComponent<GraphicRaycaster>();
            var safe=new GameObject("Centered interface",typeof(RectTransform)).GetComponent<RectTransform>();safe.SetParent(canvas.transform,false);safe.anchorMin=safe.anchorMax=new Vector2(.5f,.5f);safe.pivot=new Vector2(.5f,.5f);safe.sizeDelta=new Vector2(1600,900);
            if(!FindAnyObjectByType<EventSystem>()){var es=new GameObject("Event system");es.AddComponent<EventSystem>();es.AddComponent<StandaloneInputModule>();}
            hud=Panel(safe,"HUD",0,0,1600,900,Color.clear);hud.GetComponent<Image>().raycastTarget=false;
            var brand=Panel(hud,"Location",32,28,316,76,new Color(Ink.r,Ink.g,Ink.b,.88f));
            Text(brand,"SIDNEY HARBOR",20,12,275,24,19,Cream,false);
            locationText=Text(brand,"WILLOW LANE",20,42,275,20,12,Muted,false);
            var balance=Panel(hud,"Balance",1332,28,236,76,new Color(Ink.r,Ink.g,Ink.b,.88f));
            coinText=Text(balance,"120 coins",20,10,200,30,25,Cream,true);dayText=Text(balance,"DAY 1",20,45,190,18,12,Muted);
            waypoint=Panel(hud,"Next stop",510,28,580,50,new Color(Ink.r,Ink.g,Ink.b,.88f));waypointText=Text(waypoint,"",20,10,540,30,16,Cream,false,TextAnchor.MiddleCenter);
            var task=Panel(hud,"Current task",32,740,398,120,new Color(Ink.r,Ink.g,Ink.b,.88f));
            Text(task,"A PLACE TO CALL HOME",20,15,358,20,12,Gold);objectiveText=Text(task,"",20,42,355,55,19,Cream);
            Text(hud,"WASD  Walk    SHIFT  Run    V  View\nE  Interact    TAB  Journal    M  Map\nC  Style    B  Emotes    J  Town album\nH  Decorate    I  Inventory    ESC  Pause",1185,759,382,104,14,Cream,false,TextAnchor.MiddleRight);
            Text(hud,"·",784,432,32,32,30,Cream,false,TextAnchor.MiddleCenter);
            prompt=Panel(hud,"Interaction",530,737,540,90,new Color(Ink.r,Ink.g,Ink.b,.92f));
            promptText=Text(prompt,"",18,12,504,61,18,Cream,false,TextAnchor.MiddleCenter);
            workBar=Panel(prompt,"Work progress",20,78,500,3,new Color(.2f,.3f,.27f));workFill=Panel(workBar,"Fill",0,0,500,3,Gold).GetComponent<Image>();
            toast=Panel(safe,"Notification",440,818,720,64,new Color(Ink.r,Ink.g,Ink.b,.98f));toastText=Text(toast,"",22,8,676,48,16,Cream,false,TextAnchor.MiddleCenter);toast.gameObject.SetActive(false);
            overlay=Panel(safe,"Overlay",0,0,1600,900,Color.clear);overlay.gameObject.SetActive(false);
            StartCoroutine(PreloadThumbnails());
        }
        IEnumerator PreloadThumbnails()
        {
            foreach(var item in HarborCatalog.Items)
            {
                var request=Resources.LoadAsync<Texture2D>("Thumbnails/"+item.id);
                yield return request;
                if(!(request.asset is Texture2D texture))continue;
                thumbnails[item.id]=texture;
                if(!thumbnailWaiters.TryGetValue(item.id,out var waiting))continue;
                foreach(var image in waiting)if(image){image.texture=texture;image.enabled=true;}
                thumbnailWaiters.Remove(item.id);
            }
        }
        void Update()
        {
            if(!game||game.State==null)return;
            UpdateStreetConversation();
            hud.gameObject.SetActive(game.Started&&!Modal);
            if(game.Started&&!Modal)
            {
                coinText.text=game.State.coins+" coins";dayText.text="DAY "+game.State.day+"  /  "+(Life?Life.Clock:"10:15");
                locationText.text=game.Location;objectiveText.text=game.State.Objective;
                string text="";
                if(game.Decorating)text=(game.PlacementValid?"LEFT CLICK  Place here":"Find a clear spot on the floor")+"\nQ / R  Rotate     ESC  Cancel";
                else if(game.Focus){text=(game.Focus.seconds>0?"HOLD E":"E")+"   "+game.Focus.label;if(game.Focus.kind==InteractionKind.Chore&&game.State.chores.Contains(game.Focus.id))text="All done for today. Rest to start a new day.";}
                else if(game.FocusFurniture)text="E   "+HarborCatalog.Find(game.FocusFurniture.item).name+"\nManage furniture";
                prompt.gameObject.SetActive(text!="");promptText.text=text;workBar.gameObject.SetActive(game.ChoreProgress>0);workFill.rectTransform.sizeDelta=new Vector2(500*game.ChoreProgress,3);
                var target=ObjectivePosition();float d=Vector3.Distance(game.transform.position,target);float angle=Vector3.SignedAngle(game.view.transform.forward,new Vector3(target.x-game.transform.position.x,0,target.z-game.transform.position.z),Vector3.up);
                waypointText.text=d>3?((angle>25?">  ":angle<-25?"<  ":"")+(navigationTarget.HasValue?navigationLabel:"YOUR NEXT STOP")+"   "+Mathf.RoundToInt(d)+" m"):"";
                waypoint.gameObject.SetActive(d>3);
            }
            if(toast)toast.gameObject.SetActive(Time.unscaledTime<toastUntil);
            if(Modal&&Page=="quilt")
            {
                for(int i=0;i<4;i++)if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i))){game.SelectedFabric=i;RefreshQuilt();}
                if(game.SewingPhase){if(needle)needle.anchoredPosition=new Vector2(296+game.Needle*490,-490);if(Input.GetKeyDown(KeyCode.Space))game.Sew();}
            }
        }
        Vector3 ObjectivePosition()
        {
            if(navigationTarget.HasValue){if(Vector3.Distance(game.transform.position,navigationTarget.Value)<4)navigationTarget=null;else return navigationTarget.Value;}
            var s=game.State;if(s.picnicAccepted&&!s.picnicDelivered)return s.Count("picnic")>0?new Vector3(-112,1,-52):s.Count("vegetables")>=2&&s.Count("bread")>0?new Vector3(-12,1,-6.5f):new Vector3(109,1,-30);if(!s.welcomeRead)return new Vector3(-19.2f,1,-1.5f);
            if(s.quiltReady||!s.accepted&&!s.firstDelivered)return new Vector3(8,1,13);
            if(s.accepted&&!s.CanCraft)return new Vector3(0,1,-2);
            if(s.CanCraft)return new Vector3(-19,1,-10.7f);
            if(!s.firstDecorated){foreach(var item in HarborCatalog.Items)if(s.Count(item.id)>0)return new Vector3(-16,1,-7);return new Vector3(14,1,-2);}
            return new Vector3(8,1,13);
        }
        public void Toast(string value){toastText.text=value;toastUntil=Time.unscaledTime+5.5f;toast.SetAsLastSibling();}
        public void ClearToast(){toastUntil=0;toast.gameObject.SetActive(false);}
        public void Close(){ClearPortrait();Modal=false;Page="";overlay.gameObject.SetActive(false);hud.gameObject.SetActive(game.Started);Cursor.lockState=game.Started?CursorLockMode.Locked:CursorLockMode.None;Cursor.visible=!game.Started;}
        RectTransform Open(string page,string eyebrow,string title,string subtitle="")
        {
            ClearPortrait();Modal=true;Page=page;hud.gameObject.SetActive(false);game.CancelPlacement();Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
            foreach(Transform child in overlay)Destroy(child.gameObject);overlay.gameObject.SetActive(true);overlay.GetComponent<Image>().color=new Color(.065f,.16f,.17f,.36f);
            var sheet=Panel(overlay,"Sheet",240,86,1120,728,Cream);
            Text(sheet,eyebrow,42,28,920,20,12,new Color(.31f,.43f,.38f));
            Text(sheet,title,40,54,975,68,48,Ink,true);
            if(subtitle!="")Text(sheet,subtitle,42,127,1010,50,17,new Color(.34f,.40f,.36f));
            Button(sheet,"×",1027,24,52,44,()=>{if(game.Started)Close();else MainMenu();},false);
            Line(sheet,42,184,1036);
            return sheet;
        }
        public void MainMenu()
        {
            Modal=true;Page="main";overlay.gameObject.SetActive(true);overlay.GetComponent<Image>().color=Color.clear;
            foreach(Transform child in overlay)Destroy(child.gameObject);
            var p=Panel(overlay,"Welcome",0,0,610,900,new Color(Ink.r,Ink.g,Ink.b,.95f));
            Text(p,"SIDNEY, BRITISH COLUMBIA",68,119,470,28,14,Gold);
            Text(p,"Sidney\nHarbor",60,172,500,240,92,Cream,true).lineSpacing=.88f;
            Line(p,70,429,80,Gold);
            Text(p,"A bright little life\nby the sea.",68,462,455,106,31,Cream,true);
            Text(p,"Meet your neighbours. Find a favourite café.\nMake something lovely, and make yourself at home.",70,590,460,66,18,Muted);
            Button(p,game.State.welcomeRead?"Continue your stay   →":"Begin your stay   →",70,694,366,60,game.Begin);
            Button(p,"Settings",70,773,174,42,Settings,false);Button(p,"Quit",263,773,174,42,game.Quit,false);
            Text(overlay,"WILLOW LANE  /  SIDNEY QUAY",1100,822,450,24,13,Cream,false,TextAnchor.MiddleRight);
            Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
        }
        public void Letter()
        {
            var p=Open("letter","A LETTER FOR YOU","Welcome to Willow Lane","From the Sidney Harbor neighborhood association");
            Text(p,"The key is yours.",70,214,980,55,37,Ink,true);
            Text(p,"There is a sewing table in your cottage and a little space waiting to become your own.\n\nWe are putting together a collection of quilts for the harbor reading room. You will find the first commission on the noticeboard by the quay.\n\nNeedle & Thread has everything you need to get started. When you have earned a few coins, stop at Woods & Co. for something that feels like home.",70,287,960,247,21,Ink);
            Text(p,"We are glad you are here.\n— Your neighbors",70,559,640,70,26,Ink,true);
            Button(p,game.State.welcomeRead?"Back to the harbor":"Take the letter & 40 coins",705,637,345,54,game.Welcome);
        }
        public void Commissions()
        {
            var s=game.State;var p=Open("board","SIDNEY QUAY / NOTICEBOARD","Something made by hand","Small commissions for the people who call this harbor home.");
            var art=Panel(p,"Quilt sample",58,220,335,335,new Color(.86f,.84f,.76f));DrawQuilt(art,29,29,55,false,s.commissions);
            Text(p,QuiltRules.Title(s.commissions),446,226,610,55,36,Ink,true);
            Text(p,QuiltRules.Story(s.commissions),448,298,570,88,22,Ink);
            Text(p,"SUPPLIES",448,407,570,20,12,new Color(.33f,.44f,.38f));
            Text(p,"2 linen bundles   ·   1 spool of thread",448,439,570,40,21,Ink);
            Text(p,(160+Mathf.Min(s.commissions,5)*15)+" coins on delivery",448,511,570,45,28,Ink,true);
            if(s.quiltReady)Button(p,"Deliver your quilt   →",710,626,340,58,game.Deliver);
            else if(s.accepted){Text(p,"Commission accepted.\n"+s.Objective,60,605,610,73,19,Ink);Button(p,"Back to the harbor",760,631,290,52,Close);}
            else Button(p,"Accept commission   →",710,626,340,58,game.Accept);
            Text(p,"Completed commissions: "+s.commissions,60,570,580,27,16,new Color(.34f,.40f,.36f));
        }
        public void Supplies()
        {
            var p=Open("supplies","WILLOW LANE / NEEDLE & THREAD","Good things start here",game.State.coins+" coins in your pocket. Each quilt needs two linen bundles and one spool of thread.");
            Supply(p,64,"Linen bundle","Soft, natural cloth for a warm patchwork quilt.","linen",18,0);
            Supply(p,604,"Cotton thread","A sturdy spool in a quiet, warm ivory.","thread",9,1);
            Text(p,"In your bag:  "+game.State.Count("linen")+" linen  /  "+game.State.Count("thread")+" thread",64,623,950,35,20,Ink);
            Button(p,"Return to Willow Lane",745,662,300,42,Close,false);
        }
        void Supply(RectTransform p,float x,string name,string desc,string id,int price,int icon)
        {
            var card=Panel(p,name,x,215,456,355,new Color(.89f,.875f,.805f));
            if(icon==0){for(int i=0;i<3;i++){var r=Panel(card,"Folded linen",135+i*4,43+i*14,175,52,i%2==0?Fabric[2]:Cream);r.localRotation=Quaternion.Euler(0,0,-5+i*3);}}
            else{Panel(card,"Spool",194,37,62,105,Gold);for(int i=0;i<12;i++)Panel(card,"Thread",186,44+i*7,78,3,Cream);Panel(card,"Top",175,36,101,8,Ink);Panel(card,"Bottom",175,131,101,8,Ink);}
            Text(card,name,26,167,410,42,31,Ink,true);Text(card,desc,26,218,402,62,17,Ink);
            Button(card,"Buy  ·  "+price+" coins",26,292,401,43,()=>{game.Purchase(id,price);Supplies();});
        }
        int cataloguePage;
        public void Catalogue(bool shop,int page=0)
        {
            var p=Open(shop?"shop":"catalogue",shop?"WILLOW LANE / WOODS & CO.":"YOUR COTTAGE / FURNITURE",shop?"A room that feels like you":"Make yourself at home",shop?game.State.coins+" coins · Purchased pieces go into your home catalogue.":"Choose an owned piece, aim at a clear patch of floor, and place it. Q / R rotates the piece.");
            cataloguePage=Mathf.Clamp(page,0,(HarborCatalog.Items.Length-1)/6);
            for(int i=0;i<6&&i+cataloguePage*6<HarborCatalog.Items.Length;i++)
            {
                var item=HarborCatalog.Items[i+cataloguePage*6];float x=42+(i%3)*350,y=204+(i/3)*241;
                var card=Panel(p,item.name,x,y,334,224,new Color(.89f,.875f,.81f));
                var image=new GameObject("Preview",typeof(RectTransform),typeof(RawImage));image.transform.SetParent(card,false);var rt=(RectTransform)image.transform;Layout(rt,14,6,306,108);
                var raw=image.GetComponent<RawImage>();raw.raycastTarget=false;
                if(thumbnails.TryGetValue(item.id,out var tex))raw.texture=tex;
                else
                {
                    raw.enabled=false;
                    if(!thumbnailWaiters.TryGetValue(item.id,out var waiting))thumbnailWaiters[item.id]=waiting=new List<RawImage>();
                    waiting.Add(raw);
                }
                Text(card,item.name,18,114,300,33,26,Ink,true);
                Text(card,shop?item.price+" coins   /   Owned "+game.State.Count(item.id):"Available to place: "+game.State.Count(item.id),18,150,300,22,14,Ink);
                Button(card,shop?"Buy piece":"Place in cottage",18,181,298,32,()=>{if(shop){game.Purchase(item.id,item.price);Catalogue(true,cataloguePage);}else game.StartPlacement(item.id);},true,shop?game.State.coins>=item.price:game.State.Count(item.id)>0);
            }
            Button(p,"Previous",43,686,190,30,()=>Catalogue(shop,cataloguePage-1),false,cataloguePage>0);
            Text(p,"COLLECTION "+(cataloguePage+1)+" / "+((HarborCatalog.Items.Length+5)/6),280,688,550,25,13,Ink,false,TextAnchor.MiddleCenter);
            Button(p,"Next",875,686,195,30,()=>Catalogue(shop,cataloguePage+1),false,(cataloguePage+1)*6<HarborCatalog.Items.Length);
        }
        public void FurnitureActions(HarborPlaced item)
        {
            var definition=HarborCatalog.Find(item.item);var p=Open("furniture","YOUR COTTAGE",definition.name,definition.description);
            Text(p,"Put this piece back into your catalogue to move it or make room for something new. Your furniture stays yours.",65,244,945,100,24,Ink);
            Button(p,"Return to catalogue",65,403,420,58,()=>game.StoreFurniture(item.guid));Button(p,"Leave it here",535,403,420,58,Close,false);
        }
        public void Inventory()
        {
            var p=Open("inventory","YOUR POCKET","The things you carry","Supplies, finished work, and the pieces waiting for a place in your cottage.");
            Text(p,"Craft supplies",60,217,480,45,33,Ink,true);
            Text(p,"Linen bundles                   "+game.State.Count("linen")+"\nCotton thread                   "+game.State.Count("thread")+"\nFinished commission quilt       "+(game.State.quiltReady?1:0),62,279,490,125,21,Ink);
            Text(p,"Furniture in storage",604,217,455,45,33,Ink,true);
            string list="";foreach(var i in HarborCatalog.Items)list+=i.name+"   × "+game.State.Count(i.id)+"\n";
            Text(p,list,605,279,460,240,20,Ink);
            Text(p,"Vegetables  "+game.State.Count("vegetables")+"    Bread  "+game.State.Count("bread")+"    Packed picnics  "+game.State.Count("picnic"),60,485,920,42,21,Ink);
            Text(p,game.State.furniture.Count+" pieces placed in your cottage.",60,581,920,42,21,Ink);
            if(game.AtHome)Button(p,"Open home catalogue",727,643,330,48,()=>Catalogue(false));
        }
        public void Journal()
        {
            var s=game.State;var p=Open("journal","YOUR JOURNAL","A place to call home","Take your time. There is always something small worth doing.");
            string[] names={"Read your welcome letter","Complete a harbor commission","Place a piece of furniture"};bool[] done={s.welcomeRead,s.firstDelivered,s.firstDecorated};
            for(int i=0;i<3;i++){Text(p,done[i]?"✓":"○",64,222+i*71,40,45,28,Ink);Text(p,names[i],121,224+i*71,915,45,26,Ink,true);}
            Line(p,62,448,990);
            Text(p,"YOUR NEXT STEP",65,477,950,20,12,new Color(.32f,.45f,.37f));Text(p,s.Objective,65,518,960,58,23,Ink);
            Text(p,"Daily chores: "+s.chores.Count+" / 3   ·   25 coins each\nWater the cottage flowers, sweep the porch, and tidy the quay. Rest in your bed for a new day.",65,606,980,65,17,Ink);
        }
        public void Map()
        {
            var p=Open("map","THE HARBOR & ITS NEIGHBORHOODS","Sidney Harbor","Select a destination below to follow its marker. North is toward the water.");
            var map=Panel(p,"Town map",55,205,1010,400,new Color(.79f,.80f,.70f));
            Panel(map,"Water",0,0,1010,58,new Color(.40f,.60f,.63f));
            MapRect(map,"Beacon Green",-140,-83,57,50,new Color(.49f,.61f,.41f));
            MapRect(map,"Mariner Gardens",84,-147,57,50,new Color(.49f,.61f,.41f));
            foreach(float z in new[]{-26f,-90f,-168f})MapRect(map,"Avenue",-164,z-5,328,10,new Color(.47f,.49f,.45f));
            foreach(float x in new[]{-62f,62f})MapRect(map,"Street",x-5,-173,10,152,new Color(.47f,.49f,.45f));
            for(int i=0;i<8;i++)foreach(float z in new[]{-44f,-72f,-109f,-148f,-190f})MapRect(map,"Terrace",-45+i*13,z,8,8,new Color(.63f,.55f,.44f));
            Text(map,"SIDNEY QUAY",386,20,250,30,17,Cream,true,TextAnchor.MiddleCenter);
            Text(map,"BEACON GREEN",87,136,200,25,14,Ink,false,TextAnchor.MiddleCenter);
            Text(map,"MARINER GARDENS",706,239,220,25,14,Ink,false,TextAnchor.MiddleCenter);
            Text(map,"BEACON SHOPS",710,97,220,25,14,Ink,false,TextAnchor.MiddleCenter);
            Text(map,"THE TERRACES",390,283,230,24,15,Ink,false,TextAnchor.MiddleCenter);
            MapRect(map,"Cottage",-20,-12,9,9,Gold);Text(map,"HOME",MapX(-16)-42,61,85,25,12,Ink,false,TextAnchor.MiddleCenter);
            float px=MapX(game.transform.position.x),py=MapY(game.transform.position.z);
            Panel(map,"You",px-5,py-5,11,11,new Color(.89f,.32f,.17f));Text(map,"YOU",px+9,py-13,75,25,12,Ink);
            string[] names={"Your cottage","Beacon Green","Fresh Market","Mariner Gardens","Noticeboard"};
            Vector3[] targets={HarborWorld.Spawn,new Vector3(-112,.2f,-52),new Vector3(109,.2f,-30),new Vector3(112,.2f,-115),new Vector3(8,.2f,13)};
            for(int i=0;i<5;i++){int index=i;Button(p,names[i],55+i*204,628,194,45,()=>{navigationTarget=targets[index];navigationLabel=names[index].ToUpperInvariant();Close();},false);}
            string[] activityNames={"Café","Florist","Sewing club","Fishing pier","Blue Wharf"};
            Vector3[] stops={new Vector3(96,.2f,-32),new Vector3(148,.2f,-32),new Vector3(29,.2f,-1),new Vector3(3,.2f,30),new Vector3(121,.2f,36)};
            for(int i=0;i<5;i++){int index=i;Button(p,activityNames[i],55+i*204,680,194,32,()=>{navigationTarget=stops[index];navigationLabel=activityNames[index].ToUpperInvariant();Close();},false);}
        }
        float MapX(float x)=>Mathf.Lerp(15,995,Mathf.InverseLerp(-180,180,x));
        float MapY(float z)=>Mathf.Lerp(16,390,Mathf.InverseLerp(35,-205,z));
        void MapRect(RectTransform map,string name,float x,float z,float width,float depth,Color color){Panel(map,name,MapX(x),MapY(z+depth),width*980/360,depth*374/240,color);}
        public void Market()
        {
            var p=Open("market","FRESH MARKET / THE HARBOR PANTRY","From the neighborhood","A few good ingredients for a quiet afternoon in the park.");
            Text(p,"Seasonal vegetables",65,225,620,48,34,Ink,true);
            Text(p,"A basket from the market garden. Two baskets make a picnic.\n12 coins each  ·  In your pocket: "+game.State.Count("vegetables"),65,282,650,65,21,Ink);
            Button(p,"Buy vegetables — 12",749,265,295,54,()=>{game.Purchase("vegetables",12);Market();},true,game.State.coins>=12);
            Line(p,65,390,980);Text(p,"Fresh bread",65,425,620,48,34,Ink,true);
            Text(p,"Baked this morning. Bring one loaf to your kitchen.\n8 coins each  ·  In your pocket: "+game.State.Count("bread"),65,481,650,65,21,Ink);
            Button(p,"Buy bread — 8",749,465,295,54,()=>{game.Purchase("bread",8);Market();},true,game.State.coins>=8);
            Text(p,"Nora is organizing a picnic at Beacon Green. Look for her by the fountain.",65,625,970,52,19,Ink);
        }
        public void Kitchen()
        {
            var p=Open("kitchen","16 WILLOW LANE / THE KITCHEN","Pack something to share","A garden picnic for your neighbors.");
            Text(p,"Garden sandwiches",66,227,980,61,40,Ink,true);
            Text(p,"2 vegetable baskets + 1 fresh loaf\n\nYou have "+game.State.Count("vegetables")+" vegetable baskets, "+game.State.Count("bread")+" loaves, and "+game.State.Count("picnic")+" packed picnics.\n\nGather the ingredients at Fresh Market or the Harbor Pantry.\nTake a finished picnic to Nora at Beacon Green.",68,321,967,235,23,Ink);
            Button(p,"Prepare & pack a picnic",66,616,455,58,()=>{if(game.State.Cook()){game.Save();game.Sound("reward");Toast("A picnic packed and ready to share.");}Kitchen();},true,game.State.Count("vegetables")>=2&&game.State.Count("bread")>=1&&game.State.Count("picnic")<5);
        }
        public void Neighbor(string name){SocialConversation(name);}
        public void CraftUnavailable()
        {
            string body=game.State.quiltReady?"Your quilt is finished. Take it to the noticeboard by the quay to collect your reward.":!game.State.accepted?"Choose a commission at the noticeboard by the quay first. Then bring the supplies back to this table.":"This quilt needs 2 linen bundles and 1 spool of thread. Needle & Thread is just along Willow Lane.\n\nYou have "+game.State.Count("linen")+" linen and "+game.State.Count("thread")+" thread.";
            Info("Your sewing table",body);
        }
        public void QuiltStudio()
        {
            var p=Open("quilt","YOUR SEWING TABLE",game.SewingPhase?"A little patience in every stitch":QuiltRules.Title(game.State.commissions),game.SewingPhase?"Press SPACE or the stitch button as the needle crosses the green band. Twelve stitches finish the quilt.":"Choose a fabric, then click the patches to match the reference. Your supplies are used only when the quilt is finished.");
            if(game.SewingPhase)
            {
                DrawQuilt(p,397,208,51,false,game.State.commissions);
                var bar=Panel(p,"Stitch track",300,490,490,38,new Color(.76f,.75f,.68f));Panel(bar,"Timing band",157,0,176,38,Fabric[3]);Panel(bar,"Perfect timing",211,0,68,38,Fabric[0]);
                needle=Panel(p,"Needle",300,485,4,48,Ink);
                stitchText=Text(p,"",302,549,490,38,22,Ink,false,TextAnchor.MiddleCenter);RefreshSewing();
                Button(p,"Stitch  /  SPACE",352,623,390,55,game.Sew);
            }
            else
            {
                Text(p,"REFERENCE",72,208,305,27,13,Ink);DrawQuilt(p,73,252,43,false,game.State.commissions);
                Text(p,"YOUR PATCHWORK",407,208,428,27,13,Ink);
                quiltCells=new Image[25];quiltMarks=new Text[25];
                for(int y=0;y<5;y++)for(int x=0;x<5;x++)
                {
                    int index=y*5+x;var cell=Button(p,"",408+x*68,248+y*68,63,63,()=>game.PaintTile(index));quiltCells[index]=cell.GetComponent<Image>();
                    quiltMarks[index]=Text(cell.transform,"",0,0,63,63,22,Cream,false,TextAnchor.MiddleCenter);quiltMarks[index].raycastTarget=false;
                }
                Text(p,"FABRICS",810,218,230,25,13,Ink);palette=new Image[4];
                string[] names={"Sea glass","Terracotta","Linen","Sage"};
                for(int i=0;i<4;i++){int pick=i;var b=Button(p,(i+1)+"   "+names[i],807,266+i*61,240,47,()=>{game.SelectedFabric=pick;RefreshQuilt();});palette[i]=b.GetComponent<Image>();}
                Text(p,"1–4  Select fabric\nClick a patch to place it.\nYou can change any patch.",77,518,285,83,17,Ink);
                Button(p,"Start sewing   →",763,630,285,57,()=>game.BeginSewing());RefreshQuilt();
            }
        }
        public void RefreshQuilt()
        {
            if(quiltCells!=null)for(int i=0;i<25;i++){if(!quiltCells[i])continue;int c=game.Quilt[i];quiltCells[i].color=c<0?new Color(.81f,.80f,.74f):Fabric[c];quiltMarks[i].text=c<0?"+":"";}
            if(palette!=null)for(int i=0;i<4;i++)if(palette[i]){palette[i].color=Fabric[i];var outline=palette[i].GetComponent<Outline>();if(!outline)outline=palette[i].gameObject.AddComponent<Outline>();outline.effectColor=Ink;outline.effectDistance=game.SelectedFabric==i?new Vector2(3,-3):Vector2.zero;}
        }
        public void RefreshSewing(){if(stitchText)stitchText.text=game.Stitches+" / 12 stitches   ·   "+game.PerfectStitches+" precise";}
        public void QuiltResult(int perfect)
        {
            var p=Open("result","COMMISSION / FINISHED","Made with care",QuiltRules.Title(game.State.commissions)+" is ready for its new home.");
            DrawQuilt(p,74,231,62,false,game.State.commissions);
            Text(p,"One more beautiful thing\nin the world.",485,251,550,113,42,Ink,true);
            Text(p,"12 stitches completed\n"+perfect+" precise stitches\n\nTake the quilt to the noticeboard by the quay to collect your commission.",489,404,500,174,22,Ink);
            Button(p,"Pack the quilt & head out",704,634,345,54,Close);
        }
        void DrawQuilt(Transform parent,float x,float y,float size,bool empty,int order)
        {
            Panel(parent,"Binding",x-6,y-6,size*5+12,size*5+12,Ink);
            for(int row=0;row<5;row++)for(int col=0;col<5;col++)
            {
                Panel(parent,"Patch",x+col*size+1,y+row*size+1,size-2,size-2,Fabric[QuiltRules.ColorAt(col,row,order)]);
                for(int j=0;j<3;j++)Panel(parent,"Stitch",x+col*size+7+j*(size-13)/3,y+row*size+4,3,1,new Color(.94f,.9f,.78f,.8f));
            }
        }
        public void Rest()
        {
            var p=Open("rest","YOUR COTTAGE","Tomorrow can wait","Rest until the next day. Your commissions and furniture stay exactly where you left them.");
            Text(p,"A new day refreshes the neighborhood chores. There is no rush, and no penalty for taking your time.",70,244,970,112,27,Ink,true);
            Button(p,"Rest until tomorrow",70,434,420,59,game.RestDay);Button(p,"Stay a little longer",541,434,420,59,Close,false);
        }
        public void Pause()
        {
            var p=Open("pause","TAKE YOUR TIME","An unhurried afternoon","Your progress saves after each purchase, commission, and change to your cottage.");
            Button(p,"Return to the harbor",70,232,430,58,Close);Button(p,"Settings",70,310,430,58,Settings,false);Button(p,"Controls",70,388,430,58,Controls,false);
            Button(p,"Return to cottage entrance",570,232,475,58,game.ReturnHome,false);Button(p,"Your style & cottage colours",570,388,475,58,Wardrobe,false);Button(p,"People & activity album",570,466,475,48,TownJournal,false);Button(p,"Save & quit",570,310,475,58,game.Quit,false);
            Text(p,"Day "+game.State.day+"  ·  "+game.State.commissions+" commissions delivered\n"+game.State.coins+" coins  ·  "+game.State.furniture.Count+" pieces placed",70,533,960,87,24,Ink,true);
        }
        public void Settings()
        {
            var p=Open("settings","PREFERENCES","Make yourself comfortable","Settings are saved with your progress.");
            Text(p,"Sound volume",70,230,440,35,26,Ink,true);Slider(p,70,287,940,game.State.volume,0,1,v=>{game.State.volume=v;game.ApplySettings();});
            Text(p,"Mouse sensitivity",70,347,440,35,26,Ink,true);Slider(p,70,405,940,game.State.sensitivity,.3f,4,v=>game.State.sensitivity=v);
            Text(p,"Graphics",70,472,440,35,26,Ink,true);
            Button(p,"Performance",70,533,450,53,()=>{game.State.quality=0;game.ApplySettings();game.Save();Settings();Toast("Performance graphics selected.");},game.State.quality==0);
            Button(p,"Quality",563,533,450,53,()=>{game.State.quality=1;game.ApplySettings();game.Save();Settings();Toast("Quality graphics selected.");},game.State.quality==1);
            Button(p,"Done",752,643,260,49,()=>{game.Save();if(game.Started)Pause();else MainMenu();});
        }
        public void Controls(){Info("Settle in","WASD — Walk     SHIFT — Move faster\nMouse — Look around     E — Interact or hold to work\nV — First / third person     Scroll — Camera distance\nTAB — Journal     M — Neighborhood map     I — Inventory\nC — Character style / cottage colours     B — Emotes     J — Town album\nH — Home catalogue (inside your cottage)\n\nDecorating: Aim at the floor, left click to place, Q / R to rotate.\nAim at placed furniture and press E to put it away.\n\nQuilting: 1–4 chooses fabric. Click to place a patch.\nSewing: SPACE when the needle enters the green band.\n\nESC — Pause or close a panel     F11 — Fullscreen");}
        public void Info(string title,string text){var p=Open("info","SIDNEY HARBOR",title);Text(p,text,65,218,980,370,22,Ink);Button(p,"Back",792,644,260,49,Close);}
        RectTransform Panel(Transform parent,string name,float x,float y,float w,float h,Color color)
        {
            var o=new GameObject(name,typeof(RectTransform),typeof(Image));o.transform.SetParent(parent,false);var rt=(RectTransform)o.transform;Layout(rt,x,y,w,h);o.GetComponent<Image>().color=color;return rt;
        }
        static void Layout(RectTransform rt,float x,float y,float w,float h){rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=new Vector2(x,-y);rt.sizeDelta=new Vector2(w,h);}
        Text Text(Transform parent,string value,float x,float y,float w,float h,int size,Color color,bool display=false,TextAnchor align=TextAnchor.UpperLeft)
        {
            var o=new GameObject("Text",typeof(RectTransform),typeof(Text));o.transform.SetParent(parent,false);Layout((RectTransform)o.transform,x,y,w,h);
            var t=o.GetComponent<Text>();t.text=value;t.font=display?serif:sans;t.fontSize=size;t.color=color;t.alignment=align;t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Overflow;t.raycastTarget=false;t.lineSpacing=1.04f;return t;
        }
        RectTransform Button(Transform parent,string value,float x,float y,float w,float h,Action action,bool filled=true,bool enabled=true)
        {
            var p=Panel(parent,value,x,y,w,h,filled?Ink:new Color(.82f,.82f,.74f));var b=p.gameObject.AddComponent<Button>();b.interactable=enabled;
            var cb=b.colors;cb.normalColor=Color.white;cb.highlightedColor=new Color(.78f,.88f,.81f);cb.pressedColor=new Color(.61f,.77f,.68f);cb.disabledColor=new Color(.75f,.75f,.7f,.6f);b.colors=cb;
            Text(p,value,10,1,w-20,h-2,17,filled?Cream:Ink,false,TextAnchor.MiddleCenter);b.onClick.AddListener(()=>{game.Sound("click");action();});return p;
        }
        void Line(Transform parent,float x,float y,float w,Color? color=null){Panel(parent,"Rule",x,y,w,1,color??Border);}
        void Slider(Transform parent,float x,float y,float w,float value,float min,float max,Action<float> changed)
        {
            var root=Panel(parent,"Slider",x,y,w,18,new Color(.77f,.77f,.70f));var s=root.gameObject.AddComponent<Slider>();s.minValue=min;s.maxValue=max;
            var fill=Panel(root,"Fill",0,0,w,18,Ink);s.fillRect=fill;
            var handle=Panel(root,"Handle",0,-4,16,26,Gold);s.handleRect=handle;s.targetGraphic=handle.GetComponent<Image>();s.direction=UnityEngine.UI.Slider.Direction.LeftToRight;s.value=value;s.onValueChanged.AddListener(v=>changed(v));
        }
    }
}
