using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace Footera
{
    public sealed class MatchDirector : MonoBehaviour
    {
        [SerializeField] Shader kitShader = null;
        readonly MatchControls controls=new MatchControls();
        readonly Transform[] bodies=new Transform[22];
        readonly Transform[,] legs=new Transform[22,2];
        readonly float[] strides=new float[22];
        MatchModel match;
        PitchArt art;
        Material material;
        Camera broadcast;
        Transform ball, marker, shadow;
        Vector3 focus, followSpeed;
        float accumulated;
        Commands pending;
        const float Tick=1f/60f;

        void Awake()
        {
            match=new MatchModel();
            material=new Material(kitShader) {name="Footera · campo e uniformes"};
            art=new PitchArt(material,transform);
            for(int i=0;i<bodies.Length;i++)
            {
                var p=match.Players[i];
                var kit=art.Kits[p.Team+(p.Slot==0?2:0)];
                bodies[i]=art.Spawn((p.Team==0?"Azul ":"Coral ")+(p.Slot+1),kit,transform);
                for(int j=0;j<2;j++)
                {
                    var leg=art.Spawn("Perna",art.Leg,bodies[i]);
                    leg.localPosition=new Vector3(j==0?-.16f:.16f,.6f,0);
                    legs[i,j]=leg;
                }
            }
            ball=art.Spawn("Bola",art.Ball,transform);
            shadow=art.Spawn("Sombra da bola",art.Shadow,transform);
            marker=art.Spawn("Jogador selecionado",art.Marker,transform);
            broadcast=new GameObject("Câmera de transmissão").AddComponent<Camera>();
            broadcast.transform.SetParent(transform,false);
            broadcast.tag="MainCamera";
            broadcast.clearFlags=CameraClearFlags.SolidColor;
            broadcast.backgroundColor=new Color(.12f,.22f,.23f);
            broadcast.fieldOfView=37;
            broadcast.farClipPlane=170;
            Present(0);
        }

        void Update()
        {
            var input=controls.Read(match,out bool replay);
            if(replay && match.State==Phase.Finished)
            {
                match.NewMatch();
                focus=followSpeed=Vector3.zero;
            }
            pending.Move=input.Move;
            pending.Pass|=input.Pass; pending.Shoot|=input.Shoot;
            pending.Tackle|=input.Tackle; pending.Switch|=input.Switch;
            accumulated+=Mathf.Min(Time.deltaTime,.1f);
            while(accumulated>=Tick)
            {
                match.Step(Tick,pending);
                pending=new Commands {Move=input.Move};
                accumulated-=Tick;
            }
            Present(Time.deltaTime);
        }

        static Vector3 World(V2 p,float y=0) => new Vector3(p.X,y,p.Y);

        void Present(float dt)
        {
            for(int i=0;i<bodies.Length;i++)
            {
                var p=match.Players[i];
                bodies[i].SetPositionAndRotation(World(p.Position),Quaternion.LookRotation(World(p.Facing)));
                float speed=match.State==Phase.Playing?p.Velocity.Length():0;
                strides[i]+=speed*dt*2.2f;
                float angle=Mathf.Sin(strides[i])*Mathf.Min(speed*4,32);
                legs[i,0].localRotation=Quaternion.Euler(angle,0,0);
                legs[i,1].localRotation=Quaternion.Euler(-angle,0,0);
            }
            ball.position=World(match.Ball,match.Height);
            shadow.position=World(match.Ball);
            marker.position=bodies[match.Selected].position;
            var target=World(match.Ball)*.84f+bodies[match.Selected].position*.16f;
            target.x=Mathf.Clamp(target.x,-47,47);
            target.z=Mathf.Clamp(target.z,-30,30);
            focus=Vector3.SmoothDamp(focus,target,ref followSpeed,.17f,110,dt);
            broadcast.transform.position=focus+new Vector3(0,25,-29);
            broadcast.transform.LookAt(focus);
        }

        void OnGUI() { if(match!=null) controls.Draw(match); }
        void OnDestroy()
        {
            controls.Dispose();
            art?.Dispose();
            if(material!=null) Destroy(material);
        }
    }
}
