using System;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    public struct StickDribble
    {
        public float Phase, Shield;
        public int TouchFoot;
        float touchSide,rollResistance,touchAge;
        bool firstTouch,pushing;

        public void Begin() { this=default; firstTouch=true; }

        public static Vector2 Move(Vector2 velocity, Vector2 stick, float topSpeed, float dt)
        {
            float amount=Math.Min(1,stick.Length());
            // More stick travel is available for delicate walking touches.
            var desired=stick*(topSpeed*(.60f+.40f*amount));
            float speed=velocity.Length();
            float alignment=Vector2.Dot(Unit(velocity,Vector2.Zero),Unit(stick,Vector2.Zero));
            float running=Bound((speed-3)/5.4f,0,1);
            float traction=34-15*running;
            if(amount<.02f) traction=42-11*running;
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
            float cross=facing.X*unit.Y-facing.Y*unit.X;
            float dot=Vector2.Dot(facing,unit);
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
                Bound((.95f-Vector2.Dot(bearing,p.Facing))/.65f,0,1)*(1-pace*pace);
            float shield=protect?1:pressure;
            Shield+=Bound(shield-Shield,-dt*6,dt*7);

            // The simulation and the leg rig use the same distance-based stride.
            float previous=Phase;
            Phase+=Vector2.Distance(p.PreviousPosition,p.Position)/StrideMath.Length(speed);
            Phase-=(float)Math.Floor(Phase);
            bool longStride=pace>.84f && Shield<.20f;
            bool step=Phase<previous || (!longStride && previous<.5f && Phase>=.5f);
            var offset=m.Ball-p.Position;
            bool reachable=offset.LengthSquared()<.86f*.86f;
            touchAge+=dt;
            bool cutTouch=pace<.70f && touchAge>=MatchTuning.TightTouchInterval &&
                Vector2.Dot(Unit(m.BallVelocity,p.Facing),p.Facing)<.78f;
            bool strike=(firstTouch || step || cutTouch) && reachable && speed>.25f;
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
            float toe=.38f+.19f*pace-.08f*Shield;
            var pocket=p.Facing*toe+right*touchSide;
            var error=pocket-offset;
            if(strike)
            {
                float time=StrideMath.Length(speed)*(longStride?1:.5f)/Math.Max(speed,1);
                float push=longStride ? 2.4f+pace : .34f+.86f*pace;
                m.BallVelocity=p.Velocity+Limit(error*4,1.8f)+p.Facing*push;
                rollResistance=2*push/Math.Max(.12f,time);
                pushing=true;
            }
            bool turn=Vector2.Dot(Unit(m.BallVelocity,p.Facing),p.Facing)<.82f;
            if(turn || speed<.40f || offset.LengthSquared()>1.22f*1.22f ||
                Vector2.Dot(offset,p.Facing)<toe-.10f) pushing=false;
            if(pushing) m.BallVelocity-=Limit(m.BallVelocity,rollResistance*dt);
            else
            {
                var target=p.Velocity+Limit(error*10,5.2f);
                m.BallVelocity+=Limit(target-m.BallVelocity,dt*55);
            }
            firstTouch=false;
            m.Ball=ClampField(m.Ball+m.BallVelocity*dt,BallRadius);
        }
    }

    public struct TackleAttempt
    {
        const float Duration=.31f;
        public Vector2 Direction;
        public float Left, Recovery, ReadTime;
        public int Carrier;
        public bool Active => Left>0;
        public float Extension => Reach(Duration-Left);

        public void Begin(Footballer p,int owner,Vector2 direction,bool slide,float height)
        {
            Carrier=owner; Direction=Unit(direction,p.Facing); Left=Duration; Recovery=.70f;
            ReadTime=0;
            p.ContactDirection=Direction;
            p.TacklePose=Duration;
            p.Motion.Mark(slide?MotionKind.Slide:MotionKind.Tackle,p.Position+Direction*.96f,height);
        }

        public void Tick(float dt)
        {
            Left=Math.Max(0,Left-dt); Recovery=Math.Max(0,Recovery-dt);
        }

        public bool Hits(Footballer defender,Footballer runner,Vector2 previousBall,Vector2 ball,float dt)
        {
            float age=Duration-Left;
            if(!Active || age<.145f || age>.28f) return false;
            var toBall=ball-defender.Position;
            float length=toBall.LengthSquared();
            float along=length>.0001f?Bound(Vector2.Dot(runner.Position-defender.Position,toBall)/length,0,1):0;
            if(along>.08f && along<.94f && Vector2.DistanceSquared(runner.Position,defender.Position+along*toBall)<.33f*.33f)
                return false;
            var start=defender.PreviousPosition+Direction*Reach(age-dt)-previousBall;
            var end=defender.Position+Direction*Reach(age)-ball;
            var swept=end-start;
            float t=Bound(-Vector2.Dot(start,swept)/Math.Max(.00001f,swept.LengthSquared()),0,1);
            return (start+swept*t).LengthSquared()<.32f*.32f;
        }

        static float Reach(float age) => .22f+.74f*Bound((age-.14f)/.115f,0,1);
    }
}
