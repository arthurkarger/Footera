using System;
using System.Numerics;

namespace Footera
{
    public sealed partial class MatchModel
    {
        public RestartType Kick { get; private set; }
        public bool TakingKick => Kick!=RestartType.None;
        public bool Ready { get; private set; }
        public bool RunningUp { get; private set; }
        public Vector2 KickSpot { get; private set; }
        public Vector2 SetAim { get; private set; }
        public Vector2 StrikePoint { get; private set; }
        public int WallMask { get; private set; }
        public int WallCount { get; private set; }
        public float Timing => .5f+.5f*(float)Math.Cos(readyTime*5.4f);
        public float Precision => timed ? execution : Timing;
        public int RestartSign => restartTeam==0?1:-1;
        public bool DefendingPenalty => Kick==RestartType.Penalty && restartTeam==1;
        readonly Vector2[] stations=new Vector2[22];
        int restartTeam, taker, penaltyKeeper=-1;
        float readyTime, runTime, execution, dip, wallTime;
        bool timed, wallJump;
        Vector2 diveInput;
        Commands strike;
        readonly int[] priorSide=new int[2];
        const float WallDistance=9.15f;
        Vector2 Goal => new Vector2(RestartSign*HalfLength,0);
        Vector2 ToGoal => Unit(Goal-KickSpot,new Vector2(RestartSign,0));
        Vector2 Right => new Vector2(ToGoal.Y,-ToGoal.X);

        void ClearRestart()
        {
            Array.Clear(Keepers,0,Keepers.Length);
            Kick=RestartType.None;
            exemptPasser=indirectKicker=restartKicker=penaltyKeeper=-1;
            fromThrow=false;
            OffsideMask=WallMask=WallCount=0;
            Ready=RunningUp=wallJump=timed=false;
            dip=wallTime=readyTime=runTime=0;
            SetAim=StrikePoint=diveInput=Vector2.Zero;
            strike=default;
        }

        void AwardKick(int team,Vector2 spot,RestartType kind)
        {
            ClearRestart();
            ResetDelivery();
            Kick=kind;
            restartTeam=team;
            if(kind==RestartType.Penalty) spot=Goal-new Vector2(RestartSign*11,0);
            if(kind==RestartType.Indirect && Math.Abs(spot.Y)<=9.16f && Math.Abs(spot.X)>HalfLength-5.5f)
                spot.X=Math.Sign(spot.X)*(HalfLength-5.5f);
            KickSpot=ClampField(spot,0);
            taker=Nearest(team,KickSpot,-1,true);
            Owner=taker;
            LastTouch=team;
            Selected=team==0?taker:kind==RestartType.Penalty?0:Nearest(0,KickSpot,-1,true);
            intendedReceiver=kicker=pokedFrom=-1;
            BallMode=BallState.Possession;
            BallVelocity=Vector2.Zero;
            verticalSpeed=FlightTime=receiveTime=0;
            possessionTime=0;
            intent=default;
            ShotPowerPreview=0;
            Whistles++;
            Notice=kind==RestartType.Penalty?"Pênalti":kind==RestartType.Indirect?"Falta indireta":"Falta direta";
            brain.Restart();
            SetStations();
        }

        void SetStations()
        {
            bool penalty=Kick==RestartType.Penalty;
            float distance=Vector2.Distance(Goal,KickSpot);
            int keeper=(1-restartTeam)*11;
            var axis=ToGoal;
            var right=Right;
            float near=KickSpot.Y*RestartSign>0?-1:1;
            for(int i=0;i<22;i++)
            {
                var p=Players[i];
                p.Tackle=default;
                p.Jump=default;
                stations[i]=p.Position;
            }
            var approach=KickSpot-axis*(penalty?3.7f:2.6f)+right*.55f;
            stations[taker]=ClampField(approach,.35f);
            if(penalty)
            {
                stations[keeper]=Goal;
                int n=0;
                for(int i=0;i<22;i++)
                {
                    if(i==keeper || i==taker || Players[i].SentOff) continue;
                    var pos=Players[i].Position;
                    if(pos.X*RestartSign<35 && Vector2.DistanceSquared(pos,KickSpot)>86) continue;
                    int row=n/9;
                    int lane=(n+1)/2*(n%2==0?1:-1);
                    stations[i]=new Vector2(RestartSign*(31.6f-row*1.6f),lane*2.25f);
                    n++;
                }
                return;
            }
            int count=distance<10?0:distance<22?5:distance<27?4:distance<33?3:distance<39?2:0;
            if(Math.Abs(KickSpot.Y)>17) count=Math.Min(count,2);
            for(int index=0;index<count;index++)
            {
                var offset=right*((index-(count-1)*.5f)*.82f+near*.48f);
                var station=KickSpot+axis*WallDistance+offset;
                if(Math.Abs(station.X)>HalfLength-.4f) continue;
                int choice=-1;
                float best=float.PositiveInfinity;
                for(int i=keeper+1;i<keeper+11;i++)
                {
                    if(Players[i].SentOff || (WallMask&(1<<i))!=0) continue;
                    float cost=Vector2.DistanceSquared(Players[i].Position,station);
                    if(cost<best) {best=cost;choice=i;}
                }
                if(choice<0) break;
                WallMask|=1<<choice;
                WallCount++;
                stations[choice]=station;
            }
            stations[keeper]=Goal-new Vector2(RestartSign*1.15f,0)+
                new Vector2(0,WallCount>0?RestartSign*near*1.15f:0);
            if(Vector2.Distance(stations[keeper],KickSpot)<WallDistance) stations[keeper]=Goal;
            for(int i=0;i<22;i++)
            {
                var p=Players[i];
                if(p.SentOff || i==taker || i==keeper || (WallMask&(1<<i))!=0) continue;
                var delta=p.Position-KickSpot;
                if(p.Team!=restartTeam && (delta.LengthSquared()<91 ||
                    (KickSpot.X*RestartSign< -36 && Math.Abs(KickSpot.Y)<20.16f &&
                    p.Position.X*RestartSign< -36 && Math.Abs(p.Position.Y)<20.16f)))
                {
                    var station=ClampField(KickSpot+Unit(delta,axis)*10,1);
                    if(Vector2.Distance(station,KickSpot)<WallDistance ||
                       (KickSpot.X*RestartSign< -36 && station.X*RestartSign< -36))
                        station=ClampField(KickSpot+axis*11,1);
                    if(Vector2.Distance(station,KickSpot)<WallDistance)
                        station=ClampField(KickSpot-axis*10,1);
                    stations[i]=station;
                }
                if(p.Team==restartTeam && p.Slot>=9 && distance<38)
                    stations[i]=new Vector2(RestartSign*41,p.Slot==9?7:-7);
                AvoidWall(i);
            }
            // Keep a short outlet, including for an indirect kick.
            int outlet=Nearest(restartTeam,KickSpot,taker,true);
            float inward=KickSpot.Y*RestartSign>0?1:-1;
            stations[outlet]=ClampField(KickSpot+right*inward*6+axis*1.6f,.7f);
            AvoidWall(outlet);
            // Resolve overlaps before the walk into position, keeping the wall fixed.
            for(int i=0;i<22;i++)
            {
                if(i==taker || i==keeper || Players[i].SentOff || (WallMask&(1<<i))!=0) continue;
                for(int j=0;j<22;j++)
                {
                    if(i==j || Players[j].SentOff) continue;
                    var diff=stations[i]-stations[j];
                    if(diff.LengthSquared()>=1.21f) continue;
                    var move=Unit(diff,new Vector2(0,i<j?-1:1));
                    var candidate=ClampField(stations[j]+move*1.22f,.5f);
                    if(Players[i].Team==restartTeam || Vector2.Distance(candidate,KickSpot)>=WallDistance)
                        stations[i]=candidate;
                }
                AvoidWall(i);
            }
        }

        void AvoidWall(int id)
        {
            for(int i=0;i<22;i++)
            {
                if((WallMask&(1<<i))==0) continue;
                if(Vector2.DistanceSquared(stations[id],stations[i])<1.6f)
                    stations[id]=ClampField(stations[id]+ToGoal*2,.5f);
            }
        }

        static bool TravelTo(Footballer p,Vector2 target,float speed,float dt)
        {
            p.PreviousPosition=p.Position;
            var delta=target-p.Position;
            p.Velocity+=Limit(Limit(delta*8,speed)-p.Velocity,dt*28);
            p.Position+=Limit(p.Velocity*dt,delta.Length());
            p.Velocity=(p.Position-p.PreviousPosition)/dt;
            p.Facing=Unit(p.Velocity,p.Facing);
            if(Vector2.DistanceSquared(p.Position,target)>.0001f) return false;
            p.Position=target;
            p.Velocity=Vector2.Zero;
            return true;
        }

        void SetPlayStep(float dt,Commands input)
        {
            bool cpu=restartTeam==1;
            bool penalty=Kick==RestartType.Penalty;
            int keeper=(1-restartTeam)*11;
            bool settled=true;
            Ball+=Limit(KickSpot-Ball,dt*19);
            Height=Math.Max(BallRadius,Height-dt*6);
            for(int i=0;i<22;i++)
            {
                var p=Players[i];
                if(p.SentOff) continue;
                p.Fallen=Math.Max(0,p.Fallen-dt);
                if(p.Fallen>0){settled=false;continue;}
                var target=stations[i];
                if(i==taker && RunningUp)
                {
                    // Approach the plant foot from the side indicated by the strike.
                    float angle=penalty?SetAim.X*.15f:StrikePoint.X*.11f;
                    target=KickSpot-ToGoal*.43f+Right*angle;
                }
                bool there=TravelTo(p,target,i==taker && RunningUp?7.5f:8.4f,dt);
                if(there) p.Facing=i==taker?ToGoal:Unit(Ball-p.Position,p.Facing);
                settled&=there;
                p.Jump.Step(dt);
            }
            if(!Ready)
            {
                if(!settled || Ball!=KickSpot || Height>BallRadius || CardTime>.2f) return;
                if(penalty) Players[keeper].Facing=-ToGoal;
                Ready=true;
                Whistles++;
                Players[keeper].KeeperRecovery=Players[keeper].KeeperDiveLeft=0;
            }
            readyTime+=dt;
            if(cpu && penalty) diveInput=Limit(input.Move,1);
            if(cpu && !penalty && input.Tackle && !wallJump) JumpWall();
            if(!RunningUp)
            {
                if(!cpu)
                {
                    if(input.Move!=Vector2.Zero || !timed) SetAim=Limit(input.Move,1);
                    StrikePoint=Limit(input.Contact,1);
                    if(!timed && (input.Charge || input.Shoot))
                    {
                        execution=Timing;
                        timed=true;
                    }
                    if(!input.Shoot && (penalty || (!input.Pass && !input.Lob && !input.Through))) return;
                    strike=input;
                }
                else
                {
                    if(readyTime<.64f) return;
                    ComputerKick(penalty);
                }
                RunningUp=true;
                return;
            }
            runTime+=dt;
            if(!cpu && !penalty && !wallJump && runTime>.43f && WallCount>0) JumpWall();
            if(Vector2.DistanceSquared(Players[taker].Position,KickSpot)>.55f*.55f) return;
            ReleaseRestart(keeper);
        }

        void JumpWall()
        {
            wallJump=true;
            for(int i=0;i<22;i++)
                if((WallMask&(1<<i))!=0)
                {
                    Players[i].Jump.Impulse=3;
                    Players[i].Jump.Preparation=.085f;
                }
        }

        void ComputerKick(bool penalty)
        {
            float distance=Vector2.Distance(Goal,KickSpot);
            var keeper=Players[(1-restartTeam)*11];
            float side=keeper.Position.Y*RestartSign>0?1:-1;
            if(penalty && priorSide[restartTeam]!=0) side=-priorSide[restartTeam];
            execution=Timing;
            timed=true;
            float lateral=penalty?.75f:Math.Min(.82f,3.6f/Math.Max(1,distance*.27f));
            SetAim=new Vector2(side*lateral,penalty?.16f:-.13f);
            StrikePoint=new Vector2(side*.39f,-.48f);
            bool direct=penalty || (Kick==RestartType.Direct && distance<32 && Math.Abs(ToGoal.X)>.64f);
            strike=new Commands {Shoot=direct,ShotPower=penalty?.69f:Bound(distance/41,.4f,.9f),
                Lob=!direct && distance<42 && Math.Abs(KickSpot.Y)>10,Pass=!direct};
        }

        void KickVelocity(float power,out Vector2 velocity,out float lift,out Vector2 curve,out float down)
        {
            float distance=Vector2.Distance(Goal,KickSpot);
            float speed=15+power*17;
            if(Kick==RestartType.Penalty)
            {
                float error=Precision*(.48f+power*.86f)+Math.Max(0,power-.82f)*3;
                float lateral=SetAim.X*3.45f+error*(SetAim.X>=0?1:-1);
                float height=1.1f+SetAim.Y*1.14f+error*.65f;
                var line=Goal+Right*lateral-KickSpot;
                float flight=line.Length()/speed;
                velocity=Unit(line,ToGoal)*speed;
                lift=(height-BallRadius)/flight+.5f*MatchTuning.Gravity*flight;
                curve=Vector2.Zero;
                down=0;
                return;
            }
            float yaw=SetAim.X*.27f;
            var direction=Unit(ToGoal+Right*yaw,ToGoal);
            velocity=direction*speed;
            float time=Bound(distance/speed,.3f,1.65f);
            lift=Bound(.5f*MatchTuning.Gravity*time+1/time+SetAim.Y*3.5f-StrikePoint.Y*3.6f,.1f,13);
            curve=Right*(-StrikePoint.X*9);
            down=-StrikePoint.Y*5;
        }

        public Vector3 Preview(float seconds,float power)
        {
            KickVelocity(power,out var velocity,out float lift,out var curve,out float down);
            var ball=KickSpot;
            float h=BallRadius;
            IntegrateBall(ref ball,ref velocity,ref h,ref lift,ref curve,seconds,down);
            return new Vector3(ball.X,h,ball.Y);
        }

        void ReleaseRestart(int keeper)
        {
            var kind=Kick;
            Ready=RunningUp=false;
            restartKicker=taker;
            indirectKicker=kind==RestartType.Indirect?taker:-1;
            var p=Players[taker];
            p.Facing=ToGoal;
            foreach(var q in Players) q.KeeperCommitted=false;
            if(strike.Shoot)
            {
                KickVelocity(Bound(strike.ShotPower,.15f,1),out BallVelocity,out verticalSpeed,out bend,out dip);
                Kick=RestartType.None;
                Owner=intendedReceiver=-1;
                BallMode=BallState.Shot;
                kicker=taker;
                p.ContactDirection=Unit(BallVelocity,p.Facing);
                p.Motion.Mark(MotionKind.Drive,Ball,Height);
                p.KickPose=.28f;
                reclaimDelay=.18f;
                FlightTime=0;
                RecordPlay(taker);
                if(kind==RestartType.Penalty)
                {
                    penaltyKeeper=keeper;
                    if(restartTeam==0)
                    {
                        // Read the angle of approach and remember the last penalty, before observing the shot.
                        float approach=Vector2.Dot(p.Velocity,Right);
                        diveInput=new Vector2(priorSide[0]!=0?priorSide[0]:Math.Sign(approach),0);
                    }
                    priorSide[restartTeam]=Math.Sign(SetAim.X);
                    StartPenaltyDive(Players[keeper]);
                }
                else wallTime=.55f;
            }
            else
            {
                Kick=RestartType.None;
                if(strike.Lob || strike.Through)
                {
                    if(!Cross(taker,ToGoal+Right*SetAim.X,.6f,false))
                        Pass(taker,ToGoal+Right*SetAim.X,loft:true);
                }
                else
                {
                    int mate=Nearest(restartTeam,KickSpot,taker,true);
                    Deliver(taker,mate,Players[mate].Position,
                        Vector2.Distance(Ball,Players[mate].Position)/16,0,0,false,MotionKind.Pass);
                }
            }
            brain.Reset();
        }

        void StartPenaltyDive(Footballer keeper)
        {
            // Use the same swept contacts as open play, with a fixed target
            // chosen by the penalty input. Never retarget after commitment.
            ref var pose=ref Keepers[keeper.Team];
            pose.Reaction=MatchTuning.Reaction;
            if(Math.Abs(diveInput.X)<.24f) return;
            keeper.KeeperCommitted=true;
            keeper.KeeperDiveDirection=Right*Math.Sign(diveInput.X);
            keeper.KeeperDiveLeft=.54f;
            keeper.KeeperRecovery=.92f;
            keeper.SavePose=keeper.KeeperDiveLeft;
            pose.DiveSpan=keeper.KeeperDiveLeft;
            pose.Tracking=true;
            pose.Technique=KeeperSave.Dive;
            pose.Aim=keeper.Position+keeper.KeeperDiveDirection*2.6f;
            pose.AimHeight=Bound(1+diveInput.Y,.3f,1.8f);
            keeper.Motion.Mark(MotionKind.Dive,pose.Aim,pose.AimHeight);
        }
    }
}
