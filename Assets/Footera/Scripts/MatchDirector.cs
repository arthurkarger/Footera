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
        Vector3 focus, followSpeed, cameraOffset;
        const float BroadcastFov=34f;
        static readonly Vector3 BroadcastOffset=new Vector3(0,19,-25);
        static readonly Vector3 CornerOffset=new Vector3(0,25,-29);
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
            broadcast.fieldOfView=BroadcastFov;
            broadcast.farClipPlane=170;
            cameraOffset=BroadcastOffset;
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
                        cameraOffset=BroadcastOffset;
                        broadcast.fieldOfView=BroadcastFov;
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
            // Tele-broadcast framing: stable side view, close to play, with space ahead.
            // Use interpolated positions so the camera follows the same motion the player sees.
            var groundBall=new Vector3(ballTarget.x,0,ballTarget.z);
            var selected=players[match.Selected].Root.position;
            selected.y=0;
            var target=groundBall+Vector3.ClampMagnitude((selected-groundBall)*.23f,3f);
            var lead=World(match.BallVelocity);
            lead.z*=.55f;
            target+=Vector3.ClampMagnitude(lead*.15f,3.5f);
            float longPass=0;
            if(match.Owner<0 && match.IntendedReceiver>=0)
            {
                var destination=World(match.ReceivePoint);
                var remaining=destination-groundBall;
                longPass=Mathf.SmoothStep(0,1,Mathf.InverseLerp(12,32,remaining.magnitude));
                target+=Vector3.ClampMagnitude(remaining*.17f,4.5f)*longPass;
            }
            // Give aerial play extra headroom, without zooming out for every fast shot.
            float aerial=Mathf.InverseLerp(1.2f,4.5f,ballTarget.y);
            target.y=.55f*aerial;
            if(match.CornerReady)
            {
                var area=new Vector3(Mathf.Sign(match.Ball.X)*43,0,0);
                target=Vector3.Lerp(groundBall,area,.51f);
            }
            float cinematic=0;
            if(celebrating && match.CelebratingPlayer>=0)
            {
                cinematic=Mathf.SmoothStep(0,1,Mathf.Clamp01((match.CelebrationElapsed-.55f)/.72f));
                target=Vector3.Lerp(World(match.Ball,match.Height*.45f),players[match.CelebratingPlayer].Root.position+Vector3.up*.8f,cinematic);
            }
            target.x=Mathf.Clamp(target.x,Mathf.Lerp(-47,-53,cinematic),Mathf.Lerp(47,53,cinematic));
            target.z=Mathf.Clamp(target.z,-32,32);
            // Smooth pan and zoom independently. Keep the gameplay camera side fixed.
            float smoothTime=celebrating?.22f:match.CornerReady?.26f:.15f;
            if(dt<=0) { focus=target; followSpeed=Vector3.zero; }
            else focus=Vector3.SmoothDamp(focus,target,ref followSpeed,smoothTime,110,dt);
            float playFov=BroadcastFov+Mathf.Max(4f*longPass,2f*aerial);
            float desiredFov=Mathf.Lerp(match.CornerReady?56f:playFov,30f,cinematic);
            var desiredOffset=Vector3.Lerp(match.CornerReady?CornerOffset:BroadcastOffset,new Vector3(0,8,-12),cinematic);
            float blend=dt<=0?1:1-Mathf.Exp(-5*dt);
            broadcast.fieldOfView=Mathf.Lerp(broadcast.fieldOfView,desiredFov,blend);
            cameraOffset=Vector3.Lerp(cameraOffset,desiredOffset,blend);
            broadcast.transform.position=focus+cameraOffset;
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
