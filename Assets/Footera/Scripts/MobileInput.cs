using System;
using System.Numerics;

namespace Footera
{
    // Positions use the same safe-area units as the HUD. Positive Y points down.
    public sealed class MobileInput
    {
        public enum Button { None, Stick, Sprint, Protect, Shoot, Pass, Through }
        public enum Mode { Locked, Play, Defend, Corner, FreeKick, Penalty, Wall, Restart }
        public enum Phase { Start, Move, Release, Cancel }
        enum Swipe { Tap, Left, Right, Up, Down }
        const float DeadZone=18, ReturnZone=12;
        int stick=-1, sprint=-1, protect=-1, finger=-1, athlete=-1;
        bool sawStick,sawSprint,sawProtect,sawAction,wide,stickReleased;
        float start,now;
        Vector2 origin;
        Swipe swipe;
        Mode mode;
        public Button Active { get; private set; }
        public Vector2 Stick { get; private set; }
        public bool Steering => stick>=0;
        public bool Sprinting => sprint>=0;
        public bool Protecting => protect>=0;
        public float Power => finger<0?0:MatchModel.Bound(MatchTuning.PassChargeMin+(now-start)*MatchTuning.PassChargeRate,MatchTuning.PassChargeMin,1);

        public void BeginFrame(Mode context,int player,bool canCross,float time)
        {
            if(mode!=context || player!=athlete) CancelAction();
            if(mode!=context) protect=-1;
            mode=context;
            athlete=player;
            now=time;
            wide=canCross;
            sawStick=sawSprint=sawProtect=sawAction=stickReleased=false;
        }

        void CancelAction()
        {
            Active=Button.None;
            finger=-1;
            swipe=Swipe.Tap;
        }

        public void Touch(int id,Phase phase,Button hit,Vector2 point,Vector2 padOffset,ref Commands cmd)
        {
            bool ended=phase==Phase.Release || phase==Phase.Cancel;
            if(phase==Phase.Start)
            {
                if(hit==Button.Stick && stick<0) stick=id;
                else if(hit==Button.Sprint && sprint<0) sprint=id;
                else if(hit==Button.Protect && protect<0 && mode==Mode.Play) protect=id;
                else if(mode==Mode.Defend || mode==Mode.Wall)
                {
                    if(hit==Button.Shoot) cmd.Tackle=true;
                    if(hit==Button.Through && mode==Mode.Defend) cmd.Switch=true;
                    if(hit==Button.Pass && mode==Mode.Defend && protect<0) protect=id;
                }
                else if(finger<0 && mode!=Mode.Locked &&
                    (hit==Button.Shoot || hit==Button.Pass && mode!=Mode.Penalty ||
                     hit==Button.Through && (mode==Mode.Play || mode==Mode.FreeKick)))
                {
                    finger=id;
                    Active=hit;
                    origin=point;
                    start=now;
                    swipe=Swipe.Tap;
                    if(hit==Button.Shoot) cmd.Charge=true;
                }
            }
            if(id==stick)
            {
                sawStick=true;
                if(ended)
                {
                    stickReleased=phase==Phase.Release;
                    stick=-1;
                }
                else Stick=MatchModel.Limit(padOffset,1);
            }
            if(id==sprint) { sawSprint=true; if(ended) sprint=-1; }
            if(id==protect) { sawProtect=true; if(ended) protect=-1; }
            if(id!=finger) return;
            sawAction=true;
            if(phase!=Phase.Cancel)
            {
                swipe=Direction(point-origin);
                if(phase==Phase.Release) Commit(ref cmd);
            }
            if(ended) CancelAction();
        }

        Swipe Direction(Vector2 delta)
        {
            float distance=delta.LengthSquared();
            if(distance<ReturnZone*ReturnZone) return Swipe.Tap;
            if(distance<DeadZone*DeadZone) return swipe;
            float x=Math.Abs(delta.X), y=Math.Abs(delta.Y);
            bool horizontal=x>y;
            // Avoid alternating actions near a diagonal without locking the first direction.
            if(swipe!=Swipe.Tap && Math.Abs(x-y)<.14f*Math.Max(x,y))
                horizontal=swipe==Swipe.Left || swipe==Swipe.Right;
            return horizontal?(delta.X<0?Swipe.Left:Swipe.Right):(delta.Y<0?Swipe.Up:Swipe.Down);
        }

        public void EndFrame(ref Commands cmd)
        {
            if(!sawStick) stick=-1;
            if(!sawSprint) sprint=-1;
            if(!sawProtect) protect=-1;
            if(!sawAction) CancelAction();
            if(stick>=0 || (stickReleased && cmd.Requested!=KickType.None))
                cmd.Move=new Vector2(Stick.X,-Stick.Y);
            if(stick<0) Stick=Vector2.Zero;
            cmd.Sprint|=Sprinting;
            cmd.Protect|=Protecting && mode==Mode.Play;
            cmd.Pressure|=Protecting && mode==Mode.Defend;
        }

        KickType Delivery()
        {
            if(Active==Button.Through) return swipe==Swipe.Up?KickType.ThroughLoft:KickType.Through;
            if(swipe==Swipe.Up) return KickType.HighPass;
            if(swipe==Swipe.Left) return KickType.Cross;
            if(swipe==Swipe.Right) return KickType.Driven;
            if(swipe==Swipe.Down && wide) return KickType.LowCross;
            return KickType.Pass;
        }

        void Commit(ref Commands cmd)
        {
            cmd.ShotPower=Power;
            if(mode==Mode.Play && Active!=Button.Shoot)
            {
                cmd.Delivery=Delivery();
                return;
            }
            if(Active==Button.Pass) { cmd.Pass=true;return; }
            if(Active==Button.Through) { cmd.Lob=true;return; }
            cmd.Shoot=true;
            if(mode==Mode.Play || mode==Mode.Corner)
            {
                cmd.LowShot=swipe==Swipe.Down;
                cmd.Chip=swipe==Swipe.Up;
                cmd.Finesse=mode==Mode.Play && swipe==Swipe.Left;
                cmd.SuperShot=mode==Mode.Play && swipe==Swipe.Right;
            }
        }

        public string Caption
        {
            get
            {
                if(finger<0) return "";
                if(mode==Mode.Restart) return Active==Button.Pass?"Curto":"Longo";
                if(mode==Mode.Corner) return Active==Button.Pass?"Curto":swipe==Swipe.Down?
                    "Cruzamento rasteiro":swipe==Swipe.Up?"Cruzamento alto":"Cruzar";
                if(mode!=Mode.Play) return Active==Button.Shoot?"Chute":Active==Button.Pass?"Passe":"Cruzar";
                if(Active==Button.Shoot) return swipe==Swipe.Left?"Chute colocado":swipe==Swipe.Right?
                    "Superchute":swipe==Swipe.Up?"Cavadinha":swipe==Swipe.Down?"Chute rasteiro":"Chute";
                switch(Delivery())
                {
                    case KickType.HighPass: return "Passe alto";
                    case KickType.Cross: return "Cruzamento alto";
                    case KickType.LowCross: return "Cruzamento rasteiro";
                    case KickType.Driven: return "Passe forte";
                    case KickType.Through: return "Enfiada";
                    case KickType.ThroughLoft: return "Enfiada aérea";
                    default: return "Passe";
                }
            }
        }
    }
}
