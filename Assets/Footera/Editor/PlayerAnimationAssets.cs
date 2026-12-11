using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Footera.Editor
{
    // Bake ordinary, editable Unity clips into one controller shared by both teams.
    internal static class PlayerAnimationAssets
    {
        const string Folder="Assets/Footera/Resources";
        public const string Asset=Folder+"/PlayerMotion.controller";
        public static void Ensure()
        {
            if(AssetDatabase.LoadAssetAtPath<AnimatorController>(Asset)!=null) return;
            if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Footera","Resources");
            var controller=AnimatorController.CreateAnimatorControllerAtPath(Asset);
            controller.AddParameter("Side",AnimatorControllerParameterType.Float);
            controller.AddParameter("Forward",AnimatorControllerParameterType.Float);
            controller.AddParameter("Stride",AnimatorControllerParameterType.Float);
            var tree=new BlendTree {name="Directional locomotion",blendType=BlendTreeType.FreeformDirectional2D,
                blendParameter="Side",blendParameterY="Forward"};
            AssetDatabase.AddObjectToAsset(tree,controller);
            Add(tree,controller,"Idle",0,0);
            foreach(float speed in new[]{2.4f,6.2f,9.6f})
                Add(tree,controller,speed<3?"Walk":speed<8?"Run":"Sprint",0,speed);
            Add(tree,controller,"Backpedal",0,-6);
            Add(tree,controller,"Shuffle left",-5,0);
            Add(tree,controller,"Shuffle right",5,0);
            var machine=controller.layers[0].stateMachine;
            var state=machine.AddState("Locomotion");
            state.motion=tree;
            state.timeParameter="Stride";
            state.timeParameterActive=true;
            machine.defaultState=state;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        static void Add(BlendTree tree,AnimatorController controller,string name,float lateral,float forward)
        {
            var clip=new AnimationClip {name=name,frameRate=30};
            var settings=AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime=true;
            AnimationUtility.SetAnimationClipSettings(clip,settings);
            for(int bone=0;bone<PlayerSkeleton.Count;bone++)
            {
                var keys=new AnimationCurve[4];
                for(int j=0;j<4;j++) keys[j]=new AnimationCurve();
                for(int k=0;k<=16;k++)
                {
                    float phase=k*Mathf.PI/8;
                    var angles=LocomotionCurves.Pose((Joint)bone,phase,lateral,forward);
                    var q=Quaternion.Euler(angles.X,angles.Y,angles.Z);
                    for(int j=0;j<4;j++) keys[j].AddKey(k/16f,q[j]);
                }
                string path=PlayerSkeleton.Path(bone);
                for(int j=0;j<4;j++)
                    AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve(path,typeof(Transform),
                        "m_LocalRotation."+"xyzw"[j]),keys[j]);
            }
            clip.EnsureQuaternionContinuity();
            AssetDatabase.AddObjectToAsset(clip,controller);
            tree.AddChild(clip,new Vector2(lateral,forward));
        }

    }
}
