using System;
using System.Numerics;

namespace Footera
{
    public struct JumpState
    {
        public float Height, Velocity, Landing, Preparation;
        internal float Impulse;
        public bool Active => Height>0 || Preparation>0;

        internal void Step(float dt)
        {
            Landing=Math.Max(0,Landing-dt);
            if(Preparation>0)
            {
                Preparation=Math.Max(0,Preparation-dt);
                if(Preparation>0) return;
                Velocity=Impulse;
            }
            if(Height<=0 && Velocity<=0) return;
            Height+=Velocity*dt-MatchTuning.Gravity*dt*dt*.5f;
            Velocity-=MatchTuning.Gravity*dt;
            if(Height<=0)
            {
                Height=Velocity=0;
                Landing=.23f;
            }
        }
    }

    public sealed partial class MatchModel
    {
        internal bool HighBall => Owner<0 && (Height>.55f || verticalSpeed>2.8f);
        public bool AerialChance => HighBall && LastTouch==0 && intendedReceiver<0 &&
            BallMode!=BallState.Shot && Vector2.DistanceSquared(Ball,Players[Selected].Position)<36;
        int cushionedBy=-1;
        float nextForecast;
        Vector2 drop;
        float dropTime;
        internal Vector2 DropPoint => drop;

        // Shared short trajectory sample. Each player still has to reach it and time takeoff.
        void ReadFlight(float dt)
        {
            if(!HighBall) { nextForecast=dropTime=0; return; }
            nextForecast-=dt;
            dropTime-=dt;
            if(nextForecast>0 && FlightTime>dt) return;
            nextForecast=.05f;
            var pos=Ball;
            var velocity=BallVelocity;
            var spin=bend;
            float h=Height,lift=verticalSpeed;
            dropTime=0;
            const float step=.04f;
            for(int n=1;n<=54;n++)
            {
                var previous=pos;
                float before=h;
                IntegrateBall(ref pos,ref velocity,ref h,ref lift,ref spin,step);
                if(lift>=0 || h>2.07f) continue;
                float part=Bound((before-2.07f)/Math.Max(.001f,before-h),0,1);
                dropTime=(n-1+part)*step;
                drop=Vector2.Lerp(previous,pos,part);
                return;
            }
            drop=pos;
            dropTime=54*step;
        }

        void PrepareJump(Footballer p,int id)
        {
            if(p.Jump.Active || p.Jump.Landing>0 || p.Tackle.Active ||
                p.KeeperRecovery>0 || FlightTime<.13f || dropTime<.16f || dropTime>.40f ||
                (kicker==id && reclaimDelay>0)) return;
            bool keeper=p.Slot==0 && InKeeperArea(p,drop) && LastTouch!=p.Team;
            if(BallMode==BallState.Shot && (!keeper || Math.Abs(drop.Y)>GoalHalf+.4f || p.KeeperCommitted)) return;
            if(keeper && (FlightTime<MatchTuning.Reaction || p.KeeperDiveLeft>0 || Vector2.DistanceSquared(p.Position,drop)>5)) return;
            if(intendedReceiver==id && !Crossing && intent.Type==KickType.None) return;
            float error=Vector2.Distance(drop,p.Position+p.Velocity*dropTime);
            if(error>1.42f || Vector2.Distance(p.Position,drop)>dropTime*MatchTuning.Sprint+.45f) return;
            float forward=Vector2.Dot(p.Velocity,Unit(drop-p.Position,p.Facing));
            float impulse=Bound(2.94f+.06f*forward-.3f*error,2.15f,3.35f);
            if(dropTime>impulse/MatchTuning.Gravity+.102f) return;
            p.Jump.Impulse=impulse;
            p.Jump.Preparation=.075f;
        }

        // Intersect the horizontal sweep interval with the moving vertical reach interval.
        static bool SweepBody(Vector2 offset,Vector2 delta,float radius,float from,float to,
            float low,float high,out float entry)
        {
            entry=0;
            float exit=1;
            float a=delta.LengthSquared(), b=Vector2.Dot(offset,delta), c=offset.LengthSquared()-radius*radius;
            if(a<.000001f)
            {
                if(c>0) return false;
            }
            else
            {
                float disc=b*b-a*c;
                if(disc<0) return false;
                float root=(float)Math.Sqrt(disc);
                entry=Math.Max(entry,(-b-root)/a);
                exit=Math.Min(exit,(-b+root)/a);
            }
            float change=to-from;
            if(Math.Abs(change)<.00001f) return from>=low && from<=high && entry<=exit;
            float first=(low-from)/change, last=(high-from)/change;
            entry=Math.Max(entry,Math.Min(first,last));
            return entry<=Math.Min(exit,Math.Max(first,last));
        }

        bool AerialTouch(int id,float height,bool hands)
        {
            var p=Players[id];
            if(BallMode==BallState.Shot || height<.53f) return false;
            float relative=height-p.Jump.Height;
            float speed=BallVelocity.Length();
            bool pressured=Vector2.DistanceSquared(Players[Nearest(1-p.Team,Ball)].Position,Ball)<3.24f;
            if(hands)
            {
                if(!pressured && speed<17 && Math.Abs(verticalSpeed)<7) return false;
                var safe=Unit(new Vector2(p.Attack,Ball.Y>=0?.85f:-.85f),p.Facing);
                if(BoxSpace(p.Team,Ball+safe*6)<2) safe.Y=-safe.Y;
                p.KeeperRecovery=.47f;
                p.SavePose=.33f;
                ReleaseAerial(id,MotionKind.Punch,safe*Bound(speed*.67f,10,17),4.2f);
                return true;
            }
            if(p.Slot==0 || FlightTime<.11f) return false;
            bool request=intent.Type!=KickType.None && intent.Player==id;
            bool defending=p.Team!=LastTouch && p.Attack*p.Position.X< -17;
            bool head=relative>=1.47f;
            bool shot=request && intent.Type==KickType.Shot;
            bool close=p.Position.X*p.Attack>32 && Math.Abs(p.Position.Y)<16;
            bool finish=shot || (!request && id!=Selected && close && !defending);
            var forward=new Vector2(p.Attack,0);
            var incoming=Unit(-BallVelocity,p.Facing);
            float balance=Bound(.82f+.15f*Vector2.Dot(p.Facing,incoming)+.055f*p.Jump.Velocity
                -.12f*Math.Abs(relative-(head?1.72f:.82f))-(pressured?.16f:0)-p.Jump.Landing,.34f,1);
            if(defending && (head || relative<=1.1f))
            {
                var clear=Unit(forward+new Vector2(0,Math.Sign(Ball.Y)*.65f),forward);
                ReleaseAerial(id,head?MotionKind.Header:MotionKind.Volley,clear*(10+9*balance),4+balance*2);
                return true;
            }
            if(finish && (head || relative<=1.16f))
            {
                float power=shot && intent.Power>0?intent.Power:.66f;
                var keeper=Players[(1-p.Team)*11];
                float side=shot && Math.Abs(intent.Aim.Y)>.12f?intent.Aim.Y:keeper.Position.Y>0?-1:1;
                float error=(1-balance)*Bound(BallVelocity.Y*.19f,-3,3);
                var line=new Vector2(p.Attack*HalfLength,side*2.65f+error)-Ball;
                float pace=(head?10:15)+power*(head?8:11)+.18f*speed+Vector2.Dot(p.Velocity,forward)*.3f;
                if(shot && intent.SuperShot) pace+=balance*(head?2:5);
                if(shot && intent.Finesse) { pace*=.88f; line.Y-=error*.4f; }
                if(shot && intent.Chip) pace*=.7f;
                pace*=.72f+.28f*balance;
                float time=Bound(line.Length()/pace,.14f,1.35f);
                float goalHeight=shot && intent.Low?.32f:.48f+power*.85f;
                float lift=Bound((goalHeight-Height)/time+MatchTuning.Gravity*.5f*time,-6,7);
                if(shot && intent.Chip) lift=Math.Max(lift,Math.Min(6,3.3f+power*2.6f));
                ReleaseAerial(id,head?MotionKind.Header:MotionKind.Volley,Unit(line,forward)*pace,lift,true);
                return true;
            }
            if((request && !shot && (head || relative<1.05f)) || (head && !request && id!=Selected))
            {
                var direction=request?Unit(intent.Aim,forward):forward;
                bool driven=request && intent.Type==KickType.Driven;
                bool through=request && (intent.Type==KickType.Through || intent.Type==KickType.ThroughLoft);
                bool high=request && (intent.Type==KickType.HighPass || intent.Type==KickType.ThroughLoft ||
                    intent.Type==KickType.Cross || intent.Type==KickType.Loft);
                float charge=request?intent.Power:0;
                var run=through?AttackingKicks.Through(this,id,direction,-1,charge,high):
                    AttackingKicks.Ground(this,id,direction,-1,charge,driven);
                float distance=Vector2.Distance(run.Point,Ball);
                float pace=10+balance*6+charge*2+(driven?3:0);
                float duration=Bound(distance/pace,high?1.05f:.31f,1.25f);
                if(distance<=duration*(driven?21:17))
                {
                    Deliver(id,run.Player,run.Point,duration,BallRadius,0,false,head?MotionKind.Header:MotionKind.FirstPass);
                    return true;
                }
            }
            // A cushion redirects the free ball. Possession still requires a subsequent reachable touch.
            var kind=head?MotionKind.HeadControl:relative>1.05f?MotionKind.Chest:
                relative>.68f?MotionKind.Thigh:MotionKind.Receive;
            var exit=Unit(p.Velocity,p.Facing);
            var velocity=p.Velocity*.78f+exit*.85f+BallVelocity*(.15f-.10f*balance);
            var queued=intent;
            ReleaseAerial(id,kind,velocity,-1.2f);
            cushionedBy=id;
            reclaimDelay=.12f;
            if(request || id==Selected)
            {
                intendedReceiver=id;
                receiverMomentum=p.Velocity;
                passDuration=((float)Math.Sqrt(1.44f+2*MatchTuning.Gravity*(height-BallRadius))-1.2f)/MatchTuning.Gravity;
                passElapsed=0;
                passPoint=ClampField(Ball+velocity*passDuration,.4f);
                if(request) intent=queued;
            }
            return true;
        }

        void ReleaseAerial(int id,MotionKind motion,Vector2 velocity,float lift,bool shot=false)
        {
            var p=Players[id];
            p.Motion.Mark(motion,Ball,Height);
            p.ContactDirection=Unit(velocity,p.Facing);
            BallVelocity=velocity;
            verticalSpeed=lift;
            bend=Vector2.Zero;
            Crossing=false;
            if(motion!=MotionKind.Punch) RecordPlay(id);
            kicker=id;
            LastTouch=p.Team;
            intendedReceiver=-1;
            pokedFrom=-1;
            intent=default;
            FlightTime=nextForecast=0;
            reclaimDelay=.24f;
            BallMode=shot?BallState.Shot:BallState.Contest;
            if(shot) foreach(var player in Players) player.KeeperCommitted=false;
            brain.Reset();
        }
    }
}
