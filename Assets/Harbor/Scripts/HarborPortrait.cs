using UnityEngine;
using UnityEngine.UI;
namespace SidneyHarbor
{
    public class HarborPortrait:MonoBehaviour
    {
        Camera cameraView;RenderTexture texture;GameObject stage;
        public void Initialize(RawImage image,int preset,int outfit,int skin)
        {
            stage=new GameObject("Style preview stage");stage.transform.position=new Vector3(0,5000,0);
            var model=Instantiate(Resources.Load<GameObject>("Characters/Resident"+HarborAppearance.Keys[preset]),stage.transform);
            foreach(var t in model.GetComponentsInChildren<Transform>())t.gameObject.layer=11;
            model.transform.localRotation=Quaternion.Euler(0,165,0);HarborAppearance.Dress(model,preset,outfit,skin);
            var a=model.GetComponent<Animator>();a.runtimeAnimatorController=Resources.Load<RuntimeAnimatorController>("Residents"+HarborAppearance.Keys[preset]);a.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.Play("Idle");
            cameraView=new GameObject("Style portrait camera").AddComponent<Camera>();cameraView.transform.SetParent(stage.transform);cameraView.transform.localPosition=new Vector3(0,1.05f,-3.1f);cameraView.transform.LookAt(stage.transform.position+Vector3.up*.93f);cameraView.fieldOfView=37;cameraView.nearClipPlane=.1f;cameraView.farClipPlane=8;cameraView.cullingMask=1<<11;cameraView.clearFlags=CameraClearFlags.SolidColor;cameraView.backgroundColor=new Color(.76f,.87f,.84f);cameraView.allowHDR=false;
            var light=new GameObject("Portrait softbox").AddComponent<Light>();light.transform.SetParent(stage.transform);light.type=LightType.Directional;light.transform.rotation=Quaternion.Euler(30,-30,0);light.intensity=1.1f;light.cullingMask=1<<11;
            texture=new RenderTexture(420,560,24);texture.antiAliasing=2;texture.Create();cameraView.targetTexture=texture;image.texture=texture;
        }
        void OnDestroy(){if(cameraView)cameraView.targetTexture=null;if(texture){texture.Release();Destroy(texture);}if(stage)Destroy(stage);}
    }
}
