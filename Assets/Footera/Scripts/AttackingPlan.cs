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
            float side=origin.Y==0?sign:Math.Sign(origin.Y);
            float limit=m.OnsideDepth(carrier)-.65f;
            bool counter=Phases[team]==TeamPhase.Counter;
            bool wide=m.OnWing || m.Crossing;
            if(m.Owner<0)
            {
                Assign(id,Role.Receive,origin);
                if(m.LastPasser>=0 && m.LastPasser!=id && m.Players[m.LastPasser].Team==team)
                {
                    returnPlayer=m.LastPasser;
                    returnUntil=clock+1.65f;
                }
            }
            else if(changed || Roles[id]!=Role.Carry || Reconsider(id,false))
                Assign(id,Role.Carry,CarryTarget(m,id));
            else reserved[id]=true;

            // Fill the near post, far post and cutback lanes before allocating general support.
            bool combination=returnPlayer>=0 && clock<returnUntil && !reserved[returnPlayer] &&
                m.Players[returnPlayer].Team==team && m.Players[returnPlayer].Slot>4 &&
                Vector2.DistanceSquared(m.Players[returnPlayer].Position,origin)<400;
            if(combination && !wide)
            {
                var passer=m.Players[returnPlayer];
                Assign(returnPlayer,Role.Return,new Vector2(sign*Math.Min(limit,origin.X*sign+6),
                    origin.Y+(passer.Position.Y>origin.Y?7:-7)));
            }
            if(wide)
            {
                if(m.Crossing && m.LastPasser>=0) side=Math.Sign(m.Players[m.LastPasser].Position.Y);
                for(int slot=9;slot<=10;slot++)
                {
                    int i=team*11+slot;
                    if(!reserved[i] && i!=m.LastPasser)
                        Assign(i,Role.Run,new Vector2(sign*Math.Min(limit,slot==9?45:43),side*(slot==9?3.4f:-4.5f)));
                }
                int edge=BestFit(m,team,new Vector2(36*sign,0),Role.Support);
                if(edge>=0) Assign(edge,Role.Support,new Vector2(sign*Math.Min(36,limit),-6*side));
            }
            else
            {
                var gap=origin+new Vector2(sign*(counter?19:14),-side*6);
                int run=BestFit(m,team,gap,Role.Run);
                if(run>=0)
                {
                    var p=m.Players[run];
                    gap.X=sign*Math.Max(gap.X*sign,p.Position.X*sign+5);
                    gap.Y=Bound(gap.Y,-12,12);
                    if(carrier.Velocity.X*sign>1.8f || counter) gap=ChannelRun(m,p,carrier,gap);
                    gap.X=sign*Math.Min(limit,gap.X*sign);
                    Assign(run,Role.Run,gap);
                }
                if(Math.Abs(origin.Y)>11 && origin.X*sign<34)
                {
                    var flank=new Vector2(sign*Math.Min(limit,origin.X*sign+11),side*Bound(Math.Abs(origin.Y)+6,20,30));
                    int overlap=BestFit(m,team,flank,Role.Overlap);
                    if(overlap>=0 && Vector2.DistanceSquared(m.Players[overlap].Position,flank)<625)
                        Assign(overlap,Role.Overlap,flank);
                }
            }
            SupportLane(m,team,origin,sign,side,limit,false);
            SupportLane(m,team,origin,sign,-side,limit,true);
            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(reserved[i]) continue;
                if(!Reconsider(i,changed) && (Roles[i]==Role.Shape || Roles[i]==Role.Width || Roles[i]==Role.Hold)) continue;
                var p=m.Players[i];
                bool back=p.Slot<=4;
                bool wing=p.Slot==5 || p.Slot==8;
                float depth=origin.X*sign;
                float station=back?Bound(depth*.72f-21,-41,15):depth*.73f+(wing?7:p.Slot>=9?18:-3);
                float width=wing?Math.Sign(p.Anchor.Y)*25:p.Anchor.Y*.86f+origin.Y*.24f;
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
            for(int n=0;n<3;n++)
            {
                float advance=(forward?8:-5)+4*(n-1);
                var point=ClampField(new Vector2(sign*Math.Min(limit,origin.X*sign+advance),
                    origin.Y+side*(n==1?7:11)),2);
                if(Vector2.DistanceSquared(origin,point)<25) continue;
                int i=BestFit(m,team,point,Role.Support);
                if(i<0) return;
                float utility=Math.Min(4,Lane(m,team,origin,point))*1.4f+Space(m,team,point)*.65f
                    -Vector2.Distance(m.Players[i].Position,point)*.27f;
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
            float side=m.BallVelocity.Y>=0?1:-1;
            var rebound=new Vector2((HalfLength-6)*sign,side*4);
            int first=BestFit(m,team,rebound,Role.Rebound);
            if(first>=0) Assign(first,Role.Rebound,rebound);
            for(int i=team*11+1;i<(team+1)*11;i++)
            {
                if(reserved[i]) continue;
                var p=m.Players[i];
                if(p.Slot>=9 && i!=m.LastPasser)
                    Assign(i,Role.Run,new Vector2(sign*43,-side*5));
                else Assign(i,Role.Hold,p.Position+Limit(p.Velocity*.22f,1.6f));
            }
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

        int dribbleOwner=-1;
        Vector2 dribbleDirection;
        float dribbleUntil;

        Vector2 CarryTarget(MatchModel m,int id)
        {
            var p=m.Players[id];
            var forward=new Vector2(p.Attack,0);
            float pressure=Space(m,p.Team,p.Position);
            bool newCarrier=dribbleOwner!=id;
            if(newCarrier) { dribbleOwner=id;dribbleUntil=0;dribbleDirection=forward; }
            // Maintain the chosen route for a few touches unless it becomes blocked.
            if(clock<dribbleUntil && CarryClearance(m,p,dribbleDirection,3)>1.15f)
                return ClampField(p.Position+dribbleDirection*5,1.2f);
            Vector2 result=forward;
            float best=float.NegativeInfinity;
            for(int k=-3;k<=3;k++)
            {
                float angle=k*.44f;
                var direction=new Vector2(p.Attack*(float)Math.Cos(angle),(float)Math.Sin(angle));
                var point=ClampField(p.Position+direction*5,1.2f);
                if(Vector2.DistanceSquared(point,p.Position)<5) continue;
                float clear=CarryClearance(m,p,direction,4.5f);
                float score=Math.Min(4,clear)*1.75f+Math.Min(5,Space(m,p.Team,point))*.75f+
                    Vector2.Dot(direction,forward)*2.1f+Vector2.Dot(direction,p.Facing)*.75f+
                    Vector2.Dot(direction,dribbleDirection)*.65f;
                if(pressure<3 && clear<1.15f)score-=4;
                if(Math.Abs(point.Y)>30)score-=1.4f;
                if(p.Position.X*p.Attack>30)score-=Math.Abs(point.Y)*.11f;
                if(WideRole(p) && p.Position.X*p.Attack<29)
                    score+=Math.Sign(p.Anchor.Y)*direction.Y*.65f;
                if(score>best){best=score;result=direction;}
            }
            // A defender closing directly ahead can be beaten by planting and cutting sideways.
            dribbleDirection=result;
            dribbleUntil=clock+(pressure<3?.34f:.56f);
            return ClampField(p.Position+result*5,1.2f);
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
