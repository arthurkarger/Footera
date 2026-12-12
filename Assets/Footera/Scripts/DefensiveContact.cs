using System;
using System.Numerics;

namespace Footera
{
    public sealed partial class MatchModel
    {
        bool cushionedTackle;
        int queuedDefender=-1;
        Vector2 queuedAim;
        bool queuedTouch, queuedSlide;

        void ReadManualChallenge(Commands input,Vector2 aim)
        {
            var p=Players[Selected];
            if(Attacking || HighBall || KeeperDistributing || p.Slot==0 || p.SentOff || p.Fallen>0 || p.Jump.Active ||
                p.Tackle.Recovery>.105f || input.Switch)
            {
                queuedDefender=-1;
                return;
            }
            if(input.Tackle)
            {
                queuedDefender=Selected;
                queuedAim=aim;
                queuedTouch=input.TouchAssist;
                queuedSlide=input.Sprint;
            }
            if(queuedDefender!=Selected) { queuedDefender=-1;return; }
            if(p.Tackle.Recovery>0) return;
            queuedDefender=-1;
            var line=TackleAim(p,queuedAim,queuedTouch,queuedSlide);
            float closing=Vector2.Dot(p.Velocity-BallVelocity,line);
            p.Tackle.Begin(p,Owner,line,queuedSlide,Height,Vector2.Distance(p.Position,Ball),closing,Ball);
        }

        Vector2 carrierPosition,carrierVelocity;
        internal Vector2 ObservedRun { get; private set; }
        int observedOwner=-1;

        // Both teams read the same pre-step pose, regardless of actor order.
        // Manual containment uses the current pose. AI tracks changes over time.
        void ObserveRun(float dt)
        {
            if(Owner>=0)
            {
                carrierPosition=Players[Owner].Position;
                carrierVelocity=Players[Owner].Velocity;
                ObservedRun=observedOwner==Owner ?
                    Vector2.Lerp(ObservedRun,carrierVelocity,Math.Min(1,dt*8)):carrierVelocity;
            }
            observedOwner=Owner;
        }

        // A press is a moving screen. Match the runner across the lane, brake before
        // meeting him, and leave the inside shoulder between the ball and our goal.
        internal Vector2 Contain(Footballer p,Vector2 stick,bool manual,bool sprint)
        {
            var runner=Players[Owner];
            var run=manual?carrierVelocity:ObservedRun;
            float pace=sprint?MatchTuning.Sprint:MatchTuning.Run;
            var toward=Unit(new Vector2(-p.Attack*HalfLength,0)-Ball,runner.Facing);
            var offset=p.Position-Ball;
            float depth=Vector2.Dot(offset,toward);
            float gap=offset.Length();
            var inward=Unit(-offset,p.Facing);
            float closing=Vector2.Dot(p.Velocity-run,inward);
            var across=run-toward*Vector2.Dot(run,toward);
            bool beaten=depth<-.55f && Vector2.Dot(run,toward)>1;
            float lead=Bound(gap/14,.08f,.46f);
            float cushion=beaten?1.7f:manual?1.1f:.78f;
            cushion+=runner.Dribble.Shield*.36f-runner.Dribble.Exposure*.32f;
            var point=Ball+toward*cushion+Limit(run*lead,3.6f);
            if(depth<-.55f)
            {
                // Go around the outside hip before closing back in, even if a
                // shielding carrier has stopped with his back to the defender.
                var side=new Vector2(-toward.Y,toward.X);
                var hip=p.Position-carrierPosition;
                float width=Vector2.Dot(hip,side);
                float lane=width>=0?1:-1;
                if(Vector2.Dot(hip,toward)<-.25f && Math.Abs(width)<.85f)
                    point=carrierPosition+side*lane*1.22f+run*.32f-toward*.3f;
                else point+=side*lane*.93f;
            }
            var velocity=(point-p.Position)*3.35f+across*.52f;
            // In a foot race judge the shoulder, not the oscillating ball.
            // Run alongside before stepping across the runner's path.
            var axis=Unit(run,runner.Facing);
            var relative=p.Position-carrierPosition;
            float advantage=Vector2.Dot(relative,axis);
            if(sprint && run.LengthSquared()>25 && Vector2.Dot(p.Velocity,axis)>3 &&
                advantage<1.25f && Vector2.Dot(axis,toward)>.25f)
            {
                var side=new Vector2(-axis.Y,axis.X);
                float width=Vector2.Dot(relative,side);
                float lane=.94f*(1-Bound((advantage-.28f)/.64f,0,1));
                float cross=Bound(((width>=0?lane:-lane)-width)*4,-4,4);
                velocity=axis*(run.Length()+Bound((1.1f-advantage)*3,0,3))+side*cross;
            }
            else if(!beaten && closing>1 && depth>.1f)
            {
                float brake=closing*closing/(2*MatchTuning.Braking);
                float excess=Vector2.Dot(velocity,inward)-Math.Max(0,(gap-brake-cushion)*5);
                if(excess>0) velocity-=inward*excess;
            }
            if(manual)
            {
                // Full stick can widen the angle or pull out of pressure entirely.
                float retreat=Bound(-Vector2.Dot(stick,inward),0,1);
                velocity=velocity*(1-retreat)+stick*pace;
            }
            return Limit(velocity/pace,1);
        }

        Vector2 AssistApproach(Footballer p,Vector2 aim,bool touch)
        {
            var offset=Ball-p.Position;
            if(offset.LengthSquared()>12 || aim.LengthSquared()<.04f) return aim;
            var line=Unit(offset+Limit(BallVelocity*.07f,.42f),p.Facing);
            float consent=Bound((Vector2.Dot(Unit(aim,p.Facing),line)-.5f)*2,0,1);
            return Vector2.Lerp(aim,line*aim.Length(),consent*(touch?.32f:.18f));
        }

        Vector2 TackleAim(Footballer p,Vector2 aim,bool touch,bool slide)
        {
            var delta=Ball-p.Position;
            var requested=Unit(aim,p.Facing);
            if(delta.LengthSquared()>(slide?16:9)) return requested;
            float lead=slide?.115f:.075f;
            var line=Unit(delta+Limit((BallVelocity-p.Velocity)*lead,.55f),requested);
            if(aim.LengthSquared()<.04f && Vector2.Dot(p.Facing,line)>-.18f) return line;
            float alignment=Vector2.Dot(requested,line);
            float assist=Bound((alignment-.44f)/.4f,0,1)*(slide?.32f:touch?.76f:.59f);
            return Unit(Vector2.Lerp(requested,line,assist),requested);
        }

        // Measure what this defender has actually had time to see. A handover
        // of the pressing role does not erase another player's read of the run.
        void TrackCarrier(Footballer p,float dt)
        {
            ref var tackle=ref p.Tackle;
            if(tackle.Watching!=Owner) { tackle.Watching=Owner;tackle.ReadTime=0; }
            if(Owner<0 || p.Team==Players[Owner].Team || p.Fallen>0 || p.Jump.Active ||
               tackle.Recovery>0 || Vector2.DistanceSquared(p.Position,Ball)>36)
            { tackle.ReadTime=0;return; }
            float facing=Vector2.Dot(p.Facing,Unit(Ball-p.Position,p.Facing));
            if(Vector2.DistanceSquared(ObservedRun,carrierVelocity)>14)
                tackle.ReadTime=Math.Min(tackle.ReadTime,.10f);
            tackle.ReadTime=Bound(tackle.ReadTime+(facing>.23f?dt:-dt*2),0,.45f);
        }

        // Project the observed flight onto the defender's stride. The torso and
        // the reaching boot are distinct colliders, with different height limits.
        bool StepAcross(Footballer p,Vector2 offset,Vector2 delta,float oldHeight,out float contact)
        {
            contact=1;
            if(offset.LengthSquared()>4 || p.Jump.Active || p.Tackle.Active || p.Tackle.Recovery>.22f ||
                p.Slot==0 || Math.Min(oldHeight,Height)>.76f || Vector2.Dot(offset,delta)>0) return false;
            var incoming=Unit(-delta,p.Facing);
            float front=Vector2.Dot(p.Facing,incoming);
            if(front<.16f) return false;
            float progress=Bound((FlightTime-.065f)/MatchTuning.Reaction,0,1);
            var lane=offset+delta*Bound(-Vector2.Dot(offset,delta)/Math.Max(.00001f,delta.LengthSquared()),0,4);
            float alignment=Bound((front-.16f)*1.65f,0,1);
            float balance=1-.36f*Bound(p.Velocity.LengthSquared()/72,0,1);
            float step=progress*alignment*balance;
            float extension=.21f+(MatchTuning.BlockReach-.53f)*step;
            var boot=Unit(lane+incoming*.09f,incoming)*extension;
            return SweepBody(offset-boot,delta,.32f,oldHeight,Height,0,.39f+.37f*step,out contact);
        }

        // Test the path to the contact point, including the carrier's far hip.
        // A long touch to the near side can still be reached from an angle.
        static bool Screened(Vector2 defender,Vector2 body,Vector2 point,float shield)
        {
            var path=point-defender;
            var hip=body-defender;
            float along=Vector2.Dot(path,hip);
            float length=path.LengthSquared();
            if(along<=0 || along>=length) return false;
            float radius=MatchTuning.BodyRadius+.10f*shield;
            return hip.LengthSquared()*length-along*along<radius*radius*length;
        }

        // Sweep a low touch against the defender's planted boot. A passive defender
        // can block a dribble through his feet, but cannot hook it through the carrier.
        int CarryContact(Vector2 before,out float first)
        {
            first=1;
            if(Owner<0 || Height>.53f || KeeperDistributing) return -1;
            var runner=Players[Owner];
            int pick=-1,start=(1-runner.Team)*11;
            float exposure=runner.Dribble.Exposure;
            for(int i=start+1;i<start+11;i++)
            {
                var p=Players[i];
                if(p.SentOff || p.Fallen>0 || p.Jump.Active || p.Tackle.Active ||
                    Vector2.DistanceSquared(p.Position,Ball)>2.25f) continue;
                var offset=before-p.PreviousPosition;
                var step=Ball-p.Position-offset;
                // A previous collision can start the next tick inside this radius.
                // Only a new approach counts, not a stationary overlap or separation.
                if(Vector2.Dot(offset,step)>=0 || receiveTime>0 && offset.LengthSquared()<.42f*.42f) continue;
                var line=Unit(offset,p.Facing);
                float facing=Vector2.Dot(p.Facing,line);
                float read=Bound((p.Tackle.ReadTime-.08f)/.15f,0,1);
                // A balanced step across an exposed touch, never a second tackle during recovery.
                float incoming=Bound(Vector2.Dot(p.Velocity-BallVelocity,line)/5,0,1);
                float planted=1-Bound(p.Velocity.LengthSquared()/92,0,1);
                float stretch=read*exposure*Bound((facing-.12f)*1.6f,0,1)*Math.Max(planted,incoming);
                if(p.Tackle.Recovery>0) stretch=0;
                var foot=p.Facing*.095f+line*(stretch*.35f);
                if(!SweepBody(offset-foot,step,.32f,0,0,-1,1,out float t) || t>first) continue;
                var point=Vector2.Lerp(before,Ball,t);
                var body=Vector2.Lerp(runner.PreviousPosition,runner.Position,t);
                var defender=Vector2.Lerp(p.PreviousPosition,p.Position,t);
                if(Screened(defender,body,point,runner.Dribble.Shield)) continue;
                if(Vector2.DistanceSquared(point,body)<.15f && runner.Dribble.Shield>.4f) continue;
                if((point-defender).LengthSquared()>.16f && exposure<.18f) continue;
                first=t;
                pick=i;
            }
            return pick;
        }

        void StopCarry(int id,Vector2 point)
        {
            var p=Players[id];
            var runner=Players[Owner];
            var normal=Unit(point-p.Position,p.Facing);
            float arrival=Vector2.Dot(p.Velocity-BallVelocity,normal);
            var exit=Unit(p.Velocity,p.Facing);
            Ball=point;
            report[p.Team].Tackles++;
            LoseBalance(runner,normal,point);
            if(arrival<10 && Vector2.DistanceSquared(p.Velocity,BallVelocity)<110 &&
                p.Tackle.Recovery<=0 && Vector2.Dot(p.Facing,normal)>.12f &&
                p.Tackle.ReadTime>=MatchTuning.Reaction && Vector2.DistanceSquared(point,p.Position)<.49f)
            {
                p.Motion.Mark(MotionKind.Intercept,point,Height);
                p.ReceivePose=.2f;
                Control(id,exit);
                brain.Reset();
                return;
            }
            p.Motion.Mark(MotionKind.Block,point,Height);
            var rebound=BallVelocity+normal*Math.Max(0,arrival)*1.32f;
            Spill(id,Limit(rebound*.58f,5)+p.Velocity*.18f,.085f);
        }

        void LoseBalance(Footballer runner,Vector2 normal,Vector2 point)
        {
            // The carrier must plant before reaching back with the same leg.
            float momentum=Bound(-Vector2.Dot(runner.Velocity,normal)/MatchTuning.SprintCarry,0,1);
            float plant=.11f+momentum*.16f+runner.Dribble.Exposure*.09f;
            runner.Tackle.Recovery=Math.Max(runner.Tackle.Recovery,plant);
            runner.Tackle.ReadTime=0;
            runner.Motion.Mark(MotionKind.Bump,point,Height);
        }

        void Spill(int id,Vector2 velocity,float delay,bool trap=false)
        {
            pokedFrom=Owner;
            Owner=intendedReceiver=-1;
            intent=default;
            protecting=false;
            ResetDelivery();
            OffsideMask=0;
            restartKicker=indirectKicker=penaltyKeeper=-1;
            BallMode=BallState.Contest;
            BallVelocity=velocity;
            verticalSpeed=FlightTime=0;
            kicker=id;
            cushionedTackle=trap;
            LastTouch=Players[id].Team;
            reclaimDelay=delay;
            challengeLock=.4f;
            brain.Reset();
        }
    }
}
