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

        struct Choice
        {
            public Play Action;
            public int To;
            public Vector2 Aim;
            public float Score, Power;
            public bool Low, Finesse, Chip;
        }

        // One live possession. All times are relative to the same team clock.
        struct Possession
        {
            public int Owner;
            public float Start, NextRead, Ready, RouteUntil, FakeUntil, BurstUntil, NextFake, NextLook;
            public Vector2 Route, Fake;
            public float Pace;
            public bool Shield, Sprint;
            public Choice Pick;
        }
        Possession plan=new Possession{Owner=-1};
        readonly int[] lastOutlet={-1,-1};
        readonly float[] lastRelease=new float[2];
        readonly Vector2[] observedPosition=new Vector2[22], observedVelocity=new Vector2[22];

        void Observe(MatchModel m,Footballer owner)
        {
            // Close action is sampled at decision time. Distant runs and cover stay
            // at their last observation until the next look around the pitch.
            bool scan=clock>=plan.NextLook;
            if(scan) plan.NextLook=clock+(owner.Slot==6 || owner.Slot==7?.28f:.4f)-owner.Edge*.32f;
            for(int i=0;i<m.Players.Length;i++)
            {
                var other=m.Players[i];
                if(!scan && Vector2.DistanceSquared(other.Position,owner.Position)>144) continue;
                observedPosition[i]=other.Position;
                observedVelocity[i]=other.Velocity;
            }
        }

        static bool WideRole(Footballer p) => p.Slot==5 || p.Slot==8;
        internal bool ProtectCarry(int id) => plan.Owner==id && plan.Shield;

        // Compare current options on the same scale. A small advantage is required to
        // change a live intention, but an invalidated option never survives a scan.
        void Offer(ref Choice best,Play action,int to,Vector2 aim,float score,
            float power=0,bool low=false,bool finesse=false,bool chip=false)
        {
            if(plan.Pick.Action==action && plan.Pick.To==to) score+=.68f;
            if(score<=best.Score) return;
            best=new Choice{Action=action,To=to,Aim=aim,Score=score,Power=power,
                Low=low,Finesse=finesse,Chip=chip};
        }

        void Decide(MatchModel m,int id)
        {
            var p=m.Players[id];
            var forward=new Vector2(p.Attack,0);
            if(plan.Owner!=id)
                plan=new Possession{Owner=id,Start=clock,Route=forward,Pace=1};
            float age=clock-plan.Start;
            if(clock>=plan.NextRead)
            {
                Observe(m,p);
                var goal=forward*HalfLength;
                float range=Vector2.Distance(p.Position,goal);
                int marker=m.Nearest(1-p.Team,p.Position);
                var rival=m.Players[marker];
                float pressure=Vector2.Distance(p.Position,rival.Position);
                bool keeper=p.Slot==0;
                bool urgent=pressure<4 || range<20;
                plan.NextRead=clock+(urgent?MatchTuning.TeamScan:MatchTuning.TacticalInterval)-p.Edge*.062f;
                Choice best=new Choice{Score=float.NegativeInfinity,To=-1};
                if(!keeper)
                {
                    Route(m,p,rival,pressure,goal,ref best);
                    if(range<30) FinishOption(m,p,goal,range,pressure,ref best);
                }
                PassOptions(m,id,pressure,age,ref best);
                if(keeper && best.To<0) Offer(ref best,Play.Loft,-1,forward,0);
                if(plan.Pick.Action!=best.Action || plan.Pick.To!=best.To)
                {
                    bool firstLook=best.Action==Play.Shoot || (best.To==returnPlayer && clock<returnUntil);
                    bool breakaway=keeper && best.To>=0 && Phases[p.Team]==TeamPhase.Counter &&
                        observedVelocity[best.To].X*p.Attack>2 && (observedPosition[best.To].X-p.Position.X)*p.Attack>10;
                    float settle=keeper?(breakaway?.42f:.55f):firstLook?.28f:urgent?.39f:.47f;
                    float prepare=best.Action==Play.Shoot?.07f:best.Action==Play.Loft?.15f:.095f;
                    plan.Ready=Math.Max(settle-p.Edge*.15f,age+prepare-p.Edge*.032f);
                }
                plan.Pick=best;
                if(best.Action!=Play.Carry)
                {
                    plan.FakeUntil=plan.BurstUntil=0;
                    plan.Sprint=false;
                    plan.Shield=!keeper && pressure<1.9f && best.Action!=Play.Shoot;
                    plan.Pace=keeper?0:.64f;
                }
            }
            // The feint and cut use the same stick, turn rate and ball touches as a human.
            var heading=clock<plan.FakeUntil ? plan.Fake : plan.Route;
            if(plan.Pick.Action!=Play.Carry && age>=plan.Ready-.13f) heading=Unit(plan.Pick.Aim,heading);
            Assign(id,Role.Carry,p.Position+heading*4.5f);
        }

        public void PlayBall(MatchModel m,int id,float held)
        {
            if(m.Owner!=id || id!=plan.Owner || held<plan.Ready) return;
            var choice=plan.Pick;
            int to=choice.To;
            if(choice.Action==Play.Carry) return;
            var p=m.Players[id];
            if(p.Slot==0 && (p.KeeperRecovery>.05f || p.Jump.Active)) return;
            if(to>=0 && (m.Players[to].SentOff || m.Players[to].Fallen>0 ||
                m.Players[to].Position.X*p.Attack>m.OnsideDepth(p)))
            {
                plan.NextRead=clock;
                plan.Pick=default;
                return;
            }
            switch(choice.Action)
            {
                case Play.Shoot:
                    m.Shoot(id,choice.Aim,choice.Power,choice.Low,choice.Finesse,choice.Chip);
                    break;
                case Play.Cross:
                case Play.LowCross:
                    if(!m.Cross(id,choice.Aim,choice.Power,choice.Action==Play.LowCross,chosen:to))
                    {
                        plan.NextRead=clock;
                        plan.Pick=default;
                        return;
                    }
                    break;
                default:
                    m.ReleasePass(id,choice.Aim,choice.Action==Play.Through,choice.Action==Play.Loft,to);
                    break;
            }
            if(m.Owner<0)
            {
                lastOutlet[p.Team]=to;
                lastRelease[p.Team]=clock;
                plan.Owner=-1;
            }
        }

        void Route(MatchModel m,Footballer p,Footballer rival,float pressure,Vector2 goal,ref Choice best)
        {
            var forward=new Vector2(p.Attack,0);
            float depth=p.Position.X*p.Attack;
            bool wing=WideRole(p), back=p.Slot<=4;
            var goalward=Unit(goal-p.Position,forward);
            var drive=Unit(Vector2.Lerp(forward,goalward,Bound((depth-9)/25,0,1)),forward);
            var offset=rival.Position-p.Position;
            float ahead=Vector2.Dot(offset,drive);
            bool duel=pressure<5 && ahead>.6f;
            bool closing=Vector2.Dot(rival.Velocity-p.Velocity,offset)<-pressure;
            var side=new Vector2(-drive.Y,drive.X);
            float bestPath=float.NegativeInfinity, room=0;
            var route=drive;
            // Compare two future touches with opponents' limited closing reach. A trail
            // defender matters less than one stepping across the next touch.
            for(int k=-2;k<=2;k++)
            {
                var dir=Unit(drive*(Math.Abs(k)==2?.32f:1)+side*(k*.62f),drive);
                var end=p.Position+dir*4.4f;
                if(Math.Abs(end.Y)>HalfWidth-.65f || Math.Abs(end.X)>HalfLength-.6f) continue;
                float safety=5;
                for(int j=(1-p.Team)*11;j<(2-p.Team)*11;j++)
                {
                    var q=m.Players[j];
                    if(q.SentOff || q.Fallen>0) continue;
                    var away=q.Position-p.Position;
                    if(away.LengthSquared()>144) continue;
                    float along=Vector2.Dot(away,dir);
                    if(along<-.5f) continue;
                    float time=Bound(along/7,.09f,.44f);
                    var future=away+Limit(q.Velocity*(time*(1+p.Edge*.78f)),2.25f);
                    float station=Bound(Vector2.Dot(future,dir),.6f,4.4f);
                    safety=Math.Min(safety,(future-dir*station).Length()-time*.9f);
                }
                float value=Math.Min(safety,3.8f)*1.46f+Vector2.Dot(dir,drive)*3.2f+
                    Vector2.Dot(dir,p.Facing)*.46f;
                if(safety<1.1f) value-=4;
                if(clock<plan.RouteUntil && safety>1.15f) value+=1.6f*Vector2.Dot(dir,plan.Route);
                if(duel) value-=Vector2.Dot(rival.Velocity,side)*Vector2.Dot(dir,side)*.36f;
                if(depth>22) value+=(Math.Abs(p.Position.Y)-Math.Abs(end.Y))*.34f;
                if(value>bestPath){bestPath=value;route=dir;room=safety;}
            }
            if(bestPath==float.NegativeInfinity) route=Unit(-p.Position,-forward);
            if(clock>=plan.RouteUntil || room<1.1f) plan.RouteUntil=clock+.4f;
            if(duel && !back && room>1.1f && Vector2.Dot(route,drive)<.94f &&
                pressure>2.45f && clock>=plan.NextFake && (wing || closing && Math.Abs(Vector2.Dot(offset,side))<1.35f))
            {
                plan.Fake=Unit(drive*.5f-side*Vector2.Dot(side,route),drive);
                plan.FakeUntil=clock+.13f;
                plan.BurstUntil=clock+.69f;
                plan.NextFake=clock+1.4f;
            }
            if(pressure<1.85f || room<.9f) plan.FakeUntil=plan.BurstUntil=0;
            plan.Route=route;
            bool escaping=Vector2.Dot(offset,route)<-.45f && room>1.6f && Vector2.Dot(route,drive)>.6f;
            plan.Shield=!escaping && pressure<2.15f && (ahead<.75f || room<1.35f);
            plan.Sprint=!plan.Shield && clock>=plan.FakeUntil &&
                (escaping && depth<37 || clock<plan.BurstUntil && room>1.2f || room>3 && pressure>3.2f && depth<37);
            plan.Pace=clock<plan.FakeUntil?.57f:plan.Shield?.72f:duel && !plan.Sprint?.84f:1;
            float score=4.1f+Bound(room,0,4)*1.33f+Math.Min(pressure,5)*.52f+
                Vector2.Dot(route,drive)*1.8f+(wing?1.2f:back?-1:0);
            if(room<1 || pressure<1.8f) score-=3;
            if(duel && !back && room>1.35f) score+=wing?2.8f:1.7f;
            if(clock<plan.BurstUntil && room>1.25f) score+=2.1f;
            if(depth>34 && Math.Abs(p.Position.Y)>13) score-=(depth-34)*.32f;
            Offer(ref best,Play.Carry,-1,route,score);
        }

        void FinishOption(MatchModel m,Footballer p,Vector2 goal,float range,float pressure,ref Choice best)
        {
            var keeper=m.Players[(1-p.Team)*11];
            float depth=(goal.X-m.Ball.X)*p.Attack;
            if(depth<=0 || (Math.Abs(m.Ball.Y)>GoalHalf+1 && depth<Math.Abs(m.Ball.Y)*.46f)) return;
            float angle=depth/Math.Max(range,.5f);
            float keeperDepth=(goal.X-keeper.Position.X)*p.Attack;
            float flight=Bound(depth/29,.08f,.75f);
            float keeperY=keeper.Position.Y+Bound(keeper.Velocity.Y*flight,-1.2f,1.2f);
            float room=float.NegativeInfinity, side=0, corridor=0;
            for(int n=-1;n<=1;n+=2)
            {
                var corner=goal+new Vector2(0,n*2.65f);
                float lane=Lane(m,p.Team,m.Ball,corner);
                float atKeeper=corner.Y+(m.Ball.Y-corner.Y)*Bound(keeperDepth/depth,0,1);
                float open=Math.Abs(atKeeper-keeperY)-Math.Max(0,flight-MatchTuning.Reaction)*MatchTuning.DiveSpeed;
                float value=Math.Min(lane,2.3f)+Bound(open,-1,3);
                if(value>room){room=value;side=n;corridor=lane;}
            }
            bool alone=pressure>3 && corridor>1.35f;
            bool chip=alone && keeperDepth>6 && depth>keeperDepth+3 && depth<23 && angle>.76f;
            float score=9.4f-range*.27f+angle*3.6f+Bound(room,-1,4)*.88f+
                (p.Slot>=9?1.4f:0)+(range<16?3:0);
            if(angle<.53f || corridor<.7f) score-=5;
            if(chip || keeperDepth>depth) score+=3;
            if(Vector2.Dot(p.Facing,Unit(goal-p.Position,p.Facing))<-.25f) score-=3;
            bool low=!chip && range<13;
            Offer(ref best,Play.Shoot,-1,new Vector2(p.Attack,side*.88f),score,
                chip?.56f:Bound(.43f+range*.014f,.48f,.86f),low,!chip && !low && alone,chip);
        }

        // Residual clearance at ball arrival. Nearby defenders can step across a pass,
        // while more distant movement is uncertain and extrapolated only briefly.
        float Window(MatchModel m,int team,Vector2 point,float pace,out float control)
        {
            var line=point-m.Ball;
            float distance=line.Length();
            var axis=Unit(line,Vector2.UnitX);
            float duration=Math.Min(1.5f,distance/pace);
            float clearance=5;
            float read=1+m.Players[team*11].Edge*.95f;
            control=8;
            for(int i=(1-team)*11;i<(2-team)*11;i++)
            {
                var rival=m.Players[i];
                if(rival.SentOff || rival.Fallen>0) continue;
                var offset=observedPosition[i]-m.Ball;
                if(offset.LengthSquared()>(distance+12)*(distance+12)) continue;
                float along=Vector2.Dot(offset,axis);
                float time=Bound(along/pace,0,duration);
                var future=offset+Limit(observedVelocity[i]*Math.Min(.35f*read,time),2.1f);
                if(along>.35f && along<distance+1)
                {
                    float nearest=Bound(Vector2.Dot(future,axis),0,distance);
                    float step=Bound(time-MatchTuning.Reaction,0,.65f)*2.6f*read;
                    clearance=Math.Min(clearance,(future-axis*nearest).Length()-step);
                }
                control=Math.Min(control,(line-offset-Limit(observedVelocity[i]*Math.Min(.4f*read,duration),2.5f)).Length()
                    -Math.Max(0,duration-.25f)*1.8f);
            }
            return clearance;
        }

        void PassOptions(MatchModel m,int id,float pressure,float age,ref Choice best)
        {
            var p=m.Players[id];
            bool keeper=p.Slot==0, maker=p.Slot==6 || p.Slot==7;
            int sign=p.Attack,team=p.Team;
            float limit=m.OnsideDepth(p);
            bool counter=Phases[team]==TeamPhase.Counter;
            bool spare=localCount[team]>localCount[1-team];
            var forward=new Vector2(sign,0);
            for(int j=team*11+1;j<(team+1)*11;j++)
            {
                var mate=m.Players[j];
                if(j==id || mate.Fallen>0 || mate.SentOff || observedPosition[j].X*sign>limit) continue;
                var delta=observedPosition[j]-m.Ball;
                float distance=delta.Length();
                if(distance<3 || distance>(keeper?56:49)) continue;
                var aim=delta/distance;
                float gain=delta.X*sign;
                float view=Vector2.Dot(aim,p.Facing);
                if(view<-.45f && distance>15 && age<.46f) continue;
                var point=ClampField(observedPosition[j]+Limit(observedVelocity[j]*Math.Min(.55f,distance/26),4),1);
                float clear=Window(m,team,point,26,out float control);
                float field=Bound(gain,-12,21)*.13f;
                bool wall=j==returnPlayer && clock<returnUntil && Roles[j]==Role.Return;
                bool across=Math.Abs(delta.Y)>23 && observedPosition[j].Y*p.Position.Y<0;
                float benefit=(pressure<2.6f?2.4f:0)+(view<-.4f?-.85f:0);
                if(counter && gain>5) benefit+=spare?1.55f:.88f;
                if(!keeper && p.Style==GamePlan.Possession && clear>1.25f && control>2)
                    benefit+=wall?1.45f:distance<18 && gain>-6?1.1f:across?.6f:0;
                if(p.Style==GamePlan.Counter && gain>7 && (counter || spare)) benefit+=1.5f;
                if(p.Style==GamePlan.HighPress && counter && gain>3) benefit+=.78f;
                if(p.Style==GamePlan.Compact && p.Position.X*sign<0 && gain>9) benefit+=.95f;
                if(p.Club!=null && clear>1 && control>1)
                {
                    // Use the last scan to tell a safe forward turn from a
                    // receiver about to be trapped with his back to goal.
                    float room=6;
                    var exit=point+forward*3;
                    for(int k=(1-team)*11;k<(2-team)*11;k++)
                    {
                        if(m.Players[k].SentOff) continue;
                        room=Math.Min(room,Vector2.DistanceSquared(exit,observedPosition[k]+observedVelocity[k]*.28f));
                    }
                    benefit+=p.Club.Skill*(room*.28f-1)+(gain>5?p.Edge*.9f:0);
                }
                if(maker && gain>4) benefit+=.65f;
                if(Roles[j]==Role.Overlap && gain>1) benefit+=1.15f;
                if(j==m.LastPasser && age<1.4f) benefit+=wall && gain>1?2.8f:-2.3f;
                if(j==lastOutlet[team] && clock-lastRelease[team]<3.5f) benefit-=1.65f;
                if(!keeper && pressure>3 && age<.85f && !wall && !counter) benefit-=2;
                float runBonus=0;
                if(keeper)
                {
                    bool central=point.X*sign< -27 && Math.Abs(point.Y)<12;
                    bool free=control>3 && clear>1.7f;
                    if(counter && gain>10 && control>3)
                        runBonus=Bound(observedVelocity[j].X*sign-.8f,0,4);
                    if(central && !free) benefit-=6;
                    if(free) benefit+=(distance<24?3.2f:0)+runBonus;
                }
                float pass=2.1f+Math.Min(3,clear)*1.3f+Bound(control,-2,5)*.64f+field+
                    benefit-Math.Abs(distance-14)*.105f;
                if(clear<.95f || control<1.2f) pass-=keeper?10:5;
                if(distance<36 && (!keeper || gain>0 && clear>1.1f && control>1.4f))
                    Offer(ref best,Play.Pass,j,aim,pass);

                float speed=observedVelocity[j].X*sign;
                if(!keeper && gain>3 && distance>7 && distance<30 && (speed>1.6f || Roles[j]==Role.Run))
                {
                    var run=ClampField(point+forward*Bound(distance*.39f,3,9),1.5f);
                    float lane=Window(m,team,run,18,out float space);
                    float value=1+field+benefit+Bound(lane,0,3)*1.25f+Bound(space,0,5)*.66f+
                        Bound(speed,0,6)*.28f+(Roles[j]==Role.Run?1:0)+(maker?.65f:0);
                    if(space>1.4f && lane>1 && (run.X-point.X)*sign>2)
                        Offer(ref best,Play.Through,j,Unit(run-m.Ball,aim),value);
                }
                if(!keeper && m.OnWing && observedPosition[j].X*sign>29 && Math.Abs(observedPosition[j].Y)<13)
                {
                    bool low=clear>1.7f && distance<26;
                    float chance=9+Bound(control,0,5)*.57f+Bound(p.Position.X*sign-27,0,12)*.26f
                        -Math.Abs(43-point.X*sign)*.27f+(low?1:0);
                    Offer(ref best,low?Play.LowCross:Play.Cross,j,aim,chance,
                        observedPosition[j].Y*p.Position.Y<0?.82f:.42f);
                }
                if(distance>19 && (keeper || across || clear<1.2f) && (keeper || control>2))
                {
                    float loft=4+field+Bound(control,-1,6)*.78f-distance*.05f;
                    if(across && gain> -5 && control>3 && localCount[1-team]>=3)
                        loft+=pressure<3?3.6f:1.5f;
                    if(!keeper && distance>35) loft-=(distance-35)*.18f;
                    if(keeper)
                    {
                        // A loft bypasses the first line but takes longer to arrive.
                        float room=control-distance*.05f;
                        loft+=runBonus+(pressure<3 || gain>28?2.2f:0);
                        if(room<1.4f || gain<6) loft-=6;
                    }
                    if(!keeper && (!across || gain<1)) loft-=2.5f;
                    Offer(ref best,Play.Loft,j,aim,loft);
                }
            }
        }
    }
}
