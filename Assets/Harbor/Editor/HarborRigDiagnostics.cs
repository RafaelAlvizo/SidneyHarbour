using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
public static class HarborRigDiagnostics
{
    public static void Run()
    {
        string ap="Assets/Harbor/City/Animations/Residents.fbx";var importer=(ModelImporter)AssetImporter.GetAtPath(ap);var lines=new List<string>();
        foreach(int mode in new[]{0,1,2,3})
        {
            importer.motionNodeName=mode%2==0?"":"Armature/root";
            var clips=importer.defaultClipAnimations;
            foreach(var c in clips){c.loopTime=true;c.loopPose=true;c.lockRootHeightY=mode<2;c.lockRootPositionXZ=mode<2;c.lockRootRotation=mode<2;c.keepOriginalPositionY=mode>=2;c.heightFromFeet=mode<2;c.keepOriginalPositionXZ=false;c.keepOriginalOrientation=false;}
            importer.clipAnimations=clips;importer.SaveAndReimport();
            var clip=AssetDatabase.LoadAllAssetsAtPath(ap).OfType<AnimationClip>().First(c=>c.name=="Armature|Idle_Loop");
            foreach(string path in new[]{"Assets/Harbor/Resources/Characters/ResidentFemale.fbx","Assets/Harbor/Reference/Characters/OriginalFemale.fbx",ap})
            {
                var o=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));var anim=o.GetComponent<Animator>();
                var control=new AnimatorOverrideController(Resources.Load<RuntimeAnimatorController>("Residents"));control["Armature|Idle_Loop"]=clip;anim.runtimeAnimatorController=control;anim.applyRootMotion=false;anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;anim.Rebind();
                var h=anim.GetBoneTransform(HumanBodyBones.Head);var f=anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                string rest="restHead="+h.position+" restFoot="+f.position+" objectRot="+o.transform.eulerAngles;
                anim.Play("Idle",0,0);anim.Update(.2f);
                lines.Add("MODE "+mode+" "+path+" "+rest+" animatedHead="+h.position+" animatedFoot="+f.position+" bodyRotation="+anim.bodyRotation.eulerAngles);
                UnityEngine.Object.DestroyImmediate(o);UnityEngine.Object.DestroyImmediate(control);
            }
        }
        File.WriteAllLines("Reports/rig-import-experiment.txt",lines);
    }
}
