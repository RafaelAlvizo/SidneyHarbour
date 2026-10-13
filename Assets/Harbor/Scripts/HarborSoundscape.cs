using UnityEngine;
namespace SidneyHarbor
{
    public class HarborSoundscape:MonoBehaviour
    {
        HarborGame game;AudioSource harbor,park;
        public void Initialize(HarborGame owner,AudioSource existing)
        {
            game=owner;harbor=existing;var field=Resources.Load<AudioClip>("Audio/harbor_field");if(field){harbor.clip=field;harbor.Play();}
            park=gameObject.AddComponent<AudioSource>();park.clip=Resources.Load<AudioClip>("Audio/park_field");park.loop=true;park.spatialBlend=0;park.volume=0;if(park.clip)park.Play();
        }
        void Update()
        {
            if(!game||!park)return;var p=transform.position;
            float parkDistance=Mathf.Min(Vector2.Distance(new Vector2(p.x,p.z),new Vector2(-112,-58)),Vector2.Distance(new Vector2(p.x,p.z),new Vector2(112,-122)));
            float birds=Mathf.Clamp01(1-parkDistance/55)*.38f;
            float water=Mathf.Lerp(.045f,.36f,Mathf.InverseLerp(-70,18,p.z));if(game.AtHome){water*=.3f;birds*=.25f;}
            harbor.volume=Mathf.MoveTowards(harbor.volume,water,Time.deltaTime*.12f);park.volume=Mathf.MoveTowards(park.volume,birds,Time.deltaTime*.12f);
        }
    }
}
