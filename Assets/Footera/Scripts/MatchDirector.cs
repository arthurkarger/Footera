using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace Footera
{
    public sealed class MatchDirector : MonoBehaviour
    {
        [SerializeField] Shader kitShader = null;
        readonly MatchControls controls=new MatchControls();
        readonly PlayerAnimator[] players=new PlayerAnimator[22];
        MatchModel match;
        StadiumAudio audio;
        PitchArt art;
        Material material;
        Camera broadcast;
        Transform ball, marker, shadow;
        Vector3 focus, followSpeed;
        float accumulated;
        readonly V2[] previousPositions=new V2[22];
        V2 previousBall;
        float previousHeight;
        Phase previousState;
        Commands pending;
        const float Tick=1f/60f;

        void Awake()
        {
            match=new MatchModel();
            material=new Material(kitShader) {name="Footera · campo e uniformes"};
            art=new PitchArt(material,transform);
            var controller=Resources.Load<RuntimeAnimatorController>("PlayerMotion");
            if(!controller) throw new System.InvalidOperationException("Player animation controller missing. Run Footera > Initialize project.");
            for(int i=0;i<players.Length;i++)
            {
                var p=match.Players[i];
                var kit=art.Kits[p.Team+(p.Slot==0?2:0)];
                players[i]=new PlayerAnimator((p.Team==0?"Azul ":"Coral ")+(p.Slot+1),transform,kit,material,controller,i);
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
            if(!FindAnyObjectByType<AudioListener>()) broadcast.gameObject.AddComponent<AudioListener>();
            audio=new StadiumAudio(transform,match);
            Capture();
            Present(0);
        }

        void Update()
        {
            var input=controls.Read(match,out bool replay);
            if(replay && match.State==Phase.Finished)
            {
                match.NewMatch();
                audio.Reset(match);
                focus=followSpeed=Vector3.zero;
                pending=new Commands();
                Capture();
            }
            pending.Move=input.Move;
            pending.Sprint=input.Sprint; pending.Protect=input.Protect; pending.Pressure=input.Pressure;
            if(input.Pass || input.Through || input.Lob || input.Shoot)
            {
                pending.Pass=input.Pass; pending.Through=input.Through;
                pending.Lob=input.Lob; pending.Shoot=input.Shoot;
            }
            if(input.Shoot || input.Lob) { pending.ShotPower=input.ShotPower; pending.LowShot=input.LowShot; pending.Finesse=input.Finesse; pending.Chip=input.Chip; }
            pending.Tackle|=input.Tackle; pending.Switch|=input.Switch;
            accumulated+=Mathf.Min(Time.deltaTime,.1f);
            while(accumulated>=Tick)
            {
                Capture();
                match.Step(Tick,previousState==Phase.Playing?pending:new Commands());
                audio.Observe(match,Tick);
                if(previousState!=match.State && match.State==Phase.Restart)
                {
                    if(previousState==Phase.Celebrating)
                    {
                        focus=World(match.Ball);
                        followSpeed=Vector3.zero;
                        broadcast.fieldOfView=37;
                    }
                    Capture();
                }
                pending=new Commands {Move=input.Move,Sprint=input.Sprint,Protect=input.Protect,Pressure=input.Pressure};
                accumulated-=Tick;
            }
            art.UpdateNets(match,Time.deltaTime);
            Present(Time.deltaTime);
            audio.UpdateMix(match,Time.unscaledDeltaTime);
        }

        void Capture()
        {
            for(int i=0;i<22;i++) previousPositions[i]=match.Players[i].Position;
            previousBall=match.Ball; previousHeight=match.Height; previousState=match.State;
        }

        static Vector3 World(V2 p,float y=0) => new Vector3(p.X,y,p.Y);

        void Present(float dt)
        {
            float alpha=dt<=0?1:Mathf.Clamp01(accumulated/Tick);
            var ballTarget=World(V2.Lerp(previousBall,match.Ball,alpha),Mathf.Lerp(previousHeight,match.Height,alpha));
            for(int i=0;i<players.Length;i++)
            {
                var position=World(V2.Lerp(previousPositions[i],match.Players[i].Position,alpha));
                players[i].Sample(match,i,position,ballTarget,broadcast.transform.position,dt);
            }
            var delta=ballTarget-ball.position;
            if(delta.sqrMagnitude<16 && delta.sqrMagnitude>.000001f)
                ball.Rotate(Vector3.Cross(Vector3.up,delta.normalized),delta.magnitude/MatchModel.BallRadius*Mathf.Rad2Deg,Space.World);
            ball.position=ballTarget;
            shadow.position=new Vector3(ballTarget.x,0,ballTarget.z);
            bool celebrating=match.State==Phase.Celebrating;
            marker.gameObject.SetActive(!celebrating);
            marker.position=players[match.Selected].Root.position;
            var target=World(match.Ball)*.80f+players[match.Selected].Root.position*.20f;
            target+=World(MatchModel.Limit(match.BallVelocity*.10f,2.8f));
            if(match.CornerReady)
            {
                var area=new Vector3(Mathf.Sign(match.Ball.X)*43,0,0);
                target=Vector3.Lerp(World(match.Ball),area,.51f);
            }
            float cinematic=0;
            if(celebrating && match.CelebratingPlayer>=0)
            {
                cinematic=Mathf.SmoothStep(0,1,Mathf.Clamp01((match.CelebrationElapsed-.55f)/.72f));
                target=Vector3.Lerp(World(match.Ball,match.Height*.45f),players[match.CelebratingPlayer].Root.position+Vector3.up*.8f,cinematic);
            }
            target.x=Mathf.Clamp(target.x,Mathf.Lerp(-47,-53,cinematic),Mathf.Lerp(47,53,cinematic));
            target.z=Mathf.Clamp(target.z,-32,32);
            focus=Vector3.SmoothDamp(focus,target,ref followSpeed,celebrating?.22f:.17f,110,dt);
            float zoom=match.CornerReady?1.58f:1+Mathf.Clamp01(match.BallVelocity.Length()/34f)*.12f;
            broadcast.fieldOfView=Mathf.Lerp(broadcast.fieldOfView,Mathf.Lerp(37*zoom,30,cinematic),1-Mathf.Exp(-4*dt));
            broadcast.transform.position=focus+Vector3.Lerp(new Vector3(0,25,-29),new Vector3(0,8,-12),cinematic);
            broadcast.transform.LookAt(focus);
        }

        void OnGUI() { if(match!=null) controls.Draw(match); }
        void OnDestroy()
        {
            audio?.Dispose();
            controls.Dispose();
            foreach(var player in players) player?.Dispose();
            art?.Dispose();
            if(material!=null) Destroy(material);
        }
    }
}
