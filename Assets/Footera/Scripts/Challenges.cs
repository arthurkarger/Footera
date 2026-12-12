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
        internal int Watching;
        float plant, reach;
        Vector2 bootSide;
        public float Extension => Reach(Age);
        public Vector2 Boot => Foot(Age);
        Vector2 Foot(float age) => Direction*Reach(age)+bootSide*Bound(age/.07f,0,1);
        public bool Slide, PlayedBall;
        internal bool Missed { get; private set; }
        public bool Active => Left>0;
        float Age => (Slide?.52f:.31f)-Left;
        public float Speed => Slide ? Bound(EntrySpeed+1.8f,4,9)*(1-Age/.62f) : 2.4f;

        public void Begin(Footballer p,int owner,Vector2 direction,bool slide,float height,float distance=1.35f,float closing=0,Vector2? ball=null)
        {
            Slide=slide;
            PlayedBall=Missed=false;
            Carrier=owner;
            Direction=Unit(direction,p.Facing);
            // Choose the nearer boot before committing. Its path cannot follow a later cut.
            var side=new Vector2(Direction.Y,-Direction.X);
            bootSide=slide || !ball.HasValue ? Vector2.Zero :
                side*Bound(Vector2.Dot(ball.Value-p.Position,side),-.15f,.15f);
            EntrySpeed=Math.Max(0,Vector2.Dot(p.Velocity,Direction));
            float approach=Bound((distance-.65f)/.95f,0,1);
            plant=Bound(.038f+.06f*approach-.011f*closing,.028f,.132f);
            if(closing<2.4f && distance>1) plant=Math.Max(.124f,plant);
            reach=Bound(distance-.13f,.58f,.96f);
            Left=slide?.52f:.31f;
            Recovery=slide?1.24f:.65f;
            ReadTime=0;
            p.ContactDirection=Direction;
            p.TacklePose=Left;
            p.Motion.Mark(slide?MotionKind.Slide:MotionKind.Tackle,p.Position+Direction*(slide?1.22f:reach)+bootSide,height);
        }

        public void Tick(float dt)
        {
            // A missed lunge needs an extra plant before another change of direction.
            if(Active && Left<=dt && !PlayedBall)
            {
                Missed=true;
                Recovery+=.06f+.14f*Bound(EntrySpeed/MatchTuning.Sprint,0,1);
            }
            Left=Math.Max(0,Left-dt);
            Recovery=Math.Max(0,Recovery-dt);
            if(Recovery<=0) Missed=false;
        }

        float Reach(float age)
        {
            if(Slide) return .20f+1.02f*Bound((age-.05f)/.16f,0,1);
            float outwards=Bound((age-plant)/.10f,0,1);
            if(plant<.12f) outwards=outwards*(2-outwards);
            float retract=Bound((age-.235f)/.075f,0,1);
            return .19f+(reach-.19f)*outwards*(1-retract);
        }

        // First time of impact in relative coordinates. Infinity means the foot missed.
        public float Contact(Footballer p,Vector2 before,Vector2 after,float radius,float dt)
        {
            if(!Active || Age<(Slide?.065f:plant) || (!Slide && Age>.24f)) return float.PositiveInfinity;
            var start=p.PreviousPosition+Foot(Age-dt)-before;
            var step=p.Position+Boot-after-start;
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
        void ReadChallenge(int marker)
        {
            var p=Players[marker];
            if(KeeperDistributing || challengeLock>0 || p.Tackle.ReadTime<MatchTuning.Reaction ||
                p.Tackle.Recovery>0 || p.Jump.Active || p.Fallen>0 || p.SentOff) return;
            var runner=Players[Owner];
            var delta=Ball-p.Position;
            if(delta.LengthSquared()>8) return;
            var axis=Unit(delta,p.Facing);
            if(Vector2.Dot(p.Facing,axis)<.52f) return;
            var relative=ObservedRun-p.Velocity;
            float closing=-Vector2.Dot(relative,axis);
            float distance=delta.Length();
            var toDefender=p.Position-runner.Position;
            bool behind=Vector2.Dot(runner.Facing,Unit(toDefender,axis))<-.45f;
            float visible=Vector2.Dot(runner.Position-Ball,axis);
            bool cautious=p.Cautions>0 || InKeeperArea(p,Ball);
            if(behind || visible<.08f || closing< -2.4f) return;
            float exposure=runner.Dribble.Exposure;
            float step=Bound(distance/Math.Max(1,closing)*.54f,.05f,.15f);
            // On a head-on approach the planting leg brakes lateral momentum.
            // Project our own committed step instead of aiming for a running stride.
            var drift=p.Velocity-axis*Vector2.Dot(p.Velocity,axis);
            var plant=drift*Bound((closing-4)*.09f,0,.7f);
            var touch=delta+(relative+plant)*step+Limit((BallVelocity-runner.Velocity)*step,.28f);
            float along=Vector2.Dot(touch,axis);
            float across=Math.Abs(touch.X*axis.Y-touch.Y*axis.X);
            if(along<.05f || across>.57f || visible<.22f && runner.Dribble.Shield>.5f) return;
            bool slide=distance>1.68f && !cautious && closing>2 && closing<9 &&
                exposure>.57f && across<.31f && p.Velocity.LengthSquared()<45 &&
                Vector2.Dot(runner.Velocity,new Vector2(-p.Attack,0))>3 && along>1.16f;
            if(!slide && (along>1.27f+.16f*exposure || distance>1.55f+.085f*Math.Max(0,closing))) return;
            if(!slide && distance>1.15f && closing<.6f && visible<.43f) return;

            // Commit only if the predicted boot path clears the runner's body.
            var aim=Unit(touch+axis*.18f,axis);
            var body=runner.Position-p.Position+relative*step;
            float projection=Vector2.Dot(body,aim);
            float width=slide || cautious?.54f:.40f;
            if(projection>0 && projection<touch.Length()+.08f &&
                (body-aim*projection).LengthSquared()<width*width) return;
            p.Tackle.Begin(p,Owner,aim,slide,Height,distance,closing,Ball);
        }

        bool ResolveChallenges(Vector2 before,float dt,float firstBody=1)
        {
            // Arbitrate in time order, even when a helper tackles on the same tick.
            int winner=-1, victim=-1;
            float ballTime=float.PositiveInfinity, bodyTime=float.PositiveInfinity;
            for(int id=0;id<22;id++)
            {
                var player=Players[id];
                if(!player.Tackle.Active || player.SentOff || player.Fallen>0) continue;
                ref var attempt=ref player.Tackle;
                float ballHit=Height<.58f && !KeeperDistributing && !attempt.PlayedBall && (Owner<0 || Players[Owner].Team!=player.Team)
                    ?attempt.Contact(player,before,Ball,.32f,dt):float.PositiveInfinity;
                if(ballHit>firstBody) ballHit=float.PositiveInfinity;
                if(ballHit<=1 && Owner>=0)
                {
                    var runner=Players[Owner];
                    if(Screened(Vector2.Lerp(player.PreviousPosition,player.Position,ballHit),
                        Vector2.Lerp(runner.PreviousPosition,runner.Position,ballHit),
                        Vector2.Lerp(before,Ball,ballHit),runner.Dribble.Shield))
                        ballHit=float.PositiveInfinity;
                }
                float bodyHit=float.PositiveInfinity;
                int other=-1;
                for(int j=(1-player.Team)*11;j<(2-player.Team)*11;j++)
                {
                    var q=Players[j];
                    if(q.SentOff || q.Jump.Height>.25f || q.Fallen>0 ||
                        Vector2.DistanceSquared(q.Position,player.Position)>9) continue;
                    float hit=attempt.Contact(player,q.PreviousPosition,q.Position,attempt.Slide?.36f:.26f,dt);
                    if(hit<=firstBody && hit<bodyHit) { bodyHit=hit; other=j; }
                }
                if(Math.Min(ballHit,bodyHit)>=Math.Min(ballTime,bodyTime)) continue;
                winner=id;
                victim=other;
                ballTime=ballHit;
                bodyTime=bodyHit;
            }
            if(winner<0) return false;
            return ApplyChallenge(winner,victim,before,ballTime,bodyTime);
        }

        bool ApplyChallenge(int i,int victim,Vector2 before,float ballTime,float bodyTime)
        {
            var p=Players[i];
            ref var tackle=ref p.Tackle;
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
            if(ballTime>1) return false;
            if(IndirectOffence(i,Vector2.Lerp(before,Ball,ballTime))) return true;
            Ball=Vector2.Lerp(before,Ball,ballTime);
            tackle.PlayedBall=true;
            if(Owner>=0) report[p.Team].Tackles++;
            if(Owner>=0) LoseBalance(Players[Owner],tackle.Direction,Ball);
            p.Motion.Point=Ball;
            p.Motion.Height=Height;
            var offset=Ball-p.Position;
            float distance=offset.Length();
            float precision=Vector2.Dot(Unit(offset,tackle.Direction),tackle.Direction);
            float impactSpeed=(BallVelocity-p.Velocity).LengthSquared();
            bool trap=!tackle.Slide && precision>.84f && impactSpeed<196 &&
                (distance<.94f || precision>.94f && distance<1.21f && impactSpeed<155);
            var push=tackle.Direction*(tackle.Slide?5.4f:2.7f)+p.Velocity*.24f;
            if(trap)
            {
                // Cushion back toward the planted leg. The next swept contact
                // can secure this ball, another player can still beat us to it.
                push=p.Velocity*.5f-Unit(offset,tackle.Direction)*(1.65f+Bound((distance-.82f)*15,0,3.9f));
            }
            else if(!tackle.Slide && Owner>=0)
            {
                var side=new Vector2(-tackle.Direction.Y,tackle.Direction.X);
                float flank=Vector2.Dot(Ball-Players[Owner].Position,side);
                // An outstretched toe redirects a sprint touch across the lane,
                // rather than kicking it straight back at the carrier.
                float pace=Bound(BallVelocity.Length()*.56f,2.75f,6);
                push=BallVelocity*.24f+side*(flank>0?pace:-pace);
            }
            if(!tackle.Slide) tackle.Left=0;
            Spill(i,push,tackle.Slide?.14f:trap?.115f:.075f,trap);
            RecordPlay(i);
            return true;
        }

        static float Resistance(Footballer p,Vector2 normal,bool carrying)
        {
            float drive=Bound(Vector2.Dot(p.Velocity,normal)/8,0,1);
            float fixedFoot=1-Bound(p.Velocity.LengthSquared()/45,0,1);
            float square=Bound(Vector2.Dot(p.Facing,normal),0,1);
            float shield=carrying?p.Dribble.Shield*(1-square):0;
            return .8f+drive*.38f+fixedFoot*(.28f+square*.65f)+shield*.78f-p.Jump.Landing;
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
            // Effective strength depends on balance, leverage, and approach momentum.
            float strengthA=Resistance(a,-axis,Owner==i);
            float strengthB=Resistance(b,axis,Owner==j);
            float share=strengthA/(strengthA+strengthB);
            if(a.Team!=b.Team && (Owner==i || Owner==j))
            {
                var carrier=Players[Owner];
                var defender=Owner==i?b:a;
                var toward=Owner==i?-axis:axis;
                float side=1-Math.Abs(Vector2.Dot(carrier.Facing,toward));
                float leverage=Owner==i?1-share:share;
                float drive=Vector2.Dot(defender.Velocity,-toward);
                if(side>.36f && drive>-.25f && defender.Fallen<=0 && defender.Slot!=0)
                {
                    float impact=side*leverage*Bound((closing+1)/3,0,1)*(1-carrier.Dribble.Shield*.6f);
                    if(impact>.28f && carrier.Dribble.Imbalance<.12f)
                        carrier.Motion.Mark(MotionKind.Bump,Ball,Height);
                    carrier.Dribble.Lean(impact);
                    var forward=Unit(carrier.Velocity,carrier.Facing);
                    float difference=Vector2.Dot(carrier.Velocity-defender.Velocity,forward);
                    float across=Bound(Vector2.Dot(forward,toward)*2,0,1);
                    if(difference>0) carrier.Velocity-=forward*Math.Min(difference,impact*.65f*across);
                }
            }
            a.Velocity+=axis*(closing*(1-share));
            b.Velocity-=axis*(closing*share);
        }
    }
}
