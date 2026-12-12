using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public sealed partial class TeamBrain
    {
        public enum Role { Shape, Support, Run, Width, Hold, Press, Cover, Mark, Recover, Keeper, Carry,
            Receive, Screen, Overlap, Return, Rebound, Manual, Block }
        public enum TeamPhase { Defend, Recover, Contest, Counter, Build, Finish }
        public readonly Vector2[] Target=new Vector2[22];
        public readonly Role[] Roles=new Role[22];
        public readonly int[] Presser={-1,-1};
        public readonly int[] Marked=new int[22];
        public readonly TeamPhase[] Phases=new TeamPhase[2];
        public Vector2 PressurePoint { get; private set; }

        readonly Vector2[] pursuitVelocity=new Vector2[22];
        readonly Vector2[] desiredTarget=new Vector2[22];
        readonly float[] commitment=new float[22];
        readonly float[] nextDecision=new float[22];
        readonly bool[] reserved=new bool[22];
        readonly int[] localCount=new int[2];
        readonly int[] ballSide={1,-1};
        int duelist=-1;
        int previousTeam=-1, lastCarrier=-2, controlled=-1;
        BallState previousMode;
        float previousFlight;
        float clock, nextPlan, transitionEnd;
        bool initial=true;

        public void Reset() => nextPlan=clock;

        public void Restart()
        {
            previousTeam=-1;
            previousFlight=0;
            returnPlayer=-1;
            plan=new Possession{Owner=-1};
            Array.Fill(lastOutlet,-1);
            ballSide[0]=1; ballSide[1]=-1;
            lastCarrier=-2;
            initial=true;
            clock=nextPlan=transitionEnd=0;
            Array.Clear(commitment,0,22);
            Array.Clear(nextDecision,0,22);
            Array.Clear(Roles,0,22);
            Array.Clear(Stations,0,22);
            Array.Clear(inThird,0,2);
            Array.Clear(protectingBox,0,2);
            Array.Clear(Target,0,22);
            Array.Clear(desiredTarget,0,22);
            Array.Clear(zoneUntil,0,22);
            Array.Fill(Marked,-1);
            Array.Fill(Presser,-1);
        }

        public void Plan(MatchModel m,float dt,int manual=-1,bool manualCarrier=false)
        {
            clock+=dt;
            int carrier=m.Owner>=0?m.Owner:m.IntendedReceiver;
            int team=carrier>=0?m.Players[carrier].Team:-1;
            bool changed=initial || lastCarrier!=carrier || controlled!=manual || previousMode!=m.BallMode;
            if(m.Owner!=plan.Owner || manualCarrier) plan.Owner=-1;
            if(!changed && clock<nextPlan) return;
            nextPlan=clock+MatchTuning.TeamScan;
            if((m.BallMode==BallState.Shot || m.Crossing) && m.FlightTime<MatchTuning.Reaction)
                nextPlan=Math.Min(nextPlan,clock+MatchTuning.Reaction-m.FlightTime);
            controlled=manual;
            lastCarrier=carrier;
            previousMode=m.BallMode;
            if(team>=0 && previousTeam!=team)
            {
                if(previousTeam>=0) transitionEnd=clock+MatchTuning.Transition;
                previousTeam=team;
                returnPlayer=-1;
            }

            duelist=-1;
            localCount[0]=localCount[1]=0;
            PressurePoint=ClampField(m.Ball+Limit(m.BallVelocity*.16f,2.6f),.4f);
            for(int i=0;i<22;i++)
            {
                var p=m.Players[i];
                if(m.Owner<0 && changed && (previousFlight>m.FlightTime || m.FlightTime<=dt))
                    pursuitVelocity[i]=p.Velocity;
                lastTarget[i]=Target[i];
                Target[i]=desiredTarget[i];
                lastStation[i]=Stations[i];
                Stations[i]=Station.None;
                reserved[i]=p.SentOff || p.Fallen>0 || p.Slot==0 || i==manual;
                if(!p.SentOff && p.Fallen<=0 && Vector2.DistanceSquared(p.Position,m.Ball)<14*14)
                    localCount[p.Team]++;
                if(reserved[i])
                {
                    Roles[i]=p.Slot==0?Role.Keeper:i==manual?Role.Manual:Role.Hold;
                    Target[i]=desiredTarget[i]=p.Position;
                    Marked[i]=-1;
                }
            }
            previousFlight=m.FlightTime;
            if(m.Owner<0 && m.BallMode!=BallState.Shot) m.Forecast(path,heights,SampleStep);
            // Keep the shape through small touches across the centre line.
            float flank=m.Crossing && m.LastPasser>=0?m.Players[m.LastPasser].Position.Y:m.Ball.Y;
            if(Math.Abs(flank)>4 && m.BallMode!=BallState.Shot)
                ballSide[0]=ballSide[1]=Math.Sign(flank);
            for(int side=0;side<2;side++)
            {
                int sign=side==0?1:-1;
                bool transition=clock<transitionEnd;
                Phases[side]=team<0?TeamPhase.Contest:team!=side?
                    (transition?TeamPhase.Recover:TeamPhase.Defend):
                    transition?TeamPhase.Counter:m.Ball.X*sign>30?TeamPhase.Finish:TeamPhase.Build;
                float depth=sign*(team==side && m.Owner<0?m.ReceivePoint.X:m.Ball.X);
                inThird[side]=depth>(inThird[side]?27:31) || (m.Crossing && team==side && depth>23);
                protectingBox[side]=team!=side && (-sign*m.Ball.X>(protectingBox[side]?27:31) ||
                    m.Crossing && -sign*m.Ball.X>24);
                if(team==side) Attack(m,side,carrier,changed);
                else if(m.BallMode==BallState.Shot && side==m.LastTouch) FollowShot(m,side);
                else if(team<0 && inThird[side]) SecondBall(m,side);
                else Defend(m,side,m.Owner,changed);
            }
            if(m.Owner>=0 && !manualCarrier) Decide(m,m.Owner);
            if(m.BallMode==BallState.Shot || (m.Owner>=0 && m.Attacking && m.ShotPowerPreview>0))
                ClearShot(m);
            for(int side=0;side<2;side++) ReserveLanes(m,side,team==side?carrier:-1);
            initial=false;
        }

        void Assign(int id,Role role,Vector2 point,int opponent=-1)
        {
            if(role!=Roles[id] || opponent!=Marked[id])
                commitment[id]=clock+.28f+((id%11)*7%9)*.027f;
            Roles[id]=role;
            Marked[id]=opponent;
            Target[id]=desiredTarget[id]=ClampField(point,.5f);
            reserved[id]=true;
        }

        // The initiative to take a role depends on approach speed, balance and recent commitments.
        int BestFit(MatchModel m,int team,Vector2 point,Role role,int rival=-1)
        {
            int choice=-1;
            float best=float.NegativeInfinity;
            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(reserved[i]) continue;
                var p=m.Players[i];
                var delta=point-p.Position;
                float distance=delta.Length();
                float utility=-distance+.18f*Vector2.Dot(p.Velocity,Unit(delta,p.Facing))
                    -p.Tackle.Recovery*3-p.Jump.Landing*3;
                if(role==Roles[i] && Marked[i]==rival) utility+=clock<commitment[i]?2.6f:1.15f;
                // Do not pull a committed player out of another lane for a small saving.
                if(clock<commitment[i] && role!=Roles[i] && role!=Role.Press)
                    utility-=Roles[i]==Role.Mark || Roles[i]==Role.Run?2.8f:1.25f;
                if(role==Role.Mark && Roles[i]==Role.Screen && Marked[i]==rival) utility+=1.5f;
                if(role==Role.Mark || role==Role.Cover) utility+=p.Slot<=4?1.6f:p.Slot>=9?-2:0;
                if(role==Role.Run || role==Role.Overlap) utility+=p.Slot>=9?4:p.Slot<=4?-5:0;
                if(role==Role.Support && p.Slot<=4 && point.X*p.Attack>12) utility-=8;
                if(role==Role.Press && p.Tackle.Recovery>.35f) utility-=4;
                if(utility>best) { best=utility;choice=i; }
            }
            return choice;
        }

        bool Reconsider(int id,bool changed)
        {
            if(!changed && clock<nextDecision[id]) return false;
            nextDecision[id]=clock+MatchTuning.TeamScan*(2+(id%11)%3);
            return true;
        }

        internal Vector2 Movement(MatchModel m,int id,out bool sprint)
        {
            var p=m.Players[id];
            var delta=Target[id]-p.Position;
            float gap=delta.LengthSquared();
            var role=Roles[id];
            bool urgent=role==Role.Press || role==Role.Mark || role==Role.Cover || role==Role.Block ||
                role==Role.Recover || role==Role.Rebound;
            if(role==Role.Carry && id==plan.Owner)
            {
                sprint=plan.Sprint;
                return Unit(delta,p.Facing)*plan.Pace;
            }
            if(id==duelist && m.Owner>=0 && m.Players[m.Owner].Team!=p.Team &&
                Vector2.DistanceSquared(p.Position,m.Ball)<36)
            {
                sprint=Vector2.DistanceSquared(p.Position,m.Ball)>13 ||
                    Vector2.Dot(m.Ball-p.Position,m.ObservedRun)>1 ||
                    Vector2.Dot(p.Velocity,m.ObservedRun)>24 && Vector2.Dot(p.Position-m.Ball,m.ObservedRun)<7;
                return m.Contain(p,Vector2.Zero,false,sprint);
            }
            sprint=(urgent && gap>12) || ((role==Role.Run || role==Role.Overlap) && gap>36);
            // Players need to see a new delivery before changing course. Continue the previous stride.
            if(m.Owner<0 && (m.IntendedReceiver>=0 || m.BallMode==BallState.Shot) && m.LastTouch!=p.Team &&
                m.FlightTime<MatchTuning.Reaction+(p.Slot%3)*.014f)
            {
                sprint=false;
                return Limit(pursuitVelocity[id]/MatchTuning.Run,1);
            }
            if((role==Role.Hold && gap<1) ||
                (!urgent && role!=Role.Run && role!=Role.Overlap && gap<.24f))
                return Vector2.Zero;
            // A close return option checks its run so the passing angle survives the next touch.
            float pace=role==Role.Return && gap<225 && Phases[p.Team]!=TeamPhase.Counter?.56f:
                role==Role.Shape || role==Role.Width?.75f:1;
            var direction=Limit(delta*(urgent?1.4f:.67f),pace);
            // A yielding player takes a short detour only during the predicted conflict.
            if(detour[id]!=Vector2.Zero && gap>1)
                direction=Limit(direction+detour[id],pace);
            return direction;
        }
    }
}
