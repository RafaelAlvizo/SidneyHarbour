using System;
using UnityEngine;
namespace SidneyHarbor
{
    /// <summary>One activity attempt. Rewards are committed once by HarborLife, only after success.</summary>
    public class HarborActivitySession
    {
        public readonly string id;
        public bool finished,won,committed,started;
        public int round,step,mistakes,score,turns,first=-1,second=-1,correct,falling;
        public float elapsed,wait,tension=.44f,catchProgress,drop;
        public int phase; // fishing: 0 waiting, 1 bite, 2 reeling
        public int[] cards=new int[16],sequence=new int[8];
        public bool[] matched=new bool[16];
        public string feedback="";
        readonly System.Random random;
        public HarborActivitySession(string activity,int seed)
        {
            id=activity;random=new System.Random(seed);wait=2.5f+(float)random.NextDouble()*2.5f;falling=random.Next(4);
            for(int i=0;i<16;i++)cards[i]=i/2;for(int i=15;i>0;i--){int j=random.Next(i+1);int a=cards[i];cards[i]=cards[j];cards[j]=a;}
            PrepareRound();
        }
        public int OrderLength=>id=="flowers"?4:id=="cafe"?3:6;
        public void Start(){started=true;elapsed=0;feedback="";}
        void PrepareRound()
        {
            step=0;int a=random.Next(4),b=(a+1+random.Next(3))%4;
            for(int i=0;i<sequence.Length;i++)sequence[i]=id=="patterns"?(round%3==0?(i%2==0?a:b):round%3==1?((i/2)%2==0?a:b):(a+i)%4):random.Next(4);
            if(id=="cafe"){sequence[0]=round%2;sequence[1]=round%3==0?3:2;sequence[2]=round%2==0?4:5;}
        }
        public void Choose(int value)
        {
            if(!started||finished)return;
            if(id=="memory"){Reveal(value);return;}
            if(id=="threadrush")
            {
                if(value==falling){correct++;score+=10;feedback="Sorted!";}else{mistakes++;feedback="That goes in a different basket.";}
                drop=0;falling=random.Next(4);return;
            }
            if(id!="patterns"&&id!="cafe"&&id!="flowers")return;
            int expected=sequence[id=="patterns"?6:step];
            if(value!=expected){mistakes++;feedback=id=="patterns"?"Look at how the stitches repeat. Try another motif.":"Check the order card and try again.";if(id=="cafe"&&mistakes>=3)Finish(false);return;}
            score+=10;feedback="Lovely!";step++;
            if(id=="patterns"||step>=OrderLength)
            {
                round++;if(round>=(id=="patterns"?5:id=="flowers"?3:4))Finish(true);else PrepareRound();
            }
        }
        void Reveal(int i)
        {
            if(i<0||i>=16||matched[i]||i==first||second>=0)return;
            if(first<0){first=i;return;}second=i;turns++;
            if(cards[first]==cards[second]){matched[first]=matched[second]=true;correct+=2;first=second=-1;feedback="A matching pair.";if(correct==16){score=Mathf.Max(100,1000-turns*15);Finish(true);}}
            else{wait=.85f;feedback="Take a moment to remember those drawers.";}
        }
        public void Tick(float dt,bool press,bool hold)
        {
            if(!started||finished)return;dt=Mathf.Clamp(dt,0,.10f);elapsed+=dt;
            if(id=="memory"&&second>=0){wait-=dt;if(wait<=0){first=second=-1;feedback="";}}
            if(id=="threadrush")
            {
                drop+=dt/(correct>10?1.65f:2.1f);if(drop>=1){mistakes++;drop=0;falling=random.Next(4);feedback="Missed one. Another is on its way.";}
                if(elapsed>=30)Finish(correct>=12);
            }
            if(id!="fishing")return;
            if(phase==0){wait-=dt;if(wait<=0){phase=1;wait=1.8f;feedback="A bite! Press SPACE.";}}
            else if(phase==1)
            {
                if(press){phase=2;feedback="Keep the line in the green band.";return;}
                wait-=dt;if(wait<=0){phase=0;wait=2.5f;feedback="It swam away. Another will come.";}
            }
            else
            {
                tension+=dt*(hold?.26f:-.21f)+Mathf.Sin(elapsed*2.1f)*dt*.065f;
                tension=Mathf.Clamp01(tension);
                if(tension>.24f&&tension<.78f)catchProgress+=dt*.105f;else catchProgress=Mathf.Max(0,catchProgress-dt*.14f);
                if(tension>=.99f||tension<=.01f){mistakes++;phase=0;wait=2.5f;tension=.44f;catchProgress=0;feedback="The line went slack. Cast again when you are ready.";}
                if(catchProgress>=1){score=Mathf.Max(25,100-mistakes*10);Finish(true);}
            }
        }
        void Finish(bool success){finished=true;won=success;}
    }
}
