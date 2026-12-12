using System;
using System.Numerics;

namespace Footera
{
    public enum KeeperSave { None, Gather, Low, Feet, Spread, Dive, Tip, High, Punch }

    // Relative coordinates in pitch metres (length, width, height). The visual
    // rig and the contact sweep use the same moving glove centres.
    internal struct KeeperFrame
    {
        internal Vector3 Left, Right, OldLeft, OldRight;
        internal Vector2 Aim;
        internal float AimHeight, Extension, Spread, OldSpread;
        internal float Set, Screen, Reaction, ReadAt, MeetAt, DiveSpan, Lean, OldLean;
        internal bool Initialized, Tracking;
        internal KeeperSave Technique;
    }

    public sealed partial class MatchModel
    {
        enum KeeperPart { None, Body, Boot, Glove }
        internal readonly KeeperFrame[] Keepers=new KeeperFrame[2];
        public KeeperSave SaveType(int team) => Keepers[team].Technique;

        static Vector3 ApproachGlove(Vector3 current,Vector3 next,float limit)
        {
            var step=next-current;
            return step.LengthSquared()>limit*limit?current+Vector3.Normalize(step)*limit:next;
        }

        void MoveGloves(Footballer p,float dt)
        {
            ref var pose=ref Keepers[p.Team];
            var side=BallMode==BallState.Shot?new Vector2(0,-p.Attack):new Vector2(p.Facing.Y,-p.Facing.X);
            float lift=p.Jump.Height;
            if(!pose.Initialized)
            {
                pose.Left=new Vector3(p.Facing*.19f-side*.36f,1.02f+lift);
                pose.Right=new Vector3(p.Facing*.19f+side*.36f,1.02f+lift);
                pose.Initialized=true;
            }
            pose.OldLeft=pose.Left;
            pose.OldRight=pose.Right;
            pose.OldLean=pose.Lean;
            pose.OldSpread=pose.Spread;
            bool dive=p.KeeperDiveLeft>0 && pose.DiveSpan>0;
            float build=dive?Smooth((pose.DiveSpan-p.KeeperDiveLeft+dt)/.18f):0;
            bool rising=p.KeeperRecovery>.16f && !dive;
            pose.Extension=dive?build:rising?Math.Min(pose.Extension,Smooth((p.KeeperRecovery-.16f)/.31f)):0;
            pose.Lean=pose.Extension*p.KeeperDiveDirection.Y;
            bool wide=p.KeeperState==KeeperAction.Rush && Vector2.DistanceSquared(Ball,p.Position)<25 ||
                pose.Technique==KeeperSave.Spread && p.KeeperRecovery<=0;
            pose.Spread=Bound(pose.Spread+(wide?dt*6:-dt*4),0,1);
            var forward=p.Facing*.19f;
            float width=.35f+.26f*pose.Spread;
            float h=1.02f+lift-.19f*pose.Spread;
            Vector3 left=new Vector3(forward-side*width,h),right=new Vector3(forward+side*width,h);
            if(pose.Tracking && !rising)
            {
                // Reaching laterally rotates the shoulders down. A high dive
                // trades some lateral reach for elevation during takeoff.
                float highDive=Bound((pose.AimHeight-1.25f)/.85f,0,1);
                float ceiling=2.09f-build*(.72f-.49f*highDive);
                float vertical=Bound(pose.AimHeight-lift,.23f,ceiling);
                var across=pose.Aim-p.Position;
                float lateral=Vector2.Dot(across,side);
                float heightCost=Math.Abs(vertical-1.15f);
                float arm=.78f-.30f*heightCost+build*(.50f-.24f*highDive);
                var centre=forward+side*Bound(lateral,-arm,arm);
                var contact=new Vector3(centre,lift+vertical);
                bool stretch=Math.Abs(lateral)>.62f || dive;
                if(!stretch || lateral<0) left=contact-new Vector3(side*(stretch?.015f:.13f),0);
                if(!stretch || lateral>=0) right=contact+new Vector3(side*(stretch?.015f:.13f),0);
                if(stretch && dive)
                {
                    var support=new Vector3(centre*.60f,lift+vertical*.8f+.18f);
                    if(lateral<0) right=support; else left=support;
                }
            }
            float travel=dt*(dive?8.2f:6.6f);
            pose.Left=ApproachGlove(pose.Left,left,travel);
            pose.Right=ApproachGlove(pose.Right,right,travel);
        }

        // Continuous sphere test in relative 3D space. A hand at shoulder height
        // cannot stop a low shot simply because the ball crossed the same X/Y.
        static float GloveTime(Vector3 start,Vector3 end)
        {
            const float radius=BallRadius+.105f;
            float c=start.LengthSquared()-radius*radius;
            if(c<=0) return 0;
            var delta=end-start;
            float a=delta.LengthSquared(), b=Vector3.Dot(start,delta);
            if(b>=0 || a<.000001f) return float.PositiveInfinity;
            float disc=b*b-a*c;
            return disc<0?float.PositiveInfinity:c/(-b+(float)Math.Sqrt(disc));
        }

        KeeperPart KeeperSweep(Footballer p,Vector2 from,Vector2 to,float oldHeight,out float first)
        {
            ref var pose=ref Keepers[p.Team];
            var start=from-p.PreviousPosition;
            var end=to-p.Position;
            first=float.PositiveInfinity;
            if(start.LengthSquared()>9 && end.LengthSquared()>9) return KeeperPart.None;
            var delta=end-start;
            KeeperPart part=KeeperPart.None;
            float high=1.87f-.68f*pose.Extension-.26f*pose.Spread;
            float old=oldHeight-p.PreviousLift, now=Height-p.Jump.Height;
            var shift=new Vector2(0,.42f*pose.OldLean);
            var change=new Vector2(0,.42f*pose.Lean)-shift;
            if(SweepBody(start-shift,delta-change,.41f,old,now,.34f,high,out float body))
            {
                first=body;
                part=KeeperPart.Body;
            }
            for(int s=-1;s<=1;s+=2)
            {
                float foot=s*(.17f+pose.OldSpread*.29f);
                var offset=new Vector2(p.Attack*.055f,foot);
                var stride=new Vector2(0,s*(pose.Spread-pose.OldSpread)*.29f);
                if(SweepBody(start-offset,delta-stride,.32f,old,now,-BallRadius,.57f,out float hit) && hit<first)
                { first=hit;part=KeeperPart.Boot; }
            }
            if(p.KeeperRecovery<=.16f || p.KeeperDiveLeft>0)
            {
                var a=new Vector3(start,oldHeight);
                var b=new Vector3(end,Height);
                float touch=Math.Min(GloveTime(a-pose.OldLeft,b-pose.Left),
                    GloveTime(a-pose.OldRight,b-pose.Right));
                if(touch<=1 && touch<first)
                { first=touch;part=KeeperPart.Glove; }
            }
            return part;
        }

        Vector2 ParryLane(Footballer p,Vector2 normal)
        {
            // Prefer the open side, constrained by the incoming momentum and
            // which hand can reach the ball. Evaluate the two exits only on contact.
            float side=Math.Abs(normal.Y)>.35f?Math.Sign(normal.Y):Math.Sign(Ball.Y);
            var left=Unit(new Vector2(.54f*p.Attack,-1),p.Facing);
            var right=Unit(new Vector2(.54f*p.Attack,1),p.Facing);
            float l=Math.Min(7,BoxSpace(p.Team,Ball+left*5));
            float r=Math.Min(7,BoxSpace(p.Team,Ball+right*5));
            float opening=side*4+Bound(BallVelocity.Y*.17f,-2,2)+Bound(Ball.Y*.5f,-2,2);
            if(Math.Abs(normal.Y)>.72f) opening+=side*6;
            return r+opening>=l?right:left;
        }

        void ResolveKeeperSave(int id,KeeperPart part,Vector2 centre)
        {
            var p=Players[id];
            ref var pose=ref Keepers[p.Team];
            bool dive=p.KeeperDiveLeft>0;
            bool shot=BallMode==BallState.Shot;
            var normal=Unit(Ball-centre,p.Facing);
            float speed=(BallVelocity-p.Velocity).Length();
            float offset=Vector2.Distance(Ball,centre);
            bool aerial=!shot && Height>1;
            bool elevated=aerial && pose.Tracking && part==KeeperPart.Glove &&
                p.Jump.Height>.1f && Vector2.Dot(normal,p.Facing)>.55f;
            bool stretched=offset>.89f || Height>(elevated?2.10f:1.93f)+p.Jump.Height;
            bool pressured=aerial && BoxSpace(p.Team,Ball)<1.85f;
            bool ready=(shot?pose.Reaction>0 && FlightTime>=pose.Reaction:FlightTime>=p.ReadDelay) &&
                (p.KeeperRecovery<=.16f || dive);
            bool front=Vector2.Dot(normal,p.Facing)>0 || part==KeeperPart.Glove;
            float catchSpeed=dive?12:elevated?18.5f:aerial?17:18;
            if(shot && ready && !dive && part==KeeperPart.Glove && pose.Tracking && FlightTime>pose.Reaction+.14f)
            {
                var local=new Vector3(Ball-centre,Height);
                // A set keeper can cushion a firmer shot when both hands close
                // around it. A stretched hand has much less control.
                if(Vector3.DistanceSquared(local,pose.Left)<.20f && Vector3.DistanceSquared(local,pose.Right)<.20f &&
                    Math.Abs(p.Velocity.Y)<1.9f && Height<1.7f) catchSpeed=24.5f;
            }
            catchSpeed+=p.Edge*4;
            bool gather=ready && front && !pressured && !stretched && speed<catchSpeed &&
                Math.Abs(verticalSpeed)<7 && (part==KeeperPart.Glove || offset<.58f);
            p.KeeperDiveLeft=0;
            p.KeeperState=KeeperAction.Recover;
            p.KeeperScan=0;
            pose.Tracking=false;
            p.KeeperRecovery=dive?.58f:part==KeeperPart.Boot?.31f:.36f;
            p.SavePose=p.KeeperRecovery;
            p.ContactDirection=normal;
            if(gather)
            {
                pose.Technique=Height>1.45f?KeeperSave.High:Height<.65f?KeeperSave.Low:KeeperSave.Gather;
                float caughtHeight=Height;
                p.Motion.Mark(MotionKind.Catch,Ball,Height);
                Control(id,p.Facing,true);
                Height=caughtHeight;
                BallVelocity=Vector2.Zero;
                p.ReceivePose=.23f;
                brain.Reset();
                return;
            }
            var safe=ParryLane(p,normal);
            if(aerial && ready && front)
            {
                pose.Technique=KeeperSave.Punch;
                p.KeeperRecovery=.47f;
                ReleaseAerial(id,MotionKind.Punch,safe*Bound(speed*.67f,10,17),4.2f);
                return;
            }
            pose.Technique=part==KeeperPart.Boot?KeeperSave.Feet:stretched?KeeperSave.Tip:
                dive?KeeperSave.Dive:Height<.6f?KeeperSave.Low:KeeperSave.Spread;
            var reflected=BallVelocity-normal*(2*Math.Min(0,Vector2.Dot(BallVelocity,normal)));
            float control=!ready?.10f:part==KeeperPart.Boot?.29f:stretched?.37f:.72f;
            var direction=Unit(Vector2.Lerp(Unit(reflected,p.Facing),safe,control),safe);
            float pace=BallVelocity.Length()*(stretched?.57f:ready?MatchTuning.Parry:MatchTuning.Deflection);
            BallVelocity=direction*pace;
            verticalSpeed=stretched && Height>1.5f?3.8f:Math.Max(.8f,Math.Abs(verticalSpeed)*.30f);
            p.Motion.Mark(MotionKind.Parry,Ball,Height);
            FlightTime=0;
            LastTouch=p.Team;
            kicker=id;
            reclaimDelay=.18f;
            intendedReceiver=-1;
            cushionedTackle=false;
            BallMode=BallState.Contest;
            intent=default;
            brain.Reset();
        }
    }
}
