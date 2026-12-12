using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public struct StickDribble
    {
        public float Phase, Shield;
        public int TouchFoot;
        internal float Exposure, Imbalance;

        internal void Lean(float impact)
        {
            Imbalance=Math.Max(Imbalance,Bound(impact,0,1));
        }
        float touchSide,rollResistance,touchAge,lastSpeed;
        bool firstTouch,pushing;

        public void Begin() { this=default; firstTouch=true; }

        float strideRoom;
        Vector2 cutDirection;

        // Evaluate the next two steps only once, before anyone moves. A marker
        // chasing the back of the shirt cannot take away space in front.
        internal float RunSpeed(MatchModel m,Footballer p,Vector2 stick,bool sprint,bool protect,float dt)
        {
            cutDirection=Vector2.Zero;
            if(!sprint || protect || stick.LengthSquared()<.49f)
            {
                strideRoom=0;
                return sprint?MatchTuning.SprintCarry:MatchTuning.Dribble;
            }
            var axis=Unit(stick,p.Facing);
            float alignment=Vector2.Dot(axis,p.Facing);
            if(alignment<.8f && alignment>-.25f && p.Velocity.LengthSquared()>16)
                cutDirection=axis;
            float room=Bound((alignment-.55f)*2.5f,0,1);
            for(int i=(1-p.Team)*11;i<(2-p.Team)*11 && room>0;i++)
            {
                var q=m.Players[i];
                var delta=q.Position-p.Position;
                if(q.SentOff || q.Fallen>0 || delta.LengthSquared()>81) continue;
                float ahead=Vector2.Dot(delta,axis);
                if(ahead<0) continue;
                var future=delta+q.Velocity*Bound(ahead/MatchTuning.Sprint,.08f,.32f);
                float depth=Vector2.Dot(future,axis);
                float width=Math.Abs(future.X*axis.Y-future.Y*axis.X);
                float risk=Bound((2.1f-width)/1.35f,0,1)*Bound((6-depth)/2.8f,0,1);
                // A parallel runner only closes the lane once he gets across the shoulder.
                float crossing=Bound((5-Vector2.Dot(q.Velocity,axis))*.25f,0,1);
                room=Math.Min(room,1-risk*Bound((ahead-.48f+crossing*.65f)/1.25f,0,1));
            }
            strideRoom+=Bound(room-strideRoom,-dt*9,dt*5);
            return MatchTuning.SprintCarry+(MatchTuning.Sprint-MatchTuning.SprintCarry)*.86f*strideRoom;
        }

        public static Vector2 Move(Vector2 velocity, Vector2 stick, float topSpeed, float dt)
        {
            float amount=Math.Min(1,stick.Length());
            // More stick travel is available for delicate walking touches.
            var desired=stick*(topSpeed*(.60f+.40f*amount));
            float speed=velocity.Length();
            float alignment=Vector2.Dot(Unit(velocity,Vector2.Zero),Unit(stick,Vector2.Zero));
            float running=Bound((speed-3)/5.4f,0,1);
            float traction=36-15*running;
            if(alignment>.9f) traction=Math.Max(traction,MatchTuning.Acceleration);
            if(amount<.02f || (alignment>=.65f && desired.LengthSquared()<velocity.LengthSquared()))
                traction=Math.Max(62-7*running,speed*7.6f);
            else if(alignment<.65f)
            {
                // Plant and shed speed before driving in the new direction.
                desired*=1-running*(1-alignment)*.27f;
                traction=MatchTuning.CloseTurn+(MatchTuning.SprintTurn-MatchTuning.CloseTurn)*running;
            }
            return velocity+Limit(desired-velocity,traction*dt);
        }

        public Vector2 Turn(Vector2 facing,Vector2 desired,float speed,float dt)
        {
            if(desired.LengthSquared()<.012f) return facing;
            var unit=Vector2.Normalize(desired);
            float dot=Vector2.Dot(facing,unit);
            if(dot>.99999f) return unit;
            float cross=facing.X*unit.Y-facing.Y*unit.X;
            float angle=(float)Math.Atan2(cross,dot);
            if(dot<-.999f && Math.Abs(cross)<.001f) angle=TouchFoot==1?-(float)Math.PI:(float)Math.PI;
            float max=(12-.72f*Math.Min(speed,9))*dt;
            float increment=Bound(angle,-max,max);
            float c=(float)Math.Cos(increment),s=(float)Math.Sin(increment);
            return Unit(new Vector2(c*facing.X-s*facing.Y,s*facing.X+c*facing.Y),unit);
        }

        public void Advance(MatchModel m,Footballer p,Footballer marker,bool protect,float dt)
        {
            float speed=p.Velocity.Length();
            float pace=Bound(speed/MatchTuning.SprintCarry,0,1);
            var right=new Vector2(p.Facing.Y,-p.Facing.X);
            var threat=marker.Position-p.Position;
            float range=threat.Length();
            var bearing=Unit(threat,Vector2.Zero);
            float exposedSide=Vector2.Dot(bearing,right);
            float pressure=Bound((2.1f-range)/1.25f,0,1)*
                Bound((.95f-Vector2.Dot(bearing,p.Facing))/.65f,0,1)*(1-.48f*pace*pace);
            Imbalance=Math.Max(0,Imbalance-dt*3.5f);
            float shield=(protect?1:pressure)*(1-Imbalance*.55f);
            Shield+=Bound(shield-Shield,-dt*6,dt*7);

            // The simulation and the leg rig use the same distance-based stride.
            float previous=Phase;
            Phase+=Vector2.Distance(p.PreviousPosition,p.Position)/StrideMath.Length(speed);
            Phase-=(float)Math.Floor(Phase);
            bool longStride=pace>.84f && Shield<.20f || pace>.90f && strideRoom>.72f && !protect;
            bool step=Phase<previous || (!longStride && previous<.5f && Phase>=.5f);
            var offset=m.Ball-p.Position;
            bool reachable=offset.LengthSquared()<.86f*.86f;
            touchAge+=dt;
            bool cutTouch=pace<.70f && touchAge>=MatchTuning.TightTouchInterval-p.Edge*.09f &&
                Vector2.Dot(Unit(m.BallVelocity,p.Facing),p.Facing)<.78f;
            // A stopping touch cancels the long stride as soon as the carrier plants.
            bool braking=lastSpeed-speed>dt*12;
            lastSpeed=speed;
            // Plant on the outside foot while the ball is still playable. A
            // stretched touch has to roll on until the next supporting step.
            bool plantCut=cutDirection!=Vector2.Zero && reachable && touchAge>=.12f && !firstTouch &&
                Vector2.Dot(offset,p.Facing)>.08f && Imbalance<.35f;
            if(plantCut)
            {
                TouchFoot=Vector2.Dot(cutDirection,right)>0?0:1;
                m.BallVelocity=Vector2.Lerp(p.Velocity,cutDirection*speed,.64f);
                p.Motion.Mark(MotionKind.Touch,m.Ball,m.Height);
                touchAge=0;
                pushing=false;
            }
            bool strike=!plantCut && !braking && (firstTouch || step || cutTouch) && reachable && speed>.25f;
            if(strike)
            {
                touchAge=0;
                float side=Phase<.5f?1:-1;
                if(Shield>.25f && Math.Abs(exposedSide)>.15f) side=exposedSide>0?-1:1;
                if(Vector2.Dot(offset,p.Facing)<.12f && Math.Abs(Vector2.Dot(offset,right))>.10f)
                    side=Vector2.Dot(offset,right)>0?1:-1;
                TouchFoot=side>0?1:0;
                p.Motion.Mark(MotionKind.Touch,m.Ball,m.Height);
            }
            if(speed<.40f && Shield>.25f && Math.Abs(exposedSide)>.15f)
                TouchFoot=exposedSide>0?0:1;
            float desiredSide=(TouchFoot==1?1:-1)*(.08f+.20f*Shield);
            touchSide+=Bound(desiredSide-touchSide,-dt*2,dt*2);
            float toe=.38f+.19f*pace-.08f*Shield+.06f*strideRoom;
            // Less precise foot placement on a cut or when crowded. Stride
            // length and running speed in open space remain identical.
            toe-=p.Edge*(.17f*pressure+.09f*Imbalance);
            var pocket=p.Facing*toe+right*touchSide;
            if(Shield>0 && range<2)
            {
                // Roll the ball towards the free hip. A frontal press must still be
                // beaten by turning, the ball cannot pass through the carrier.
                float towards=Vector2.Dot(pocket,bearing);
                if(towards>0)
                    pocket-=bearing*(towards*Shield*Bound((2-range)*.8f,0,1)*.78f);
            }
            var error=pocket-offset;
            if(strike)
            {
                float time=StrideMath.Length(speed)*(longStride?1:.5f)/Math.Max(speed,1);
                float push=longStride ? 2.4f+pace+1.12f*strideRoom : .34f+.86f*pace;
                m.BallVelocity=p.Velocity+Limit(error*4,1.8f)+p.Facing*push;
                rollResistance=2*push/Math.Max(.12f,time);
                pushing=true;
            }
            bool turn=Vector2.Dot(Unit(m.BallVelocity,p.Facing),p.Facing)<.82f;
            if(turn || braking || speed<.40f || offset.LengthSquared()>1.22f*1.22f ||
                Vector2.Dot(offset,p.Facing)<toe-.10f) pushing=false;
            if(pushing) m.BallVelocity-=Limit(m.BallVelocity,rollResistance*dt);
            else
            {
                var target=p.Velocity+Limit(error*(10+p.Edge*5),5.2f);
                // The next touch needs a supporting leg. Do not pull a long touch
                // instantly back to the new facing when turning under contact.
                float balance=1-Imbalance*.56f;
                if(turn && offset.LengthSquared()>.48f) balance*=.74f;
                m.BallVelocity+=Limit(target-m.BallVelocity,dt*(braking || turn?94:55)*balance);
            }
            firstTouch=false;
            m.Ball=ClampField(m.Ball+m.BallVelocity*dt,BallRadius);
            var separation=m.Ball-p.Position;
            float longTouch=Bound((separation.Length()-.46f)/.55f,0,1);
            float cut=turn?Bound((m.BallVelocity-p.Velocity).Length()/6,0,1):0;
            Exposure=Bound(longTouch+pace*pace*.31f+cut*.52f+Imbalance*.48f,0,1);
        }
    }
}
