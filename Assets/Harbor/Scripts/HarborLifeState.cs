using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor
{
    [Serializable] public class HarborFriend { public string name; public int warmth,talkDay,talks,giftDay; public List<string> topics=new List<string>(); }
    [Serializable] public class HarborActivityRecord { public string id; public int played,wins,best,rewardDay,rewards; }
    [Serializable] public class HarborChatLine { public string name,text; public bool player; public int day; }
    public partial class HarborState
    {
        public int avatarPreset=1,outfit=0,skinTone=0,homePalette=0;
        public string playerName="Alex";
        public float townMinutes=10*60+15;
        public List<HarborFriend> friends=new List<HarborFriend>();
        public List<HarborActivityRecord> activities=new List<HarborActivityRecord>();
        public List<HarborChatLine> conversations=new List<HarborChatLine>();
        public List<string> discoveries=new List<string>();
        public bool arrivedInSidney;
        public HarborFriend Friend(string name)
        {
            var f=friends.Find(x=>x.name==name);if(f!=null)return f;
            f=new HarborFriend{name=name};friends.Add(f);return f;
        }
        public string Friendship(string name){int n=Friend(name).warmth;return n>=65?"Close friend":n>=30?"Friend":n>=10?"Familiar face":"New neighbour";}
        public bool ShareTopic(string name,string topic)
        {
            var f=Friend(name);if(f.talkDay!=day){f.talkDay=day;f.talks=0;f.topics.Clear();}
            if(f.talks>=3||f.topics.Contains(topic))return false;
            f.topics.Add(topic);f.talks++;f.warmth=Math.Min(100,f.warmth+4);return true;
        }
        public bool GiveGift(string name,string id)
        {
            if(id!="bread"&&id!="bouquet"&&id!="picnic")return false;
            var f=Friend(name);if(f.giftDay==day||Count(id)<1)return false;
            Add(id,-1);f.giftDay=day;f.warmth=Math.Min(100,f.warmth+(id=="bouquet"?12:8));return true;
        }
        public void Chat(string name,string text,bool player=false)
        {
            if(string.IsNullOrWhiteSpace(text))return;
            conversations.Add(new HarborChatLine{name=name,text=text.Length>320?text.Substring(0,320):text,player=player,day=day});
            while(conversations.Count>80)conversations.RemoveAt(0);
        }
        public HarborActivityRecord Activity(string id)
        {
            var a=activities.Find(x=>x.id==id);if(a!=null)return a;
            a=new HarborActivityRecord{id=id};activities.Add(a);return a;
        }
        public int FinishActivity(string id,int score,bool won)
        {
            if(!HarborActivities.Ids.Contains(id))return 0;
            var a=Activity(id);a.played++;if(!won)return 0;a.wins++;a.best=Math.Max(a.best,Mathf.Clamp(score,0,10000));
            if(a.rewardDay!=day){a.rewardDay=day;a.rewards=0;}
            if(a.rewards>=3)return 0;a.rewards++;
            int pay=id=="fishing"?28:id=="cafe"?45:id=="flowers"?35:40;
            coins=Math.Min(10000000,coins+pay);
            if(id=="flowers"&&Count("bouquet")<99)Add("bouquet",1);
            if(id=="fishing"&&Count("sea_tokens")<99)Add("sea_tokens",1);
            return pay;
        }
        public bool Discover(string id)
        {
            if(discoveries.Contains(id))return false;discoveries.Add(id);coins=Math.Min(10000000,coins+15);return true;
        }
        public bool ValidateLife()
        {
            if(friends==null)friends=new List<HarborFriend>();if(activities==null)activities=new List<HarborActivityRecord>();
            if(conversations==null)conversations=new List<HarborChatLine>();if(discoveries==null)discoveries=new List<string>();
            avatarPreset=Mathf.Clamp(avatarPreset,0,5);outfit=Mathf.Clamp(outfit,0,7);skinTone=Mathf.Clamp(skinTone,0,3);homePalette=Mathf.Clamp(homePalette,0,3);
            if(string.IsNullOrWhiteSpace(playerName))playerName="Alex";playerName=playerName.Trim();if(playerName.Length>20)playerName=playerName.Substring(0,20);
            if(float.IsNaN(townMinutes)||float.IsInfinity(townMinutes))townMinutes=615;townMinutes=Mathf.Clamp(townMinutes,480,1170);
            if(friends.Count>64||activities.Count>16||conversations.Count>80||discoveries.Count>32)return false;
            if(friends.Any(f=>f==null||string.IsNullOrEmpty(f.name)||f.warmth<0||f.warmth>100||f.talks<0||f.talks>3))return false;
            foreach(var f in friends)if(f.topics==null)f.topics=new List<string>();
            return activities.All(a=>a!=null&&HarborActivities.Ids.Contains(a.id)&&a.played>=0&&a.wins>=0&&a.wins<=a.played&&a.best>=0&&a.best<=10000&&a.rewards>=0&&a.rewards<=3)&&conversations.All(c=>c!=null&&c.name!=null&&c.text!=null&&c.text.Length<=320);
        }
    }
    public static class HarborActivities
    {
        public static readonly string[] Ids={"fishing","cafe","flowers","patterns","memory","threadrush"};
        public static string Title(string id)=>id=="fishing"?"A little time on the pier":id=="cafe"?"The morning coffee run":id=="flowers"?"Flowers for someone":id=="patterns"?"Complete the Stitch":id=="memory"?"The Notions Cabinet":"Thread Rush";
        public static string Instructions(string id)=>id=="fishing"?"Wait for a bite, then press SPACE. Hold SPACE to reel; release to ease the tension. Keep the line inside the safe band until the catch meter fills. Every fish goes back into the sea.":id=="cafe"?"Read each order, then choose the ingredients in order. Serve four drinks. Three mistakes end the shift; you can try again for free.":id=="flowers"?"Build the bouquet shown on the florist’s card. Choose each flower in order. Finish three arrangements to earn a bouquet you can give to a neighbour.":id=="patterns"?"Study the repeating stitches. Choose the missing motif to complete each row. Solve five rows; take as much time as you like.":id=="memory"?"Open two drawers at a time. Match all eight pairs of sewing notions. Unmatched drawers close again; there is no time limit.":"Sort the falling notions into their matching baskets. Press 1, 2, 3 or 4 before each notion reaches the bottom. Sort at least 12 correctly in 30 seconds.";
    }
}
