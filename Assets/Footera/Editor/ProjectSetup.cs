using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Footera.Editor
{
    public static class ProjectSetup
    {
        const string Root = "Assets/Footera";
        const string ScenePath = Root + "/Scenes/Match.unity";
        const string PipelinePath = Root + "/Settings/MobileURP.asset";

        [InitializeOnLoadMethod]
        static void OnImport()
        {
            if (!Application.isBatchMode)
                EditorApplication.delayCall += () =>
                {
                    PlayerAnimationAssets.Ensure();
                    if (GraphicsSettings.defaultRenderPipeline == null && !EditorApplication.isPlayingOrWillChangePlaymode)
                        Initialize();
                };
        }

        [MenuItem("Footera/Initialize project")]
        public static void Initialize()
        {
            PlayerAnimationAssets.Ensure();
            if (!AssetDatabase.IsValidFolder(Root + "/Settings"))
                AssetDatabase.CreateFolder(Root, "Settings");
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var rendererPath = Root + "/Settings/MobileRenderer.asset";
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
                if (renderer == null)
                {
                    renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                    AssetDatabase.CreateAsset(renderer, rendererPath);
                }
                if (ResourceReloader.ReloadAllNullIn(renderer, "Packages/com.unity.render-pipelines.universal"))
                    EditorUtility.SetDirty(renderer);
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.renderScale = 1f;
                pipeline.msaaSampleCount = 1;
                pipeline.shadowDistance = 35f;
                pipeline.supportsHDR = false;
                pipeline.useSRPBatcher = true;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            QualitySettings.vSyncCount = 0;
            PlayerSettings.companyName = "Footera";
            PlayerSettings.productName = "Footera";
            PlayerSettings.bundleVersion = "0.2.1";
            PlayerSettings.Android.bundleVersionCode = 3;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.footera.game");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel23;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            EditorUserBuildSettings.buildAppBundle = false;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                throw new FileNotFoundException("Match scene missing", ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("Footera initialized.");
        }

        public static void Build()
        {
            PlayerAnimationChecks.Run();
            GameplayChecks.Run();
            Initialize();
            var args=Environment.GetCommandLineArgs();
            var i=Array.IndexOf(args,"-customBuildPath");
            var target=EditorUserBuildSettings.activeBuildTarget;
            if(target!=BuildTarget.Android && target!=BuildTarget.StandaloneWindows64)
                throw new InvalidOperationException("Unsupported target: "+target);
            string path=i>=0 && i+1<args.Length?args[i+1]:
                (target==BuildTarget.Android?"build/Android/Footera.apk":"build/StandaloneWindows64/Footera.exe");
            if(target==BuildTarget.Android)
            {
                // CI supplies a monotonically increasing UTC-minute build code.
                // Equal codes on retries are acceptable to Android; never lower the installed code.
                int versionIndex=Array.IndexOf(args,"-footeraVersionCode");
                if(versionIndex>=0)
                {
                    if(versionIndex+1>=args.Length || !int.TryParse(args[versionIndex+1],out int code) ||
                        code<3 || code>2100000000)
                        throw new InvalidOperationException("Invalid Footera Android version code.");
                    PlayerSettings.Android.bundleVersionCode=code;
                }
            }
            if(target==BuildTarget.Android && !path.EndsWith(".apk",StringComparison.OrdinalIgnoreCase)) path=Path.Combine(path,"Footera.apk");
            if(target==BuildTarget.StandaloneWindows64 && !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) path=Path.Combine(path,"Footera.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[] { ScenePath },
                locationPathName=path,target=target,options=BuildOptions.None});
            if(result.summary.result!=BuildResult.Succeeded)
                throw new InvalidOperationException("Build failed: "+result.summary.result);
        }
    }
}
