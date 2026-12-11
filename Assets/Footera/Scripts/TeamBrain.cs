using System;
using System.Numerics;

namespace Footera
{
    public sealed class TeamBrain
    {
        public readonly Vector2[] Target = new Vector2[22];
        public Vector2 PressurePoint { get; private set; }
        public readonly int[] Presser = new int[2];
        float untilPlan;
        public void Reset() => untilPlan = 0;

        public void Plan(MatchModel m, float dt)
        {
            untilPlan -= dt;
            if (untilPlan > 0) return;
            untilPlan = MatchTuning.TacticalInterval;
            var ball = m.Ball;
            PressurePoint=MatchModel.ClampField(ball+m.BallVelocity*.15f,.6f);
            for (int team = 0; team < 2; team++)
            {
                int carrierId = m.Owner >= 0 ? m.Owner : m.IntendedReceiver;
                bool ourBall = carrierId >= 0 && m.Players[carrierId].Team == team;
                var intercept = MatchModel.ClampField(ball + m.BallVelocity * .22f, .6f);
                int press = m.Nearest(team, intercept, -1, true);
                Presser[team] = press;
                Vector2 coverPoint = intercept - new Vector2(5.5f*m.Players[press].Attack,0);
                int coveringPlayer = m.Nearest(team,coverPoint,press,true);
                for (int i = team * 11; i < team * 11 + 11; i++)
                {
                    var p = m.Players[i];
                    Vector2 target;
                    if (p.Slot == 0)
                    {
                        float depth = MatchModel.Bound(52.5f+ball.X*p.Attack,0,75);
                        float rush = !ourBall && depth<17 && Math.Abs(ball.Y)<13 ?
                            Math.Min(5.8f,depth*.46f) : 1.8f;
                        var goal = new Vector2(-MatchModel.HalfLength*p.Attack,0);
                        target = goal + MatchModel.Unit(ball-goal,new Vector2(p.Attack,0))*rush;
                    }
                    else if (i == m.Owner)
                    {
                        var defender = m.Players[m.Nearest(1 - team, p.Position)];
                        float gap = Vector2.Distance(p.Position, defender.Position);
                        float dodge = gap < 5 ? (p.Position.Y >= defender.Position.Y ? 3 : -3) : 0;
                        target = p.Position + new Vector2(7 * p.Attack, dodge - p.Position.Y * .13f);
                    }
                    else if (m.Owner < 0 && i == m.IntendedReceiver) target = m.ReceivePoint;
                    else if (!ourBall && i == press)
                    {
                        var cover = intercept - new Vector2(2.1f*p.Attack,0);
                        bool challenge = Vector2.DistanceSquared(ball,p.Position)<30 || m.Owner<0;
                        target = challenge ? intercept : cover;
                    }
                    else if (!ourBall && i == coveringPlayer && Vector2.DistanceSquared(p.Position,coverPoint)<225)
                    {
                        // Screen the passing lane to the nearest outlet on the goal side.
                        int outlet=m.Nearest(1-team,coverPoint,carrierId,true);
                        var lane=m.Players[outlet].Position-intercept;
                        target=lane.X*p.Attack<0 ? intercept+MatchModel.Limit(lane*.55f,7) : coverPoint;
                        target=Vector2.Lerp(target,p.Anchor,.14f);
                    }
                    else
                    {
                        float advance = ball.X * .57f + (ourBall ? 13 : -4) * p.Attack;
                        target = p.Anchor + new Vector2(advance, ball.Y * .27f);
                        if (ourBall && p.Slot > 4)
                        {
                            var carrier = m.Players[carrierId];
                            float side = p.Anchor.Y >= carrier.Position.Y ? 1 : -1;
                            float forward = p.Slot > 8 ? 10 : p.Slot % 2 == 0 ? -5 : 5;
                            var support = carrier.Position + new Vector2(forward * p.Attack, side * (6 + p.Slot % 3 * 2));
                            if (Vector2.DistanceSquared(carrier.Position, target) < 320)
                                target = Vector2.Lerp(target, support, .68f);
                            if (i == m.LastPasser && m.Owner >= 0 && m.Owner != i)
                                target = Vector2.Lerp(target, carrier.Position + new Vector2(9 * p.Attack, side * 5), .65f);
                            var rival = m.Players[m.Nearest(1 - team, target)];
                            if (Vector2.DistanceSquared(target, rival.Position) < 16)
                                target += new Vector2(2.5f * p.Attack, side * 3);
                        }
                        if (!ourBall && p.Slot <= 4)
                        {
                            var rival = m.Players[m.Nearest(1 - team, target, -1, true)];
                            float line = target.X;
                            target = Vector2.Lerp(target, rival.Position - new Vector2(2.4f * p.Attack, 0), .46f);
                            target.X = MatchModel.Bound(target.X,line-3.5f,line+3.5f);
                        }
                    }
                    if (ourBall && p.Slot != 0 && i != carrierId)
                    {
                        var carrier = m.Players[carrierId];
                        bool flank = p.Slot == 1 || p.Slot == 4;
                        if (flank && Math.Abs(carrier.Position.Y)>12 && p.Anchor.Y*carrier.Position.Y>0)
                            target = new Vector2(carrier.Position.X+8*p.Attack,Math.Sign(p.Anchor.Y)*28);
                        if (p.Slot>=9 && ball.X*p.Attack>28)
                        {
                            float depth=MatchModel.Bound(ball.X*p.Attack+(p.Slot==9?8:2),31,48);
                            float post=(p.Slot==9?1:-1)*Math.Sign(ball.Y+.001f);
                            target=new Vector2(depth*p.Attack,post*(4+Math.Min(4,Math.Abs(ball.Y)*.20f)));
                        }
                        if(p.Slot>=5 && p.Slot<=8 && carrierId==m.Owner)
                            target=Support(m,p,carrier,target);
                        // The forward on the carrier's side can start between two defenders
                        // as the carrier drives forward. The other striker remains available to feet.
                        if (p.Slot>=9 && m.Owner==carrierId && carrier.Velocity.X*p.Attack>2.5f)
                        {
                            int partner=team*11+(p.Slot==9?10:9);
                            float here=Math.Abs(p.Position.Y-carrier.Position.Y);
                            float there=Math.Abs(m.Players[partner].Position.Y-carrier.Position.Y);
                            if (partner==carrierId || here<there || (here==there && p.Slot==9))
                                target=ChannelRun(m,p,carrier,target);
                        }
                        int mate=m.Nearest(team,target,i,true);
                        var gap=target-m.Players[mate].Position;
                        if(gap.LengthSquared()<16) target+=MatchModel.Unit(gap,p.Facing)*2.8f;
                    }
                    bool preparingShot = m.Owner >= 0 && team == 0 && m.Attacking && m.ShotPowerPreview > 0;
                    bool shotInFlight = m.BallMode==BallState.Shot && team==m.LastTouch;
                    if ((preparingShot || shotInFlight) && i!=(preparingShot ? m.Owner : m.LastPasser))
                    {
                        var line = preparingShot ? new Vector2(MatchModel.HalfLength*p.Attack,0)-ball : m.BallVelocity;
                        var axis=MatchModel.Unit(line,Vector2.UnitX);
                        var offset=p.Position-ball;
                        float ahead=Vector2.Dot(offset,axis);
                        var lateral=offset-axis*ahead;
                        if(ahead>0 && ahead<22 && lateral.LengthSquared()<3)
                            target=p.Position+MatchModel.Unit(lateral,new Vector2(-axis.Y,axis.X))*3;
                    }
                    Target[i] = MatchModel.ClampField(target, 1);
                }
            }
        }

        static Vector2 Support(MatchModel m,Footballer mate,Footballer carrier,Vector2 formation)
        {
            var lane=mate.Position-carrier.Position;
            float distance=lane.Length();
            if(distance<3 || distance>MatchTuning.SupportRadius) return formation;
            var axis=lane/distance;
            var side=new Vector2(-axis.Y,axis.X);
            float clearance=6;
            float occupiedSide=0;
            for(int j=(1-mate.Team)*11;j<(2-mate.Team)*11;j++)
            {
                var rival=m.Players[j].Position-carrier.Position;
                float along=Vector2.Dot(rival,axis);
                if(along<1 || along>distance+1) continue;
                float lateral=Vector2.Dot(rival,side);
                if(Math.Abs(lateral)<clearance) {clearance=Math.Abs(lateral);occupiedSide=lateral;}
            }
            if(clearance<1.8f)
                return mate.Position+side*(occupiedSide>=0?-3.4f:3.4f)+carrier.Velocity*.18f;
            // Hold an open passing angle while the carrier is facing us.
            if(Vector2.Dot(axis,carrier.Facing)>.25f && Vector2.DistanceSquared(mate.Position,formation)<25 &&
                Vector2.DistanceSquared(mate.Position,m.Players[m.Nearest(1-mate.Team,mate.Position)].Position)>
                    MatchTuning.HoldRadius*MatchTuning.HoldRadius)
                return mate.Position;
            return formation;
        }

        static Vector2 ChannelRun(MatchModel m,Footballer runner,Footballer carrier,Vector2 support)
        {
            float ahead=(runner.Position.X-carrier.Position.X)*runner.Attack;
            if (ahead<1 || ahead>24) return support;
            Footballer left=null,right=null;
            for(int i=(1-runner.Team)*11+1;i<(2-runner.Team)*11;i++)
            {
                var d=m.Players[i];
                float depth=(d.Position.X-runner.Position.X)*runner.Attack;
                if(depth < -1 || depth > 11) continue;
                if(d.Position.Y<runner.Position.Y && (left==null || left.Position.Y<d.Position.Y)) left=d;
                if(d.Position.Y>=runner.Position.Y && (right==null || right.Position.Y>d.Position.Y)) right=d;
            }
            if(left==null || right==null) return support;
            float width=right.Position.Y-left.Position.Y;
            if(width<2.8f || width>14) return support;
            var midpoint=(left.Position+right.Position)*.5f;
            return midpoint+new Vector2(4*runner.Attack,0);
        }

        public int LoftReceiver(MatchModel m,int id,Vector2 aim,bool through)
        {
            var p = m.Players[id];
            bool directed = aim.LengthSquared() > .05f;
            aim = MatchModel.Unit(aim, p.Facing);
            float best = float.NegativeInfinity;
            int result = id;
            for (int i = p.Team * 11; i < p.Team * 11 + 11; i++)
            {
                if (i == id) continue;
                var mate = m.Players[i];
                var delta = mate.Position - p.Position;
                float range = delta.Length();
                var unit = MatchModel.Unit(delta, aim);
                float dot = Vector2.Dot(aim, unit);
                const float ideal = 31;
                float score = dot * (directed ? 42 : 16) - Math.Abs(range - ideal) * (through ? .34f : .72f);
                if (directed && dot < .2f) score -= 25;
                if (range < 2) score -= 14;
                if (mate.Slot == 0 && p.Slot > 4) score -= 15;
                if (through) score += Vector2.Dot(mate.Velocity, unit) * .45f + delta.X * p.Attack * .16f;
                float pressure = Vector2.Distance(mate.Position, m.Players[m.Nearest(1 - p.Team, mate.Position)].Position);
                score += Math.Min(pressure, 5) * .65f;
                for (int j = (1 - p.Team) * 11; j < (2 - p.Team) * 11; j++)
                {
                    var rival = m.Players[j].Position - p.Position;
                    float along = Vector2.Dot(rival, unit);
                    if (along > .5f && along < range && (rival - along * unit).LengthSquared() < 1.6f)
                        score -= 1;
                }
                if (score > best) { best = score; result = i; }
            }
            return result;
        }

        public void PlayBall(MatchModel m, int id, float held)
        {
            var p = m.Players[id];
            var rival = m.Players[m.Nearest(1 - p.Team, p.Position)];
            float gap = Vector2.Distance(p.Position, rival.Position);
            if (p.Position.X * p.Attack > 33 && Math.Abs(p.Position.Y) < 18)
            {
                var keeper = m.Players[(1 - p.Team) * 11];
                m.Shoot(id, new Vector2(p.Attack, keeper.Position.Y >= 0 ? -1 : 1));
            }
            else if (p.Slot == 0 || gap < 3.4f || held > 2.6f)
                m.Pass(id, new Vector2(p.Attack, -p.Position.Y * .022f), through: gap>2 && p.Slot<=8, loft: p.Slot==0);
        }
    }
}
