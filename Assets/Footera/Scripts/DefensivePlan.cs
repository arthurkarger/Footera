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
                    float eta=distance/MatchTuning.Sprint+Math.Min(ramp*.5f,distance*.15f);
                    float score=Math.Max(seconds,eta)+cost+Math.Max(0,eta-seconds)*.5f;
                    if(score<best) { best=score;winner=i;target=path[n]; }
                    if(eta<=seconds) break;
                }
            }
            return winner;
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
                    press=Race(m,team,out engage);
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
                press=BestFit(m,team,engage,Role.Press);
                if(press<0) { Presser[team]=-1;return; }
                var defender=m.Players[press];
                float distance=Vector2.Distance(defender.Position,m.Ball);
                bool help=controlled>=0 && m.Players[controlled].Team==team &&
                    Vector2.DistanceSquared(m.Players[controlled].Position,m.Ball)<5;
                if(help) engage+=toward*1.6f+new Vector2(0,m.Players[controlled].Position.Y>m.Ball.Y?-1.5f:1.5f);
                else if(distance>3)
                    engage+=toward*(exposed?1.95f:.86f);
                else
                {
                    // Contain a carrier moving sideways instead of lunging into the previous touch.
                    var approach=Unit(m.Ball-defender.Position,defender.Facing);
                    float closing=Vector2.Dot(defender.Velocity-runner.Velocity,approach);
                    bool shield=runner.Dribble.Shield>.35f;
                    engage=m.Ball+Limit(runner.Velocity*.11f,.8f)+toward*(shield || closing>4?.90f:.48f);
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
            int back=BestFit(m,team,centre,Role.Cover);
            if(back>=0) Assign(back,Role.Cover,centre);

            // Prioritise the most dangerous unclaimed runs. Each mark consumes exactly one defender.
            int start=(1-team)*11;
            for(int i=start+1;i<start+11;i++)
            {
                var q=m.Players[i];
                danger[i]=float.NegativeInfinity;
                if(q.SentOff || q.Fallen>0 || i==m.Owner) continue;
                if(i==carrier && Vector2.DistanceSquared(engage,q.Position)<9) continue;
                var ahead=q.Position+Limit(q.Velocity*.36f,2.6f);
                float toGoal=Vector2.Distance(ahead,goal);
                float toBall=Vector2.Distance(ahead,m.Ball);
                if(toGoal>33 && toBall>22) continue;
                float run=Vector2.Dot(q.Velocity,Unit(goal-ahead,q.Facing));
                danger[i]=33-toGoal*.72f-toBall*.28f+run*.78f-Math.Abs(ahead.Y)*.14f+
                    (i==carrier?6:0)+(toGoal<16?7:0);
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
                if(!track) spot=Vector2.Lerp(projected,m.Ball,.28f)+inside*.8f;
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
                var target=goal+new Vector2(sign*station,p.Anchor.Y*width+Bound(m.Ball.Y*.36f,-9,9));
                if(box && p.Slot<=4) target.X=goal.X+sign*Bound(depth*.52f,4,12);
                Assign(i,recover?Role.Recover:Role.Shape,target);
            }
        }
    }
}
