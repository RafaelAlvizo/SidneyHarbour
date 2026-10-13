using UnityEngine;
namespace SidneyHarbor
{
    public static class HarborAppearance
    {
        public static readonly string[] Keys={"Male","Female","Male2","Female2","Male3","Female3"};
        public static readonly string[] Names={"Classic part","Double bun","Cropped cut","Long waves","Soft part","Short crop"};
        public static readonly string[] Outfits={"Pacific blue","Rose garden","Sunshine","Sea glass","Lavender","Coral coast","Cedar green","Warm ivory"};
        public static readonly Color[] Colors={new Color(.24f,.62f,.83f),new Color(.9f,.38f,.53f),new Color(.95f,.73f,.22f),new Color(.40f,.76f,.65f),new Color(.65f,.49f,.81f),new Color(.95f,.47f,.32f),new Color(.26f,.54f,.37f),new Color(.91f,.87f,.76f)};
        static HarborStyleLibrary library;
        public static HarborStyleLibrary Library=>library?library:library=Resources.Load<HarborStyleLibrary>("HarborStyles");
        public static void Dress(GameObject visual,int preset,int outfit,int skin)
        {
            var l=Library;if(!l)return;outfit=Mathf.Clamp(outfit,0,7);skin=Mathf.Clamp(skin,0,3);
            foreach(var r in visual.GetComponentsInChildren<Renderer>())
            {
                var mats=r.sharedMaterials;
                for(int j=0;j<mats.Length;j++)
                {
                    if(!mats[j])continue;string n=mats[j].name;
                    if(n.StartsWith("ResidentShirt"))mats[j]=l.shirts[outfit];
                    else if(n.StartsWith("ResidentTrousers"))mats[j]=l.trousers[outfit%l.trousers.Length];
                    else if(n.StartsWith("ResidentSkin"))mats[j]=(preset%2==0?l.maleSkin:l.femaleSkin)[skin];
                    else if(n.StartsWith("ResidentHair"))mats[j]=l.hair[preset%l.hair.Length];
                }
                r.sharedMaterials=mats;
            }
        }
    }
}
