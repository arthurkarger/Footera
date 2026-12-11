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
            pending.Sprint=input.Sprint; pending.Protect=input.Protect;
            if(input.Shoot) { pending.ShotPower=input.ShotPower; pending.LowShot=input.LowShot; }
            pending.Pass|=input.Pass; pending.Shoot|=input.Shoot;
            pending.Tackle|=input.Tackle; pending.Switch|=input.Switch;
            accumulated+=Mathf.Min(Time.deltaTime,.1f);
            while(accumulated>=Tick)
            {
                match.Step(Tick,pending);
                pending=new Commands {Move=input.Move,Sprint=input.Sprint,Protect=input.Protect};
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
                var rotation=Quaternion.LookRotation(World(p.Facing));
                bodies[i].SetPositionAndRotation(World(p.Position),dt>0?Quaternion.Slerp(bodies[i].rotation,rotation,1-Mathf.Exp(-24*dt)):rotation);
                float speed=match.State==Phase.Playing?p.Velocity.Length():0;
                strides[i]+=speed*dt*3.8f;
                float angle=Mathf.Sin(strides[i])*Mathf.Min(speed*5,52);
                float pose=p.KickPose>0?Mathf.Sin((1-p.KickPose/.28f)*Mathf.PI)*72:p.ReceivePose>0?Mathf.Sin(p.ReceivePose/.23f*Mathf.PI)*53:p.TacklePose>0?Mathf.Sin(p.TacklePose/.26f*Mathf.PI)*60:0;
                legs[i,0].localRotation=Quaternion.Euler(Mathf.Lerp(angle,-pose,Mathf.Clamp01(pose/24)),0,0);
                legs[i,1].localRotation=Quaternion.Euler(-angle*(1-Mathf.Clamp01(pose/80)),0,0);
            }
            var ballTarget=World(match.Ball,match.Height);
            var delta=ballTarget-ball.position;
            if(delta.sqrMagnitude<16 && delta.sqrMagnitude>.000001f)
                ball.Rotate(Vector3.Cross(Vector3.up,delta.normalized),delta.magnitude/MatchModel.BallRadius*Mathf.Rad2Deg,Space.World);
            ball.position=ballTarget;
            shadow.position=World(match.Ball);
            marker.position=bodies[match.Selected].position;
            var target=World(match.Ball)*.80f+bodies[match.Selected].position*.20f;
            target+=World(MatchModel.Limit(match.BallVelocity*.10f,2.8f));
            target.x=Mathf.Clamp(target.x,-47,47);
            target.z=Mathf.Clamp(target.z,-30,30);
            focus=Vector3.SmoothDamp(focus,target,ref followSpeed,.17f,110,dt);
            float zoom=1+Mathf.Clamp01(match.BallVelocity.Length()/34f)*.12f;
            broadcast.fieldOfView=Mathf.Lerp(broadcast.fieldOfView,37*zoom,1-Mathf.Exp(-4*dt));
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
