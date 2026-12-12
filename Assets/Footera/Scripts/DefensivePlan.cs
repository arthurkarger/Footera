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
                var gap=engage-p.Position;
                float distance=gap.Length();
                float approach=Vector2.Dot(p.Velocity,Unit(gap,p.Facing));
                float cost=distance-.17f*approach+p.Tackle.Recovery*5+p.Jump.Landing*3;
                if(distance>2.4f && Vector2.Dot(gap,toward)>1) cost+=1.9f;
                if(Marked[i]>=0 && distance>3 && Roles[i]==Role.Mark &&
                    Vector2.Dot(m.Players[Marked[i]].Position-engage,toward)>2) cost+=3;
                if(i==Presser[team]) cost-=clock<commitment[i]?2.7f:1.35f;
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
                else if(help) engage+=toward*1.6f+new Vector2(0,m.Players[controlled].Position.Y>m.Ball.Y?-1.5f:1.5f);
                else if(distance>3)
                {
                    float delay=Bound(distance/MatchTuning.Sprint,.18f,.5f);
                    var ahead=m.Ball+Limit(runner.Velocity*delay,3.6f);
                    bool beaten=Vector2.Dot(defender.Position-m.Ball,toward)<-.6f;
                    engage=ahead+toward*(beaten?2.1f:exposed?1.45f:.76f);
                }
                else
                {
                    // Contain a carrier moving sideways instead of lunging into the previous touch.
                    var approach=Unit(m.Ball-defender.Position,defender.Facing);
                    float closing=Vector2.Dot(defender.Velocity-runner.Velocity,approach);
                    bool shield=runner.Dribble.Shield>.35f;
                    engage=m.Ball+Limit(runner.Velocity*.11f,.8f)+toward*(shield || closing>4?.90f:.48f);
                    var chase=runner.Position-defender.Position;
                    if(Vector2.Dot(runner.Facing,Unit(chase,approach))>.65f &&
                        Vector2.Dot(runner.Velocity,toward)>1.5f)
                    {
                        var shoulder=new Vector2(-runner.Facing.Y,runner.Facing.X);
                        float flank=Vector2.Dot(shoulder,chase)>0?-1:1;
                        engage=runner.Position+Limit(runner.Velocity*.32f,2.4f)+shoulder*flank*1.15f;
                    }
                }
            }
            if(press<0) { Presser[team]=-1;return; }
            Presser[team]=press;
            Assign(press,shot?Role.Rebound:Role.Press,engage);

            // Cover the duel from the goal side, not the trail of a ball already travelling past us.
            var front=m.Owner<0 && !shot?engage:PressurePoint;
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
                var projected=q.Position+Limit(q.Velocity*.25f,1.8f);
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
