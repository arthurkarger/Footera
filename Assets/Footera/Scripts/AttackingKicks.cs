using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    // Plans are sampled only at the kick. The match simulation owns all subsequent contacts.
    internal static class AttackingKicks
    {
        public struct Run
        {
            public int Player;
            public Vector2 Point;
            public float Seconds;
        }

        public static Run Ground(MatchModel m,int passer,Vector2 stick,int chosen=-1,float charge=0,bool driven=false)
        {
            var p=m.Players[passer];
            float force=Bound(stick.Length(),0,1);
            var aim=Unit(stick,p.Facing);
            float ideal=charge>0?5+charge*21:7+force*9;
            bool directed=force>.18f;
            float best=float.NegativeInfinity;
            Run plan=default;
            for(int i=p.Team*11;i<p.Team*11+11;i++)
            {
                if(i==passer || (chosen>=0 && i!=chosen)) continue;
                if(m.Players[i].SentOff) continue;
                var mate=m.Players[i];
                float range=Vector2.Distance(m.Ball,mate.Position);
                float pace=Bound(MatchTuning.GroundSpeed+range*.20f+force*2,
                    MatchTuning.GroundSpeed,MatchTuning.DrivenGroundSpeed);
                if(charge>0) pace+=6*(charge-.53f);
                if(driven) pace+=MatchTuning.DrivenBoost;
                float travel=Math.Max(.10f,range/pace);
                // Re-evaluate travel to the moving target, especially on passes up the line.
                var leadVelocity=Limit(mate.Velocity*.92f,8.5f);
                var centre=mate.Position+leadVelocity*travel;
                for(int step=0;step<2;step++)
                {
                    travel=Math.Max(.10f,Vector2.Distance(m.Ball,centre)/pace);
                    centre=mate.Position+leadVelocity*travel;
                }
                var axis=Unit(centre-m.Ball,aim);
                var side=new Vector2(-axis.Y,axis.X);
                // The stick points at the teammate. Lead and lane safety refine the delivery.
                float alignment=Vector2.Dot(aim,Unit(mate.Position-m.Ball,axis));
                float preference=directed ? 42*alignment+13*Vector2.Dot(aim,axis) : 17*Vector2.Dot(aim,axis);
                preference-=Math.Abs(range-ideal)*.65f;
                if(mate.Fallen>0) preference-=80;
                if(range<2 || (mate.Slot==0 && p.Slot>4)) preference-=12;
                for(int lane=-1;lane<=1;lane++)
                {
                    // Choose which side of the receiver to play to; flight stays straight after contact.
                    var point=ClampField(centre+side*(lane*Math.Min(MatchTuning.LaneOffset,travel*1.3f)),.85f);
                    var line=point-m.Ball;
                    float length=line.Length();
                    var unit=Unit(line,aim);
                    float clear=3,space=6;
                    for(int j=(1-p.Team)*11;j<(2-p.Team)*11;j++)
                    {
                        if(m.Players[j].SentOff) continue;
                        var rival=m.Players[j];
                        float t=Bound(Vector2.Dot(rival.Position-m.Ball,unit)/pace,0,travel);
                        var predicted=rival.Position+Limit(rival.Velocity*Math.Min(t,.45f),2);
                        float along=Bound(Vector2.Dot(predicted-m.Ball,unit),0,length);
                        clear=Math.Min(clear,Vector2.Distance(predicted,m.Ball+unit*along));
                        space=Math.Min(space,Vector2.Distance(point,predicted));
                    }
                    float score=preference+Math.Min(2,clear)*3+.55f*space-.45f*Math.Abs(lane);
                    if(score<=best) continue;
                    best=score;
                    plan=new Run{Player=i,Point=point,Seconds=Math.Max(.10f,length/pace)};
                }
            }
            return plan;
        }

        static float Travel(float range,float charge,bool loft)
        {
            if(loft) return Math.Max(1.30f-.23f*charge,range/(15+charge*10));
            // Solve s = arrivalSpeed * t + drag * t²/2 backwards from the meeting point.
            float arrivalSpeed = Bound(10.5f + range*.18f, MatchTuning.ThroughArrivalMin, MatchTuning.ThroughArrivalMax);
            if(charge>0) arrivalSpeed+=4*(charge-.48f);
            return Math.Max(.22f, 2*range/(arrivalSpeed +
                (float)Math.Sqrt(arrivalSpeed*arrivalSpeed + 2*MatchTuning.RollDrag*range)));
        }

        static Vector2 Reach(Footballer runner, Vector2 heading, float seconds)
        {
            var change = heading*(MatchTuning.Sprint*.87f) - runner.Velocity;
            float ramp = change.Length()/MatchTuning.Acceleration;
            float accelerating = Math.Min(seconds,ramp);
            var velocityGain = Limit(change,accelerating*MatchTuning.Acceleration);
            return ClampField(runner.Position + runner.Velocity*seconds +
                velocityGain*(seconds-.5f*accelerating),1.1f);
        }

        public static Run Through(MatchModel m,int passer,Vector2 aim,int chosen=-1,float charge=0,bool loft=false)
        {
            var p=m.Players[passer];
            var forward=new Vector2(p.Attack,0);
            aim=Unit(aim,Unit(p.Facing+forward,forward));
            float best=float.NegativeInfinity;
            Run plan=default;
            for(int i=p.Team*11+1;i<(p.Team+1)*11;i++)
            {
                if(i==passer || (chosen>=0 && i!=chosen)) continue;
                if(m.Players[i].SentOff) continue;
                var runner=m.Players[i];
                var natural=Unit(forward*.66f+Unit(runner.Velocity,forward)*.44f+aim*.28f,forward);
                for(int lane=-1;lane<=1;lane++)
                {
                    var heading=Unit(natural+new Vector2(-natural.Y,natural.X)*(.92f*lane),forward);
                    float seconds=Travel(Vector2.Distance(m.Ball,runner.Position),charge,loft);
                    Vector2 point=runner.Position;
                    // Iterate receiver motion and ball arrival to a common time.
                    for(int j=0;j<5;j++)
                    {
                        point=Reach(runner,heading,Math.Min(seconds,2.25f));
                        seconds=Travel(Vector2.Distance(m.Ball,point),charge,loft);
                    }
                    var line=point-m.Ball;
                    float distance=line.Length();
                    var axis=Unit(line,forward);
                    float safety=5;
                    float drag=loft?MatchTuning.AirDrag:MatchTuning.RollDrag;
                    float speed=distance/seconds+.5f*drag*seconds;
                    for(int j=(1-p.Team)*11;j<(2-p.Team)*11;j++)
                    {
                        if(m.Players[j].SentOff) continue;
                        var d=m.Players[j];
                        float along=Bound(Vector2.Dot(d.Position-m.Ball,axis),0,distance);
                        float t=2*along/(speed+(float)Math.Sqrt(Math.Max(.01f,speed*speed-2*drag*along)));
                        if(loft && .5f*MatchTuning.Gravity*t*(seconds-t)+BallRadius>2.25f) continue;
                        var predicted=d.Position+Limit(d.Velocity*Math.Min(.55f,t),3.5f);
                        float station=Bound(Vector2.Dot(predicted-m.Ball,axis),0,distance);
                        float clearance=Vector2.Distance(predicted,m.Ball+axis*station);
                        safety=Math.Min(safety,clearance-.75f-Math.Min(2.4f,Math.Max(0,t-.22f)*2.6f));
                    }
                    float gain=Vector2.Dot(point-runner.Position,forward);
                    float ideal=charge>0?(loft?17:10)+charge*20:20;
                    float score=(loft?19:24)*Vector2.Dot(aim,axis)+4*safety+.36f*gain+
                        .32f*Vector2.Dot(runner.Velocity,heading)-.30f*Math.Abs(distance-ideal)
                        - Math.Abs(lane)*1.2f - Math.Max(0,-line.X*p.Attack)*.8f;
                    if(runner.Fallen>0) score-=80;
                    if(score<=best) continue;
                    best=score; plan=new Run{Player=i,Point=point,Seconds=seconds};
                }
            }
            return plan;
        }

        public struct Strike
        {
            public Vector2 Velocity;
            public float Lift;
        }

        public static Strike Finish(MatchModel m,int shooter,Vector2 aim,float power,
            bool low,bool finesse,bool chip,float variation,bool superShot=false)
        {
            var p=m.Players[shooter];
            float goalX=HalfLength*p.Attack;
            var centre=new Vector2(goalX,0)-m.Ball;
            float range=centre.Length();
            float depth=Math.Abs(centre.X);
            float angle=depth/Math.Max(1,range);
            float chance=Bound((18-range)/12,0,1)*angle;
            float speed=(low?19:finesse?18:22)+power*(low?13:finesse?10:17)+chance*1.8f;
            if(superShot) speed+=MatchTuning.PowerShotBoost*(.72f+.28f*power);
            var keeper=m.Players[(1-p.Team)*11];
            float pressure=Vector2.Distance(p.Position,m.Players[m.Nearest(1-p.Team,p.Position)].Position);
            float preferred=Bound(aim.Y*3.2f,-3.2f,3.2f);
            float margin=.48f+(1-angle)*.35f;
            float best=float.NegativeInfinity;
            Vector2 target=new Vector2(goalX,0);
            float lift=0,launch=speed;
            for(int lane=-4;lane<=4;lane++)
            {
                var point=new Vector2(goalX,lane*(GoalHalf-margin)/4);
                var axis=Unit(point-m.Ball,p.Facing);
                float length=Vector2.Distance(point,m.Ball);
                float flight=Math.Max(.08f,length/speed);
                if(chip) flight=Bound(.84f+length*.028f,.85f,1.75f);
                float pace=chip?Math.Min(length/flight+.5f*MatchTuning.AirDrag*flight,13+power*10):speed;
                float goalHeight=low?BallRadius:finesse?1.05f+.65f*power:superShot?.56f+power*1.16f:.43f+power*.90f;
                float up=low?0:chip?MatchTuning.Gravity*flight*.5f+power*.9f:
                    Math.Min(7.2f,(goalHeight-BallRadius)/flight+.5f*MatchTuning.Gravity*flight);
                float obstruction=0;
                for(int j=0;j<m.Players.Length;j++)
                {
                    if(j==shooter) continue;
                    if(m.Players[j].SentOff) continue;
                    var d=m.Players[j];
                    float station=Vector2.Dot(d.Position-m.Ball,axis);
                    if(station<=0 || station>length+.25f) continue;
                    float t=station/Math.Max(pace,1);
                    var position=d.Position+Limit(d.Velocity*Math.Min(t,.36f),1.8f);
                    float lateral=Math.Abs((position.X-m.Ball.X)*axis.Y-(position.Y-m.Ball.Y)*axis.X);
                    float height=Math.Max(BallRadius,BallRadius+up*t-.5f*MatchTuning.Gravity*t*t);
                    bool goalie=d==keeper;
                    float reach=goalie?.64f+Bound(t-MatchTuning.Reaction,0,.34f)*MatchTuning.DiveSpeed:
                        d.Team==p.Team?.37f:.52f;
                    float clearance=Math.Max(lateral-reach,height-(goalie?2.1f:1.65f));
                    float risk=Bound(1.8f-clearance,0,3.5f)*(goalie?1.25f:1);
                    // An ally already exiting the lane is less costly than a set defender.
                    if(d.Team==p.Team && t>.16f && lateral>reach) risk*=.55f;
                    obstruction=Math.Max(obstruction,risk);
                }
                float score=-obstruction*(2.8f+p.Edge*2.2f) - Math.Abs(preferred-point.Y)*(.13f+.36f*Math.Abs(aim.Y))
                    + .14f*Math.Min(5,Math.Abs(point.Y-keeper.Position.Y));
                if(score<=best) continue;
                best=score; target=point; launch=pace; lift=up;
            }
            float excess=Math.Max(0,range-16);
            float error=.20f+excess*excess*.0065f+(1-angle)*.9f+
                Math.Max(0,2-pressure)*.54f+Math.Max(0,p.Velocity.Length()-5)*.14f;
            if(p.Club!=null)
                error=error*(1-p.Edge*.86f)+(1-p.Club.Skill)*(.29f+.025f*range);
            if(superShot) error=error*MatchTuning.PowerShotSpread+.24f*power;
            target.Y+=variation*error*(1-.25f*chance)*(finesse?.67f:1)*(.74f+.47f*power);
            return new Strike{Velocity=Unit(target-m.Ball,p.Facing)*launch,Lift=lift};
        }
    }
}
