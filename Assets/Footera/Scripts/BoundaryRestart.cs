using System;
using System.Numerics;

namespace Footera
{
    public enum BoundaryKind { None, ThrowIn, Corner, GoalKick }
    public enum BoundaryStage { None, Exit, Stoppage, Preparation, Positioning, Ready, Throw }

    public sealed partial class MatchModel
    {
        public BoundaryKind Boundary { get; private set; }
        public BoundaryStage Stage { get; private set; }
        public Vector2 RestartSpot { get; private set; }
        public int BoundaryTaker => boundaryTaker;
        public bool SettingUp => Stage!=BoundaryStage.None && State==Phase.Restart;
        public float SignalWeight => SettingUp ? Smooth((elapsedOut-.1f)*4)*(1-Smooth((elapsedOut-1.45f)*2)) : 0;
        public Vector2 SignalDirection { get; private set; }
        public float SetupBlend => SettingUp ? Smooth((elapsedOut-1.05f)/(setupTime-1.05f)) :
            Stage==BoundaryStage.None?0:1;
        public float ReachWeight { get; private set; }
        public float PlaceWeight { get; private set; }

        int boundaryTaker=-1, outlet, secondOutlet;
        float elapsedOut, setupTime, waitForKick, throwTime, returnHeight, returnLift, returnArc;
        bool expedited, fromThrow;
        Vector2 returnStart, returnVelocity, restartFacing;
        Commands throwInput;
        readonly Vector2[] origins=new Vector2[22];
        const float BrakeTime=.36f, ReturnTime=1.28f, PlaceTime=.56f;

        static float Smooth(float t)
        {
            t=Bound(t,0,1);
            return t*t*(3-2*t);
        }

        // Accelerate over the first 12%, cruise, then ease into the final stance.
        static float Travel(float t)
        {
            const float ramp=.12f;
            float edge=Math.Min(t,1-t);
            float distance=edge<ramp?edge*edge/(2*ramp):edge-ramp*.5f;
            return t<.5f?distance/(1-ramp):1-distance/(1-ramp);
        }

        static float LineTime(float from,float to,float limit)
        {
            if(Math.Abs(to)<=limit) return float.PositiveInfinity;
            if(Math.Abs(to-from)<.00001f) return 0;
            return Bound((Math.Sign(to)*limit-from)/(to-from),0,1);
        }

        void ClearBoundary()
        {
            Boundary=BoundaryKind.None;
            Stage=BoundaryStage.None;
            boundaryTaker=-1;
            elapsedOut=waitForKick=throwTime=ReachWeight=PlaceWeight=0;
            RestartSpot=SignalDirection=default;
            expedited=false;
            throwInput=default;
        }

        void BeginBoundary(Vector2 crossing,bool endLine)
        {
            int end=crossing.X>=0?1:-1, side=crossing.Y>=0?1:-1;
            int team=1-LastTouch, sign=team==0?1:-1;
            float activeDip=dip;
            ClearRestart();
            dip=activeDip;
            ClearBoundary();
            State=Phase.Restart;
            Stage=BoundaryStage.Exit;
            pendingShot=-1;
            Boundary=!endLine?BoundaryKind.ThrowIn:end==sign?BoundaryKind.Corner:BoundaryKind.GoalKick;
            Owner=intendedReceiver=kicker=pokedFrom=-1;
            intent=default;
            protecting=Crossing=CornerReady=false;
            manualLeft=selectLock=autoSwitchDelay=ShotPowerPreview=0;
            BallMode=BallState.Loose;
            brain.Restart();
            foreach(var p in Players)
            {
                p.Tackle=default;
                p.KeeperDiveLeft=p.KeeperRecovery=p.KeeperRead=p.KeeperScan=0;
                p.KeeperCommitted=false;
                p.KeeperState=KeeperAction.Set;
                p.KickPose=p.ReceivePose=p.TacklePose=p.SavePose=0;
            }
            if(Boundary==BoundaryKind.Corner)
            {
                report[team].Corners++;
                Notice="Escanteio";
                RestartSpot=new Vector2(end*(HalfLength-.68f),side*(HalfWidth-.68f));
                PlanCorner(team,side);
                restartFacing=Unit(new Vector2(-sign*.28f,-side),-Vector2.UnitY*side);
                SignalDirection=Unit(RestartSpot-Referee.Position,Vector2.UnitX*sign);
                setupTime=3.38f;
            }
            else
            {
                bool lateral=Boundary==BoundaryKind.ThrowIn;
                Notice=lateral?"Lateral":"Tiro de meta";
                RestartSpot=lateral?new Vector2(Bound(crossing.X,-HalfLength,HalfLength),side*HalfWidth):
                    new Vector2(end*(HalfLength-5.5f),side*4.5f);
                boundaryTaker=lateral?Nearest(team,RestartSpot,-1,true):team*11;
                if(Players[boundaryTaker].SentOff) boundaryTaker=Nearest(team,RestartSpot,-1,true);
                restartFacing=lateral?-Vector2.UnitY*side:Vector2.UnitX*sign;
                SignalDirection=lateral?Vector2.UnitX*sign:Unit(RestartSpot-Referee.Position,restartFacing);
                setupTime=lateral?2.92f:3.12f;
                PlanOutlets(team,sign,side,lateral);
            }
            stations[boundaryTaker]=RestartSpot-restartFacing*(Boundary==BoundaryKind.ThrowIn?.32f:.48f);
            Selected=team==0?boundaryTaker:Nearest(0,Boundary==BoundaryKind.Corner?
                new Vector2(-43,side*4):RestartSpot,-1,true);
            // Allow longer approaches when play was concentrated on the opposite wing.
            float run=Vector2.Distance(stations[boundaryTaker],Players[boundaryTaker].Position);
            float approachTime=BrakeTime+PlaceTime+run/9.6f;
            float returnTime=ReturnTime+PlaceTime+(Vector2.Distance(Ball,RestartSpot)+5)/16;
            setupTime=Math.Max(setupTime,Math.Min(4.65f,Math.Max(approachTime,returnTime)));
            for(int i=0;i<22;i++)
            {
                if(i==boundaryTaker || Players[i].SentOff) continue;
                var origin=Players[i].Position;
                stations[i]=origin+Limit(stations[i]-origin,(setupTime-.66f)*8.8f);
            }
            SpaceStations(team);
        }

        Vector2 LegalStation(int id,Vector2 spot,int team)
        {
            if(id==boundaryTaker) return spot;
            spot=ClampField(spot,.55f);
            var p=Players[id];
            if(Boundary==BoundaryKind.GoalKick && p.Team!=team &&
                Math.Abs(spot.Y)<20.7f && spot.X*p.Attack>HalfLength-17)
            {
                float front=spot.X*p.Attack-(HalfLength-17);
                if(20.7f-Math.Abs(spot.Y)<front) spot.Y=20.7f*Math.Sign(spot.Y);
                else spot.X=p.Attack*(HalfLength-17);
            }
            float gap=p.Team==team?1.6f:Boundary==BoundaryKind.Corner?9.5f:2.35f;
            var away=spot-RestartSpot;
            if(away.LengthSquared()<gap*gap)
            {
                var inward=Unit(-RestartSpot,restartFacing);
                spot=RestartSpot+Unit(away+inward*.6f,inward)*gap;
                spot=ClampField(spot,.55f);
                if(Vector2.DistanceSquared(spot,RestartSpot)<(gap-.1f)*(gap-.1f))
                    spot=RestartSpot+inward*gap;
            }
            return spot;
        }

        // Resolve conflicts once per stoppage. These are destinations, never live tackles.
        void SpaceStations(int team)
        {
            for(int pass=0;pass<5;pass++)
            for(int i=0;i<22;i++)
            {
                if(Players[i].SentOff || i==boundaryTaker) continue;
                var point=LegalStation(i,stations[i],team);
                for(int j=0;j<i;j++)
                {
                    if(Players[j].SentOff || j==boundaryTaker) continue;
                    var d=point-stations[j];
                    float gap=Players[i].Team==Players[j].Team?2.25f:1.05f;
                    if(d.LengthSquared()<gap*gap)
                        point=LegalStation(i,stations[j]+Unit(d,new Vector2(0,i%2==0?1:-1))*gap,team);
                }
                stations[i]=point;
            }
        }

        void PlanOutlets(int team,int sign,int side,bool lateral)
        {
            var near=lateral?RestartSpot+new Vector2(7*sign,-5*side):new Vector2(-31*sign,14*side);
            var far=lateral?RestartSpot+new Vector2(-6*sign,-9*side):new Vector2(-29*sign,-15*side);
            near=ClampField(near,2);
            far=ClampField(far,2);
            outlet=Nearest(team,near,boundaryTaker,true);
            secondOutlet=-1;
            float best=float.MaxValue;
            for(int i=team*11+1;i<team*11+11;i++)
            {
                if(i==boundaryTaker || i==outlet || Players[i].SentOff) continue;
                float distance=Vector2.DistanceSquared(Players[i].Position,far);
                if(distance<best){secondOutlet=i;best=distance;}
            }
            for(int i=0;i<22;i++)
            {
                var p=Players[i];
                if(p.SentOff || i==boundaryTaker) continue;
                var point=p.Anchor;
                if(lateral)
                {
                    if(p.Slot!=0) point+=new Vector2(RestartSpot.X*.55f,side*7);
                }
                else if(p.Slot!=0)
                {
                    point.X-=sign*(p.Team==team?9:14);
                    point.Y*=p.Team==team?1.16f:.9f;
                }
                stations[i]=p.Position+Limit(point-p.Position,lateral?10:18);
                if(i==outlet) stations[i]=near;
                if(i==secondOutlet) stations[i]=far;
            }
        }

        void BoundaryStep(float dt,Commands input)
        {
            if(SettingUp)
            {
                if(input.Skip) expedited=true;
                int count=expedited?3:1;
                for(int n=0;n<count && SettingUp;n++) PrepareBoundary(dt);
                return;
            }
            if(Stage==BoundaryStage.Throw)
            {
                throwTime+=dt;
                float t=Smooth(throwTime/.2f);
                Ball=Vector2.Lerp(Players[boundaryTaker].Position-restartFacing*.07f,
                    RestartSpot+restartFacing*.19f,t);
                Height=2.04f+.13f*4*t*(1-t)-.21f*t;
                if(t>=1) ReleaseThrow();
                return;
            }
            waitForKick+=dt;
            bool cpu=Players[boundaryTaker].Team!=0 || SimulateBoth;
            if(Boundary==BoundaryKind.Corner)
            {
                if(waitForKick>12) input=new Commands{Pass=true};
                CornerStep(dt,input);
                return;
            }
            if(cpu && input.Switch) Selected=Nearest(0,RestartSpot,Selected,true);
            MoveOutlets(dt,cpu?input.Move:Vector2.Zero);
            if(cpu?waitForKick<.56f:input.Requested==KickType.None && waitForKick<12) return;
            if(cpu || input.Requested==KickType.None) input=new Commands{Pass=true};
            if(Boundary==BoundaryKind.ThrowIn)
            {
                Stage=BoundaryStage.Throw;
                throwInput=input;
                return;
            }
            var kind=input.Requested;
            bool high=kind==KickType.Loft || kind==KickType.HighPass || kind==KickType.ThroughLoft ||
                kind==KickType.Cross || kind==KickType.Shot;
            int id=boundaryTaker;
            var aim=Unit(input.Move,restartFacing);
            int target=-1;
            if(cpu)
            {
                target=OutletTarget(aim,false);
                int team=Players[id].Team;
                var receiver=Players[target].Position;
                if(BoxSpace(team,receiver)<3 || !ClearLane(team,receiver))
                {
                    high=true;
                    target=brain.LoftReceiver(this,id,aim,false,0);
                }
            }
            BeginRelease();
            ReleasePass(id,aim,kind==KickType.Through || kind==KickType.ThroughLoft,high,target,input.ShotPower,kind);
        }

        void PrepareBoundary(float dt)
        {
            float before=elapsedOut;
            elapsedOut+=dt;
            if(Stage==BoundaryStage.Exit && elapsedOut>=.12f)
            {
                Stage=BoundaryStage.Stoppage;
                Whistles++;
            }
            if(Stage==BoundaryStage.Stoppage && elapsedOut>=BrakeTime)
                Stage=BoundaryStage.Preparation;
            float arrive=setupTime-PlaceTime;
            if(elapsedOut<BrakeTime)
            {
                for(int i=0;i<22;i++)
                {
                    var p=Players[i];
                    if(p.SentOff) continue;
                    p.PreviousPosition=p.Position;
                    p.Velocity-=Limit(p.Velocity,dt*32);
                    p.Position+=p.Velocity*dt;
                }
            }
            else
            {
                if(before<BrakeTime) for(int i=0;i<22;i++) origins[i]=Players[i].Position;
                PositionTeams(dt,arrive);
            }
            for(int i=0;i<22;i++)
            {
                var p=Players[i];
                if(p.SentOff) continue;
                p.Jump.Preparation=0;
                p.Jump.Step(dt);
                p.Fallen=Math.Max(0,p.Fallen-dt);
            }
            if(before<ReturnTime)
            {
                MoveFreeBall(dt);
                // Rebound off the perimeter, keeping the ball on the stadium apron.
                if(Math.Abs(Ball.Y)>37-BallRadius && Ball.Y*BallVelocity.Y>0)
                    BallVelocity.Y*=-.31f;
                if(Math.Abs(Ball.X)>61 && Ball.X*BallVelocity.X>0) BallVelocity.X*=-.32f;
                if(elapsedOut>=ReturnTime)
                {
                    returnStart=Ball;
                    returnHeight=Height;
                    returnVelocity=Limit(BallVelocity,6);
                    returnLift=Bound(verticalSpeed,-3,3);
                    returnArc=Math.Min(3.2f,Vector2.Distance(returnStart,stations[boundaryTaker])*.14f);
                    if(Boundary==BoundaryKind.GoalKick && Math.Abs(returnStart.Y)<GoalHalf+1 &&
                        Math.Abs(returnStart.X)>HalfLength) returnArc=3.6f;
                    Stage=BoundaryStage.Positioning;
                }
                return;
            }
            ReceiveRestartBall(arrive,dt);
            if(elapsedOut<setupTime) return;
            // A slightly delayed runner should finish his approach before the whistle clears.
            // Limit the grace period if a crowded route keeps two players yielding.
            if(elapsedOut<setupTime+.35f && !InPosition()) return;
            int id=boundaryTaker;
            Control(id,restartFacing);
            receiveTime=0;
            challengeLock=.35f;
            FlightTime=passElapsed=passDuration=0;
            BallMode=BallState.Possession;
            BallVelocity=Vector2.Zero;
            Height=Boundary==BoundaryKind.ThrowIn?2.04f:BallRadius;
            exemptPasser=id;
            CornerReady=Boundary==BoundaryKind.Corner;
            Stage=BoundaryStage.Ready;
            State=Phase.Playing;
        }

        bool InPosition()
        {
            for(int i=0;i<22;i++)
            {
                var p=Players[i];
                if(p.SentOff) continue;
                if(Vector2.DistanceSquared(p.Position,stations[i])>.04f || p.Jump.Height>0 || p.Fallen>0)
                    return false;
            }
            return true;
        }

        void PositionTeams(float dt,float arrive)
        {
            for(int i=0;i<22;i++)
            {
                var p=Players[i];
                if(p.SentOff) continue;
                p.PreviousPosition=p.Position;
                float start=BrakeTime+(i==boundaryTaker?0:(i%4)*.055f);
                float finish=i==boundaryTaker?arrive:setupTime-.08f;
                float u=Bound((elapsedOut-start)/(finish-start),0,1);
                var path=stations[i]-origins[i];
                var next=origins[i]+path*Travel(u);
                // Yield sideways to a runner crossing this route, without moving a settled player.
                if(u>.02f && u<.92f && path.LengthSquared()>1)
                {
                    var tangent=Unit(new Vector2(-path.Y,path.X),Vector2.UnitY);
                    float shift=0;
                    for(int j=0;j<22;j++)
                    {
                        if(i==j || Players[j].SentOff) continue;
                        var d=next-Players[j].Position;
                        if(d.LengthSquared()>=2.25f) continue;
                        shift+=(Vector2.Dot(d,tangent)>0?1:-1)*(1-d.LengthSquared()/2.25f);
                    }
                    next+=tangent*Bound(shift,-1,1)*.64f;
                }
                var desired=(next-p.Position)/dt;
                float speed=Math.Max(MatchTuning.Run,path.Length()*1.22f/(finish-start));
                p.Position+=Limit(desired,speed)*dt;
                p.Velocity=(p.Position-p.PreviousPosition)/dt;
                p.Facing=i==boundaryTaker && elapsedOut>arrive-.32f?restartFacing:
                    Unit(p.Velocity,Unit(RestartSpot-p.Position,p.Facing));
            }
            SeparateRestartPlayers();
        }

        // No shoulder checks, falls or fouls during a stoppage. Keep the taker planted.
        void SeparateRestartPlayers()
        {
            for(int i=0;i<22;i++)
            for(int j=0;j<i;j++)
            {
                var a=Players[i];
                var b=Players[j];
                if(a.SentOff || b.SentOff) continue;
                var offset=a.Position-b.Position;
                if(offset.LengthSquared()>=.64f) continue;
                var push=Unit(offset,Vector2.UnitY)*Math.Min(.18f,.8f-offset.Length());
                if(i!=boundaryTaker) a.Position+=push*(j==boundaryTaker?1:.5f);
                if(j!=boundaryTaker) b.Position-=push*(i==boundaryTaker?1:.5f);
            }
        }

        void ReceiveRestartBall(float arrive,float dt)
        {
            float duration=arrive-ReturnTime;
            float t=Bound((elapsedOut-ReturnTime)/duration,0,1);
            float u=Travel(t);
            float phase=Bound((elapsedOut-arrive)/PlaceTime,0,1);
            bool throwing=Boundary==BoundaryKind.ThrowIn;
            float v=Smooth(throwing?phase:phase/.72f);
            var hands=stations[boundaryTaker]+restartFacing*.40f;
            var target=throwing?stations[boundaryTaker]-restartFacing*.07f:RestartSpot;
            var previous=Ball;
            Ball=Vector2.Lerp(returnStart,hands,u)+returnVelocity*(duration*t*(1-t)*(1-t))+(target-hands)*v;
            Height=Math.Max(BallRadius,returnHeight+(1.27f-returnHeight)*u+
                returnLift*duration*t*(1-t)*(1-t)+returnArc*16*t*t*(1-t)*(1-t))+
                ((throwing?2.04f:BallRadius)-1.27f)*v;
            if(throwing) Ball+=restartFacing*(.26f*4*v*(1-v));
            BallVelocity=(Ball-previous)/dt;
            ReachWeight=Smooth((elapsedOut-arrive+.32f)/.32f)*(throwing?1:1-Smooth((phase-.66f)/.30f));
            PlaceWeight=throwing?0:Smooth(phase/.65f)*(1-Smooth((phase-.72f)/.28f));
        }

        void MoveOutlets(float dt,Vector2 move)
        {
            for(int i=0;i<22;i++)
            {
                if(i==boundaryTaker || Players[i].SentOff) continue;
                var spot=stations[i];
                if(i==Selected && move.LengthSquared()>.02f) spot=Players[i].Position+move*3;
                if(i==outlet || i==secondOutlet)
                {
                    float drift=(float)Math.Sin(waitForKick*1.65f)*(i==outlet?1.8f:-1.5f);
                    spot.X+=drift;
                }
                Approach(Players[i],LegalStation(i,spot,Players[boundaryTaker].Team),dt);
            }
            SeparateRestartPlayers();
        }

        int OutletTarget(Vector2 aim,bool longer)
        {
            int team=Players[boundaryTaker].Team, choice=outlet;
            float best=float.NegativeInfinity;
            for(int i=team*11+1;i<team*11+11;i++)
            {
                var p=Players[i];
                if(p.SentOff || i==boundaryTaker || p.Fallen>0) continue;
                var delta=p.Position-Ball;
                float distance=delta.Length();
                if(distance>(longer?27:20) && Boundary==BoundaryKind.ThrowIn) continue;
                float score=Vector2.Dot(aim,Unit(delta,aim))*9+
                    Math.Min(4,BoxSpace(team,p.Position))-Math.Abs(distance-(longer?18:9))*.36f;
                if(Boundary==BoundaryKind.GoalKick && distance<29 && ClearLane(team,p.Position) &&
                    BoxSpace(team,p.Position)>3) score+=9;
                if(score>best){best=score;choice=i;}
            }
            return choice;
        }

        void ReleaseThrow()
        {
            int id=boundaryTaker;
            var aim=Unit(throwInput.Move,restartFacing);
            bool longer=throwInput.Requested!=KickType.Pass;
            int to=OutletTarget(aim,longer);
            var end=ClampField(Players[to].Position+Limit(Players[to].Velocity*.32f,1),1);
            float duration=Bound(Vector2.Distance(Ball,end)/(longer?16:13),.64f,1.65f);
            BeginRelease();
            fromThrow=true;
            indirectKicker=id;
            Deliver(id,to,end,duration,.36f,0,false,MotionKind.ThrowIn);
        }

        void BeginRelease()
        {
            restartKicker=boundaryTaker;
            CornerReady=false;
            ClearBoundary();
        }
    }
}
