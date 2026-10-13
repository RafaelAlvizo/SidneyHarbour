using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
namespace SidneyHarbor
{
    public partial class HarborUI
    {
        HarborPortrait portrait;
        RectTransform activityRoot,activityToken,activityTension,activityCatch;
        Text activityStatus,activityFeedback,activityTimer;
        Image[] activityTiles;Text[] activityLabels;
        InputField chatInput;
        RectTransform speech;Text speechText;HarborResident[] speechResidents;float speechScan;
        public bool ActivityHeld{get;private set;}
        HarborLife Life=>game.GetComponent<HarborLife>();
        readonly string[] notions={"Button","Thread","Needle","Thimble","Scissors","Fabric","Ribbon","Hoop"};
        static readonly Color[] Bright={new Color(.23f,.61f,.74f),new Color(.89f,.40f,.49f),new Color(.88f,.67f,.23f),new Color(.37f,.69f,.51f),new Color(.59f,.46f,.74f),new Color(.87f,.52f,.32f),new Color(.35f,.61f,.61f),new Color(.58f,.66f,.36f)};
        void UpdateStreetConversation()
        {
            if(!game.Started||Modal){if(speech)speech.gameObject.SetActive(false);return;}
            if(speechResidents==null)speechResidents=FindObjectsByType<HarborResident>();
            speechScan-=Time.deltaTime;if(speechScan>0)return;speechScan=.1f;
            HarborResident best=null;float distance=49;
            foreach(var resident in speechResidents)if(resident&&resident.BubbleUntil>Time.time){float d=(resident.transform.position-game.transform.position).sqrMagnitude;if(d<distance){best=resident;distance=d;}}
            if(!best){if(speech)speech.gameObject.SetActive(false);return;}
            Vector3 point=game.view.WorldToScreenPoint(best.transform.position+Vector3.up*2.04f);
            if(point.z<0||point.x<60||point.x>Screen.width-60||point.y<80||point.y>Screen.height-75){if(speech)speech.gameObject.SetActive(false);return;}
            if(!speech){speech=Panel(hud,"Neighbour speech",0,0,284,67,new Color(.98f,.97f,.90f,.94f));speech.GetComponent<Image>().raycastTarget=false;speechText=Text(speech,"",12,7,260,56,16,Ink,false,TextAnchor.MiddleCenter);}
            speech.gameObject.SetActive(true);speech.anchoredPosition=new Vector2((point.x-Screen.width*.5f)/canvas.scaleFactor+800-142,-((Screen.height*.5f-point.y)/canvas.scaleFactor+450-67));speechText.text=best.residentName+"\n"+best.Bubble;
        }
        void ClearPortrait(){if(portrait){Destroy(portrait.gameObject);portrait=null;}ActivityHeld=false;}
        InputField Field(Transform parent,string value,string placeholder,float x,float y,float width,Action<string> onSubmit=null)
        {
            var p=Panel(parent,"Text field",x,y,width,46,Color.white);var f=p.gameObject.AddComponent<InputField>();
            var text=Text(p,value,12,4,width-24,38,18,Ink);text.supportRichText=false;var hint=Text(p,placeholder,12,4,width-24,38,18,new Color(.4f,.5f,.48f));
            f.textComponent=text;f.placeholder=hint;f.characterLimit=140;f.lineType=InputField.LineType.SingleLine;f.text=value;
            if(onSubmit!=null)f.onSubmit.AddListener(v=>onSubmit(v));return f;
        }
        void Preview(RectTransform p,float x,float y,float width,float height,int preset,int outfit,int skin)
        {
            var panel=Panel(p,"Character preview",x,y,width,height,new Color(.75f,.87f,.82f));var imageObject=new GameObject("Portrait image",typeof(RectTransform),typeof(RawImage));imageObject.transform.SetParent(panel,false);Layout((RectTransform)imageObject.transform,0,0,width,height);var raw=imageObject.GetComponent<RawImage>();raw.raycastTarget=false;
            var go=new GameObject("Portrait lifetime");portrait=go.AddComponent<HarborPortrait>();portrait.Initialize(raw,preset,outfit,skin);
        }
        public void Wardrobe()
        {
            var s=game.State;var p=Open("wardrobe","MAKE YOURSELF AT HOME","Your own kind of coastal","Choose a look, a favourite colour, and a name. Changes are saved as you make them.");
            Preview(p,48,206,304,406,s.avatarPreset,s.outfit,s.skinTone);
            Text(p,"YOUR NAME",389,210,500,20,12,Ink);var field=Field(p,s.playerName,"Your name",389,240,646);field.characterLimit=20;field.onEndEdit.AddListener(v=>{s.playerName=string.IsNullOrWhiteSpace(v)?"Alex":v.Trim();game.Save();});
            Text(p,"HAIR & SILHOUETTE",389,306,600,20,12,Ink);
            for(int i=0;i<6;i++){int pick=i;Button(p,HarborAppearance.Names[i],389+(i%3)*218,337+(i/3)*49,207,40,()=>{s.avatarPreset=pick;game.Avatar.Rebuild();game.Save();Wardrobe();},s.avatarPreset==i);}
            Text(p,"COLOUR / "+HarborAppearance.Outfits[s.outfit].ToUpperInvariant(),389,446,610,20,12,Ink);
            for(int i=0;i<8;i++){int pick=i;var b=Button(p,s.outfit==i?"✓":"",389+i*81,478,69,42,()=>{s.outfit=pick;game.Avatar.Rebuild();game.Save();Wardrobe();});b.GetComponent<Image>().color=HarborAppearance.Colors[i];}
            Text(p,"SKIN TONE",389,542,210,20,12,Ink);
            for(int i=0;i<4;i++){int pick=i;var b=Button(p,s.skinTone==i?"✓":"",389+i*80,573,69,38,()=>{s.skinTone=pick;game.Avatar.Rebuild();game.Save();Wardrobe();});b.GetComponent<Image>().color=new[]{new Color(.88f,.69f,.52f),new Color(.71f,.49f,.33f),new Color(.42f,.26f,.18f),new Color(.29f,.17f,.11f)}[i];}
            Text(p,"COTTAGE WALLS",48,638,180,20,12,Ink);
            for(int i=0;i<4;i++){int pick=i;Button(p,new[]{"Linen","Sage","Sky","Rose"}[i],231+i*126,628,114,43,()=>{s.homePalette=pick;Life.ApplyHomePalette();game.Save();Wardrobe();},s.homePalette==i);}
            Button(p,"Ready for the day",785,635,251,48,Close);
        }
        public void EmoteMenu()
        {
            var p=Open("emotes","A LITTLE EXPRESSION","Say it with a gesture","Nearby neighbours may wave or cheer back. Move to stop a gesture.");
            string[] ids={"Wave","Cheer","Dance","Talk"},titles={"A friendly wave","A little celebration","Dance by the sea","Have a chat"};
            for(int i=0;i<4;i++){int k=i;var card=Panel(p,ids[i],64+i*253,230,236,313,new Color(.88f,.92f,.87f));Text(card,ids[i].Substring(0,1),38,34,160,130,86,Bright[i],true,TextAnchor.MiddleCenter);Text(card,titles[i],18,185,200,52,24,Ink,true,TextAnchor.MiddleCenter);Button(card,ids[i],18,249,200,44,()=>Life.Emote(ids[k]));}
            Text(p,"B opens this page. V switches your view. Your style is under C.",66,610,977,45,20,Ink);
        }
        public void SocialConversation(string name)
        {
            var s=game.State;var friend=s.Friend(name);
            if(s.conversations.Count==0||s.conversations.Last().name!=name){s.Chat(name,HarborConversation.Greeting(name,s.day,friend.warmth));game.Save();}
            var p=Open("neighbor","A MOMENT WITH YOUR NEIGHBOURS",name,s.Friendship(name)+"  ·  Enjoys "+HarborConversation.Hobby(name)+"  ·  Friendship "+friend.warmth+" / 100");
            var recent=s.conversations.Where(c=>c.name==name).Reverse().Take(3).Reverse().ToArray();
            for(int i=0;i<recent.Length;i++)
            {
                var c=recent[i];var bubble=Panel(p,"Conversation",58,206+i*92,1000,82,c.player?new Color(.84f,.91f,.88f):new Color(.99f,.98f,.93f));
                Text(bubble,c.player?s.playerName:name,16,8,950,20,13,Bright[0]);Text(bubble,c.text,16,31,959,44,17,Ink).supportRichText=false;
            }
            Action<string> send=t=>{if(string.IsNullOrWhiteSpace(t))return;string clean=t.Trim();s.Chat(name,clean,true);s.Chat(name,HarborConversation.Reply(name,clean,s.day));bool closer=s.ShareTopic(name,HarborConversation.Topic(clean));game.Save();SocialConversation(name);if(closer)Toast("A little better acquainted. +4 friendship");};
            chatInput=Field(p,"","Ask about their day, hobbies, or the town…",58,496,808,send);Button(p,"Say hello",884,496,174,46,()=>send(chatInput.text==""?"Hello!":chatInput.text));
            Button(p,"Your plans today?",58,556,232,42,()=>send("What are your plans today?"),false);Button(p,"A favourite place?",311,556,232,42,()=>send("What is your favourite place in town?"),false);
            Button(p,"Give a small gift",565,556,232,42,()=>GiftMenu(name),false);Button(p,"See you around",819,556,239,42,Close,false);
            if(name=="Nora")
            {
                if(s.picnicDelivered)Text(p,"The picnic is shared. Nora will remember your kindness.",60,631,960,44,20,Ink);
                else if(!s.picnicAccepted)Button(p,"I’ll bring a picnic  ·  Neighbourhood errand",58,629,1000,49,()=>{s.picnicAccepted=true;game.Save();SocialConversation(name);Toast("Gather 2 vegetables and 1 bread, then prepare the picnic at home.");});
                else Button(p,"Share the picnic  ·  Thank-you gift: 110 coins",58,629,1000,49,()=>{if(s.DeliverPicnic()){s.Friend(name).warmth=Math.Min(100,s.Friend(name).warmth+16);s.Chat(name,"You brought everything! Let’s find a table. Thank you for making time for all of us.");game.Save();game.Sound("reward");Toast("Picnic shared. +110 coins");}SocialConversation(name);},true,s.Count("picnic")>0);
            }
            else Text(p,friend.talkDay==s.day&&friend.talks>=3?"You’ve had a lovely catch-up today. Chat again tomorrow to grow your friendship.":"Different topics help you get to know each other. Small gifts are welcome once a day.",60,630,975,54,18,Ink);
        }
        public void GiftMenu(string name)
        {
            var p=Open("gift","SOMETHING THOUGHTFUL","A little something for "+name,"One gift each day is plenty. A bouquet from the florist makes a lovely present.");string[] ids={"bread","bouquet","picnic"},names={"Fresh bread","Handmade bouquet","A picnic to share"};
            for(int i=0;i<3;i++){int k=i;Text(p,names[i],70,233+i*121,550,43,30,Ink,true);Text(p,"In your bag: "+game.State.Count(ids[i]),73,278+i*121,500,30,17,Ink);Button(p,"Give this",771,249+i*121,275,48,()=>{if(game.State.GiveGift(name,ids[k])){game.State.Chat(name,"That’s so thoughtful. I’ll think of you when I enjoy it. Thank you!");game.Save();game.Sound("reward");Toast("Gift shared. Your friendship has grown.");}SocialConversation(name);},true,game.State.Count(ids[i])>0&&game.State.Friend(name).giftDay!=game.State.day);}
            Button(p,"Back to our conversation",69,639,976,47,()=>SocialConversation(name),false);
        }
        public void TownJournal()
        {
            var s=game.State;var p=Open("townjournal","YOUR DAYS IN SIDNEY","The people & the little things","A record of the friends, places, and activities that make the town your own.");
            Text(p,"FAMILIAR FACES",58,218,460,22,12,Bright[0]);int row=0;
            foreach(var f in s.friends.OrderByDescending(f=>f.warmth).Take(7)){Text(p,f.name,61,259+row*46,175,30,21,Ink,true);Text(p,s.Friendship(f.name)+"  ·  "+f.warmth+" / 100",235,261+row*46,285,30,17,Ink);row++;}
            if(row==0)Text(p,"Say hello to a neighbour.\nEvery friendship starts somewhere.",61,265,450,90,24,Ink,true);
            Text(p,"ACTIVITY ALBUM",572,218,460,22,12,Bright[0]);
            for(int i=0;i<6;i++){var a=s.Activity(HarborActivities.Ids[i]);Text(p,HarborActivities.Title(a.id),572,259+i*52,480,30,21,Ink,true);Text(p,a.wins+" completed  ·  best "+a.best,574,288+i*52,470,22,13,Ink);}
            Text(p,"SIDNEY POSTCARDS   "+s.discoveries.Count+" / 5",60,639,600,31,20,Ink);Button(p,"Find a place to visit",773,633,272,49,Map);
        }
        public void Cafe()
        {
            var p=Open("cafe","BEACON CAFÉ","A warm welcome","A coffee, a little conversation, or a hand behind the counter.");
            Text(p,"Take a moment",65,229,470,53,36,Ink,true);Text(p,"Fresh bread travels well. Take a loaf to a neighbour, or pack a picnic at home.",67,301,442,126,23,Ink);
            Button(p,"Buy a loaf  ·  8 coins",67,465,440,55,()=>{game.Purchase("bread",8);Cafe();},true,game.State.coins>=8);
            Text(p,"Help with the orders",586,229,470,53,36,Ink,true);Text(p,"Four drinks, a few familiar faces, and a little practice. Finish a shift for 45 coins.",588,301,438,126,23,Ink);
            Button(p,"Start a café shift",588,465,440,55,()=>Life.BeginActivity("cafe"));Text(p,"Three rewarded shifts each day. You can keep practising afterwards.",67,611,952,53,18,Ink);
        }
        public void ActivityHub()
        {
            var p=Open("activities","SIDNEY SOCIAL CLUB","An afternoon at the sewing club","Three games inspired by your StitchingGame sewing room. No entry fees; take a seat and play.");
            string[] ids={"patterns","memory","threadrush"};string[] skills={"PATTERNS","MEMORY","SORTING"};
            for(int i=0;i<3;i++){int k=i;var card=Panel(p,ids[i],57+i*342,219,321,382,new Color(.89f,.93f,.88f));Text(card,skills[i],24,26,270,24,13,Bright[i]);Text(card,HarborActivities.Title(ids[i]),24,78,273,94,35,Ink,true);Text(card,i==0?"Find the missing motif in a repeating row of stitches.":i==1?"Remember what’s tucked away in the sixteen little drawers.":"Catch the notions before they fall into the wrong basket.",24,190,270,106,19,Ink);Button(card,"Let’s play",24,307,273,50,()=>Life.BeginActivity(ids[k]));}
            Button(p,"Your activity album",57,640,1005,49,TownJournal,false);
        }
        public void ActivityIntro()
        {
            var a=Life.Session;var p=Open("activityintro","A LITTLE TIME WELL SPENT",HarborActivities.Title(a.id),"Play at your own pace. Leaving an unfinished activity never costs coins or supplies.");
            Text(p,HarborActivities.Instructions(a.id),72,235,965,214,28,Ink,true);
            Text(p,"Three rewarded completions per activity each day. More play is always welcome.\nYour best score and finished activities are saved.",75,495,960,84,20,Ink);
            Button(p,"Let’s begin",74,633,969,52,Life.StartActivity);
        }
        public void ActivityBoard()
        {
            var a=Life.Session;activityTiles=null;activityLabels=null;
            var p=Open("activity","MAKE A LITTLE TIME",HarborActivities.Title(a.id));activityRoot=p;
            if(a.id=="fishing")
            {
                foreach(Transform c in overlay)Destroy(c.gameObject);overlay.GetComponent<Image>().color=Color.clear;
                p=Panel(overlay,"Fishing",350,574,900,282,new Color(Cream.r,Cream.g,Cream.b,.96f));activityRoot=p;
                Text(p,"A LITTLE TIME ON THE PIER",28,21,800,28,16,Ink);
                activityStatus=Text(p,"Waiting for a bite…",28,60,835,41,25,Ink,true);
                var track=Panel(p,"Line tension",28,122,630,28,new Color(.77f,.82f,.75f));Panel(track,"Safe band",151,0,340,28,Bright[3]);activityTension=Panel(track,"Tension",0,-4,4,36,Ink);
                activityCatch=Panel(p,"Catch progress",28,169,0,8,Bright[0]);
                activityFeedback=Text(p,"SPACE to hook; hold to reel, release to ease.",28,207,620,49,17,Ink);
                var hold=Button(p,"Hold to reel",689,122,184,63,()=>{},true);var trigger=hold.gameObject.AddComponent<EventTrigger>();
                var down=new EventTrigger.Entry{eventID=EventTriggerType.PointerDown};down.callback.AddListener(_=>{ActivityHeld=true;if(a.phase==1)a.Tick(.001f,true,true);});trigger.triggers.Add(down);
                var up=new EventTrigger.Entry{eventID=EventTriggerType.PointerUp};up.callback.AddListener(_=>ActivityHeld=false);trigger.triggers.Add(up);
                Button(p,"Leave pier game",689,208,184,40,Close,false);return;
            }
            activityStatus=Text(p,"",60,207,990,40,22,Ink,true);activityFeedback=Text(p,"",62,578,984,39,17,Ink);activityTimer=Text(p,"",791,127,259,38,18,Ink,false,TextAnchor.MiddleRight);
            if(a.id=="memory")
            {
                activityTiles=new Image[16];activityLabels=new Text[16];
                for(int i=0;i<16;i++){int k=i;var tile=Button(p,"",260+(i%4)*153,258+(i/4)*76,140,66,()=>a.Choose(k));activityTiles[i]=tile.GetComponent<Image>();activityLabels[i]=Text(tile,"",5,2,130,62,18,Cream,false,TextAnchor.MiddleCenter);}
                Text(p,"Open two drawers. Find their matching notions.",61,637,990,40,19,Ink,false,TextAnchor.MiddleCenter);
            }
            else if(a.id=="patterns")
            {
                activityTiles=new Image[7];activityLabels=new Text[7];
                for(int i=0;i<7;i++){var tile=Panel(p,"Pattern motif",88+i*136,287,115,118,Bright[0]);activityTiles[i]=tile.GetComponent<Image>();activityLabels[i]=Text(tile,"",4,25,107,72,29,Cream,true,TextAnchor.MiddleCenter);}
                for(int i=0;i<4;i++){int k=i;var b=Button(p,new[]{"Cross","Bloom","Wave","Star"}[i],139+i*216,465,197,67,()=>{a.Choose(k);RefreshActivity();});b.GetComponent<Image>().color=Bright[i];}
            }
            else if(a.id=="threadrush")
            {
                var lane=Panel(p,"Sorting table",160,268,800,251,new Color(.86f,.91f,.85f));activityToken=Panel(lane,"Falling notion",310,0,180,53,Bright[0]);activityLabels=new[]{Text(activityToken,"",6,4,168,45,22,Cream,true,TextAnchor.MiddleCenter)};
                for(int i=0;i<4;i++){int k=i;var b=Button(p,(i+1)+"  "+notions[i],136+i*220,526,205,52,()=>a.Choose(k));b.GetComponent<Image>().color=Bright[i];}
                Text(p,"12 correct sorts finish the round. Use keys 1–4 or click a basket.",60,637,1000,40,18,Ink,false,TextAnchor.MiddleCenter);
            }
            else
            {
                int n=a.OrderLength;activityTiles=new Image[n];activityLabels=new Text[n];
                for(int i=0;i<n;i++){var tile=Panel(p,"Order card",142+i*(836f/n),280,836f/n-15,131,new Color(.87f,.92f,.86f));activityTiles[i]=tile.GetComponent<Image>();activityLabels[i]=Text(tile,"",6,14,836f/n-27,102,25,Ink,true,TextAnchor.MiddleCenter);}
                int count=a.id=="cafe"?6:4;
                for(int i=0;i<count;i++){int k=i;var b=Button(p,Ingredient(a.id,i),72+i*(979f/count),467,979f/count-12,78,()=>{a.Choose(k);RefreshActivity();});b.GetComponent<Image>().color=Bright[i];}
                Text(p,"Choose the ingredients from left to right, just like the order card.",61,637,990,40,18,Ink,false,TextAnchor.MiddleCenter);
            }
            RefreshActivity();
        }
        string Ingredient(string id,int n)=>id=="cafe"?new[]{"Espresso","Tea","Milk","Oat milk","Cinnamon","Vanilla"}[n]:new[]{"Pink cosmos","Cream daisy","Lavender","Green fern"}[n];
        public void RefreshActivity()
        {
            var a=Life.Session;if(a==null||Page!="activity")return;
            if(a.id=="fishing")
            {
                activityStatus.text=a.phase==0?"Watching the water…":a.phase==1?"A bite! Press SPACE now.":"Keep the tension inside the green band";
                activityTension.anchoredPosition=new Vector2(a.tension*626,4);activityCatch.sizeDelta=new Vector2(630*a.catchProgress,8);activityFeedback.text=a.feedback==""?"SPACE to hook; hold to reel, release to ease.":a.feedback;return;
            }
            activityFeedback.text=a.feedback;activityTimer.text=a.id=="threadrush"?Mathf.CeilToInt(30-a.elapsed)+" seconds":"Take your time";
            activityStatus.text=a.id=="memory"?a.correct/2+" / 8 pairs  ·  "+a.turns+" turns":a.id=="threadrush"?a.correct+" sorted  ·  Goal: 12":"Round "+(a.round+1)+" / "+(a.id=="patterns"?5:a.id=="flowers"?3:4)+(a.id=="cafe"?"  ·  "+a.mistakes+" / 3 mistakes":"");
            if(a.id=="memory")for(int i=0;i<16;i++){bool show=a.matched[i]||a.first==i||a.second==i;activityTiles[i].color=show?Bright[a.cards[i]]:Ink;activityLabels[i].text=show?notions[a.cards[i]]:(i+1).ToString();activityTiles[i].GetComponent<Button>().interactable=!a.matched[i];}
            else if(a.id=="patterns")for(int i=0;i<7;i++){activityTiles[i].color=i==6?Ink:Bright[a.sequence[i]];activityLabels[i].text=i==6?"?":new[]{"×","✿","≈","✦"}[a.sequence[i]];}
            else if(a.id=="threadrush"){activityToken.anchoredPosition=new Vector2(310,-a.drop*196);activityToken.GetComponent<Image>().color=Bright[a.falling];activityLabels[0].text=notions[a.falling];}
            else for(int i=0;i<a.OrderLength;i++){activityTiles[i].color=i<a.step?new Color(.66f,.82f,.68f):new Color(.87f,.92f,.86f);activityLabels[i].text=(i<a.step?"✓\n":"")+Ingredient(a.id,a.sequence[i]);}
        }
        public void ActivityResult()
        {
            var a=Life.Session;var p=Open("activityresult","A LITTLE TIME WELL SPENT",a.won?"That was a lovely little break":"Every little bit is practice",HarborActivities.Title(a.id));
            Text(p,a.won?"Nicely done, "+game.State.playerName+".":"Ready for another go?",70,230,970,78,45,Ink,true);
            string result=a.won?"Score: "+a.score+"\n"+(Life.LastReward>0?"You earned "+Life.LastReward+" coins.":"You’ve collected today’s three rewards. This one is for the joy of it."):"Nothing lost. Take a breath, then try again whenever you like.";
            if(a.won&&a.id=="flowers"&&Life.LastReward>0)result+="\nA bouquet is in your bag, ready to give to a neighbour.";
            if(a.won&&a.id=="fishing")result+="\nA silver herring, bright in the sunlight. Back into the sea it goes.";
            Text(p,result,73,334,963,209,25,Ink);
            Button(p,"Play again",72,624,465,57,()=>Life.BeginActivity(a.id));Button(p,"Back to my day",577,624,465,57,Close,false);
        }
    }
}
