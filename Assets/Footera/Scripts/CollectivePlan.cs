using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public sealed partial class TeamBrain
    {
        // Stations identify a single responsibility within a team. Role still
        // describes the player's movement and passing behaviour.
        public enum Station { None, NearPost, FarPost, Spot, Edge, Outlet, Switch,
            NearGuard, FarGuard, Cutback, Shield }
        public readonly Station[] Stations=new Station[22];
        readonly Station[] lastStation=new Station[22];
        readonly float[] zoneUntil=new float[22];
        readonly bool[] inThird=new bool[2], protectingBox=new bool[2];
        readonly Vector2[] lastTarget=new Vector2[22], detour=new Vector2[22];
        readonly Vector2[] laneEnd=new Vector2[22], future=new Vector2[22];
        readonly int[] order=new int[22];

        bool ManualContest(MatchModel m,int team,Vector2 point)
        {
            if(controlled<0 || m.Players[controlled].Team!=team) return false;
            var p=m.Players[controlled];
            if(p.SentOff || p.Fallen>0 || p.Slot==0) return false;
            var gap=point-p.Position;
            return gap.LengthSquared()<5 || gap.LengthSquared()<20 &&
                (gap-p.Velocity*.32f).LengthSquared()<4;
        }

        // Allocate a zone before choosing its occupant. An existing runner can
        // keep a station through a short pass, unless a closer option is clearly better.
        void Fill(MatchModel m,int team,Station zone,Role role,Vector2 point)
        {
            int pick=-1;
            float least=float.MaxValue;
            bool guard=zone>=Station.NearGuard;
            for(int i=team*11+1;i<team*11+11;i++)
            {
                if(reserved[i]) continue;
                var p=m.Players[i];
                var offset=point-p.Position;
                float cost=offset.Length()-.22f*Vector2.Dot(p.Velocity,Unit(offset,p.Facing));
                if(lastStation[i]==zone) cost-=clock<zoneUntil[i]?8:4;
                else if(clock<zoneUntil[i] && lastStation[i]!=Station.None) cost+=2;
                if(guard) cost+=p.Slot<=4?-3:p.Slot>=9?6:0;
                else
                {
                    if(p.Slot<=4) cost+=18;
                    if(role==Role.Run) cost+=p.Slot>=9?-5:2;
                    if(role==Role.Width && (p.Slot==5 || p.Slot==8)) cost-=4;
                    if(p.Anchor.Y*point.Y<0) cost+=Math.Min(4,Math.Abs(point.Y)*.32f);
                }
                if(cost<least){least=cost;pick=i;}
            }
            if(pick<0) return;
            if(lastStation[pick]!=zone) zoneUntil[pick]=clock+.85f;
            Stations[pick]=zone;
            Assign(pick,role,point);
        }

        // Each team gets a finite set of complementary runs. A carrier or
        // designated receiver already using a zone frees one player for recycling.
        void FinalThird(MatchModel m,int team,Vector2 origin,float limit)
        {
            int sign=team==0?1:-1;
            int side=ballSide[team];
            float depth=origin.X*sign;
            float line=Math.Min(limit,Bound(depth+10,40,45.6f));
            float spot=Math.Min(line-5.6f,40.8f);
            float edge=Math.Min(spot-6.8f,33);
            float shift=Bound(origin.Y*.13f,-2.1f,2.1f);
            var near=new Vector2(sign*line,side*5.3f);
            var far=new Vector2(sign*(line-1.25f),-side*6.4f);
            var penalty=new Vector2(sign*spot,-shift*.48f);
            var top=new Vector2(sign*edge,shift);
            if(Vector2.DistanceSquared(origin,near)>25) Fill(m,team,Station.NearPost,Role.Run,near);
            if(Vector2.DistanceSquared(origin,far)>25) Fill(m,team,Station.FarPost,Role.Run,far);
            if(Vector2.DistanceSquared(origin,penalty)<25)
                penalty=new Vector2(sign*(spot-2),-side*10);
            if(Vector2.DistanceSquared(origin,top)<25)
                top=new Vector2(sign*(edge-2),side*10);
            Fill(m,team,Station.Spot,Role.Support,penalty);
            Fill(m,team,Station.Edge,Role.Support,top);

            float flank=Math.Min(limit,Bound(depth-3,27,39));
            Fill(m,team,Station.Switch,Role.Width,new Vector2(sign*flank,-side*22));
            if(Math.Abs(origin.Y)<15)
                Fill(m,team,Station.Outlet,Role.Width,new Vector2(sign*(flank-2),side*22));

            // Keep two defenders in rest defence even when a fullback has advanced.
            for(int i=team*11+1;i<team*11+11;i++)
            {
                if(reserved[i]) continue;
                var p=m.Players[i];
                bool fullback=p.Slot==1 || p.Slot==4;
                float x=p.Slot>4?edge-6:Bound(depth*.52f-6,8,19)+(fullback?6:0);
                float y=p.Slot>4?side*15:p.Anchor.Y*.93f+shift;
                Assign(i,Role.Shape,new Vector2(sign*Math.Min(limit,x),y));
            }
        }

        static int Priority(Role role)
        {
            switch(role)
            {
                case Role.Keeper: case Role.Manual: case Role.Carry: case Role.Receive:
                case Role.Press: case Role.Block: return 0;
                case Role.Rebound: case Role.Cover: return 1;
                case Role.Mark: case Role.Run: return 2;
                case Role.Support: case Role.Return: case Role.Screen: case Role.Overlap: return 3;
                default: return 4;
            }
        }

        // Score adjacent channels, then the next line. A marker can adjust
        // across a pass lane, while a spare defender can drop into the next zone.
        static readonly Vector2[] alternatives={
            new Vector2(0,1),new Vector2(0,-1),new Vector2(1,0),new Vector2(-1,0),
            new Vector2(.75f,1),new Vector2(.75f,-1),new Vector2(-.75f,1),new Vector2(-.75f,-1)
        };

        float Conflict(int begin,int count,Vector2 point,float space)
        {
            float penalty=0;
            for(int k=begin;k<count;k++)
            {
                int j=order[k];
                float d=Vector2.DistanceSquared(laneEnd[j],point);
                float radius=Roles[j]==Role.Keeper?4:space;
                if(d<radius*radius) penalty+=radius*radius-d;
            }
            return penalty;
        }

        Vector2 ChooseLane(MatchModel m,int id,int count,float limit,bool attack)
        {
            var p=m.Players[id];
            int start=11*p.Team;
            var origin=Target[id];
            bool closeMark=Roles[id]==Role.Mark || Roles[id]==Role.Cover;
            float radius=closeMark?3.85f:5.25f;
            var best=origin;
            float score=Conflict(start,count,origin,radius)*4;
            bool support=attack && (Roles[id]==Role.Support || Roles[id]==Role.Return || Roles[id]==Role.Width);
            if(support && Space(m,p.Team,origin)<2.3f) score+=7;
            if(score<.001f) return best;
            float range=closeMark?2.35f:4.4f;
            for(int n=0;n<16;n++)
            {
                var candidate=origin+alternatives[n%8]*(n<8?range:range*1.75f);
                candidate=ClampField(candidate,.9f);
                float x=candidate.X*p.Attack;
                if(attack ? x>Math.Min(limit,46.5f) : x< -48) continue;
                float value=Conflict(start,count,candidate,radius)*4;
                if(value>=score) continue;
                value+=Vector2.DistanceSquared(candidate,origin)*.22f;
                value+=Math.Min(4,Vector2.DistanceSquared(candidate,lastTarget[id])*.09f);
                if(closeMark && candidate.X*p.Attack>origin.X*p.Attack+1) value+=7;
                if(support)
                {
                    value+=Math.Max(0,3-Space(m,p.Team,candidate))*3;
                    if(Lane(m,p.Team,m.Ball,candidate)<1) value+=4;
                }
                if(value<score) {score=value;best=candidate;}
            }
            return best;
        }

        // Commit in order of tactical authority. This also covers runs, marks,
        // rebound duty and shot-lane corrections that used to bypass spacing.
        void ReserveLanes(MatchModel m,int team,int carrier)
        {
            int start=team*11, count=start;
            bool attack=carrier>=0 || inThird[team];
            float limit=carrier<0?HalfLength:m.OnsideDepth(m.Players[carrier])-.65f;
            for(int rank=0;rank<=4;rank++)
            for(int i=start;i<start+11;i++)
            {
                var p=m.Players[i];
                if(p.SentOff || Priority(Roles[i])!=rank) continue;
                detour[i]=Vector2.Zero;
                if(rank>0 && p.Fallen<=0) Target[i]=ChooseLane(m,i,count,limit,attack);
                var end=Target[i];
                if(i==m.Owner || i==controlled) end=p.Position+Limit(p.Velocity*.27f,2);
                if(p.Slot==0 && (p.KeeperState==KeeperAction.Claim || p.KeeperState==KeeperAction.Sweep))
                    end=p.KeeperTarget;
                laneEnd[i]=end;
                var path=Limit(end-p.Position,3.1f);
                future[i]=p.Position+Limit(p.Velocity*.13f,1)+path*.73f;
                if(rank>0 && p.Fallen<=0 && path.LengthSquared()>1)
                    YieldRoute(m,i,count,path);
                order[count++]=i;
            }
        }

        // A projected crossing yields to the earlier reservation. Re-evaluate on
        // the team scan, not every physics tick. The receiver never yields.
        void YieldRoute(MatchModel m,int id,int count,Vector2 path)
        {
            var p=m.Players[id];
            for(int k=p.Team*11;k<count;k++)
            {
                int j=order[k];
                var gap=p.Position-m.Players[j].Position;
                if(gap.LengthSquared()>64) continue;
                var change=future[id]-future[j]-gap;
                float closing=-Vector2.Dot(change,gap);
                if(closing<=0) continue;
                float t=Math.Min(1,closing/Math.Max(.001f,change.LengthSquared()));
                if((gap+change*t).LengthSquared()>4) continue;
                var side=Unit(new Vector2(-path.Y,path.X),Vector2.UnitY);
                if(Vector2.Dot(side,gap)<0) side=-side;
                detour[id]=side*.61f-Unit(path,p.Facing)*.32f;
                break;
            }
        }
    }
}
