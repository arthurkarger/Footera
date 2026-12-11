using System;
using System.Numerics;

namespace Footera
{
    public sealed class TeamBrain
    {
        public readonly Vector2[] Target = new Vector2[22];
        public Vector2 PressurePoint { get; private set; }
        public readonly int[] Presser = new int[2];
        public enum Role { Shape, Support, Run, Width, Hold, Press, Cover, Mark, Recover, Keeper, Carry, Receive }
        public readonly Role[] Roles = new Role[22];
        readonly float[] commitment = new float[22];
        readonly int[] marks = new int[22];
        readonly bool[] claimed = new bool[22];
        readonly float[] transition = new float[2];
        readonly int[] previousPress = { -1, -1 };
        readonly int[] previousCover = { -1, -1 };
        int possessionTeam = -2;
        int lastCarrier = -1;
        float untilPlan;
        public void Reset() => untilPlan = 0;
        public void Restart()
        {
            Reset();
            possessionTeam = -2;
            lastCarrier = -1;
            for (int i=0;i<22;i++) { commitment[i]=0; Roles[i]=Role.Shape; marks[i]=-1; }
            for (int t=0;t<2;t++) { previousPress[t]=previousCover[t]=-1; transition[t]=0; }
        }

        static float Clamp(float n,float min,float max) => MatchModel.Bound(n,min,max);
        static Vector2 Unit(Vector2 v,Vector2 fallback) => MatchModel.Unit(v,fallback);
        static Vector2 Limit(Vector2 v,float max) => MatchModel.Limit(v,max);

        int PickPresser(MatchModel m,int team,Vector2 intercept)
        {
            int winner=team*11+1;
            float best=float.PositiveInfinity;
            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(m.Players[i].SentOff) continue;
                var p=m.Players[i];
                var delta=intercept-p.Position;
                float distance=delta.Length();
                float toward=Vector2.Dot(p.Velocity,Unit(delta,p.Facing));
                float score=distance/7.8f-.055f*toward;
                if(p.Tackle.Recovery>0) score+=.34f;
                if(p.Slot<=4 && distance>10) score+=.22f;
                if(previousPress[team]==i) score-=.27f;
                if(score<best) {best=score;winner=i;}
            }
            return winner;
        }

        int PickCover(MatchModel m,int team,int press,Vector2 point)
        {
            int winner=team*11+1;
            float best=float.PositiveInfinity;
            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(i==press)continue;
                if(m.Players[i].SentOff) continue;
                var p=m.Players[i];
                float score=Vector2.Distance(p.Position,point)+(p.Slot>=9?3:0);
                if(i==previousCover[team])score-=2;
                if(score<best){best=score;winner=i;}
            }
            return winner;
        }

        static float Lane(MatchModel m,int team,Vector2 from,Vector2 to)
        {
            var d=to-from;
            float length=d.Length();
            if(length<.1f)return 0;
            var axis=d/length;
            float clearance=6;
            for(int j=(1-team)*11+1;j<(2-team)*11;j++)
            {
                if(m.Players[j].SentOff) continue;
                var p=m.Players[j];
                float along=Vector2.Dot(p.Position-from,axis);
                if(along<.8f || along>length+.8f)continue;
                var predicted=p.Position+Limit(p.Velocity*Math.Min(.35f,along/22),1.6f);
                float t=Clamp(Vector2.Dot(predicted-from,axis),0,length);
                clearance=Math.Min(clearance,Vector2.Distance(predicted,from+axis*t));
            }
            return clearance;
        }

        static float Space(MatchModel m,int team,Vector2 point)
        {
            float space=9;
            for(int j=(1-team)*11+1;j<(2-team)*11;j++)
                if(!m.Players[j].SentOff) space=Math.Min(space,Vector2.Distance(point,m.Players[j].Position));
            return space;
        }

        static float Crowding(MatchModel m,int id,Vector2 point)
        {
            float cost=0;
            int team=m.Players[id].Team;
            for(int j=team*11+1;j<(team+1)*11;j++)
            {
                if(j==id)continue;
                if(m.Players[j].SentOff) continue;
                float distance=Vector2.Distance(point,m.Players[j].Position);
                cost+=Math.Max(0,4.5f-distance)*.65f;
            }
            return cost;
        }

        float AttackValue(MatchModel m,int id,Footballer carrier,Vector2 point,Vector2 shape,Role role)
        {
            var p=m.Players[id];
            point=MatchModel.ClampField(point,1);
            float range=Vector2.Distance(carrier.Position,point);
            float ahead=(point.X-carrier.Position.X)*p.Attack;
            float score=Lane(m,p.Team,carrier.Position,point)*1.35f+
                Math.Min(6,Space(m,p.Team,point))*.85f-Crowding(m,id,point)-
                Math.Abs(range-(p.Slot>=9?19:13))*.24f-
                Vector2.Distance(point,p.Position)*.13f-Vector2.Distance(point,shape)*.10f;
            score+=Clamp(ahead,-10,20)*.085f;
            if(range<5)score-=4;
            if(role==Role.Run) score+=p.Slot>=9?1.5f:p.Slot<=4?-3:.2f;
            if(role==Role.Width && Math.Abs(carrier.Position.Y)<18)score+=.8f;
            if(role==Role.Hold && range>=7 && range<=20)score+=.8f;
            if(role==Roles[id] && commitment[id]>0)score+=1.7f;
            if(role==Role.Run && transition[p.Team]>0)score+=.8f;
            if(p.Slot<=4 && ahead>8)score-=3;
            return score;
        }

        void Consider(MatchModel m,int id,Footballer carrier,Vector2 shape,Vector2 point,Role role,
            ref Vector2 bestPoint,ref Role bestRole,ref float best)
        {
            float value=AttackValue(m,id,carrier,point,shape,role);
            if(value>best){best=value;bestPoint=point;bestRole=role;}
        }

        Vector2 AttackSupport(MatchModel m,int id,Footballer carrier,Vector2 shape,out Role role)
        {
            var p=m.Players[id];
            var forward=new Vector2(p.Attack,0);
            float side=p.Anchor.Y>=carrier.Position.Y?1:-1;
            if(Math.Abs(p.Anchor.Y-carrier.Position.Y)<1)side=p.Slot%2==0?1:-1;
            var lateral=new Vector2(0,side);
            var bestPoint=shape;
            Role bestRole=Role.Shape;
            float best=AttackValue(m,id,carrier,shape,shape,bestRole);
            Consider(m,id,carrier,shape,p.Position,Role.Hold,ref bestPoint,ref bestRole,ref best);
            // Nearby midfielders present a triangle rather than occupying the same lane.
            if(Vector2.Distance(p.Position,carrier.Position)<30 && p.Slot>=5)
            {
                Consider(m,id,carrier,shape,carrier.Position+forward*6+lateral*9,Role.Support,ref bestPoint,ref bestRole,ref best);
                Consider(m,id,carrier,shape,carrier.Position-forward*7+lateral*8,Role.Support,ref bestPoint,ref bestRole,ref best);
                Consider(m,id,carrier,shape,carrier.Position+forward*13+lateral*12,Role.Run,ref bestPoint,ref bestRole,ref best);
                if(id==m.LastPasser)
                    Consider(m,id,carrier,shape,carrier.Position+forward*9+lateral*5,Role.Run,ref bestPoint,ref bestRole,ref best);
            }
            if(p.Slot>=9)
            {
                Consider(m,id,carrier,shape,p.Position+forward*10+lateral*4,Role.Run,ref bestPoint,ref bestRole,ref best);
                Consider(m,id,carrier,shape,shape+lateral*7,Role.Width,ref bestPoint,ref bestRole,ref best);
            }
            if(Math.Abs(p.Anchor.Y)>13 && (p.Slot>=5 || Math.Abs(carrier.Position.Y)>12))
                Consider(m,id,carrier,shape,new Vector2(shape.X,Math.Sign(p.Anchor.Y)*29),Role.Width,ref bestPoint,ref bestRole,ref best);
            role=bestRole;
            return bestPoint;
        }

        Vector2 MarkThreat(MatchModel m,int id,int carrier,Vector2 shape,out Role role)
        {
            var p=m.Players[id];
            int threat=-1;
            float best=float.NegativeInfinity;
            for(int j=(1-p.Team)*11+1;j<(2-p.Team)*11;j++)
            {
                if(j==carrier || claimed[j])continue;
                if(m.Players[j].SentOff) continue;
                var q=m.Players[j];
                float distance=Vector2.Distance(q.Position,shape);
                if(distance>20)continue;
                float danger=Clamp(-q.Position.X*p.Attack+25,0,75)*.13f-distance*.40f-
                    Math.Abs(q.Position.Y)*.07f+Math.Max(0,-q.Velocity.X*p.Attack)*.32f;
                if(j==marks[id])danger+=1.8f;
                if(danger>best){best=danger;threat=j;}
            }
            if(threat<0 || best< -2.5f)
            {
                marks[id]=-1;role=Role.Recover;return shape;
            }
            marks[id]=threat;claimed[threat]=true;
            var rival=m.Players[threat];
            var predicted=rival.Position+Limit(rival.Velocity*.26f,2.2f);
            var goal=new Vector2(-MatchModel.HalfLength*p.Attack,0);
            var goalSide=predicted+Unit(goal-predicted,new Vector2(-p.Attack,0))*2.2f;
            role=Role.Mark;
            return Vector2.Lerp(shape,goalSide,p.Slot<=4?.64f:.44f);
        }

        Vector2 CarryTarget(MatchModel m,int id)
        {
            var p=m.Players[id];
            var f=new Vector2(p.Attack,0);
            var side=new Vector2(0,1);
            Vector2 result=p.Position+f*8;
            float best=float.NegativeInfinity;
            for(int k=-2;k<=2;k++)
            {
                var point=MatchModel.ClampField(p.Position+f*(8-Math.Abs(k)*1.3f)+side*k*4,1);
                float score=Space(m,p.Team,point)*1.2f+Lane(m,p.Team,p.Position,point)*1.3f-
                    Math.Abs(point.Y)*.05f-Vector2.Distance(point,Target[id])*.035f;
                if(score>best){best=score;result=point;}
            }
            return result;
        }

        public void Plan(MatchModel m, float dt)
        {
            untilPlan -= dt;
            for(int i=0;i<22;i++)commitment[i]=Math.Max(0,commitment[i]-dt);
            for(int t=0;t<2;t++){transition[t]=Math.Max(0,transition[t]-dt);}
            int activeCarrier=m.Owner>=0?m.Owner:m.IntendedReceiver;
            int activeTeam=activeCarrier>=0?m.Players[activeCarrier].Team:-1;
            bool changed=activeTeam!=possessionTeam || activeCarrier!=lastCarrier;
            if(changed)
            {
                if(activeTeam!=possessionTeam)
                {
                    for(int t=0;t<2;t++){transition[t]=.9f;previousPress[t]=previousCover[t]=-1;}
                    for(int i=0;i<22;i++){commitment[i]=0;marks[i]=-1;}
                }
                possessionTeam=activeTeam;lastCarrier=activeCarrier;
            }
            if (untilPlan > 0 && !changed) return;
            untilPlan = MatchTuning.TacticalInterval;
            Array.Clear(claimed,0,claimed.Length);
            var ball = m.Ball;
            PressurePoint=MatchModel.ClampField(ball+m.BallVelocity*.15f,.6f);
            for (int team = 0; team < 2; team++)
            {
                int carrierId = m.Owner >= 0 ? m.Owner : m.IntendedReceiver;
                bool ourBall = carrierId >= 0 && m.Players[carrierId].Team == team;
                var intercept = MatchModel.ClampField(ball + m.BallVelocity * .22f, .6f);
                bool flight=m.HighBall && m.BallMode!=BallState.Shot && m.FlightTime>=MatchTuning.Reaction;
                if(flight) intercept=MatchModel.ClampField(ball+Limit(m.DropPoint-ball,13),.5f);
                int press = PickPresser(m,team,intercept);
                Presser[team] = press;
                previousPress[team]=press;
                Vector2 coverPoint = MatchModel.ClampField(intercept - new Vector2(5.5f*m.Players[press].Attack,0),1);
                int coveringPlayer = PickCover(m,team,press,coverPoint);
                previousCover[team]=coveringPlayer;
                for (int i = team * 11; i < team * 11 + 11; i++)
                {
                    if(m.Players[i].SentOff) continue;
                    var p = m.Players[i];
                    Vector2 target;
                    Role role=Role.Shape;
                    if (p.Slot == 0)
                    {
                        float depth = MatchModel.Bound(52.5f+ball.X*p.Attack,0,75);
                        float rush = !ourBall && depth<17 && Math.Abs(ball.Y)<13 ?
                            Math.Min(5.8f,depth*.46f) : 1.8f;
                        var goal = new Vector2(-MatchModel.HalfLength*p.Attack,0);
                        role=Role.Keeper;
                        target = goal + MatchModel.Unit(ball-goal,new Vector2(p.Attack,0))*rush;
                        // Cover the ball-to-goal angle, but never leave the goal on a shot.
                        if(m.Owner>=0 && !ourBall && depth<15 && Math.Abs(ball.Y)<12)
                        {
                            float gap=Space(m,1-team,ball);
                            if(gap>3.5f && Vector2.Distance(ball,p.Position)<11)
                                target=goal+Unit(ball-goal,new Vector2(p.Attack,0))*Math.Min(8,depth*.65f);
                        }
                    }
                    else if (i == m.Owner)
                    {
                        role=Role.Carry;
                        target=CarryTarget(m,i);
                    }
                    else if (m.Owner < 0 && i == m.IntendedReceiver) { role=Role.Receive; target = m.ReceivePoint; }
                    else if (!ourBall && i == press)
                    {
                        role=Role.Press;
                        var cover = intercept - new Vector2(2.1f*p.Attack,0);
                        bool challenge = Vector2.DistanceSquared(ball,p.Position)<30 || m.Owner<0;
                        target = challenge ? intercept : cover;
                    }
                    else if (!ourBall && i == coveringPlayer && Vector2.DistanceSquared(p.Position,coverPoint)<225)
                    {
                        role=Role.Cover;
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
                        if(!ourBall)
                        {
                            target.Y*=.88f;
                            if(p.Slot<=8) target=MarkThreat(m,i,carrierId,target,out role);
                            else role=Role.Recover;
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
                        target=AttackSupport(m,i,carrier,target,out role);
                        // The forward on the carrier's side can start between two defenders
                        // as the carrier drives forward. The other striker remains available to feet.
                        if (p.Slot>=9 && m.Owner==carrierId && carrier.Velocity.X*p.Attack>2.5f)
                        {
                            int partner=team*11+(p.Slot==9?10:9);
                            float here=Math.Abs(p.Position.Y-carrier.Position.Y);
                            float there=Math.Abs(m.Players[partner].Position.Y-carrier.Position.Y);
                            if (m.Players[partner].SentOff || partner==carrierId || here<there || (here==there && p.Slot==9))
                            {
                                var channel=ChannelRun(m,p,carrier,target);
                                if(Vector2.DistanceSquared(channel,target)>.01f)
                                {target=channel;role=Role.Run;}
                            }
                        }
                        int mate=m.Nearest(team,target,i,true);
                        var gap=target-m.Players[mate].Position;
                        if(gap.LengthSquared()<16) target+=MatchModel.Unit(gap,p.Facing)*2.8f;
                    }
                    bool delivery=ourBall && (m.OnWing || m.Crossing);
                    if(delivery && i!=carrierId && i!=m.LastPasser && p.Slot>=6)
                    {
                        float side=m.Crossing?Math.Sign(m.Players[m.LastPasser].Position.Y):Math.Sign(ball.Y);
                        if(p.Slot>=9)
                        {
                            bool near=p.Slot==9;
                            target=new Vector2(p.Attack*(near?45:43),side*(near?3.4f:-4.5f));
                            role=Role.Run;
                        }
                        else if(p.Slot==6 || p.Slot==7)
                        {
                            target=new Vector2(p.Attack*(p.Slot==6?37:40),side*(p.Slot==6?-7:1));
                            role=Role.Support;
                        }
                    }
                    if(m.BallMode==BallState.Shot && team==m.LastTouch && i!=m.LastPasser && p.Slot>=9)
                    {
                        // Follow up on opposite sides of the keeper without crossing the shot line.
                        target=new Vector2(46*p.Attack,p.Slot==9?4:-4);
                        role=Role.Run;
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
                    target=MatchModel.ClampField(target,1);
                    bool urgent=delivery || flight || role==Role.Press || role==Role.Cover || Roles[i]==Role.Press || Roles[i]==Role.Cover ||
                        role==Role.Receive || role==Role.Carry || role==Role.Keeper ||
                        preparingShot || shotInFlight || changed;
                    // Commit to an off-ball decision briefly, with immediate transitions for urgent tasks.
                    if(!urgent && commitment[i]>0 && Roles[i]!=role &&
                        Vector2.DistanceSquared(p.Position,Target[i])>2.25f)
                        continue;
                    if(Roles[i]!=role || changed)commitment[i]=role==Role.Run?.65f:.38f;
                    Roles[i]=role;
                    Target[i]=target;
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
                if(m.Players[j].SentOff) continue;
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
                if(m.Players[i].SentOff) continue;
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
                if(m.Players[i].SentOff) continue;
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
                    if(m.Players[j].SentOff) continue;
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
            var p=m.Players[id];
            if(m.Owner!=id)return;
            var forward=new Vector2(p.Attack,0);
            var goal=new Vector2(MatchModel.HalfLength*p.Attack,0);
            float range=Vector2.Distance(p.Position,goal);
            float pressure=Space(m,p.Team,p.Position);
            float angle=Math.Abs(goal.X-p.Position.X)/Math.Max(1,range);
            float shotLane=Lane(m,p.Team,m.Ball,goal);
            float best=2.0f+Math.Min(5,Space(m,p.Team,Target[id]))*.42f+
                Math.Min(4,pressure)*.24f-held*.65f;
            int action=0;
            Vector2 aim=forward;
            float power=.65f;
            bool low=false,finesse=false;
            if(p.Slot!=0 && range<29)
            {
                float score=9-range*.27f+angle*2+Math.Min(3,shotLane)*.9f+
                    Math.Min(4,pressure)*.32f;
                if(range<12)score+=2;
                if(angle<.42f)score-=3;
                if(score>best)
                {
                    var keeper=m.Players[(1-p.Team)*11];
                    aim=new Vector2(p.Attack,keeper.Position.Y>=0?-.9f:.9f);
                    action=1;best=score;
                    power=Clamp(.45f+range*.012f,.48f,.85f);
                    low=range<13;finesse=!low && angle>.55f && pressure>2;
                }
            }
            for(int j=p.Team*11+1;j<(p.Team+1)*11;j++)
            {
                if(j==id)continue;
                if(m.Players[j].SentOff) continue;
                var mate=m.Players[j];
                var delta=mate.Position-p.Position;
                float distance=delta.Length();
                if(distance<3 || distance>42)continue;
                var point=mate.Position+Limit(mate.Velocity*.25f,2);
                float clear=Lane(m,p.Team,m.Ball,point);
                float space=Space(m,p.Team,point);
                float advance=Vector2.Dot(delta,forward);
                float score=1.4f+Math.Min(3.5f,clear)*1.2f+Math.Min(6,space)*.55f+
                    Clamp(advance,-15,22)*.11f-Math.Abs(distance-14)*.09f;
                if(clear<.85f)score-=3.6f;
                if(pressure<2.5f && distance<18)score+=1.4f;
                if(advance<0 && pressure<2)score+=1.15f;
                if(j==m.LastPasser && held<.7f)score-=1.1f;
                if(p.Slot==0)score+=3;
                if(held>2.2f)score+=1.5f;
                if(score>best){best=score;action=2;aim=Unit(delta,forward);}
                if(advance>5 && distance>9 && distance<31)
                {
                    var runPoint=MatchModel.ClampField(point+forward*7,1);
                    float runSpace=Space(m,p.Team,runPoint);
                    float runLane=Lane(m,p.Team,m.Ball,runPoint);
                    float runScore=score+Math.Min(5,runSpace)*.46f+Math.Min(3,runLane)*.6f-
                        Math.Min(3,clear)*.65f-1.4f;
                    if(Vector2.Dot(mate.Velocity,forward)>2)runScore+=1.35f;
                    if(Roles[j]==Role.Run)runScore+=.75f;
                    if(runLane<1)runScore-=3;
                    if(runScore>best){best=runScore;action=3;aim=Unit(runPoint-m.Ball,forward);}
                }
                if(m.OnWing && mate.Position.X*p.Attack>30 && Math.Abs(mate.Position.Y)<13)
                {
                    float crossValue=6.4f+Math.Min(space,5)*.64f+Math.Min(4,Math.Abs(p.Position.Y)*.12f)
                        -Math.Abs(44-mate.Position.X*p.Attack)*.23f;
                    if(crossValue>best)
                    {
                        best=crossValue;
                        action=clear>2.4f && distance<25?6:5;
                        aim=Unit(point-m.Ball,forward);
                        power=mate.Position.Y*p.Position.Y<0?.82f:.42f;
                    }
                }
                if(distance>19 && distance<42 && (p.Slot==0 || clear<1.1f) && space>2)
                {
                    float loftScore=score+2.2f-Math.Min(3,clear)*.9f+Math.Min(5,space)*.18f;
                    if(loftScore>best){best=loftScore;action=4;aim=Unit(delta,forward);}
                }
            }
            if(action>=5 && m.Cross(id,aim,power,action==6)) return;
            if(action==1)m.Shoot(id,aim,power,low,finesse);
            else if(action>=2)m.Pass(id,aim,through:action==3,loft:action==4);
            else if(held>3.2f || p.Slot==0)m.Pass(id,forward,loft:p.Slot==0);
        }
    }
}
