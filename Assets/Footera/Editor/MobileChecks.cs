using System;
using System.Numerics;
using Button = Footera.MobileInput.Button;
using Touch = Footera.MobileInput.Phase;
using Mode = Footera.MobileInput.Mode;

namespace Footera.Editor
{
    public static partial class GameplayChecks
    {
        // Same safe-area coordinates and finger lifecycle as the Unity adapter, without a device dependency.
        static Commands Gesture(Button button,Vector2 swipe,float duration=.4f,bool wing=false,Mode mode=Mode.Play)
        {
            var pad=new MobileInput();
            var origin=new Vector2(721,369);
            Commands c=default;
            pad.BeginFrame(mode,9,wing,1);
            pad.Touch(7,Touch.Start,button,origin,default,ref c);
            pad.EndFrame(ref c);
            Require(c.Requested==KickType.None && pad.Active==button,"touch does not kick before release");
            c=default;
            pad.BeginFrame(mode,9,wing,1+duration*.5f);
            pad.Touch(7,Touch.Move,Button.None,origin+swipe,default,ref c);
            pad.EndFrame(ref c);
            Require(c.Requested==KickType.None && pad.Caption.Length>0,"gesture previews without releasing");
            pad.BeginFrame(mode,9,wing,1+duration);
            pad.Touch(7,Touch.Release,Button.None,origin+swipe,default,ref c);
            pad.EndFrame(ref c);
            Require(pad.Active==Button.None && pad.Power==0 && c.ShotPower>=.22f,"release clears preview");
            return c;
        }

        static void CheckTouchOwnership()
        {
            var pad=new MobileInput();
            var origin=new Vector2(802,400);
            var axis=new Vector2(.8f,-.6f);
            Commands c=default;
            pad.BeginFrame(Mode.Play,9,false,1);
            pad.Touch(14,Touch.Start,Button.Stick,default,axis,ref c);
            pad.Touch(7,Touch.Start,Button.Shoot,origin,default,ref c);
            pad.Touch(4,Touch.Start,Button.Sprint,default,default,ref c);
            pad.EndFrame(ref c);
            Require(c.Sprint && c.Charge && !c.Shoot && c.Move==new Vector2(.8f,.6f),"three independent touches");
            c=default;
            pad.BeginFrame(Mode.Play,9,false,1.2f);
            pad.Touch(4,Touch.Move,Button.None,default,default,ref c);
            pad.Touch(7,Touch.Move,Button.Pass,origin-new Vector2(36,2),default,ref c);
            pad.Touch(14,Touch.Move,Button.None,default,axis,ref c);
            pad.EndFrame(ref c);
            Require(pad.Caption=="Chute colocado" && c.Sprint && !c.Shoot,"swipe stays on starting button");
            pad.BeginFrame(Mode.Play,9,false,1.4f);
            pad.Touch(7,Touch.Move,Button.None,origin-new Vector2(25,26),default,ref c);
            pad.Touch(14,Touch.Move,Button.None,default,axis,ref c);
            pad.EndFrame(ref c);
            Require(pad.Caption=="Chute colocado" && !pad.Sprinting,"diagonal hysteresis and missing finger cleanup");
            c=default;
            pad.BeginFrame(Mode.Play,9,false,1.6f);
            pad.Touch(14,Touch.Release,Button.None,default,default,ref c);
            pad.Touch(7,Touch.Release,Button.None,origin-new Vector2(2,32),default,ref c);
            pad.EndFrame(ref c);
            Require(c.Shoot && c.Chip && !c.Finesse && c.Move==new Vector2(.8f,.6f),"last direction and simultaneous release");
            Commands queued=default;
            queued.Queue(c);
            queued.Queue(default);
            Require(queued.Shoot && queued.Chip && queued.ShotPower==c.ShotPower && queued.Move==c.Move,
                "between-tick input keeps aim and power");
            queued.Queue(Gesture(Button.Pass,new Vector2(30,0)));
            Require(queued.Requested==KickType.Driven && !queued.Chip && !queued.Shoot,"new command clears old modifiers");

            for(int n=0;n<3;n++)
            {
                c=default;
                pad.BeginFrame(Mode.Play,9,false,2);
                pad.Touch(7,Touch.Start,Button.Pass,origin,default,ref c);
                pad.EndFrame(ref c);
                pad.BeginFrame(n==1?Mode.Defend:Mode.Play,n==2?10:9,false,3);
                pad.Touch(7,n==0?Touch.Cancel:Touch.Release,Button.None,origin,default,ref c);
                pad.EndFrame(ref c);
                Require(c.Requested==KickType.None && pad.Active==Button.None && !c.Tackle,
                    "cancel, turnover and switching player invalidate a held command");
            }
        }

        static MatchModel MobilePass(Button button,Vector2 gesture,float duration=.4f,bool wing=false)
        {
            var m=Fixture(wing?new Vector2(36,1):new Vector2(15,0),new Vector2(2,0));
            if(wing)
            {
                m.Players[9].Position=new Vector2(25,24);
                m.Ball=m.Players[9].Position+Vector2.UnitX*.5f;
            }
            var cmd=Gesture(button,gesture,duration,m.CanCrossLow);
            cmd.Move=wing?-Vector2.UnitY:Vector2.UnitX;
            m.Step(Tick,cmd);
            for(int n=0;n<5 && m.Owner==9;n++) m.Step(Tick,default);
            Require(m.Owner<0 && m.IntendedReceiver==10 && m.Selected==10,"mobile delivery uses receiver and selection");
            return m;
        }

        static MatchModel MobileShot(Vector2 gesture,MotionKind motion)
        {
            var m=ShotFixture(31,50,1);
            var cmd=Gesture(Button.Shoot,gesture);
            cmd.Move=-Vector2.UnitY;
            var contact=m.Ball;
            m.Step(Tick,cmd);
            Require(m.BallMode==BallState.Shot && m.Players[9].Motion.Kind==motion &&
                m.Players[9].Motion.Point==contact,"gesture produces a shot at foot contact");
            return m;
        }

        static float Peak(MatchModel m,int ticks)
        {
            float peak=m.Height;
            for(int i=0;i<ticks && m.Owner<0 && m.State==Phase.Playing;i++)
            {
                m.Step(Tick,default);
                peak=Math.Max(peak,m.Height);
            }
            return peak;
        }

        static void CheckMobileGestures()
        {
            CheckTouchOwnership();
            var right=new Vector2(38,0);
            var up=new Vector2(0,-38);
            var tap=new Vector2(10,7);
            var normal=MobileShot(tap,MotionKind.Drive);
            var power=MobileShot(right,MotionKind.PowerShot);
            var placed=MobileShot(-right,MotionKind.Inside);
            var chip=MobileShot(up,MotionKind.Chip);
            var low=MobileShot(-up,MotionKind.Low);
            Require(power.BallVelocity.Length()>normal.BallVelocity.Length()+3 &&
                placed.BallVelocity.Length()<normal.BallVelocity.Length(),"power and placed strike speeds");
            var launch=placed.BallVelocity;
            float h=Peak(normal,28);
            Require(Peak(chip,48)>h+.5f && Peak(low,24)<.24f,"chip and low shot heights");
            Peak(placed,20);
            Require(Math.Abs(launch.X*placed.BallVelocity.Y-launch.Y*placed.BallVelocity.X)>1,"finesse curves after impact");

            var ground=MobilePass(Button.Pass,tap);
            var driven=MobilePass(Button.Pass,right);
            var charged=MobilePass(Button.Pass,tap,.8f);
            Require(ground.BallMode==BallState.GroundPass && driven.BallVelocity.Length()>ground.BallVelocity.Length()+4 &&
                charged.BallVelocity.Length()>ground.BallVelocity.Length(),"charged and driven passes have real pace");
            var firstTime=Gesture(Button.Pass,right);
            firstTime.Move=-Vector2.UnitX;
            ground.Step(Tick,firstTime);
            for(int n=0;n<80 && ground.LastPasser==9;n++) ground.Step(Tick,default);
            Require(ground.LastPasser==10 && ground.IntendedReceiver==9 &&
                ground.Players[10].Motion.Kind==MotionKind.DrivenPass,"first-time return keeps the selected pass");
            var loft=MobilePass(Button.Pass,up,.4f,true);
            var cross=MobilePass(Button.Pass,-right,.4f,true);
            var cutback=MobilePass(Button.Pass,-up,.4f,true);
            Require(!loft.Crossing && cross.Crossing && cutback.Crossing && loft.BallMode==BallState.LoftPass &&
                cross.BallMode==BallState.LoftPass && cutback.BallMode==BallState.GroundPass,"explicit wide deliveries");
            Require(Peak(cross,70)>2.5f && Peak(cutback,35)<.24f,"cross trajectories");
            var early=MobilePass(Button.Pass,-right);
            Require(early.Crossing && early.Players[9].Motion.Kind==MotionKind.Cross,
                "an early cross can lead a teammate into the box");
            Require(MobilePass(Button.Pass,up,.8f).PassTimeLeft<MobilePass(Button.Pass,up,.1f).PassTimeLeft,
                "charge also varies short aerial passes");
            Require(Gesture(Button.Pass,-up).Requested==KickType.Pass,"no low cross in central play");
            var split=MobilePass(Button.Through,tap);
            var over=MobilePass(Button.Through,up);
            Require(split.BallMode==BallState.ThroughPass && over.BallMode==BallState.LoftPass &&
                over.ReceivePoint.X>18 && Peak(over,45)>1.3f,"aerial through ball leads the run");
            for(int n=0;n<105 && over.Owner<0;n++) over.Step(Tick,default);
            Require(over.Owner==10,"runner reaches the aerial through ball");
            Require(MobilePass(Button.Through,up,.8f).PassTimeLeft<MobilePass(Button.Through,up,.1f).PassTimeLeft,
                "charge changes the aerial interception time");
            Require(Gesture(Button.Shoot,-up,.3f,false,Mode.Corner).LowShot &&
                Gesture(Button.Shoot,up,.3f,false,Mode.Corner).Chip &&
                Gesture(Button.Pass,tap,.3f,false,Mode.Corner).Pass,"short and high/low corners");
            Require(Gesture(Button.Pass,up,.3f,false,Mode.Restart).Requested==KickType.Pass &&
                Gesture(Button.Shoot,right,.3f,false,Mode.Restart).Requested==KickType.Shot,"short and long restart buttons");
            Require(!Gesture(Button.Shoot,right,.3f,false,Mode.Penalty).SuperShot &&
                Gesture(Button.Through,up,.3f,false,Mode.FreeKick).Lob,"restart controls remain contextual");
        }
    }
}
