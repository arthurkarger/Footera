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
        Transform ball, marker, shadow, yellow, red;
        PlayerAnimator official;
        float setView;
        Vector3 kickTarget, kickOffset;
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

        MainMenu menu;
        MenuCinema cinema;
        MenuSoundtrack soundtrack;
        GameObject menuEar;
        readonly PauseFrame pause=new PauseFrame();

        void Awake()
        {
            menu = new MainMenu();
            menu.PrepareBackdrop();
            cinema=MenuCinema.Create(transform,menu.Stadium);
            menu.Live=cinema!=null;
            if(!FindAnyObjectByType<AudioListener>())
            {
                menuEar=new GameObject("Menu Audio Listener");
                menuEar.transform.SetParent(transform,false);
                menuEar.AddComponent<AudioListener>();
            }
            soundtrack=MenuSoundtrack.Ensure();
            soundtrack.SetMenu(true);
        }

        void BeginMatch()
        {
            cinema?.Dispose();
            cinema=null;
            menu.Live=false;
            soundtrack?.SetMenu(false);
            if(menuEar) menuEar.SetActive(false);
            menu.ReleaseBackdrop();
            if(Application.isMobilePlatform) Input.multiTouchEnabled=true;
            match=new MatchModel(menu.ClubAt(0),menu.ClubAt(1),unchecked((uint)System.Environment.TickCount));
            material=new Material(kitShader) {name="Footera · campo e uniformes"};
            art=new PitchArt(material,transform,menu);
            var controller=Resources.Load<RuntimeAnimatorController>("PlayerMotion");
            if(!controller) throw new System.InvalidOperationException("Player animation controller missing. Run Footera > Initialize project.");
            for(int i=0;i<players.Length;i++)
            {
                var p=match.Players[i];
                var kit=art.Kits[p.Team+(p.Slot==0?2:0)];
                players[i]=new PlayerAnimator(menu.Team(p.Team)+" "+(p.Slot+1),transform,kit,material,controller,i);
            }
            official=new PlayerAnimator("Árbitro",transform,art.Kits[4],material,controller,22);
            yellow=art.Spawn("Amarelo",art.Yellow,official.CardHand);
            red=art.Spawn("Vermelho",art.Red,official.CardHand);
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

        static bool PausePressed()
        {
            if(Input.GetKeyDown(KeyCode.Escape)) return true;
            var hit=GlassUI.PauseArea;
            for(int i=0;i<Input.touchCount;i++)
            {
                var t=Input.GetTouch(i);
                if(t.phase==TouchPhase.Began && hit.Contains(new Vector2(t.position.x,Screen.height-t.position.y)))
                    return true;
            }
            var mouse=Input.mousePosition;
            return Input.GetMouseButtonDown(0) && hit.Contains(new Vector2(mouse.x,Screen.height-mouse.y));
        }

        void OpenMenu()
        {
            pending=default;
            controls.Cancel();
            menu.OpenReport(match);
            pause.Freeze(broadcast,!menu.Finished);
        }

        void CloseMenu(bool restart)
        {
            pause.Restore();
            menu.CloseReport();
            if(!restart) return;
            match=new MatchModel(menu.ClubAt(0),menu.ClubAt(1),unchecked((uint)System.Environment.TickCount));
            audio.Reset(match);
            accumulated=setView=0;
            focus=followSpeed=Vector3.zero;
            cameraOffset=BroadcastOffset;
            broadcast.fieldOfView=BroadcastFov;
            Capture();
            Present(0);
        }

        void OnApplicationPause(bool paused)
        {
            if(paused && match!=null && !menu.InMatch) OpenMenu();
        }

        void Update()
        {
            if(match==null || menu.InMatch)
            {
                if(menu.InMatch) pause.FinishCapture();
                if(Input.GetKeyDown(KeyCode.Escape)) menu.Back();
                if(cinema!=null)
                {
                    cinema.Update(menu.HomeVisible,Time.unscaledDeltaTime);
                    menu.Dissolve=cinema.Fade;
                }
                switch(menu.Consume())
                {
                    case MainMenu.Action.Start: BeginMatch();break;
                    case MainMenu.Action.Resume: CloseMenu(false);break;
                    case MainMenu.Action.Restart: CloseMenu(true);break;
                    case MainMenu.Action.Leave:
                        pause.Restore();
                        UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
                        break;
                }
                return;
            }
            // Before controls.Read: a pause tap must never skip a restart or fire a shot.
            if(PausePressed()) { OpenMenu();return; }
            var input=controls.Read(match);
            pending.Queue(input);
            accumulated+=Mathf.Min(Time.deltaTime,.1f);
            while(accumulated>=Tick)
            {
                Capture();
                match.Step(Tick,previousState==Phase.Playing || match.SettingUp?pending:new Commands());
                art.StepNet(match,Tick);
                audio.Observe(match,Tick);
                if(previousState!=match.State && match.State==Phase.Restart && !match.SettingUp)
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
                pending=new Commands {Contact=input.Contact,Move=input.Move,Sprint=input.Sprint,Protect=input.Protect,Pressure=input.Pressure,TouchAssist=input.TouchAssist};
                accumulated-=Tick;
            }
            Present(Time.deltaTime);
            audio.UpdateMix(match,Time.unscaledDeltaTime);
            if(match.State==Phase.Finished) OpenMenu();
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
            art.PresentNet(match,alpha);
            var ballTarget=World(V2.Lerp(previousBall,match.Ball,alpha),Mathf.Lerp(previousHeight,match.Height,alpha));
            for(int i=0;i<players.Length;i++)
            {
                bool active=!match.Players[i].SentOff || Mathf.Abs(match.Players[i].Position.Y)<=MatchModel.HalfWidth+2;
                if(players[i].Root.gameObject.activeSelf!=active) players[i].Root.gameObject.SetActive(active);
                if(!active) continue;
                var position=World(V2.Lerp(previousPositions[i],match.Players[i].Position,alpha));
                players[i].Sample(match,i,position,ballTarget,broadcast.transform.position,dt);
            }
            official.Sample(match,22,World(match.Referee.Position),ballTarget,broadcast.transform.position,dt);
            bool showing=match.CardTime>.22f && match.CardTime<1.92f;
            yellow.gameObject.SetActive(showing && match.DisplayCard==Sanction.Yellow);
            red.gameObject.SetActive(showing && match.DisplayCard==Sanction.Red);
            if(showing)
            {
                var card=match.DisplayCard==Sanction.Yellow?yellow:red;
                card.rotation=broadcast.transform.rotation;
            }
            var delta=ballTarget-ball.position;
            if(match.ReachWeight<.95f && delta.sqrMagnitude<16 && delta.sqrMagnitude>.000001f)
                ball.Rotate(Vector3.Cross(Vector3.up,delta.normalized),delta.magnitude/MatchModel.BallRadius*Mathf.Rad2Deg,Space.World);
            ball.position=ballTarget;
            shadow.position=new Vector3(ballTarget.x,0,ballTarget.z);
            bool celebrating=match.State==Phase.Celebrating;
            marker.gameObject.SetActive(!celebrating && !match.SettingUp);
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
            bool boundary=match.Stage!=BoundaryStage.None;
            float setup=match.SetupBlend;
            float corner=match.Boundary==BoundaryKind.Corner?setup:0;
            if(boundary)
            {
                // Follow the loose ball first. Open up the view as the ball returns.
                var trail=groundBall+Vector3.up*(ballTarget.y*.55f)+Vector3.ClampMagnitude(lead*.09f,1.6f);
                var restart=World(match.RestartSpot);
                var area=new Vector3(Mathf.Sign(restart.x)*43,0,0);
                var frame=match.Boundary==BoundaryKind.Corner?Vector3.Lerp(restart,area,.51f):
                    restart-restart.normalized*4;
                target=Vector3.Lerp(trail,frame,setup);
            }
            float cinematic=0;
            if(celebrating && match.CelebratingPlayer>=0)
            {
                cinematic=Mathf.SmoothStep(0,1,Mathf.Clamp01((match.CelebrationElapsed-.55f)/.72f));
                target=Vector3.Lerp(World(match.Ball,match.Height*.45f),players[match.CelebratingPlayer].Root.position+Vector3.up*.8f,cinematic);
            }
            float limit=boundary?57:Mathf.Lerp(47,53,cinematic);
            target.x=Mathf.Clamp(target.x,-limit,limit);
            target.z=Mathf.Clamp(target.z,boundary?-36:-32,boundary?36:32);
            // Smooth pan and zoom independently. Keep the gameplay camera side fixed.
            bool set=match.TakingKick && match.CardTime<.5f;
            if(set)
            {
                var location=World(match.KickSpot);
                var axis=(new Vector3(match.RestartSign*MatchModel.HalfLength,0,0)-location).normalized;
                kickTarget=location+axis*4+Vector3.up*1.05f;
                kickOffset=-axis*11+Vector3.up*2.7f+Vector3.Cross(axis,Vector3.up)*.65f;
            }
            setView=Mathf.MoveTowards(setView,set?1:0,dt*(set?1.9f:2.8f));
            float framing=Mathf.SmoothStep(0,1,setView);
            target=Vector3.Lerp(target,kickTarget,framing);
            float smoothTime=celebrating?.22f:boundary?.18f:.15f;
            if(dt<=0) { focus=target; followSpeed=Vector3.zero; }
            else focus=Vector3.SmoothDamp(focus,target,ref followSpeed,smoothTime,110,dt);
            float playFov=BroadcastFov+Mathf.Max(4f*longPass,2f*aerial);
            float desiredFov=Mathf.Lerp(Mathf.Lerp(playFov,56f,corner),30f,cinematic);
            var desiredOffset=Vector3.Lerp(Vector3.Lerp(BroadcastOffset,CornerOffset,corner),new Vector3(0,8,-12),cinematic);
            desiredOffset=Vector3.Lerp(desiredOffset,kickOffset,framing);
            desiredFov=Mathf.Lerp(desiredFov,40,framing);
            float blend=dt<=0?1:1-Mathf.Exp(-5*dt);
            broadcast.fieldOfView=Mathf.Lerp(broadcast.fieldOfView,desiredFov,blend);
            cameraOffset=Vector3.Lerp(cameraOffset,desiredOffset,blend);
            broadcast.transform.position=focus+cameraOffset;
            var rotation=Quaternion.LookRotation(-cameraOffset);
            broadcast.transform.rotation=Quaternion.Slerp(broadcast.transform.rotation,rotation,
                boundary && dt>0?1-Mathf.Exp(-12*dt):1);
        }

        void OnGUI()
        {
            if(match==null || menu.InMatch) { menu.Draw(match,pause.Image);return; }
            controls.Draw(match,broadcast,menu);
            menu.PauseButton();
        }
        void OnDestroy()
        {
            pause.Restore();
            menu?.ReleaseBackdrop();
            menu?.DisposePreviews();
            cinema?.Dispose();
            audio?.Dispose();
            official?.Dispose();
            controls.Dispose();
            foreach(var player in players) player?.Dispose();
            art?.Dispose();
            if(material!=null) Destroy(material);
        }
    }
}
