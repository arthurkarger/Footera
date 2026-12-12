using System;
using System.Numerics;

namespace Footera
{
    public sealed partial class MatchModel
    {
        // Only after the referee has awarded a goal. Local axes are depth,
        // height and width, with positive depth pointing into either goal.
        internal Vector3 GoalPosition => new Vector3(Math.Abs(Ball.X)-HalfLength,Height,Ball.Y);

        // Net tension increases as the slack runs out. A shot close to a support
        // has less free cord available. Damping absorbs energy on the way in
        // and leaves only a small fraction for the return.
        static float Tension(float stretch,float speed,float clearance)
        {
            if(stretch<=0) return 0;
            float taut=1-Bound(clearance/1.05f,0,1);
            float stiffness=142+taut*taut*480+110*stretch*stretch;
            return stretch*stiffness+speed*(speed>0?12+taut*6:10);
        }

        void RegisterContact(Vector3 centre,Vector3 approach,float end)
        {
            float speed=approach.Length();
            if(speed<.35f || netTouched && NetImpactAge<.30f) return;
            var normal=approach/speed;
            normal.X*=end;
            NetImpactNormal=normal;
            NetImpactPoint=new Vector3(
                end*(HalfLength+(approach.X!=0?GoalDepth:Bound(centre.X,0,GoalDepth))),
                approach.Y!=0?GoalHeight:Bound(centre.Y,0,GoalHeight),
                approach.Z!=0?Math.Sign(approach.Z)*GoalHalf:Bound(centre.Z,-GoalHalf,GoalHalf));
            NetImpactStrength=Bound(speed/26,.045f,1);
            NetImpactAge=0;
            NetImpactSequence++;
            netTouched=true;
        }

        // The rear uprights and the side rails are rigid. Direct the ball
        // along the seam when it would otherwise stretch through a support.
        static void GuardSeam(ref float axis,ref float speed,float end,ref float z,ref float lateral)
        {
            float a=end-axis,b=GoalHalf-Math.Abs(z);
            float overlap=(BallRadius+.05f)*1.6f-Math.Max(0,a)-Math.Max(0,b);
            if(overlap<=0) return;
            // Past the end of one panel only the other axis can close the gap.
            float nx=a>0?1:0,nz=b>0?Math.Sign(z):0;
            float inv=1/Math.Max(1,nx*nx+nz*nz);
            float impulse=Math.Max(0,speed*nx+lateral*nz)*1.22f*inv;
            axis-=nx*overlap*inv;
            z-=nz*overlap*inv;
            speed-=nx*impulse;
            lateral-=nz*impulse;
        }

        void AdvanceGoalBall(float dt)
        {
            float end=scoringTeam==0?1:-1;
            var pos=GoalPosition;
            var vel=new Vector3(end*BallVelocity.X,verticalSpeed,BallVelocity.Y);
            const float back=GoalDepth-BallRadius, side=GoalHalf-BallRadius, roof=GoalHeight-BallRadius;
            int steps=Math.Max(1,(int)Math.Ceiling(dt*240f));
            float h=dt/steps;
            for(int i=0;i<steps;i++)
            {
                NetImpactAge+=h;
                float x=pos.X-back, y=pos.Y-roof, z=Math.Abs(pos.Z)-side;
                float flank=Math.Sign(pos.Z);
                float rail=GoalHalf-Math.Abs(pos.Z);
                float floor=pos.Y+.14f;
                float post=Math.Min(pos.X,Math.Abs(GoalDepth-pos.X));
                float pushX=Tension(x,vel.X,Math.Min(rail,floor));
                float pushY=Tension(y,vel.Y,Math.Min(pos.X,rail));
                float pushZ=Tension(z,vel.Z*flank,Math.Min(post,Math.Min(floor,GoalHeight-pos.Y)));
                vel-=new Vector3(pushX,pushY+MatchTuning.Gravity,flank*pushZ)*h;
                // Sliding along the fabric transfers momentum to neighbouring panels.
                float drag=.45f+(netTouched?1.45f:0);
                vel.X*=1-h*(drag+(y>0 || z>0?5:0));
                vel.Z*=1-h*(drag+(x>0 || y>0?5:0));
                if(x>0 || z>0) vel.Y*=1-3*h;
                var next=pos+vel*h;
                var hit=new Vector3(
                    x<=0 && next.X>back?vel.X:0,
                    y<=0 && next.Y>roof?vel.Y:0,
                    z<=0 && Math.Abs(next.Z)>side?vel.Z:0);
                if(!netTouched && i==0)
                {
                    if(y>0 && vel.Y>0) hit.Y=vel.Y;
                    if(z>0 && vel.Z*flank>0) hit.Z=vel.Z;
                }
                if(hit!=Vector3.Zero) RegisterContact(pos,hit,end);
                GuardSeam(ref next.X,ref vel.X,GoalDepth,ref next.Z,ref vel.Z);
                GuardSeam(ref next.Y,ref vel.Y,GoalHeight,ref next.Z,ref vel.Z);
                pos=next;
                if(pos.Y<=BallRadius)
                {
                    pos.Y=BallRadius;
                    vel.Y=vel.Y < -1.5f ? -vel.Y*.32f : 0;
                    vel.X*=1-2.8f*h;
                    vel.Z*=1-2.8f*h;
                }
                if(pos.X<BallRadius) { pos.X=BallRadius;vel.X=Math.Max(0,vel.X); }
            }
            Ball=new Vector2(end*(HalfLength+pos.X),pos.Z);
            Height=pos.Y;
            BallVelocity=new Vector2(end*vel.X,vel.Z);
            verticalSpeed=vel.Y;
        }
    }
}
