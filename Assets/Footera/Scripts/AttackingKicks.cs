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

        static float Travel(float range)
        {
            // Solve s = arrivalSpeed * t + drag * t²/2 backwards from the meeting point.
            float arrivalSpeed = Bound(8 + range*.15f, 9, 14);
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

        public static Run Through(MatchModel m,int passer,Vector2 aim)
        {
            var p=m.Players[passer];
            var forward=new Vector2(p.Attack,0);
            aim=Unit(aim,Unit(p.Facing+forward,forward));
            float best=float.NegativeInfinity;
            Run plan=default;
            for(int i=p.Team*11+1;i<(p.Team+1)*11;i++)
            {
                if(i==passer) continue;
                var runner=m.Players[i];
                var natural=Unit(forward*.66f+Unit(runner.Velocity,forward)*.44f+aim*.28f,forward);
                for(int lane=-1;lane<=1;lane++)
                {
                    var heading=Unit(natural+new Vector2(-natural.Y,natural.X)*(.92f*lane),forward);
                    float seconds=Travel(Vector2.Distance(m.Ball,runner.Position));
                    Vector2 point=runner.Position;
                    // Iterate receiver motion and ball arrival to a common time.
                    for(int j=0;j<5;j++)
                    {
                        point=Reach(runner,heading,Math.Min(seconds,2.25f));
                        seconds=Travel(Vector2.Distance(m.Ball,point));
                    }
                    var line=point-m.Ball;
                    float distance=line.Length();
                    var axis=Unit(line,forward);
                    float safety=5;
                    for(int j=(1-p.Team)*11;j<(2-p.Team)*11;j++)
                    {
                        var d=m.Players[j];
                        float along=Bound(Vector2.Dot(d.Position-m.Ball,axis),0,distance);
                        float speed=distance/seconds+.5f*MatchTuning.RollDrag*seconds;
                        float t=2*along/(speed+(float)Math.Sqrt(Math.Max(.01f,speed*speed-2*MatchTuning.RollDrag*along)));
                        var predicted=d.Position+Limit(d.Velocity*Math.Min(.55f,t),3.5f);
                        float station=Bound(Vector2.Dot(predicted-m.Ball,axis),0,distance);
                        float clearance=Vector2.Distance(predicted,m.Ball+axis*station);
                        safety=Math.Min(safety,clearance-.75f-Math.Min(2.4f,Math.Max(0,t-.22f)*2.6f));
                    }
                    float gain=Vector2.Dot(point-runner.Position,forward);
                    float score=19*Vector2.Dot(aim,axis)+4*safety+.36f*gain+
                        .32f*Vector2.Dot(runner.Velocity,heading)-.30f*Math.Abs(distance-20)
                        - Math.Abs(lane)*1.2f - Math.Max(0,-line.X*p.Attack)*.8f;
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
            bool low,bool finesse,bool chip,float variation)
        {
            var p=m.Players[shooter];
            float goalX=HalfLength*p.Attack;
            var centre=new Vector2(goalX,0)-m.Ball;
            float range=centre.Length();
            float depth=Math.Abs(centre.X);
            float angle=depth/Math.Max(1,range);
            float speed=(low?19:finesse?18:22)+power*(low?13:finesse?10:17);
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
                float goalHeight=low?BallRadius:finesse?1.05f+.65f*power:.43f+power*.90f;
                float up=low?0:chip?MatchTuning.Gravity*flight*.5f+power*.9f:
                    Math.Min(7.2f,(goalHeight-BallRadius)/flight+.5f*MatchTuning.Gravity*flight);
                float obstruction=0;
                for(int j=0;j<m.Players.Length;j++)
                {
                    if(j==shooter) continue;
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
                    obstruction=Math.Max(obstruction,Bound(1.8f-clearance,0,3.5f)*(goalie?1.25f:1));
                }
                float score=-obstruction*2.8f - Math.Abs(preferred-point.Y)*(.13f+.36f*Math.Abs(aim.Y))
                    + .14f*Math.Min(5,Math.Abs(point.Y-keeper.Position.Y));
                if(score<=best) continue;
                best=score; target=point; launch=pace; lift=up;
            }
            float excess=Math.Max(0,range-16);
            float error=.20f+excess*excess*.0065f+(1-angle)*.9f+
                Math.Max(0,2-pressure)*.54f+Math.Max(0,p.Velocity.Length()-5)*.14f;
            target.Y+=variation*error*(finesse?.67f:1)*(.74f+.47f*power);
            return new Strike{Velocity=Unit(target-m.Ball,p.Facing)*launch,Lift=lift};
        }
    }
}
