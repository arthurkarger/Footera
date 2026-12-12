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
            // Infer lateral bend from successive observations; never read the shot's
            // intended target or extrapolate the entire flight of a long shot.
            var spin = p.ObservedCurve;
            float h = Height, lift = verticalSpeed;
            const float step = .04f;
            for (int n = 0; n < 18; n++)
            {
                var previous = pos;
                float before = h;
                IntegrateBall(ref pos, ref vel, ref h, ref lift, ref spin, step);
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
                FlightTime<p.ReadDelay || HalfLength+Ball.X*p.Attack>26) return false;
            var pos=Ball;
            var vel=BallVelocity;
            var spin=p.ObservedCurve;
            float h=Height,lift=verticalSpeed;
            const float step=.08f;
            for(int n=1;n<=18;n++)
            {
                IntegrateBall(ref pos,ref vel,ref h,ref lift,ref spin,step);
                if(!InKeeperArea(p,pos) || Math.Abs(pos.Y)>13 || h>2.36f) continue;
                float eta=Arrival(p,pos,MatchTuning.SweepSpeed,.53f);
                bool high=h>1.65f;
                if(eta>n*step || (high && (lift>0 || n*step<.22f && !p.Jump.Active))) continue;
                // Arriving before a rival is insufficient if the ball gets there later.
                // Compare all runners in reach, including a fast runner behind a closer one.
                bool contested=false;
                float margin=high?.04f:.13f;
                float horizon=n*step+margin;
                float radius=MatchTuning.Sprint*horizon+1;
                for(int i=0;i<Players.Length;i++)
                {
                    var q=Players[i];
                    if(q.Slot==0 || q.SentOff || q.Fallen>horizon ||
                        Vector2.DistanceSquared(q.Position,pos)>radius*radius) continue;
                    bool ally=q.Team==p.Team;
                    float time=Arrival(q,pos,ally?MatchTuning.Run:MatchTuning.Sprint,.6f);
                    // Reach over a runner only if there is room to plant and
                    // take off. A flat delivery still belongs to the earlier runner.
                    bool above=high && h>2.17f && eta+.24f<n*step && (q.Position-pos).LengthSquared()>1.44f;
                    float cutoff=ally?eta-.08f:above?eta:high && h>1.85f?n*step-.12f:horizon;
                    if(time+q.Fallen<cutoff){contested=true;break;}
                }
                if(contested) continue;
                target=pos;
                ref var pose=ref Keepers[p.Team];
                pose.MeetAt=FlightTime+n*step;
                pose.AimHeight=h;
                return true;
            }
            return false;
        }

        // Sight of the wind-up influences the set stance, never the shot target.
        // A covering defender improves the angle but can also conceal the strike.
        bool ReadApproach(Footballer p,Vector2 threat,Vector2 goal,out float shade)
        {
            ref var pose=ref Keepers[p.Team];
            pose.Screen=0;
            shade=0;
            var line=threat-p.Position;
            float length=line.Length();
            var axis=Unit(line,p.Facing);
            bool covered=false;
            var toGoal=Unit(goal-threat,-axis);
            for(int i=p.Team*11+1;i<p.Team*11+11;i++)
            {
                var q=Players[i];
                if(q.SentOff || q.Fallen>0) continue;
                var offset=q.Position-p.Position;
                float along=Vector2.Dot(offset,axis);
                if(along<.3f || along>=length) continue;
                float width=offset.Y*axis.X-offset.X*axis.Y;
                pose.Screen=Math.Max(pose.Screen,Bound(1-Math.Abs(width)/.78f,0,1));
                var gap=q.Position-threat;
                float depth=Vector2.Dot(gap,toGoal);
                if(depth<=0 || depth>6 || (gap-depth*toGoal).LengthSquared()>4) continue;
                covered=true;
                shade=Bound(-width*p.Attack*.18f,-.24f,.24f);
            }
            return covered;
        }

        void ObserveFlight(Footballer p,float dt,bool fresh)
        {
            if(fresh)
                p.ObservedCurve=Vector2.Zero;
            else
            {
                var acceleration=(BallVelocity-p.ObservedVelocity)/dt;
                var axis=Unit(BallVelocity,p.Facing);
                var change=acceleration-axis*Vector2.Dot(axis,acceleration);
                p.ObservedCurve=Vector2.Lerp(p.ObservedCurve,Limit(change,7),.26f);
            }
            p.ObservedVelocity=BallVelocity;
        }

        void ReactToShot(Footballer p,float dt,ref Vector2 direction,ref float speed)
        {
            ref var pose=ref Keepers[p.Team];
            p.KeeperState=KeeperAction.React;
            p.KeeperScan=0;
            var forward=new Vector2(p.Attack,0);
            if(FlightTime<=dt+.0001f || pose.Reaction<=0)
            {
                float distance=Vector2.Distance(Ball,p.Position);
                float difficulty=Bound((BallVelocity.Length()-20)/24,0,1);
                float delay=distance<9?.16f:.185f;
                pose.Reaction=delay-p.Edge*.09f+.025f*difficulty+.065f*pose.Screen-.046f*pose.Set;
                pose.ReadAt=0;
                pose.Tracking=false;
                pose.Technique=distance<5?KeeperSave.Spread:KeeperSave.None;
            }
            ObserveFlight(p,dt,FlightTime<=dt+.0001f);
            if(FlightTime<pose.Reaction)
            {
                direction=Limit(p.Velocity/speed,1)*.78f;
                return;
            }

            // Cache longer predictions. Only follow the last few metres every tick.
            if(FlightTime>=pose.ReadAt)
            {
                pose.Tracking=ShotArrival(p,out var point,out float height,out float time);
                // A lob above a stranded keeper needs a recovery run. A standing
                // jump requires time to plant and move both arms overhead.
                bool lob=height>2.38f && verticalSpeed>1 && HalfLength+p.Position.X*p.Attack>5;
                if(lob && !p.Jump.Active && time<.38f) pose.Tracking=false;
                pose.ReadAt=FlightTime+(time>.38f || time==0?.055f-p.Edge*.05f:0);
                pose.Aim=point;
                pose.AimHeight=height;
                pose.MeetAt=FlightTime+time;
            }
            if(!pose.Tracking)
            {
                if(Height>1.6f && BallVelocity.X*p.Attack<0 &&
                    HalfLength+Ball.X*p.Attack<26)
                {
                    p.KeeperState=KeeperAction.Retreat;
                    direction=Limit(forward*(.72f-HalfLength)-p.Position,1);
                }
                return;
            }
            float seconds=Math.Max(0,pose.MeetAt-FlightTime);
            float lateral=pose.Aim.Y-p.Position.Y;
            float gap=Math.Abs(lateral);
            float high=pose.AimHeight;
            float wrongFoot=Bound(-Math.Sign(lateral)*p.Velocity.Y,0,5);
            bool close=seconds<.16f;
            pose.Technique=high>1.72f?KeeperSave.High:high<.58f?
                (close && gap<.68f?KeeperSave.Feet:KeeperSave.Low):
                close?KeeperSave.Spread:KeeperSave.Gather;
            if(FlightTime<pose.Reaction+wrongFoot*.016f) return;
            // Plant the outside foot before a full dive. A keeper square to
            // the ball needs less adjustment than one defending a cut across goal.
            float plant=.045f+.07f*Math.Abs(p.Facing.Y)+.009f*wrongFoot-.024f*pose.Set;
            if(gap>1.28f && seconds<.44f && FlightTime<pose.Reaction+plant)
            {
                pose.Tracking=false;
                return;
            }
            float standing=Arrival(p,pose.Aim,speed,.55f);
            float reach=1.4f-.29f*Math.Abs(high-1.15f);
            float travel=Arrival(p,pose.Aim,MatchTuning.DiveSpeed,reach);
            bool extend=gap>.67f && (standing>seconds-.07f || high>1.74f || gap>1.45f);
            if(extend && seconds<.405f && seconds>.04f && travel<seconds+.12f &&
                !p.KeeperCommitted && p.KeeperRecovery<=0 && !p.Jump.Active && InKeeperArea(p,p.Position))
            {
                p.KeeperState=KeeperAction.Dive;
                p.KeeperCommitted=true;
                pose.DiveSpan=Bound(seconds+.085f,.22f,.47f);
                p.KeeperDiveLeft=pose.DiveSpan;
                p.KeeperRecovery=pose.DiveSpan+.43f;
                pose.Technique=gap>1.35f || high>1.8f?KeeperSave.Tip:KeeperSave.Dive;
                p.ContactDirection=p.KeeperDiveDirection=new Vector2(0,Math.Sign(lateral));
                p.Motion.Mark(MotionKind.Dive,pose.Aim,high);
                p.SavePose=p.KeeperDiveLeft;
                direction=p.KeeperDiveDirection;
                speed=MatchTuning.DiveSpeed;
                return;
            }
            if(high>1.9f && seconds>.15f && seconds<.37f && gap<.85f &&
                !p.Jump.Active && p.Jump.Landing<=0 && !p.KeeperCommitted)
            {
                p.Jump.Impulse=Bound((high-1.68f)*4.6f,1.65f,3.1f);
                p.Jump.Preparation=.06f;
                p.KeeperCommitted=true;
            }
            float stride=Bound(lateral/Math.Max(.46f,(seconds-.14f)*speed),-1,1);
            direction=new Vector2(0,stride);
        }

        void KeeperMovement(Footballer p,float dt,out Vector2 direction,out float speed)
        {
            direction=Vector2.Zero;
            speed=4.7f;
            var goal=new Vector2(-HalfLength*p.Attack,0);
            var forward=new Vector2(p.Attack,0);
            float depth=HalfLength+Ball.X*p.Attack;
            bool attacker=Owner>=0 && Players[Owner].Team!=p.Team && depth<19;
            if(p.ReadCarrier!=Owner) p.KeeperRead=0;
            p.ReadCarrier=Owner;
            p.KeeperRead=attacker?Math.Min(1,p.KeeperRead+dt):0;
            ref var pose=ref Keepers[p.Team];
            if(BallMode==BallState.Shot && FlightTime<=dt+.0001f) pose.Reaction=0;
            if(p.KeeperDiveLeft>0)
            {
                p.KeeperState=KeeperAction.Dive;
                direction=p.KeeperDiveDirection;
                speed=MatchTuning.DiveSpeed;
                return;
            }
            if(p.KeeperRecovery>.16f)
            {
                pose.Tracking=false;
                p.KeeperState=KeeperAction.Recover;
                p.KeeperScan=0;
                return;
            }
            if(BallMode==BallState.Shot && LastTouch!=p.Team)
            {
                ReactToShot(p,dt,ref direction,ref speed);
                return;
            }
            if(Owner<0 && LastTouch!=p.Team && HighBall)
                ObserveFlight(p,dt,FlightTime<=dt+.0001f);
            else p.ObservedCurve=Vector2.Zero;
            pose.Reaction=pose.DiveSpan=0;
            pose.Tracking=false;
            if(p.KeeperRecovery<=0) pose.Technique=KeeperSave.None;
            bool winding=false;
            float prepared=0;
            if(attacker)
            {
                var runner=Players[Owner];
                var line=Unit(goal-Ball,-forward);
                float alignment=Bound(Vector2.Dot(runner.Facing,line),0,1);
                float advancing=Bound(Vector2.Dot(runner.Velocity,line)/6,0,1);
                // A carrier who slows from a set approach may be planting to shoot.
                // This works on both sides and never inspects the kick controls.
                winding=alignment>.85f && advancing<.38f && pose.Set>.63f && p.KeeperRead>.2f;
                prepared=alignment*(winding?1:.42f+.33f*advancing);
            }
            pose.Set+=Bound(prepared-pose.Set,-dt*3,dt*3);
            // Cache positioning work. Shot reactions and physical contacts remain per tick.
            p.KeeperScan-=dt;
            if(p.KeeperScan<=0 || Owner<0 && FlightTime<=dt+.0001f || Owner>=0 && (p.KeeperState==KeeperAction.Sweep || p.KeeperState==KeeperAction.Claim))
            {
                p.KeeperScan=MatchTuning.TeamScan-p.Edge*.05f;
                bool closing=p.KeeperState==KeeperAction.Rush;
                p.KeeperState=KeeperAction.Set;
                var travel=Owner>=0?Players[Owner].Velocity:BallVelocity;
                var threat=Ball+Limit(travel*(.19f-.11f*pose.Set),1.45f);
                if(attacker) threat+=Players[Owner].Facing*(.32f*pose.Set);
                bool covered=ReadApproach(p,threat,goal,out float shade);
                float angle=Bound(Math.Abs(threat.Y)/Math.Max(1,depth),0,1);
                float advance=Bound(4.6f-depth*.16f,1.35f,4)*(1-.45f*angle);
                if(depth>29) advance=Bound((depth-29)*.13f+1.35f,1.35f,7);
                if(covered) advance=Math.Max(1.2f,advance-.85f);
                if(attacker && p.KeeperRead>=p.ReadDelay && Math.Abs(Ball.Y)<12)
                {
                    var runner=Players[Owner];
                    var path=Unit(goal-Ball,-forward);
                    float approach=Vector2.Dot(runner.Velocity,path);
                    float exposed=Vector2.Dot(Ball-runner.Position,path);
                    float chance=Arrival(p,threat,MatchTuning.SweepSpeed,.55f);
                    // Close an isolated runner in stages. Stay set for a cutback or a
                    // covered wide threat instead of chasing the attacker across goal.
                    bool direct=angle<(closing?.87f:.7f);
                    bool race=approach>1.4f && exposed>.48f && chance<depth/Math.Max(5,approach);
                    bool committed=closing && depth<15 && approach>-.65f;
                    if(!covered && direct && (committed || race || depth<13 && (!winding || depth<6)))
                    {
                        p.KeeperState=KeeperAction.Rush;
                        advance=Bound(depth*(race?.56f:.38f)+.75f,advance,8.2f);
                        if(depth<7 && exposed>.18f && approach>.5f) advance=depth-.26f;
                        if(winding && !race && depth>6) advance=Math.Min(advance,HalfLength+p.Position.X*p.Attack+.2f);
                    }
                }
                advance=Bound(advance,.55f,Math.Max(.55f,depth-.25f));
                var post=new Vector2(0,GoalHalf);
                // Intersect the angle bisector from the shooting position with the
                // selected depth. This follows the near post on tight angles.
                var axis=Unit(Unit(goal-post-threat,-forward)+Unit(goal+post-threat,-forward),-forward);
                var target=goal+forward*advance;
                float distance=(threat.X-target.X)*p.Attack;
                target.Y=threat.Y+axis.Y*Math.Max(0,distance)/Math.Max(.04f,-axis.X*p.Attack);
                float width=p.KeeperState==KeeperAction.Rush?5:GoalHalf-.32f;
                target.Y=Bound(target.Y+shade,-width,width);
                if(SweepPoint(p,out var intercept))
                {
                    p.KeeperState=HighBall?KeeperAction.Claim:KeeperAction.Sweep;
                    target=intercept;
                }
                else if((p.Position.X-target.X)*p.Attack>2.4f && p.KeeperState==KeeperAction.Set)
                    p.KeeperState=KeeperAction.Retreat;
                p.KeeperTarget=target;
            }
            if(p.KeeperState==KeeperAction.Claim || p.KeeperState==KeeperAction.Sweep)
            {
                float time=pose.MeetAt-FlightTime;
                pose.Tracking=time<.32f;
                pose.Aim=p.KeeperTarget;
                pose.Technique=pose.AimHeight>1.45f?KeeperSave.High:KeeperSave.Low;
                if(pose.AimHeight>1.83f && time>.18f && time<.37f && p.KeeperRecovery<=0 &&
                    !p.Jump.Active && p.Jump.Landing<=0 &&
                    Vector2.DistanceSquared(p.Position+p.Velocity*time,pose.Aim)<1.6f)
                {
                    p.Jump.Preparation=.07f;
                    p.Jump.Impulse=Bound((pose.AimHeight-1.58f)*4,1.7f,3.05f);
                }
            }
            if(p.KeeperState!=KeeperAction.Set) speed=MatchTuning.SweepSpeed;
            if(p.KeeperRecovery>0) speed*=.55f;
            var offset=p.KeeperTarget-p.Position;
            if(offset.LengthSquared()>.015f)
                direction=Limit(offset*(p.KeeperState==KeeperAction.Set?1.65f:2.4f),1);
        }

        bool CollectExposedBall()
        {
            var carrier=Players[Owner];
            int id=(1-carrier.Team)*11;
            var keeper=Players[id];
            if(keeper.KeeperState!=KeeperAction.Rush || keeper.KeeperRead<keeper.ReadDelay ||
                keeper.KeeperRecovery>0 || keeper.Fallen>0 || keeper.SentOff || Height>.6f ||
                !InKeeperArea(keeper,Ball) || !InKeeperArea(keeper,keeper.Position)) return false;
            var offset=Ball-keeper.Position;
            if(offset.LengthSquared()>.63f*.63f || Vector2.Dot(keeper.Facing,offset)<0 ||
                Vector2.Dot(Ball-carrier.Position,keeper.Position-carrier.Position)<=0) return false;
            Keepers[keeper.Team].Technique=KeeperSave.Low;
            keeper.KeeperState=KeeperAction.Recover;
            keeper.KeeperRecovery=.36f;
            keeper.SavePose=.25f;
            keeper.Motion.Mark(MotionKind.Catch,Ball,Height);
            Control(id,keeper.Facing,true);
            return true;
        }
    }
}
