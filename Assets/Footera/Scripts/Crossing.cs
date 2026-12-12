using System;
using System.Numerics;

namespace Footera
{
    public sealed partial class MatchModel
    {
        public bool CornerReady { get; private set; }
        public bool Crossing { get; private set; }
        public bool OnWing => Owner>=0 && CanCrossLow;
        public bool CanCrossLow
        {
            get
            {
                int id=Owner>=0?Owner:intendedReceiver;
                if(id<0 || Players[id].Slot==0) return false;
                var point=Owner>=0?Ball:passPoint;
                return point.X*Players[id].Attack>18 && Math.Abs(point.Y)>16;
            }
        }
        float cornerTime;
        int shortOption;
        Vector2 bend;

        void ResetDelivery()
        {
            dip=0;
            cushionedBy=-1;
            Crossing=false;
            bend=Vector2.Zero;
            nextForecast=0;
        }

        // Set-piece positions are relative to the attacking goal line and the flag.
        static readonly Vector2[] CornerShape = {
            new Vector2(100,0), new Vector2(49,-12), new Vector2(44,8), new Vector2(25,-11),
            new Vector2(21,14), new Vector2(12,8), new Vector2(13.5f,.5f), new Vector2(20,-5),
            new Vector2(8,28), new Vector2(8,6.6f), new Vector2(9,-7.2f)
        };

        // Hybrid corner defence. Only the two post runs and the penalty spot
        // have individual markers. Keep a central guard, two exits and an edge screen.
        static readonly Vector2[] CornerDefence = {
            new Vector2(1.7f,1), new Vector2(28,-14), new Vector2(32,6), new Vector2(14,-12),
            new Vector2(13,13), new Vector2(6.5f,0), new Vector2(12,.2f), new Vector2(18,-5),
            new Vector2(10.5f,25), new Vector2(6.6f,6.1f), new Vector2(7.6f,-6.7f)
        };

        // Who occupies each role in the two mirrored corner shapes, including replacements.
        readonly int[] cornerRoles=new int[22];
        void PlanCorner(int team,int side)
        {
            int start=team*11, opponents=(1-team)*11, sign=team==0?1:-1;
            int preferred=start+(side*sign>0?8:5);
            int nearby=Nearest(team,RestartSpot,-1,true);
            boundaryTaker=!Players[preferred].SentOff && Vector2.Distance(Players[preferred].Position,RestartSpot)
                <=Vector2.Distance(Players[nearby].Position,RestartSpot)+2?preferred:nearby;
            shortOption=Nearest(team,RestartSpot,boundaryTaker,true);
            for(int i=0;i<22;i++) cornerRoles[i]=i;
            AssignCornerRole(start+5,boundaryTaker);
            AssignCornerRole(start+8,shortOption);
            for(int slot=0;slot<11;slot++)
            {
                int i=cornerRoles[start+slot];
                var layout=CornerShape[slot];
                var point=new Vector2(sign*(HalfLength-layout.X),side*layout.Y);
                stations[i]=point;
                var guard=CornerDefence[slot];
                stations[opponents+slot]=new Vector2(sign*(HalfLength-guard.X),side*guard.Y);
            }
            // A pairwise exchange removes long crossing runs. Keep the original pairing
            // between each attacking station and its marker, even after an exchange.
            for(int pass=0;pass<3;pass++)
            for(int a=0;a<22;a++)
            for(int b=a+1;b<(a/11+1)*11;b++)
            {
                int i=cornerRoles[a],j=cornerRoles[b];
                if(i==boundaryTaker || j==boundaryTaker || i==shortOption || j==shortOption ||
                   Players[i].Slot==0 || Players[j].Slot==0 || Players[i].SentOff || Players[j].SentOff) continue;
                var x=Players[i].Position;
                var y=Players[j].Position;
                if(Vector2.Dot(x-y,stations[i]-stations[j])>=-4) continue;
                (stations[i],stations[j])=(stations[j],stations[i]);
                (cornerRoles[a],cornerRoles[b])=(j,i);
            }
            cornerTime=0;
        }

        void AssignCornerRole(int role,int id)
        {
            int from=Array.IndexOf(cornerRoles,id);
            (cornerRoles[from],cornerRoles[role])=(cornerRoles[role],id);
        }

        void CornerStep(float dt,Commands input)
        {
            cornerTime+=dt;
            int id=Owner;
            var taker=Players[id];
            int sign=taker.Attack, side=Math.Sign(Ball.Y);
            bool cpu=taker.Team!=0 || SimulateBoth;
            if(cpu && input.Switch)
                Selected=Nearest(0,new Vector2(-44,side*3),Selected,true);
            if(cpu && input.Move.LengthSquared()>.02f)
            {
                var controlled=Players[Selected];
                Approach(controlled,LegalStation(Selected,controlled.Position+input.Move*3,taker.Team),dt);
            }
            // Time the first runs while the taker sets up. Markers follow with a short delay.
            for(int slot=3;slot<=10;slot++)
            {
                int i=cornerRoles[taker.Team*11+slot];
                if(Players[i].SentOff || i==id || i==shortOption) continue;
                var runner=Players[i];
                var marker=Players[cornerRoles[(1-taker.Team)*11+slot]];
                var start=stations[i];
                bool post=slot==9 || slot==10;
                float delay=slot==9?0:slot==10?.23f:.42f;
                float wave=(float)Math.Sin(Math.Max(0,cornerTime-delay)*1.8f);
                var goal=start;
                if(post) goal+=new Vector2(sign*wave*1.6f,-wave*Math.Sign(start.Y)*.72f);
                else if(slot==6) goal+=new Vector2(-sign*wave,side*wave*1.7f);
                Approach(runner,goal,dt);
                var mark=stations[cornerRoles[(1-taker.Team)*11+slot]];
                if(post || slot==6) mark+=Limit((runner.Position-start)*.74f,1.4f);
                if(!marker.SentOff && (!cpu || marker!=Players[Selected] || input.Move.LengthSquared()<=.02f))
                    Approach(marker,mark,dt);
            }
            SeparateRestartPlayers();
            if(cpu && cornerTime<.55f) return;
            if(!cpu && !input.Shoot && !input.Through && !input.Lob && !input.Pass) return;
            var aim=input.Move;
            float power=input.ShotPower>0?input.ShotPower:.6f;
            bool low=input.LowShot || input.Through;
            bool shortPass=input.Pass;
            if(cpu)
            {
                float near=BoxSpace(taker.Team,new Vector2(45*sign,4*side));
                float far=BoxSpace(taker.Team,new Vector2(44*sign,-4*side));
                shortPass=Math.Max(near,far)<1.5f && BoxSpace(taker.Team,Players[shortOption].Position)>2;
                power=near>far?.36f:.82f;
                aim=new Vector2(-sign*.25f,-side);
                low=near>3 && ClearLane(taker.Team,Players[cornerRoles[taker.Team*11+9]].Position);
            }
            BeginRelease();
            if(shortPass || !Cross(id,aim,power,low,true,!cpu && input.Chip))
            {
                var point=Players[shortOption].Position;
                Deliver(id,shortOption,point,Vector2.Distance(point,Ball)/16,0,0,false,MotionKind.Pass);
            }
        }

        void Approach(Footballer p,Vector2 target,float dt)
        {
            p.PreviousPosition=p.Position;
            p.Velocity+=Limit(Limit((target-p.Position)*3,4)-p.Velocity,dt*16);
            p.Position=ClampField(p.Position+p.Velocity*dt,.5f);
            p.Facing=Unit(Ball-p.Position,p.Facing);
        }

        float BoxSpace(int team,Vector2 point) =>
            Vector2.Distance(point,Players[Nearest(1-team,point)].Position);

        bool ClearLane(int team,Vector2 target)
        {
            var line=target-Ball;
            for(int i=(1-team)*11;i<(2-team)*11;i++)
            {
                if(Players[i].SentOff) continue;
                var offset=Players[i].Position-Ball;
                float t=Bound(Vector2.Dot(offset,line)/Math.Max(.01f,line.LengthSquared()),0,1);
                if((offset-t*line).LengthSquared()<1.1f) return false;
            }
            return true;
        }

        internal bool Cross(int id,Vector2 aim,float power,bool low,bool corner=false,bool high=false,int chosen=-1,bool explicitCross=false)
        {
            if(Owner!=id) return false;
            var p=Players[id];
            int sign=p.Attack, side=Math.Sign(Ball.Y);
            float force=Bound(power<=0?.58f:power,.15f,1);
            bool early=!corner && Ball.X*sign<35;
            float across=side*(7-13*force);
            var focus=new Vector2(sign*(HalfLength-(early?12:8)+aim.X*sign*5),
                across+aim.Y*1.5f);
            var axis=Unit(aim,Unit(focus-Ball,p.Facing));
            float best=float.NegativeInfinity;
            int target=-1;
            Vector2 point=default;
            for(int i=p.Team*11+1;i<(p.Team+1)*11;i++)
            {
                var mate=Players[i];
                if((chosen>=0 && i!=chosen) || mate.SentOff || i==id || (corner && i==shortOption) || Math.Abs(mate.Position.Y)>21 ||
                    mate.Position.X*sign<(early?19:27)) continue;
                float travel=Bound(Vector2.Distance(Ball,mate.Position)/(low?24:20),.45f,2.1f);
                var predicted=mate.Position+Limit(mate.Velocity*travel*.64f,5);
                var meet=ClampField(predicted+Limit(focus-predicted,travel*(early?4:2.3f)),1);
                if(Vector2.DistanceSquared(meet,Ball)<25) continue;
                float score=Vector2.Dot(axis,Unit(meet-Ball,p.Facing))*9-
                    Vector2.Distance(meet,focus)*.68f+Math.Min(4,BoxSpace(p.Team,meet))*.78f;
                if(low && !ClearLane(p.Team,meet)) score-=4;
                if(score<=best) continue;
                best=score;target=i;point=meet;
            }
            // An early high cross can target the entering runner before anyone reaches the box.
            if(target<0 && explicitCross && high)
            {
                target=brain.LoftReceiver(this,id,aim,true,force);
                if(target==id) return false;
                var runner=Players[target];
                float travel=Bound(Vector2.Distance(Ball,runner.Position)/20,.55f,2);
                point=ClampField(runner.Position+Limit(runner.Velocity*travel*.62f+
                    new Vector2(sign*3,-side*2),travel*6),1);
            }
            if(target<0) return false;
            float distance=Vector2.Distance(Ball,point);
            float seconds=low?distance/(20+force*6):
                Bound(distance/(16+force*7)+(high?.37f:.09f),.93f,2.25f);
            if(explicitCross && high)
            {
                seconds=Math.Max(seconds,Math.Max(1.35f-.28f*force,distance/(21+force*7)));
                if(side==0) side=aim.Y>0?-1:1;
            }
            float arrival=low?0:high?2.12f:1.84f+.24f*force;
            Deliver(id,target,point,seconds,arrival,low?0:side*sign*(corner?3.6f:2.3f),true,low && explicitCross?MotionKind.LowCross:MotionKind.Cross);
            return true;
        }

        // Solve once at release. Only gravity, drag, spin and real contacts act during flight.
        void Deliver(int id,int target,Vector2 point,float seconds,float arrival,float curve,bool cross,MotionKind motion)
        {
            var p=Players[id];
            if(cross) point=PlacePass(p,point,true);
            var line=point-Ball;
            float t=Math.Max(.12f,seconds);
            bool air=arrival>BallRadius || Height>BallRadius+.1f;
            var axis=Unit(line,p.Facing);
            bend=new Vector2(-axis.Y,axis.X)*curve;
            float drag=air?MatchTuning.AirDrag:MatchTuning.RollDrag;
            BallVelocity=line/t+(axis*drag-bend)*(.5f*t);
            verticalSpeed=air?(Math.Max(BallRadius,arrival)-Height)/t+MatchTuning.Gravity*.5f*t:0;
            p.ContactDirection=Unit(BallVelocity,p.Facing);
            if(motion==MotionKind.Cross || motion==MotionKind.LowCross || motion==MotionKind.Pass)
            {
                p.Facing=p.ContactDirection;
                p.KickPose=.28f;
            }
            p.Motion.Mark(motion,Ball,Height);
            RecordPlay(id);
            Crossing=cross;
            passPoint=point;
            passDuration=t;
            passElapsed=FlightTime=nextForecast=0;
            cushionedBy=-1;
            intendedReceiver=target;
            receiverMomentum=Players[target].Velocity;
            kicker=id;
            LastTouch=p.Team;
            reclaimDelay=.26f;
            if(motion!=MotionKind.ThrowIn) report[p.Team].Passes++;
            BallMode=air?BallState.LoftPass:BallState.GroundPass;
            Owner=-1;
            protecting=false;
            intent=default;
            if(p.Team==0) Selected=target;
            brain.Reset();
        }
    }
}
