using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public sealed partial class TeamBrain
    {
        const float SampleStep=.08f;
        readonly Vector2[] path=new Vector2[11];
        readonly float[] heights=new float[11];
        readonly float[] danger=new float[22];

        // Compare reachable points along the observed trajectory, including loose balls and parries.
        int Race(MatchModel m,int team,out Vector2 target)
        {
            int winner=-1;
            float best=float.PositiveInfinity;
            target=PressurePoint;
            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(reserved[i]) continue;
                var p=m.Players[i];
                float cost=p.Tackle.Recovery*.33f+(Presser[team]==i?-.11f:0);
                if(i==m.LastPasser && m.FlightTime<.13f) cost+=.16f;
                for(int n=0;n<path.Length;n++)
                {
                    float seconds=(n+1)*SampleStep;
                    if(heights[n]>2.25f && n<path.Length-1) continue;
                    var delta=path[n]-p.Position;
                    float closing=Vector2.Dot(p.Velocity,Unit(delta,p.Facing));
                    float ramp=(MatchTuning.Sprint-closing)/MatchTuning.Acceleration;
                    float distance=Math.Max(0,delta.Length()-.52f);
                    float read=m.LastTouch!=team ? Math.Max(0,MatchTuning.Reaction-m.FlightTime):0;
                    float lost=read*(1-Bound(closing/MatchTuning.Sprint,0,1));
                    float eta=distance/MatchTuning.Sprint+Math.Min(ramp*.5f,distance*.15f)+lost;
                    float score=Math.Max(seconds,eta)+cost+Math.Max(0,eta-seconds)*.5f;
                    if(score<best) { best=score;winner=i;target=path[n]; }
                    if(eta<=seconds) break;
                }
            }
            return winner;
        }

        // Only leave the line to block a shot we have seen and can actually reach.
        void BlockLane(MatchModel m,int team)
        {
            if(m.FlightTime<MatchTuning.Reaction) return;
            float speed=m.BallVelocity.Length();
            if(speed<4) return;
            var axis=m.BallVelocity/speed;
            int best=-1;
            float earliest=.48f;
            var point=m.Ball;
            for(int i=team*11+1;i<team*11+11;i++)
            {
                if(reserved[i]) continue;
                var p=m.Players[i];
                var offset=p.Position-m.Ball;
                float seconds=Vector2.Dot(offset,axis)/speed;
                if(seconds<0 || seconds>=earliest || Vector2.Dot(p.Facing,-axis)<.1f) continue;
                var meet=m.Ball+m.BallVelocity*seconds;
                var predicted=p.Position+p.Velocity*seconds;
                float adjust=.72f+Math.Min(4*seconds,.5f*MatchTuning.Acceleration*seconds*seconds);
                if(Vector2.DistanceSquared(meet,predicted)>adjust*adjust) continue;
                earliest=seconds;
                point=meet;
                best=i;
            }
            if(best>=0) Assign(best,Role.Block,point);
        }

        // Close from inside the ball. Prefer a teammate who can arrive balanced
        // without abandoning a dangerous run directly behind the defence.
        int ClosingDefender(MatchModel m,int team,Vector2 engage,Vector2 toward)
        {
            int pick=-1;
            float least=float.MaxValue;
            for(int i=team*11+1;i<team*11+11;i++)
            {
                if(reserved[i]) continue;
                var p=m.Players[i];
                // Estimate the first point this player can reach on the carrier's
                // observed route. Penalise trailing runs and hard changes of direction.
                var runner=m.Players[m.Owner];
                float horizon=Bound(Vector2.Distance(p.Position,m.Ball)/14,.10f,.52f);
                var future=m.Ball+Limit(runner.Velocity*horizon,4);
                var gap=future+toward*.6f-p.Position;
                float distance=gap.Length();
                float approach=Vector2.Dot(p.Velocity,Unit(gap,p.Facing));
                float trailing=Vector2.Dot(m.Ball-p.Position,toward);
                float cost=distance-.17f*approach+p.Tackle.Recovery*5+p.Jump.Landing*3;
                if(trailing>.45f && distance>2) cost+=Math.Min(4,trailing+1);
                if(Vector2.Dot(p.Facing,Unit(gap,p.Facing))<-.2f) cost+=.8f;
                if(Marked[i]>=0 && distance>3 && Roles[i]==Role.Mark &&
                    Vector2.Dot(m.Players[Marked[i]].Position-engage,toward)>2) cost+=3;
                if(i==Presser[team] && trailing<.55f) cost-=clock<commitment[i]?2.7f:1.35f;
                if(Roles[i]==Role.Cover && distance<3.2f) cost-=1.1f;
                if(cost<least){least=cost;pick=i;}
            }
            return pick;
        }

        void Defend(MatchModel m,int team,int carrier,bool changed)
        {
            int sign=team==0?1:-1;
            var goal=new Vector2(-HalfLength*sign,0);
            var toward=Unit(goal-m.Ball,new Vector2(-sign,0));
            float depth=HalfLength+m.Ball.X*sign;
            bool box=depth<22;
            bool exposed=localCount[team]<localCount[1-team];
            bool shot=m.BallMode==BallState.Shot;
            Vector2 engage;
            int press;
            if(m.Owner<0)
            {
                if(!shot)
                {
                    if(m.Crossing && m.HighBall && m.FlightTime>=MatchTuning.Reaction)
                    {
                        // Follow the observed descent, not the passer's selected teammate.
                        engage=m.Ball+Limit(m.DropPoint-m.Ball,16);
                        press=BestFit(m,team,engage,Role.Press);
                    }
                    else press=Race(m,team,out engage);
                    var keeper=m.Players[team*11];
                    if(press>=0 && (keeper.KeeperState==KeeperAction.Sweep || keeper.KeeperState==KeeperAction.Claim) &&
                        Vector2.DistanceSquared(engage,keeper.KeeperTarget)<5)
                    {
                        // Leave a clear route to the keeper and guard the second ball.
                        engage+=new Vector2(1.8f*sign,engage.Y>0?-2.5f:2.5f);
                    }
                }
                else
                {
                    BlockLane(m,team);
                    // Attack the possible second ball from the side, leaving the keeper's lane clear.
                    float side=m.BallVelocity.Y>=0?1:-1;
                    engage=goal+new Vector2(5*sign,side*3.8f);
                    press=BestFit(m,team,engage,Role.Rebound);
                }
            }
            else
            {
                var runner=m.Players[carrier];
                engage=m.Ball+Limit(runner.Velocity*.19f,1.5f);
                press=ClosingDefender(m,team,engage,toward);
                if(press<0) { Presser[team]=-1;return; }
                var defender=m.Players[press];
                float distance=Vector2.Distance(defender.Position,m.Ball);
                bool help=controlled>=0 && m.Players[controlled].Team==team &&
                    Vector2.DistanceSquared(m.Players[controlled].Position,m.Ball)<5;
                // Screen a short outlet instead of running into the keeper after a catch.
                if(m.KeeperDistributing)
                {
                    int outlet=m.Nearest(runner.Team,m.Ball,carrier,true);
                    var lane=Unit(m.Players[outlet].Position-m.Ball,toward);
                    engage=m.Ball+Unit(toward+lane,toward)*6;
                }
                else if(help)
                {
                    var side=new Vector2(-toward.Y,toward.X);
                    float flank=Vector2.Dot(m.Players[controlled].Position-m.Ball,side)>0?-1:1;
                    engage+=toward*2.25f+side*flank*2.4f;
                }
                else
                {
                    duelist=press;
                    float delay=Bound(distance/MatchTuning.Sprint,.12f,.5f);
                    var ahead=m.Ball+Limit(runner.Velocity*delay,3.6f);
                    bool beaten=Vector2.Dot(defender.Position-m.Ball,toward)<-.6f;
                    engage=ahead+toward*(beaten?2.1f:exposed?1.45f:.76f);
                }
            }
            if(press<0) { Presser[team]=-1;return; }
            Presser[team]=press;
            Assign(press,shot?Role.Rebound:Role.Press,engage);

            // Cover the duel from the goal side, not the trail of a ball already travelling past us.
            var front=m.Owner<0 && !shot?engage:PressurePoint;
            if(carrier>=0)
            {
                var runner=m.Players[carrier];
                float rush=Bound(Vector2.Dot(runner.Velocity,toward)/8,0,1);
                front=Vector2.Lerp(front,m.Ball+Limit(runner.Velocity*.44f,3.45f),rush);
            }
            var centre=Vector2.Lerp(front,goal,Bound(5.6f/Math.Max(1,Vector2.Distance(front,goal)),.13f,.56f));
            centre.Y=Bound(centre.Y*.78f,-14,14);
            if(box) centre=Vector2.Lerp(centre,goal+new Vector2(6*sign,0),.38f);
            if(carrier>=0)
            {
                // Slide behind the side the presser cannot cover, retaining a central outlet.
                var tangent=new Vector2(-toward.Y,toward.X);
                float side=Vector2.Dot(m.Players[press].Position-front,tangent);
                float cut=Vector2.Dot(m.Players[carrier].Velocity,tangent);
                centre+=tangent*Bound(cut*.32f-side*.42f,-2.3f,2.3f);
            }
            int back=BestFit(m,team,centre,Role.Cover);
            if(back>=0) Assign(back,Role.Cover,centre);

            // Prioritise the most dangerous unclaimed runs. Each mark consumes exactly one defender.
            int start=(1-team)*11;
            for(int i=start+1;i<start+11;i++)
            {
                var q=m.Players[i];
                danger[i]=float.NegativeInfinity;
                if(q.SentOff || q.Fallen>0 || i==m.Owner) continue;
                if(m.Owner<0 && Vector2.DistanceSquared(engage,q.Position)<4) continue;
                var ahead=q.Position+Limit(q.Velocity*.36f,2.6f);
                float toGoal=Vector2.Distance(ahead,goal);
                float toBall=Vector2.Distance(ahead,m.Ball);
                if(toGoal>33 && toBall>22) continue;
                float run=Vector2.Dot(q.Velocity,Unit(goal-ahead,q.Facing));
                float unguarded=Bound(Vector2.DistanceSquared(centre,ahead)*.08f,0,3);
                danger[i]=33-toGoal*.72f-toBall*.28f+run*.78f-Math.Abs(ahead.Y)*.14f+
                    unguarded+(toGoal<16?7:0);
            }
            int capacity=box?4:exposed?3:2;
            for(int n=0;n<capacity;n++)
            {
                int rival=-1;
                float priority=float.NegativeInfinity;
                for(int i=start+1;i<start+11;i++)
                    if(danger[i]>priority) {priority=danger[i];rival=i;}
                if(rival<0) break;
                danger[rival]=float.NegativeInfinity;
                var q=m.Players[rival];
                float sprint=Bound(Vector2.Dot(q.Velocity,Unit(goal-q.Position,toward))/8,0,1);
                var projected=q.Position+Limit(q.Velocity*(.24f+.2f*sprint),3.25f);
                var inside=Unit(goal-projected,new Vector2(-sign,0));
                var spot=projected+inside*(box?1.1f:1.65f);
                // Deny a direct pass to a stationary outlet while staying goal-side.
                var passLine=Unit(m.Ball-projected,inside);
                if(!box && Vector2.Dot(passLine,inside)>.15f)
                    spot+=passLine*.55f;
                int marker=BestFit(m,team,spot,Role.Mark,rival);
                if(marker<0) break;
                bool track=Vector2.Dot(q.Velocity,inside)>2 || (projected.X-m.Ball.X)*sign<0 || box;
                if(!track) spot=projected+Limit((m.Ball-projected)*.28f,4)+inside*.8f;
                else if(!box && Vector2.Dot(q.Velocity,inside)>2)
                    spot+=inside*Bound(Vector2.Dot(q.Velocity,inside)*.20f,0,1.6f);
                if(Vector2.DistanceSquared(spot,centre)<5 || Vector2.DistanceSquared(spot,engage)<5)
                    spot=projected+inside*1.25f+new Vector2(-inside.Y,inside.X)*(projected.Y*sign>0?-1.6f:1.6f);
                // Two runs into one channel need staggered defenders, not two
                // markers chasing the same patch of grass.
                for(int j=team*11+1;j<team*11+11;j++)
                {
                    if(!reserved[j] || m.Players[j].SentOff || Roles[j]!=Role.Mark) continue;
                    var space=spot-Target[j];
                    if(space.LengthSquared()<6.25f)
                        spot=Target[j]+Unit(space,new Vector2(-inside.Y,inside.X))*2.5f;
                }
                Assign(marker,track?Role.Mark:Role.Screen,spot,rival);
            }

            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(reserved[i]) continue;
                var p=m.Players[i];
                bool recover=Phases[team]==TeamPhase.Recover || (p.Position.X-m.Ball.X)*sign>1;
                if(!Reconsider(i,changed) && (Roles[i]==Role.Shape || Roles[i]==Role.Recover)) continue;
                float line=p.Slot<=4?14:p.Slot<=8?4:-9;
                float baseDepth=Bound(depth*.68f+7,7,54);
                float station=Bound(baseDepth-line+(box?5:0),4,63);
                float width=box?.47f:exposed?.59f:.71f;
                if(p.Slot<=4 && !box && carrier>=0)
                {
                    // Drop the line together when a wide runner can get in behind.
                    float drop=Bound(Vector2.Dot(m.Players[carrier].Velocity,toward)*.65f,0,4);
                    station=Math.Max(6,station-drop);
                    if(Math.Abs(m.Ball.Y)>15) width=.82f;
                }
                var target=goal+new Vector2(sign*station,p.Anchor.Y*width+Bound(m.Ball.Y*.36f,-9,9));
                if(box && p.Slot<=4) target.X=goal.X+sign*Bound(depth*.52f,4,12);
                Assign(i,recover?Role.Recover:Role.Shape,target);
            }
        }
    }
}
