using System.Collections;
using UnityEngine;

namespace SidneyHarbor.Game
{
    public sealed class SidYardPet : MonoBehaviour
    {
        static Sprite heart;
        float again;
        public void Pet()
        {
            var player=SidPlayer.I;
            if(!player || !player.body || SidVehicle.Inside || Time.time<again) return;
            again=Time.time+1.45f;
            player.StartCoroutine(Stroke(player,transform.position));
        }

        static IEnumerator Stroke(SidPlayer player,Vector3 at)
        {
            var original=player.transform.position;
            var toward=at-original;toward.y=0;
            if(toward.sqrMagnitude>.01f) player.transform.rotation=Quaternion.LookRotation(toward);
            var body=player.body; body.Kneel(true); body.Do(SidCharacter.Action.Interact);
            if(!heart) heart=Resources.Load<Sprite>("ArcadeGames/Emoji/heart");
            var motes=new SpriteRenderer[3];
            if(heart) for(int i=0;i<motes.Length;i++)
            {
                var sprite=new GameObject("Pet heart").AddComponent<SpriteRenderer>();
                sprite.sprite=heart;float size=(.22f+.035f*i)/Mathf.Max(.05f,heart.bounds.size.y);
                sprite.transform.localScale=Vector3.one*size; sprite.enabled=false; motes[i]=sprite;
            }
            float elapsed=0;
            try
            {
                while(elapsed<1.58f)
                {
                    elapsed+=Time.deltaTime;
                    if(!player || !body || (player.transform.position-original).sqrMagnitude>.45f*.45f || SidVehicle.Inside) break;
                    var camera=SidCamera.I ? SidCamera.I.cam : Camera.main;
                    for(int i=0;i<motes.Length;i++)
                    {
                        var sprite=motes[i]; if(!sprite) continue;
                        float t=Mathf.Clamp01((elapsed-.16f-i*.15f)/1.09f);
                        sprite.enabled=t>0 && t<1;
                        var cross=camera ? camera.transform.right : Vector3.right;
                        sprite.transform.position=at+Vector3.up*(.67f+t*.9f)+cross*((i-1)*(.11f+t*.16f)+Mathf.Sin(t*4+i)*.075f);
                        if(camera) sprite.transform.rotation=camera.transform.rotation;
                        sprite.color=new Color(1,1,1,1-Mathf.SmoothStep(0,1,(t-.55f)/.45f));
                    }
                    yield return null;
                }
            }
            finally
            {
                if(body) body.Kneel(false);
                foreach(var sprite in motes) if(sprite) Destroy(sprite.gameObject);
            }
        }
    }
}
