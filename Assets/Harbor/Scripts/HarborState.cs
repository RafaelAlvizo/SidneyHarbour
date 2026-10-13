using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace SidneyHarbor
{
    [Serializable] public class Stock { public string id; public int count; public Stock(string key,int amount){id=key;count=amount;} }
    [Serializable] public class PlacedItem { public string guid; public string item; public Vector3 position; public float yaw; }
    [Serializable] public partial class HarborState
    {
        public int version=1, coins=120, day=1, commissions=0;
        public bool welcomeRead, accepted, quiltReady, firstDelivered, firstDecorated;
        public List<Stock> stock=new List<Stock>();
        public List<PlacedItem> furniture=new List<PlacedItem>();
        public List<string> chores=new List<string>();
        public Vector3 position=new Vector3(0,0.2f,6);
        public float yaw=180, pitch=0, volume=.6f, sensitivity=1.5f;
        public int quality=1;
        public bool reduceMotion,thirdPerson,picnicAccepted,picnicDelivered;
        public bool Cook(){if(Count("vegetables")<2||Count("bread")<1||Count("picnic")>=5)return false;Add("vegetables",-2);Add("bread",-1);Add("picnic",1);return true;}
        public bool DeliverPicnic(){if(!picnicAccepted||picnicDelivered||Count("picnic")<1)return false;Add("picnic",-1);coins+=110;picnicDelivered=true;return true;}
        public int Count(string id){return stock.Find(s=>s.id==id)?.count??0;}
        public void Add(string id,int amount){var s=stock.Find(x=>x.id==id);if(s==null){s=new Stock(id,0);stock.Add(s);}s.count=Math.Max(0,s.count+amount);}
        public bool Buy(string id,int cost,int amount=1)
        {
            if(cost<0 || amount<1 || coins<cost || Count(id)+amount>99)return false;
            coins-=cost;Add(id,amount);return true;
        }
        public bool Accept(){if(accepted || quiltReady)return false;accepted=true;return true;}
        public bool CanCraft=>accepted&&!quiltReady&&Count("linen")>=2&&Count("thread")>=1;
        public bool Craft(){if(!CanCraft)return false;Add("linen",-2);Add("thread",-1);quiltReady=true;return true;}
        public int Deliver()
        {
            if(!accepted||!quiltReady)return 0;
            int pay=160+Math.Min(commissions,5)*15;
            coins+=pay;commissions++;accepted=false;quiltReady=false;firstDelivered=true;return pay;
        }
        public bool Chore(string id){if(chores.Contains(id))return false;chores.Add(id);coins+=25;return true;}
        public bool Place(string id,Vector3 position,float yaw,out PlacedItem result)
        {
            result=null;if(Count(id)<1||furniture.Count>=30||HarborCatalog.Find(id)==null)return false;
            Add(id,-1);result=new PlacedItem{guid=Guid.NewGuid().ToString("N"),item=id,position=position,yaw=yaw};
            furniture.Add(result);firstDecorated=true;return true;
        }
        public bool Store(string guid)
        {
            var item=furniture.Find(x=>x.guid==guid);if(item==null)return false;
            if(Count(item.item)>=99)return false;Add(item.item,1);furniture.Remove(item);return true;
        }
        public void NextDay(){day++;chores.Clear();townMinutes=8*60+30;}
        public string Objective
        {
            get{
                if(picnicAccepted&&!picnicDelivered)return Count("picnic")>0?"Bring the picnic to Nora at Beacon Green":Count("vegetables")>=2&&Count("bread")>0?"Prepare the picnic in your cottage kitchen":"Gather 2 vegetable baskets and 1 loaf for Nora";
                if(!welcomeRead)return "Read the letter at your cottage mailbox";
                if(!accepted&&!firstDelivered)return "Take a commission at the harbor noticeboard";
                if(accepted&&!quiltReady&&!CanCraft)return "Buy 2 linen bundles and 1 thread at Needle & Thread";
                if(accepted&&!quiltReady)return "Make the commission quilt at your sewing table";
                if(quiltReady)return "Deliver your quilt at the harbor noticeboard";
                if(!firstDecorated)return "Buy a piece at Woods & Co. and place it at home";
                return "Make yourself at home. New commissions are available";
            }
        }
        public bool Valid()
        {
            if(!ValidateLife())return false;
            if(version!=1||coins<0||coins>10000000||day<1||commissions<0||stock==null||furniture==null||chores==null)return false;
            if(!Finite(position.x)||!Finite(position.y)||!Finite(position.z)||!Finite(yaw)||!Finite(pitch)||!Finite(volume)||!Finite(sensitivity))return false;
            volume=Mathf.Clamp01(volume);sensitivity=Mathf.Clamp(sensitivity,.3f,4);quality=Mathf.Clamp(quality,0,1);
            if(stock.Any(s=>s==null||string.IsNullOrEmpty(s.id)||s.count<0||s.count>99))return false;
            if(stock.Select(s=>s.id).Distinct().Count()!=stock.Count||furniture.Count>30)return false;
            return furniture.All(f=>f!=null&&HarborCatalog.Find(f.item)!=null&&!string.IsNullOrEmpty(f.guid)&&Finite(f.position.x)&&Finite(f.position.y)&&Finite(f.position.z)&&Finite(f.yaw));
        }
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
    }
    public class CatalogItem
    {
        public string id,name,model,description;public int price;public Vector3 size;public float displayYaw;
        public CatalogItem(string i,string n,int p,string m,Vector3 s,string d,float y=0){id=i;name=n;price=p;model=m;size=s;description=d;displayYaw=y;}
    }
    public static class HarborCatalog
    {
        public static readonly CatalogItem[] Items={
            new CatalogItem("rug","Harbor patchwork",65,"patchwork_rug",new Vector3(1.9f,.07f,1.4f),"A quilted rug in sea glass and terracotta."),
            new CatalogItem("plant","Coastal flowers in clay",40,"sidney_potted_flowers",new Vector3(.55f,.9f,.55f),"A little color for a sunny corner."),
            new CatalogItem("table","Cottage side table",85,"side_table",new Vector3(1,.6f,.6f),"Oak, painted timber, and a brass drawer pull."),
            new CatalogItem("lamp","Linen floor lamp",110,"floor_lamp",new Vector3(.7f,1.8f,.7f),"A warm pool of light for your reading corner."),
            new CatalogItem("chair","Reading chair",155,"mid_century_lounge_chair",new Vector3(.95f,1.1f,1.05f),"A comfortable place to put down your needles."),
            new CatalogItem("bookcase","Seaside bookcase",135,"cozy_bookcase",new Vector3(2.9f,2.25f,.6f),"A place for the stories you bring home."),
            new CatalogItem("flowers","Coastal flower box",75,"sidney_flower_bed",new Vector3(3.2f,.94f,1.1f),"Cosmos, daisies, and lavender for a bright corner."),
            new CatalogItem("bistro","Breakfast for two",185,"cozy_bistro_set",new Vector3(1.35f,1.1f,2.4f),"Cedar seats and a little vase of flowers."),
            new CatalogItem("sofa","The Sunday sofa",220,"sofa_03",new Vector3(2.3f,1.1f,1.05f),"Soft upholstery, made for unhurried afternoons.")
        };
        public static CatalogItem Find(string id)=>Array.Find(Items,x=>x.id==id);
    }
    [Serializable] class SaveEnvelope {public string checksum;public string payload;}
    public static class HarborSave
    {
        public static string DirectoryPath=>Path.Combine(Application.persistentDataPath,"Harbor");
        public static string FilePath=>Path.Combine(DirectoryPath,"save-v1.json");
        public static string Hash(string payload){using(var s=SHA256.Create())return Convert.ToBase64String(s.ComputeHash(Encoding.UTF8.GetBytes(payload)));}
        public static void Write(HarborState state,string path=null)
        {
            if(!state.Valid())throw new InvalidDataException("Save validation failed.");
            path=path??FilePath;Directory.CreateDirectory(Path.GetDirectoryName(path));
            var json=JsonUtility.ToJson(state);var envelope=JsonUtility.ToJson(new SaveEnvelope{checksum=Hash(json),payload=json},true);
            string tmp=path+".tmp";File.WriteAllText(tmp,envelope);
            if(File.Exists(path))File.Replace(tmp,path,path+".bak");else File.Move(tmp,path);
        }
        public static HarborState Read(out string status,string path=null)
        {
            path=path??FilePath;status="";
            foreach(string candidate in new[]{path,path+".bak"})
            {
                if(!File.Exists(candidate))continue;
                try{
                    var env=JsonUtility.FromJson<SaveEnvelope>(File.ReadAllText(candidate));
                    if(env==null||env.payload==null||Hash(env.payload)!=env.checksum)continue;
                    var state=JsonUtility.FromJson<HarborState>(env.payload);if(state==null||!state.Valid())continue;
                    if(candidate!=path)status="Recovered your previous save.";
                    return state;
                }catch(Exception e){Debug.LogWarning("Could not read saved progress: "+e.Message);}
            }
            if(File.Exists(path))
            {
                try{File.Copy(path,path+".corrupt-"+DateTime.UtcNow.ToString("yyyyMMddHHmmss"),false);status="Your unreadable save was preserved. Starting a fresh visit.";}
                catch(Exception e){status="Your save could not be read. Starting a fresh visit.";Debug.LogWarning(e.Message);}
            }
            return new HarborState();
        }
    }
    public static class QuiltRules
    {
        public const int Size=5;
        static readonly string[] Names={"The reading-room quilt","Window light","Sunday gingham","Lighthouse steps","The garden path","A tide-pool morning"};
        static readonly string[] Stories={"A sea-glass star for the old reading room, where the windows face the water.","The pantry keeper has asked for a quilt inspired by the warm squares of light on her kitchen floor.","A familiar checked pattern for the spare room above the post office. Someone is coming home this weekend.","The lighthouse cottage needs something warm for the evenings. A stepped pattern in quiet coastal colors.","A quilt for a neighbor who spends every morning among the flowers. Let the garden find its way inside.","A small quilt for a new arrival on Willow Lane. Colors gathered from a morning along the water."};
        public static string Title(int order)=>Names[order%Names.Length];
        public static string Story(int order)=>Stories[order%Stories.Length];
        public static int ColorAt(int x,int y,int order)
        {
            int dx=Math.Abs(x-2),dy=Math.Abs(y-2);
            switch(order%6){case 0:return (dx+dy)%4;case 1:return x==2||y==2?2:(x+y)%2==0?0:3;case 2:return (x%2)+(y%2)*2;case 3:return (x+y)%4;case 4:return dx==dy?1:(dx+dy)%3;default:return (Math.Max(dx,dy)+x%2)%4;}
        }
        public static bool Complete(int[] tiles,int order){if(tiles==null||tiles.Length!=25)return false;for(int y=0;y<5;y++)for(int x=0;x<5;x++)if(tiles[y*5+x]!=ColorAt(x,y,order))return false;return true;}
    }
}
