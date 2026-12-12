using System;
using System.Numerics;

namespace Footera
{
    public enum KeeperAction { Set, Rush, Sweep, Claim, React, Dive, Recover, Retreat }

    public sealed partial class MatchModel
    {
        internal void Forecast(Vector2[] points,float[] heights,float step)
        {
            var pos=Ball;
            var vel=BallVelocity;
            var spin=bend;
            float h=Height, lift=verticalSpeed;
            for(int n=0;n<points.Length;n++)
            {
                IntegrateBall(ref pos,ref vel,ref h,ref lift,ref spin,step,dip);
                points[n]=pos;
                heights[n]=h;
            }
        }

        bool ShotArrival(Footballer p, out Vector2 point, out float height, out float time)
        {
            point = Ball; height = Height; time = 0;
            if (BallVelocity.X * p.Attack >= -.1f || (Ball.X-p.Position.X)*p.Attack < 0) return false;
            var pos = Ball;
            var vel = BallVelocity;
            var spin = bend;
            float h = Height, lift = verticalSpeed;
            const float step = .04f;
            for (int n = 0; n < 38; n++)
            {
                var previous = pos;
                float before = h;
                IntegrateBall(ref pos, ref vel, ref h, ref lift, ref spin, step,dip);
                if ((pos.X-p.Position.X)*p.Attack <= 0)
                {
                    float dx=pos.X-previous.X;
                    float f = Math.Abs(dx)<.00001f ? 0 : Bound((p.Position.X-previous.X)/dx,0,1);
                    point = Vector2.Lerp(previous,pos,f);
                    height = before+(h-before)*f;
                    time = (n+f)*step;
                    return Math.Abs(point.Y) < GoalHalf+1.5f && height < GoalHeight+.25f;
                }
                if (vel.LengthSquared() < .04f) break;
            }
            return false;
        }

        // Time to cover a distance includes braking or building up speed from rest.
        static float Arrival(Footballer p,Vector2 target,float pace,float reach)
        {
            var offset=target-p.Position;
            float distance=Math.Max(0,offset.Length()-reach);
            float v=Bound(Vector2.Dot(p.Velocity,Unit(offset,p.Facing)),-pace,pace);
            const float a=MatchTuning.Acceleration;
            float ramp=(pace-v)/a;
            float travel=(v+pace)*.5f*ramp;
            return distance>travel?ramp+(distance-travel)/pace:
                ((float)Math.Sqrt(v*v+2*a*distance)-v)/a;
        }

        bool SweepPoint(Footballer p,out Vector2 target)
        {
            target=Ball;
            if(Owner>=0 || (LastTouch==p.Team && intendedReceiver>=0) ||
                FlightTime<MatchTuning.Reaction || HalfLength+Ball.X*p.Attack>26) return false;
            var pos=Ball;
            var vel=BallVelocity;
            var spin=bend;
            float h=Height,lift=verticalSpeed;
            const float step=.08f;
            for(int n=1;n<=18;n++)
            {
                IntegrateBall(ref pos,ref vel,ref h,ref lift,ref spin,step,dip);
                if(!InKeeperArea(p,pos) || Math.Abs(pos.Y)>13 || h>2.36f) continue;
                float eta=Arrival(p,pos,MatchTuning.SweepSpeed,.53f);
                bool high=h>1.65f;
                if(eta>n*step || (high && (lift>0 || n*step<.22f && !p.Jump.Active))) continue;
                var rival=Players[Nearest(1-p.Team,pos,-1,true)];
                var ally=Players[Nearest(p.Team,pos,-1,true)];
                float margin=high?.02f:.14f;
                if(Arrival(rival,pos,MatchTuning.Sprint,.6f)<eta+margin ||
                    Arrival(ally,pos,MatchTuning.Run,.55f)<eta-.05f) continue;
                target=pos;
                return true;
            }
            return false;
        }

        void KeeperMovement(Footballer p,float dt,out Vector2 direction,out float speed)
        {
            direction=Vector2.Zero;
            speed=4.7f;
            var goal=new Vector2(-HalfLength*p.Attack,0);
            var forward=new Vector2(p.Attack,0);
            float depth=HalfLength+Ball.X*p.Attack;
            bool attacker=Owner>=0 && Players[Owner].Team!=p.Team && depth<19;
            p.KeeperRead=attacker?Math.Min(1,p.KeeperRead+dt):0;
            if(p.KeeperDiveLeft>0)
            {
                p.KeeperState=KeeperAction.Dive;
                direction=p.KeeperDiveDirection;
                speed=MatchTuning.DiveSpeed;
                return;
            }
            if(p.KeeperRecovery>.16f)
            {
                p.KeeperState=KeeperAction.Recover;
                p.KeeperScan=0;
                return;
            }
            if(BallMode==BallState.Shot && LastTouch!=p.Team)
            {
                p.KeeperState=KeeperAction.React;
                p.KeeperScan=0;
                if(FlightTime<MatchTuning.Reaction)
                {
                    // Keep the existing step until the keeper has read the strike.
                    direction=Limit(p.Velocity/speed,1);
                    return;
                }
                if(!ShotArrival(p,out var arrival,out float height,out float seconds))
                {
                    if(Height>1.7f && BallVelocity.X*p.Attack<0)
                    {
                        p.KeeperState=KeeperAction.Retreat;
                        direction=Limit(goal+forward*.82f-p.Position,1);
                    }
                    return;
                }
                float lateral=arrival.Y-p.Position.Y;
                float wrongFoot=Bound(-Math.Sign(lateral)*p.Velocity.Y,0,4);
                if(FlightTime<MatchTuning.Reaction+wrongFoot*.023f) return;
                float reach=.63f+MatchTuning.KeeperReach*Bound(seconds/.15f,0,1);
                bool dive=Math.Abs(lateral)>.49f && seconds<=MatchTuning.DiveTime &&
                    Arrival(p,arrival,MatchTuning.DiveSpeed,reach)<=seconds &&
                    height<=2.18f && !p.Jump.Active && InKeeperArea(p,p.Position);
                if(dive && !p.KeeperCommitted && p.KeeperRecovery<=0)
                {
                    p.KeeperState=KeeperAction.Dive;
                    p.KeeperCommitted=true;
                    p.KeeperDiveLeft=MatchTuning.DiveTime;
                    p.KeeperRecovery=MatchTuning.DiveTime+.36f;
                    p.ContactDirection=p.KeeperDiveDirection=new Vector2(0,Math.Sign(lateral));
                    p.Motion.Mark(MotionKind.Dive,arrival,height);
                    p.SavePose=p.KeeperDiveLeft;
                    direction=p.KeeperDiveDirection;
                    speed=MatchTuning.DiveSpeed;
                    return;
                }
                direction=new Vector2(0,Bound(lateral/Math.Max(.38f,seconds*speed),-1,1));
                return;
            }

            // Cache positioning work. Shot reactions and physical contacts remain per tick.
            p.KeeperScan-=dt;
            if(p.KeeperScan<=0 || Owner>=0 && (p.KeeperState==KeeperAction.Sweep || p.KeeperState==KeeperAction.Claim))
            {
                p.KeeperScan=MatchTuning.TeamScan;
                bool closing=p.KeeperState==KeeperAction.Rush;
                p.KeeperState=KeeperAction.Set;
                var threat=Ball+Limit(BallVelocity*.12f,1.15f);
                var post=new Vector2(0,GoalHalf);
                var axis=Unit(Unit(threat-goal-post,forward)+Unit(threat-goal+post,forward),forward);
                float advance=Bound(4.6f-depth*.16f,1.35f,4);
                if(depth>29) advance=Bound((depth-29)*.13f+1.35f,1.35f,7);
                if(attacker && p.KeeperRead>=MatchTuning.Reaction && Math.Abs(Ball.Y)<12)
                {
                    var cover=Players[Nearest(p.Team,Ball,-1,true)];
                    bool protectedLane=Vector2.Dot(cover.Position-Ball,forward)<0 &&
                        Vector2.DistanceSquared(cover.Position,Ball)<(closing?5:10);
                    var runner=Players[Owner];
                    var toBall=Unit(Ball-p.Position,forward);
                    bool closingBall=Vector2.Dot(runner.Velocity,toBall)<-1.5f;
                    bool exposedTouch=Vector2.Dot(Ball-runner.Position,toBall)<-.20f;
                    bool reachable=Arrival(p,Ball,MatchTuning.SweepSpeed,.55f) <
                        Math.Max(.24f,depth/Math.Max(5,runner.Velocity.Length())+.12f);
                    if(!protectedLane && (depth<10 || (depth<14 && reachable) ||
                        (closingBall && exposedTouch && reachable) || (closing && depth<15)))
                    {
                        p.KeeperState=KeeperAction.Rush;
                        advance=Bound(depth*.51f+1.5f,advance,8.4f);
                        if(depth<7) advance=depth-.28f;
                    }
                }
                advance=Bound(advance,.55f,Math.Max(.55f,depth-.25f));
                var target=goal+axis*(advance/Math.Max(.36f,axis.X*p.Attack));
                target.Y=Bound(target.Y,-GoalHalf+.4f,GoalHalf-.4f);
                if(SweepPoint(p,out var intercept))
                {
                    p.KeeperState=HighBall?KeeperAction.Claim:KeeperAction.Sweep;
                    target=intercept;
                }
                else if((p.Position.X-target.X)*p.Attack>2.4f && p.KeeperState==KeeperAction.Set)
                    p.KeeperState=KeeperAction.Retreat;
                p.KeeperTarget=target;
            }
            if(p.KeeperState!=KeeperAction.Set) speed=MatchTuning.SweepSpeed;
            if(p.KeeperRecovery>0) speed*=.55f;
            var offset=p.KeeperTarget-p.Position;
            if(offset.LengthSquared()>.015f) direction=Limit(offset*1.32f,1);
        }

        bool CollectExposedBall()
        {
            var carrier=Players[Owner];
            int id=(1-carrier.Team)*11;
            var keeper=Players[id];
            if(keeper.KeeperState!=KeeperAction.Rush || keeper.KeeperRead<MatchTuning.Reaction ||
                keeper.KeeperRecovery>0 || keeper.Fallen>0 || keeper.SentOff || Height>.6f ||
                !InKeeperArea(keeper,Ball) || !InKeeperArea(keeper,keeper.Position)) return false;
            var offset=Ball-keeper.Position;
            if(offset.LengthSquared()>.63f*.63f || Vector2.Dot(keeper.Facing,offset)<0 ||
                Vector2.Dot(Ball-carrier.Position,keeper.Position-carrier.Position)<=0) return false;
            keeper.KeeperState=KeeperAction.Recover;
            keeper.KeeperRecovery=.36f;
            keeper.SavePose=.25f;
            keeper.Motion.Mark(MotionKind.Catch,Ball,Height);
            Control(id,keeper.Facing);
            return true;
        }
    }
}
