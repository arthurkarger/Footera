using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public sealed partial class TeamBrain
    {
        public enum Role { Shape, Support, Run, Width, Hold, Press, Cover, Mark, Recover, Keeper, Carry,
            Receive, Screen, Overlap, Return, Rebound, Manual }
        public enum TeamPhase { Defend, Recover, Contest, Counter, Build, Finish }
        public readonly Vector2[] Target=new Vector2[22];
        public readonly Role[] Roles=new Role[22];
        public readonly int[] Presser={-1,-1};
        public readonly int[] Marked=new int[22];
        public readonly TeamPhase[] Phases=new TeamPhase[2];
        public Vector2 PressurePoint { get; private set; }

        readonly Vector2[] pursuitVelocity=new Vector2[22];
        readonly float[] commitment=new float[22];
        readonly float[] nextDecision=new float[22];
        readonly bool[] reserved=new bool[22];
        readonly int[] localCount=new int[2];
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
            lastCarrier=-2;
            initial=true;
            clock=nextPlan=transitionEnd=0;
            Array.Clear(commitment,0,22);
            Array.Clear(nextDecision,0,22);
            Array.Clear(Roles,0,22);
            Array.Fill(Marked,-1);
            Array.Fill(Presser,-1);
        }

        public void Plan(MatchModel m,float dt,int manual=-1)
        {
            clock+=dt;
            int carrier=m.Owner>=0?m.Owner:m.IntendedReceiver;
            int team=carrier>=0?m.Players[carrier].Team:-1;
            bool changed=initial || lastCarrier!=carrier || controlled!=manual || previousMode!=m.BallMode;
            if(!changed && clock<nextPlan) return;
            nextPlan=clock+MatchTuning.TeamScan;
            controlled=manual;
            lastCarrier=carrier;
            previousMode=m.BallMode;
            if(team>=0 && previousTeam!=team)
            {
                if(previousTeam>=0) transitionEnd=clock+MatchTuning.Transition;
                previousTeam=team;
                returnPlayer=-1;
            }

            localCount[0]=localCount[1]=0;
            PressurePoint=ClampField(m.Ball+Limit(m.BallVelocity*.16f,2.6f),.4f);
            for(int i=0;i<22;i++)
            {
                var p=m.Players[i];
                if(m.Owner<0 && changed && (previousFlight>m.FlightTime || m.FlightTime<=dt))
                    pursuitVelocity[i]=p.Velocity;
                reserved[i]=p.SentOff || p.Fallen>0 || p.Slot==0 || i==manual;
                if(!p.SentOff && p.Fallen<=0 && Vector2.DistanceSquared(p.Position,m.Ball)<14*14)
                    localCount[p.Team]++;
                if(reserved[i])
                {
                    Roles[i]=p.Slot==0?Role.Keeper:i==manual?Role.Manual:Role.Hold;
                    Target[i]=p.Position;
                    Marked[i]=-1;
                }
            }
            previousFlight=m.FlightTime;
            if(m.Owner<0 && m.BallMode!=BallState.Shot) m.Forecast(path,heights,SampleStep);
            for(int side=0;side<2;side++)
            {
                int sign=side==0?1:-1;
                bool transition=clock<transitionEnd;
                Phases[side]=team<0?TeamPhase.Contest:team!=side?
                    (transition?TeamPhase.Recover:TeamPhase.Defend):
                    transition?TeamPhase.Counter:m.Ball.X*sign>30?TeamPhase.Finish:TeamPhase.Build;
                if(team==side) Attack(m,side,carrier,changed);
                else if(m.BallMode==BallState.Shot && side==m.LastTouch) FollowShot(m,side);
                else Defend(m,side,carrier,changed);
            }
            if(m.BallMode==BallState.Shot || (m.Owner>=0 && m.Attacking && m.ShotPowerPreview>0))
                ClearShot(m);
            initial=false;
        }

        void Assign(int id,Role role,Vector2 point,int opponent=-1)
        {
            if(role!=Roles[id] || opponent!=Marked[id])
                commitment[id]=clock+.28f+((id%11)*7%9)*.027f;
            Roles[id]=role;
            Marked[id]=opponent;
            Target[id]=ClampField(point,.5f);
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
            bool urgent=role==Role.Press || role==Role.Mark || role==Role.Recover || role==Role.Rebound;
            sprint=(urgent && gap>12) || ((role==Role.Run || role==Role.Overlap) && gap>36) ||
                (role==Role.Carry && Phases[p.Team]==TeamPhase.Counter && gap>25);
            // Players need to see a new delivery before changing course. Continue the previous stride.
            if(m.Owner<0 && m.IntendedReceiver>=0 && m.LastTouch!=p.Team &&
                m.FlightTime<MatchTuning.Reaction+(p.Slot%3)*.014f)
            {
                sprint=false;
                return Limit(pursuitVelocity[id]/MatchTuning.Run,1);
            }
            if(role==Role.Hold && gap<1) return Vector2.Zero;
            // A close return option checks its run so the passing angle survives the next touch.
            float pace=role==Role.Return && gap<225 && Phases[p.Team]!=TeamPhase.Counter?.56f:
                role==Role.Shape || role==Role.Width?.75f:1;
            return Limit(delta*(urgent?1.4f:.67f),pace);
        }
    }
}
