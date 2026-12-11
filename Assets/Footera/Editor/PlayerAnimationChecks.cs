using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Footera.Editor
{
    internal static class PlayerAnimationChecks
    {
        [MenuItem("Footera/Run animation checks")]
        public static void Run()
        {
            PlayerAnimationAssets.Ensure();
            var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(PlayerAnimationAssets.Asset);
            var tree=controller.layers[0].stateMachine.defaultState.motion as BlendTree;
            if(tree==null || tree.children.Length!=7) throw new InvalidOperationException("Missing directional locomotion clips.");
            var root=new GameObject("Animation check");
            try
            {
                var bones=PlayerSkeleton.Create(root.transform);
                foreach(var child in tree.children)
                {
                    var clip=(AnimationClip)child.motion;
                    foreach(var binding in AnimationUtility.GetCurveBindings(clip))
                        if(root.transform.Find(binding.path)==null) throw new InvalidOperationException("Unknown joint: "+binding.path);
                    if(child.position==Vector2.zero) continue;
                    clip.SampleAnimation(root,0);
                    var thigh=bones[(int)Joint.LeftThigh].localRotation;
                    var knee=bones[(int)Joint.LeftShin].localRotation;
                    clip.SampleAnimation(root,.25f);
                    float hipChange=Quaternion.Angle(thigh,bones[(int)Joint.LeftThigh].localRotation);
                    clip.SampleAnimation(root,.5f);
                    float kneeChange=Quaternion.Angle(knee,bones[(int)Joint.LeftShin].localRotation);
                    if(hipChange<2 || kneeChange<2) throw new InvalidOperationException("Inactive leg channel in "+clip.name);
                    clip.SampleAnimation(root,1);
                    if(Quaternion.Angle(thigh,bones[(int)Joint.LeftThigh].localRotation)>.1f)
                        throw new InvalidOperationException("Non-looping stride in "+clip.name);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
