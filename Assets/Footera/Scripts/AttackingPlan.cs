using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public sealed partial class TeamBrain
    {
        float returnUntil;
        int returnPlayer=-1;

        void Attack(MatchModel m,int team,int id,bool changed)
        {
            Presser[team]=-1;
            var carrier=m.Players[id];
            var sign=carrier.Attack;
            var origin=m.Owner<0?m.ReceivePoint:carrier.Position;
            float side=Math.Abs(origin.Y)>3?Math.Sign(origin.Y):ballSide[team];
            float limit=m.OnsideDepth(carrier)-.65f;
            bool counter=Phases[team]==TeamPhase.Counter;
            bool vertical=carrier.Style==GamePlan.Counter && (counter || localCount[team]>localCount[1-team]);
            bool patient=carrier.Style==GamePlan.Possession;
            if(m.Owner<0)
            {
                Assign(id,Role.Receive,origin);
                if(m.LastPasser>=0 && m.LastPasser!=id && m.Players[m.LastPasser].Team==team)
                {
                    returnPlayer=m.LastPasser;
                    returnUntil=clock+1.65f;
                }
            }
            else Assign(id,Role.Carry,carrier.Position);

            if(inThird[team])
            {
                FinalThird(m,team,origin,limit);
                return;
            }
            bool combination=returnPlayer>=0 && clock<returnUntil && !reserved[returnPlayer] &&
                m.Players[returnPlayer].Team==team && m.Players[returnPlayer].Slot>4 &&
                Vector2.DistanceSquared(m.Players[returnPlayer].Position,origin)<400;
            if(combination && !m.OnWing)
            {
                var passer=m.Players[returnPlayer];
                float flank=passer.Position.Y>origin.Y?1:-1;
                var give=new Vector2(sign*Math.Min(limit,origin.X*sign+(counter?9:6)),origin.Y+flank*7);
                var other=new Vector2(give.X,origin.Y-flank*7);
                // Go beyond the marker on the free side, without crossing a clear channel.
                if(Lane(m,team,origin,give)<1 && Lane(m,team,origin,other)>2 &&
                    Vector2.DistanceSquared(passer.Position,other)<225) give=other;
                Assign(returnPlayer,Role.Return,give);
            }
            // Reserve the weak-side outlet before the near-side support auction.
            int outside=team*11+(side*sign>0?5:8);
            if(Math.Abs(origin.Y)>7 && !reserved[outside] && origin.X*sign<36)
            {
                float depth=origin.X*sign+(counter?13:6);
                Assign(outside,Role.Width,new Vector2(sign*Math.Min(limit,depth),-side*(counter?20:23)));
            }
            // Between midfield and the box, split the defensive line with one
            // runner rather than dispatching both forwards to the same offside line.
            var gap=origin+new Vector2(sign*(vertical?23:counter?19:patient?11:14),-side*6);
            int run=BestFit(m,team,gap,Role.Run);
            if(run>=0)
            {
                var p=m.Players[run];
                gap.X=sign*Math.Max(gap.X*sign,p.Position.X*sign+5);
                gap.Y=Bound(gap.Y,-12,12);
                if(carrier.Velocity.X*sign>1.8f || counter || vertical) gap=ChannelRun(m,p,carrier,gap);
                gap.X=sign*Math.Min(limit,gap.X*sign);
                Assign(run,Role.Run,gap);
            }
            if(Math.Abs(origin.Y)>11 && origin.X*sign<34 && (carrier.Style!=GamePlan.Compact || counter))
            {
                var flank=new Vector2(sign*Math.Min(limit,origin.X*sign+11),side*Bound(Math.Abs(origin.Y)+6,20,30));
                int overlap=BestFit(m,team,flank,Role.Overlap);
                if(overlap>=0 && Vector2.DistanceSquared(m.Players[overlap].Position,flank)<625)
                    Assign(overlap,Role.Overlap,flank);
            }
            SupportLane(m,team,origin,sign,side,limit,false);
            SupportLane(m,team,origin,sign,-side,limit,true);
            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(reserved[i]) continue;
                if(!Reconsider(i,changed) && (Roles[i]==Role.Shape || Roles[i]==Role.Width || Roles[i]==Role.Hold)) continue;
                var p=m.Players[i];
                bool back=p.Back;
                bool wing=p.Slot==5 || p.Slot==8;
                float depth=origin.X*sign;
                float station=back?Bound(depth*.72f-21,-41,15):depth*.73f+(wing?7:p.Forward?18:-3);
                if(p.Club!=null)
                {
                    if(!back) station+=Bound((p.Anchor.X*sign+7)*.4f,-5,6);
                    else if(p.Style==GamePlan.HighPress) station+=4;
                    else if(p.Style==GamePlan.Compact) station-=3;
                }
                float width=wing?Math.Sign(p.Anchor.Y)*(patient?26:25):p.Anchor.Y*.86f+origin.Y*.24f;
                var point=new Vector2(sign*Math.Min(limit,station),width);
                bool hold=Vector2.DistanceSquared(point,p.Position)<4 && Space(m,team,p.Position)>3;
                Assign(i,hold?Role.Hold:wing?Role.Width:Role.Shape,hold?p.Position:point);
            }
        }

        void SupportLane(MatchModel m,int team,Vector2 origin,float sign,float side,float limit,bool forward)
        {
            int choice=-1;
            float best=float.NegativeInfinity;
            Vector2 target=origin;
            var leader=m.Players[team*11];
            // Better readers search both the inside lane and the space beyond it.
            int lanes=leader.Edge>.16f?5:3;
            for(int n=0;n<lanes;n++)
            {
                float advance=(forward?8:-5)+(n<3?4*(n-1):n==3?-2:2);
                if(leader.Style==GamePlan.Possession) advance*=.76f;
                if(leader.Style==GamePlan.Counter && forward) advance+=4;
                var point=ClampField(new Vector2(sign*Math.Min(limit,origin.X*sign+advance),
                    origin.Y+side*(n>=3?14:n==1?7:11)),2);
                if(Vector2.DistanceSquared(origin,point)<25) continue;
                int i=BestFit(m,team,point,Role.Support);
                if(i<0) return;
                var mate=m.Players[i];
                float distance=Vector2.Distance(mate.Position,point);
                float arrival=Bound(distance/MatchTuning.Run,0,.5f);
                var next=origin+Limit(m.Players[m.Owner>=0?m.Owner:m.IntendedReceiver].Velocity*arrival,2.6f);
                float utility=Math.Min(4,Lane(m,team,next,point))*1.4f+Math.Min(6,Space(m,team,point))*.65f
                    -distance*.27f+Vector2.Dot(Unit(point-mate.Position,mate.Facing),mate.Velocity)*.11f;
                if(leader.Club!=null)
                {
                    // Reward a useful next touch, not just a free destination.
                    var outlet=point+new Vector2(sign*5,-side*2);
                    utility+=leader.Club.Skill*(Math.Min(4,Space(m,team,outlet))-.16f*Math.Abs(point.Y-mate.Anchor.Y));
                }
                // An open outlet can check its run instead of constantly chasing the ball.
                if(distance<2 && Lane(m,team,next,mate.Position)>2 && Space(m,team,mate.Position)>2.5f &&
                    mate.Position.X*sign<limit) point=mate.Position;
                for(int j=team*11+1;j<(team+1)*11;j++)
                    if(reserved[j] && Vector2.DistanceSquared(point,Target[j])<30) utility-=6;
                if(Roles[i]==Role.Support && Vector2.DistanceSquared(Target[i],point)<9) utility+=1.5f;
                if(utility>best){best=utility;choice=i;target=point;}
            }
            if(choice>=0) Assign(choice,Role.Support,target);
        }

        void FollowShot(MatchModel m,int team)
        {
            Presser[team]=-1;
            int sign=team==0?1:-1;
            int side=Math.Abs(m.BallVelocity.Y)>.5f?Math.Sign(m.BallVelocity.Y):ballSide[team];
            var rebound=new Vector2((HalfLength-6)*sign,side*4);
            int first=BestFit(m,team,rebound,Role.Rebound);
            if(first>=0) Assign(first,Role.Rebound,rebound);
            FinalThird(m,team,rebound,46);
        }

        void SecondBall(MatchModel m,int team)
        {
            int first=Race(m,team,out var engage);
            Presser[team]=first;
            if(first>=0)
            {
                var second=ManualContest(m,team,engage)?engage+new Vector2(team==0?-4:4,-ballSide[team]*3):engage;
                Assign(first,Role.Press,second);
            }
            FinalThird(m,team,engage,46);
        }

        void ClearShot(MatchModel m)
        {
            int team=m.Owner>=0?m.Players[m.Owner].Team:m.LastTouch;
            var line=m.Owner>=0?new Vector2(HalfLength*m.Players[m.Owner].Attack,0)-m.Ball:m.BallVelocity;
            var axis=Unit(line,Vector2.UnitX);
            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(i==(m.Owner>=0?m.Owner:m.LastPasser) || m.Players[i].SentOff || i==controlled) continue;
                var p=m.Players[i];
                var offset=p.Position-m.Ball;
                float along=Vector2.Dot(offset,axis);
                var lateral=offset-axis*along;
                if(along>0 && along<22 && lateral.LengthSquared()<3)
                    Target[i]=ClampField(p.Position+Unit(lateral,new Vector2(-axis.Y,axis.X))*3,.5f);
            }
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
                float t=Bound(Vector2.Dot(predicted-from,axis),0,length);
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

    }
}
