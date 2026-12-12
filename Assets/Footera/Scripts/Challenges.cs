using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public struct TackleAttempt
    {
        public Vector2 Direction;
        public float Left, Recovery, ReadTime, EntrySpeed;
        public int Carrier;
        public bool Slide, PlayedBall;
        public bool Active => Left>0;
        float Age => (Slide?.52f:.31f)-Left;
        public float Extension => Reach(Age);
        public float Speed => Slide ? Bound(EntrySpeed+1.8f,4,9)*(1-Age/.62f) : 2.4f;

        public void Begin(Footballer p,int owner,Vector2 direction,bool slide,float height)
        {
            Slide=slide;
            PlayedBall=false;
            Carrier=owner;
            Direction=Unit(direction,p.Facing);
            EntrySpeed=Math.Max(0,Vector2.Dot(p.Velocity,Direction));
            Left=slide?.52f:.31f;
            Recovery=slide?1.24f:.65f;
            ReadTime=0;
            p.ContactDirection=Direction;
            p.TacklePose=Left;
            p.Motion.Mark(slide?MotionKind.Slide:MotionKind.Tackle,p.Position+Direction*.96f,height);
        }

        public void Tick(float dt)
        {
            Left=Math.Max(0,Left-dt);
            Recovery=Math.Max(0,Recovery-dt);
        }

        float Reach(float age) => Slide ? .20f+1.02f*Bound((age-.05f)/.16f,0,1) :
            .22f+.74f*Bound((age-.14f)/.115f,0,1);

        // First time of impact in relative coordinates. Infinity means the foot missed.
        public float Contact(Footballer p,Vector2 before,Vector2 after,float radius,float dt)
        {
            if(!Active || Age<(Slide?.065f:.14f)) return float.PositiveInfinity;
            var start=p.PreviousPosition+Direction*Reach(Age-dt)-before;
            var step=p.Position+Direction*Extension-after-start;
            float c=start.LengthSquared()-radius*radius;
            if(c<=0) return 0;
            float a=step.LengthSquared(), b=Vector2.Dot(start,step);
            float discriminant=b*b-a*c;
            if(b>=0 || a<.000001f || discriminant<0) return float.PositiveInfinity;
            float time=(-b-(float)Math.Sqrt(discriminant))/a;
            return time<=1?time:float.PositiveInfinity;
        }
    }

    public sealed partial class MatchModel
    {
        void ReadChallenge(int marker,float dt)
        {
            var p=Players[marker];
            if(KeeperDistributing) { p.Tackle.ReadTime=0;return; }
            var runner=Players[Owner];
            var delta=Ball-p.Position;
            var axis=Unit(delta,p.Facing);
            float closing=Vector2.Dot(p.Velocity-runner.Velocity,axis);
            float distance=delta.Length();
            bool behind=Vector2.Dot(runner.Facing,Unit(p.Position-runner.Position,axis))<-.5f;
            float alignment=Vector2.Dot(p.Facing,axis);
            float anticipation=Bound(closing*.29f,0,3.75f);
            bool canRead=!p.SentOff && p.Tackle.Recovery<=0 &&
                p.Fallen<=0 && !p.Jump.Active && closing> -2 && distance<1.55f+anticipation &&
                alignment>.58f && !(behind && (p.Cautions>0 || distance>1.1f));
            if(!canRead)
            {
                // A brief shielding touch interrupts a tackle, not awareness of the duel.
                bool tracking=distance<2.2f && alignment>.4f && !behind && p.Tackle.Recovery<=0;
                p.Tackle.ReadTime=tracking?Math.Max(0,p.Tackle.ReadTime-dt*.6f):0;
                return;
            }
            p.Tackle.ReadTime+=dt;
            if(challengeLock>0 || p.Tackle.ReadTime<MatchTuning.Reaction) return;
            var predicted=delta+(runner.Velocity-p.Velocity)*.115f;
            float across=Math.Abs(axis.X*predicted.Y-axis.Y*predicted.X);
            bool slide=distance>1.48f && distance<2.65f && closing>2 && closing<13 && !behind &&
                p.Cautions==0 && !InKeeperArea(p,Ball) && runner.Velocity.LengthSquared()>15 &&
                across<.65f && alignment>.74f && Vector2.Dot(axis,predicted)>.26f;
            if(slide && (closing>10 || p.Velocity.LengthSquared()>49 ||
                Vector2.Dot(Ball-runner.Position,p.Position-runner.Position)<=0)) return;
            if(!slide && distance>=1.55f) return;

            // Test the approach to the ball against the runner's projected body.
            // If the leg would have to go through the opponent, keep jockeying.
            float lead=slide?.105f:.15f;
            var step=Limit(p.Velocity*lead,.58f);
            var body=runner.Position+runner.Velocity*lead-p.Position-step;
            var touch=delta+Limit((BallVelocity-runner.Velocity)*.06f,.25f)+runner.Velocity*lead-step;
            var aim=delta+Limit(runner.Velocity*.10f,.42f);
            var line=Unit(aim,axis);
            float along=Vector2.Dot(body,line);
            float width=slide || p.Cautions>0 || InKeeperArea(p,Ball)?.54f:.40f;
            if(along>0 && along<Vector2.Dot(touch,line)+.06f && (body-line*along).LengthSquared()<width*width) return;
            if(!slide)
            {
                // A standing tackle extends after the plant. Demand a visible gap
                // between ball and boots, especially when the carrier is turning.
                float exposure=Vector2.Dot(runner.Position-Ball,axis);
                float separation=Vector2.DistanceSquared(Ball,runner.Position);
                float escape=Vector2.Dot(BallVelocity-runner.Velocity,axis);
                if(behind || exposure<.12f || separation<.10f || escape>2.6f) return;
                if(closing>8 || across>.55f || Vector2.Dot(axis,touch)<-.26f) return;
                if(distance>1.22f && closing<1.1f && exposure<.48f) return;
            }
            p.Tackle.Begin(p,Owner,aim,slide,Height);
        }

        bool ResolveChallenges(Vector2 before,float dt,float firstBody=1)
        {
            for(int i=0;i<22;i++)
            {
                var p=Players[i];
                if(!p.Tackle.Active || p.SentOff) continue;
                ref var tackle=ref p.Tackle;
                float ballTime=Height<.58f && !tackle.PlayedBall && (Owner<0 || Players[Owner].Team!=p.Team)
                    ?tackle.Contact(p,before,Ball,.32f,dt):float.PositiveInfinity;
                if(ballTime>firstBody) ballTime=float.PositiveInfinity;
                float bodyTime=float.PositiveInfinity;
                int victim=-1;
                for(int j=(1-p.Team)*11;j<(2-p.Team)*11;j++)
                {
                    var q=Players[j];
                    if(q.SentOff || q.Jump.Height>.25f || q.Fallen>0) continue;
                    float hit=tackle.Contact(p,q.PreviousPosition,q.Position,tackle.Slide?.36f:.26f,dt);
                    if(hit<=firstBody && hit<bodyTime) { bodyTime=hit; victim=j; }
                }
                bool ballFirst=ballTime<bodyTime || tackle.PlayedBall;
                if(victim>=0)
                {
                    var runner=Players[victim];
                    var axis=Unit(runner.Position-p.Position,tackle.Direction);
                    float closing=Vector2.Dot(p.Velocity-runner.Velocity,axis);
                    float impact=Math.Max(closing,tackle.EntrySpeed*.75f);
                    bool behind=Vector2.Dot(runner.Facing,axis)>.6f;
                    bool late=tackle.Carrier==victim && victim!=Owner && !ballFirst;
                    // A frontal collision is not necessarily a high-force lunge by the defender.
                    bool danger=tackle.Slide && tackle.EntrySpeed>7.2f && impact>11.5f;
                    bool reckless=danger || (tackle.Slide && (behind || late || impact>6.4f)) ||
                        (!ballFirst && behind && impact>5);
                    if(!ballFirst || danger || (tackle.Slide && reckless && impact>5 && (behind || late)))
                    {
                        bool playable=!late && Vector2.DistanceSquared(Ball,p.Position)<3.3f &&
                            Vector2.Dot(Unit(Ball-p.Position,p.Facing),tackle.Direction)>.52f && !behind;
                        tackle.Left=0;
                        var point=Vector2.Lerp(runner.PreviousPosition,runner.Position,bodyTime);
                        ReportFoul(i,victim,point,playable,reckless,danger);
                        return TakingKick || State==Phase.Finished;
                    }
                }
                if(ballTime>1) continue;
                if(IndirectOffence(i,Vector2.Lerp(before,Ball,ballTime))) return true;
                Ball=Vector2.Lerp(before,Ball,ballTime);
                tackle.PlayedBall=true;
                if(Owner>=0) Players[Owner].Motion.Mark(MotionKind.Bump,Ball,Height);
                pokedFrom=Owner;
                Owner=intendedReceiver=-1;
                ResetDelivery();
                RecordPlay(i);
                restartKicker=indirectKicker=penaltyKeeper=-1;
                BallMode=BallState.Contest;
                BallVelocity=tackle.Direction*(tackle.Slide?5.4f:3.8f)+p.Velocity*.24f;
                verticalSpeed=0;
                FlightTime=0;
                kicker=i;
                LastTouch=p.Team;
                reclaimDelay=.11f;
                challengeLock=.4f;
                if(!tackle.Slide) tackle.Left=0;
                return true;
            }
            return false;
        }

        void ShoulderContact(int i,int j,Vector2 axis)
        {
            var a=Players[i];var b=Players[j];
            float closing=Vector2.Dot(b.Velocity-a.Velocity,axis);
            if(closing<=0 || a.Tackle.Active || b.Tackle.Active) return;
            if(!TakingKick && !Advantage && a.Team!=b.Team && (Owner==i || Owner==j) && closing>4.8f)
            {
                var runner=Players[Owner];
                int defender=Owner==i?j:i;
                var marker=Players[defender];
                var into=Owner==i?axis:-axis;
                bool rear=Vector2.Dot(runner.Facing,into)>.70f;
                bool driving=Vector2.Dot(marker.Velocity,into)>5.2f;
                if(rear && driving && marker.Slot!=0 && challengeLock<=0)
                {
                    ReportFoul(defender,Owner,runner.Position,false,closing>6,closing>9);
                    return;
                }
            }
            float stabilityA=.5f+a.Dribble.Shield*.15f-a.Jump.Landing*.4f;
            float share=Bound(stabilityA-b.Dribble.Shield*.15f+b.Jump.Landing*.4f,.25f,.75f);
            a.Velocity+=axis*(closing*(1-share));
            b.Velocity-=axis*(closing*share);
        }
    }
}
