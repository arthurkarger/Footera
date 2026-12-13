using UnityEngine;
using UnityEngine.Rendering;
using N=System.Numerics;

namespace Footera
{
    // One live performer. The scene renders directly under IMGUI without an
    // offscreen colour buffer, post effects, shadow maps or extra audio listener.
    internal sealed class MenuCinema
    {
        readonly MenuMotion reel=new MenuMotion(System.Environment.TickCount);
        readonly Transform stage,ball;
        readonly Transform[] bones;
        readonly SkinnedMeshRenderer player;
        readonly PitchArt art;
        readonly Material fabric,ground;
        readonly Mesh floor;
        readonly Camera view;
        int take;
        static readonly int Subject=Shader.PropertyToID("_Subject"), Leather=Shader.PropertyToID("_Leather"),
            Stand=Shader.PropertyToID("_Stand"), Footprints=Shader.PropertyToID("_Footprints");

        internal static MenuCinema Create(Transform parent,Texture stadium)
        {
            var light=Resources.Load<Shader>("Menu/KitLight");
            var arena=Resources.Load<Shader>("Menu/Arena");
            if(!light || !arena || !stadium || !light.isSupported || !arena.isSupported) return null;
            return new MenuCinema(parent,stadium,light,arena);
        }

        MenuCinema(Transform parent,Texture stadium,Shader light,Shader arena)
        {
            stage=new GameObject("Footera • Abertura").transform;
            stage.SetParent(parent,false);
            fabric=new Material(light);
            ground=new Material(arena){mainTexture=stadium};
            art=new PitchArt(fabric);
            ball=art.Spawn("Bola",art.Ball,stage);
            var actor=new GameObject("Atleta").transform;
            actor.SetParent(stage,false);
            bones=PlayerSkeleton.Create(actor);
            player=actor.gameObject.AddComponent<SkinnedMeshRenderer>();
            player.sharedMaterial=fabric;
            player.bones=bones;
            player.rootBone=bones[0];
            player.quality=SkinQuality.Bone1;
            player.shadowCastingMode=ShadowCastingMode.Off;
            player.receiveShadows=false;
            floor=new Mesh{name="Gramado e arquibancada"};
            // A single far backdrop and a perspective turf plane in one mesh.
            // The vertex shader stretches the last quad to the far clip plane.
            floor.vertices=new[]{new Vector3(-50,0,-50),new Vector3(-50,0,50),
                new Vector3(50,0,50),new Vector3(50,0,-50),new Vector3(-1,-1,1),
                new Vector3(-1,1,1),new Vector3(1,1,1),new Vector3(1,-1,1)};
            floor.uv=new[]{Vector2.zero,Vector2.zero,Vector2.zero,Vector2.zero,
                Vector2.one,Vector2.one,Vector2.one,Vector2.one};
            floor.triangles=new[]{0,1,2,0,2,3,4,5,6,4,6,7};
            floor.UploadMeshData(true);
            var backdrop=art.Spawn("Estádio",floor,stage);
            backdrop.GetComponent<MeshRenderer>().sharedMaterial=ground;
            view=new GameObject("Câmera • Menu").AddComponent<Camera>();
            view.transform.SetParent(stage,false);
            view.allowHDR=false;view.allowMSAA=false;
            view.clearFlags=CameraClearFlags.SolidColor;
            view.backgroundColor=new Color(.018f,.023f,.036f);
            view.nearClipPlane=.08f;view.farClipPlane=85;
            Present();
        }

        internal float Fade => reel.Fade;
        internal void Update(bool home,float dt)
        {
            if(stage.gameObject.activeSelf!=home) stage.gameObject.SetActive(home);
            if(!home) return;
            reel.Advance(dt);
            Present();
        }

        static Vector3 Point(N.Vector3 v) => new Vector3(v.X,v.Y,v.Z);
        static Quaternion Spin(N.Quaternion q) => new Quaternion(q.X,q.Y,q.Z,q.W);

        void Present()
        {
            if(take!=reel.Take)
            {
                take=reel.Take;
                var club=Clubs.At(reel.ClubIndex);
                var old=player.sharedMesh;
                player.sharedMesh=art.BuildKit(reel.Away?club.Away:club.Home,reel.Slot%2,reel.Slot+1);
                player.localBounds=new Bounds(Vector3.zero,Vector3.one*4);
                if(old) art.Release(old);
            }
            bones[0].position=Point(reel.Hip);
            for(int i=0;i<bones.Length;i++) bones[i].rotation=Spin(reel.Rotation[i]);
            ball.SetPositionAndRotation(Point(reel.Ball),Spin(reel.BallRotation));
            var a=bones[5].position;var b=bones[8].position;
            ground.SetVector(Footprints,new Vector4(a.x,a.z,b.x,b.z));
            ground.SetVector(Subject,new Vector4(reel.Hip.X,reel.Hip.Z,reel.Hip.Y,reel.Wide));
            ground.SetVector(Leather,new Vector4(reel.Ball.X,reel.Ball.Z,reel.Ball.Y,0));

            var safe=GlassUI.Safe;
            float aspect=(float)Screen.width/Mathf.Max(1,Screen.height);
            float anchor=(safe.x+safe.width*.74f)/Mathf.Max(1,Screen.width);
            reel.Frame(aspect,anchor,out var eye,out var forward,out float fov);
            view.fieldOfView=fov;
            view.transform.SetPositionAndRotation(Point(eye),Quaternion.LookRotation(Point(forward)));
            ground.SetVector(Stand,new Vector4(.085f*forward.X,.14f*forward.Y,Mathf.Clamp01(1.34f-a.y*3.4f),
                Mathf.Clamp01(1.34f-b.y*3.4f)));
        }

        internal void Dispose()
        {
            stage.gameObject.SetActive(false);
            Object.Destroy(stage.gameObject);
            art.Dispose();
            Object.Destroy(floor);
            Object.Destroy(fabric);
            Object.Destroy(ground);
        }
    }
}
