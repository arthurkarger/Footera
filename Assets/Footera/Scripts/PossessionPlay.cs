using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public sealed partial class TeamBrain
    {
        public int LoftReceiver(MatchModel m,int id,Vector2 aim,bool through,float charge=0)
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
                float ideal=charge>0?13+charge*28:31;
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

        enum Play { Carry, Shoot, Pass, Through, Loft, Cross, LowCross }

        public void PlayBall(MatchModel m, int id, float held)
        {
            var p=m.Players[id];
            if(m.Owner!=id)return;
            var forward=new Vector2(p.Attack,0);
            var goal=new Vector2(MatchModel.HalfLength*p.Attack,0);
            float range=Vector2.Distance(p.Position,goal);
            float pressure=Space(m,p.Team,p.Position);
            float angle=Math.Abs(goal.X-p.Position.X)/Math.Max(1,range);
            var keeper=m.Players[(1-p.Team)*11];
            var leftPost=goal+new Vector2(0,-2.55f);
            var rightPost=goal+new Vector2(0,2.55f);
            float left=Math.Min(3,Lane(m,p.Team,m.Ball,leftPost))+.44f*keeper.Position.Y;
            float right=Math.Min(3,Lane(m,p.Team,m.Ball,rightPost))-.44f*keeper.Position.Y;
            float shotLane=Math.Max(left,right);
            float best=2.0f+Math.Min(5,Space(m,p.Team,Target[id]))*.42f+
                Math.Min(4,pressure)*.24f-held*.65f;
            var action=Play.Carry;
            int chosen=-1;
            float limit=m.OnsideDepth(p);
            bool counter=Phases[p.Team]==TeamPhase.Counter;
            bool spare=localCount[p.Team]>localCount[1-p.Team];
            if(pressure>3 && Lane(m,p.Team,p.Position,Target[id])>2)
                best+=counter?3.8f:2.4f;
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
                    aim=new Vector2(p.Attack,left>=right?-.9f:.9f);
                    action=Play.Shoot;best=score;
                    power=Bound(.45f+range*.012f,.48f,.85f);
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
                if(mate.Fallen>0 || mate.Position.X*p.Attack>limit || distance<3 || distance>42)continue;
                var point=mate.Position+Limit(mate.Velocity*.25f,2);
                float clear=Lane(m,p.Team,m.Ball,point);
                float space=Space(m,p.Team,point);
                float advance=Vector2.Dot(delta,forward);
                float score=1.4f+Math.Min(3.5f,clear)*1.2f+Math.Min(6,space)*.55f+
                    Bound(advance,-15,22)*.11f-Math.Abs(distance-14)*.09f;
                if(clear<.85f)score-=3.6f;
                if(pressure<2.5f && distance<18)score+=1.4f;
                if(advance<0 && pressure<2)score+=1.15f;
                if(j==m.LastPasser && held<1.25f)
                    score+=advance>1 && clear>1.2f && Roles[j]==Role.Return?2.6f:-1.5f;
                if(counter && advance>5 && clear>1) score+=spare?1.9f:.95f;
                if(Roles[j]==Role.Overlap && clear>1.2f) score+=1.25f;
                if(p.Slot==0)score+=3;
                if(held>2.2f)score+=1.5f;
                if(score>best){best=score;action=Play.Pass;chosen=j;aim=Unit(delta,forward);}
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
                    if(runScore>best){best=runScore;action=Play.Through;chosen=j;aim=Unit(runPoint-m.Ball,forward);}
                }
                if(m.OnWing && mate.Position.X*p.Attack>30 && Math.Abs(mate.Position.Y)<13)
                {
                    float crossValue=6.4f+Math.Min(space,5)*.64f+Math.Min(4,Math.Abs(p.Position.Y)*.12f)
                        -Math.Abs(44-mate.Position.X*p.Attack)*.23f;
                    if(crossValue>best)
                    {
                        best=crossValue;
                        chosen=j;
                        action=clear>2.4f && distance<25?Play.LowCross:Play.Cross;
                        aim=Unit(point-m.Ball,forward);
                        power=mate.Position.Y*p.Position.Y<0?.82f:.42f;
                    }
                }
                if(distance>19 && distance<42 && (p.Slot==0 || clear<1.1f) && space>2)
                {
                    float loftScore=score+2.2f-Math.Min(3,clear)*.9f+Math.Min(5,space)*.18f;
                    if(loftScore>best){best=loftScore;action=Play.Loft;chosen=j;aim=Unit(delta,forward);}
                }
            }
            if((action==Play.Cross || action==Play.LowCross) && m.Cross(id,aim,power,action==Play.LowCross,chosen:chosen)) return;
            if(action==Play.Shoot)m.Shoot(id,aim,power,low,finesse);
            else if(action!=Play.Carry)m.ReleasePass(id,aim,action==Play.Through,action==Play.Loft,chosen);
            else if(held>3.2f || p.Slot==0)m.Pass(id,forward,loft:p.Slot==0);
        }
    }
}
