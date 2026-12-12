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
            ConfigureAppIcon();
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

        static void ConfigureAppIcon()
        {
            const string iconPath = Root + "/Branding/FooteraIcon.png";
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath);
            if (icon == null)
                throw new FileNotFoundException("Footera application icon missing", iconPath);

            // Default and Windows executable icons.
            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { icon });
            var sizes = PlayerSettings.GetIconSizesForTargetGroup(BuildTargetGroup.Standalone);
            var standalone = new Texture2D[sizes.Length];
            for (int i = 0; i < standalone.Length; i++) standalone[i] = icon;
            if (standalone.Length > 0)
                PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Standalone, standalone);

#if UNITY_ANDROID
            var target = UnityEditor.Build.NamedBuildTarget.Android;
            foreach (var kind in new[] { UnityEditor.Android.AndroidPlatformIconKind.Legacy,
                                         UnityEditor.Android.AndroidPlatformIconKind.Round })
            {
                var slots = PlayerSettings.GetPlatformIcons(target, kind);
                foreach (var slot in slots) slot.SetTextures(icon);
                PlayerSettings.SetPlatformIcons(target, kind, slots);
            }

            // Keep the entire silhouette inside the adaptive launcher mask's safe area.
            const string bgPath = Root + "/Settings/FooteraIconBackground.png";
            const string fgPath = Root + "/Settings/FooteraIconForeground.png";
            const int size = 512;
            const int inset = 86;
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(source, File.ReadAllBytes(iconPath)))
                throw new InvalidOperationException("Cannot decode Footera icon");
            var background = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var foreground = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var black = new Color32(0, 0, 0, 255);
            var bgPixels = new Color32[size * size];
            var fgPixels = new Color32[size * size];
            int inner = size - 2 * inset;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int index = y * size + x;
                bgPixels[index] = black;
                if (x >= inset && x < size - inset && y >= inset && y < size - inset)
                {
                    float u = (x - inset + 0.5f) / inner;
                    float v = (y - inset + 0.5f) / inner;
                    float alpha = source.GetPixelBilinear(u, v).r;
                    fgPixels[index] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255));
                }
                else fgPixels[index] = new Color32(255, 255, 255, 0);
            }
            background.SetPixels32(bgPixels);
            foreground.SetPixels32(fgPixels);
            background.Apply();
            foreground.Apply();
            File.WriteAllBytes(bgPath, background.EncodeToPNG());
            File.WriteAllBytes(fgPath, foreground.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(source);
            UnityEngine.Object.DestroyImmediate(background);
            UnityEngine.Object.DestroyImmediate(foreground);
            AssetDatabase.ImportAsset(bgPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(fgPath, ImportAssetOptions.ForceSynchronousImport);
            var bg = AssetDatabase.LoadAssetAtPath<Texture2D>(bgPath);
            var fg = AssetDatabase.LoadAssetAtPath<Texture2D>(fgPath);
            var adaptiveKind = UnityEditor.Android.AndroidPlatformIconKind.Adaptive;
            var adaptive = PlayerSettings.GetPlatformIcons(target, adaptiveKind);
            foreach (var slot in adaptive)
            {
                var layers = new Texture2D[slot.maxLayerCount];
                if (layers.Length > 0) layers[0] = bg;
                for (int i = 1; i < layers.Length; i++) layers[i] = fg;
                slot.SetTextures(layers);
            }
            PlayerSettings.SetPlatformIcons(target, adaptiveKind, adaptive);
#endif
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
