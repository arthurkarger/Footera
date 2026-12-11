using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Footera.Editor
{
    public static class ProjectSetup
    {
        const string Root = "Assets/Footera";
        const string ScenePath = Root + "/Scenes/Training.unity";
        const string PipelinePath = Root + "/Settings/MobileURP.asset";

        [MenuItem("Footera/Initialize project")]
        public static void Initialize()
        {
            foreach (var folder in new[] {"Scenes", "Settings", "Materials"})
                Directory.CreateDirectory(Root + "/" + folder);
            AssetDatabase.Refresh();
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, Root + "/Settings/MobileRenderer.asset");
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
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.footera.game");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel23;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            EditorUserBuildSettings.buildAppBundle = false;
            if (!File.Exists(ScenePath))
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var grass = MaterialFor("Grass", new Color(.18f,.47f,.22f));
                var white = MaterialFor("White", Color.white);
                var home = MaterialFor("Home", new Color(.12f,.35f,.85f));
                var away = MaterialFor("Away", new Color(.85f,.18f,.15f));
                Block("Pitch", new Vector3(0,-.15f,0), new Vector3(105,.3f,68), grass);
                Line("Halfway", 0, 0, .12f, 68, white);
                foreach (float x in new[] {-52.5f,52.5f})
                {
                    Line("Goal line",x,0,.12f,68,white);
                    Block("Goal crossbar",new Vector3(x,2.44f,0),new Vector3(.12f,.12f,7.32f),white);
                    foreach(float z in new[] {-3.66f,3.66f})
                        Block("Goal post",new Vector3(x,1.22f,z),new Vector3(.12f,2.44f,.12f),white);
                }
                foreach (float z in new[] {-34f,34f}) Line("Touchline",0,z,105,.12f,white);
                for (int side=0;side<2;side++)
                {
                    int sign = side==0 ? -1 : 1;
                    for(int i=0;i<11;i++)
                    {
                        float x = i==0 ? 49 : i<=4 ? 32 : i<=8 ? 15 : 5;
                        float z = i==0 ? 0 : i<=4 ? (i-2.5f)*12 : i<=8 ? (i-6.5f)*12 : (i-9.5f)*16;
                        var p=GameObject.CreatePrimitive(PrimitiveType.Capsule);
                        p.name=(side==0?"Home ":"Away ")+(i+1);
                        p.transform.position=new Vector3(sign*x,.9f,z);
                        p.transform.localScale=new Vector3(.65f,.9f,.65f);
                        p.GetComponent<Renderer>().sharedMaterial=side==0?home:away;
                    }
                }
                var ball=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name="Ball";
                ball.transform.position=new Vector3(0,.11f,0);
                ball.transform.localScale=Vector3.one*.22f;
                ball.GetComponent<Renderer>().sharedMaterial=white;
                var light=new GameObject("Sun").AddComponent<Light>();
                light.type=LightType.Directional;
                light.intensity=1.1f;
                light.shadows=LightShadows.None;
                light.transform.rotation=Quaternion.Euler(50,-30,0);
                var camera=new GameObject("Broadcast Camera").AddComponent<Camera>();
                camera.tag="MainCamera";
                camera.gameObject.AddComponent<AudioListener>();
                camera.transform.position=new Vector3(0,49,-45);
                camera.transform.LookAt(Vector3.zero);
                camera.orthographic=true;
                camera.orthographicSize=34;
                camera.farClipPlane=200;
                EditorSceneManager.SaveScene(scene,ScenePath);
            }
            if (Array.FindIndex(EditorBuildSettings.scenes,s=>s.path==ScenePath)<0)
            {
                var scenes=new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
                scenes.Add(new EditorBuildSettingsScene(ScenePath,true));
                EditorBuildSettings.scenes=scenes.ToArray();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Footera initialized.");
        }

        static Material MaterialFor(string name, Color color)
        {
            var path=Root+"/Materials/"+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material!=null)return material;
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(shader==null)throw new InvalidOperationException("URP shader unavailable.");
            material=new Material(shader);
            material.color=color;
            AssetDatabase.CreateAsset(material,path);
            return material;
        }
        static void Block(string name, Vector3 position, Vector3 size, Material mat)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name=name;
            go.transform.position=position;
            go.transform.localScale=size;
            go.GetComponent<Renderer>().sharedMaterial=mat;
        }
        static void Line(string name,float x,float z,float sx,float sz,Material mat)
        {
            Block(name,new Vector3(x,.005f,z),new Vector3(sx,.01f,sz),mat);
        }

        public static void Build()
        {
            Initialize();
            var args=Environment.GetCommandLineArgs();
            var i=Array.IndexOf(args,"-customBuildPath");
            var target=EditorUserBuildSettings.activeBuildTarget;
            if(target!=BuildTarget.Android && target!=BuildTarget.StandaloneWindows64)
                throw new InvalidOperationException("Unsupported target: "+target);
            string path=i>=0 && i+1<args.Length?args[i+1]:
                (target==BuildTarget.Android?"build/Android/Footera.apk":"build/StandaloneWindows64/Footera.exe");
            if(target==BuildTarget.Android && !path.EndsWith(".apk",StringComparison.OrdinalIgnoreCase)) path=Path.Combine(path,"Footera.apk");
            if(target==BuildTarget.StandaloneWindows64 && !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) path=Path.Combine(path,"Footera.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes,s=>s.enabled),s=>s.path),
                locationPathName=path,target=target,options=BuildOptions.None});
            if(result.summary.result!=BuildResult.Succeeded)
                throw new InvalidOperationException("Build failed: "+result.summary.result);
        }
    }
}
