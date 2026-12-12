using System;
using System.Numerics;

namespace Footera.Editor
{
    public static partial class GameplayChecks
    {
        static MatchModel ManualDuel(float gap,float side)
        {
            var m=Fixture(new Vector2(-18,16),Vector2.Zero);
            m.Owner=20;
            m.LastTouch=1;
            var runner=m.Players[20];
            runner.Position=Vector2.Zero;
            runner.Facing=-Vector2.UnitX;
            runner.Velocity=runner.Facing*3;
            runner.Dribble.Begin();
            m.Ball=runner.Facing*.51f;
            m.BallVelocity=runner.Velocity;
            m.Players[9].Position=new Vector2(-gap,side);
            return m;
        }

        static void CheckManualChallenge()
        {
            foreach(bool mobile in new[]{false,true})
            {
                var m=ManualDuel(1.36f,.06f);
                var p=m.Players[9];
                m.Step(Tick,new Commands{Move=Vector2.UnitX,Tackle=true,TouchAssist=mobile});
                Require(p.Tackle.Active && m.Owner==20,"manual poke starts on the command tick, without instant possession");
                for(int n=0;n<12 && m.Owner!=9;n++) m.Step(Tick,default);
                Require(m.Owner==9 && p.Tackle.PlayedBall && m.Fouls==0,"aligned standing tackle cushions into control");
                for(int n=0;n<5;n++) m.Step(Tick,default);
                Require(m.Owner==9,"the same contact must not immediately reverse possession");
                Require(m.Totals(0).Tackles==1 && m.Totals(1).Tackles==0,"one tackle for a successful poke");

                m=ManualDuel(1.36f,.06f);
                p=m.Players[9];
                m.Step(Tick,new Commands{Move=-Vector2.UnitX,Tackle=true,TouchAssist=mobile});
                for(int n=0;n<10;n++) m.Step(Tick,default);
                Require(!p.Tackle.PlayedBall && p.Tackle.Direction.X<0,"assistance respects a deliberately opposite input");

                m=ManualDuel(3.3f,.35f);
                p=m.Players[9];
                m.Step(Tick,new Commands{Pressure=true,TouchAssist=mobile});
                Require(p.Velocity.X>0 && p.Facing.X>.9f && !p.Tackle.Active,"contain closes without a tackle");
                for(int n=0;n<6;n++) m.Step(Tick,new Commands{Pressure=true,Move=-Vector2.UnitX,TouchAssist=mobile});
                Require(p.Velocity.X<0 && !p.Tackle.Active,"manual retreat overrides containment");
            }

            var queued=ManualDuel(3,0);
            queued.Players[9].Tackle.Recovery=.06f;
            queued.Step(Tick,new Commands{Tackle=true,Sprint=true,Move=Vector2.UnitX});
            Require(!queued.Players[9].Tackle.Active,"buffer does not bypass recovery");
            for(int i=0;i<5;i++) queued.Step(Tick,default);
            Require(queued.Players[9].Tackle.Active && queued.Players[9].Tackle.Slide,"buffer retains slide modifier");
            queued=ManualDuel(3,0);
            queued.Players[9].Tackle.Recovery=.06f;
            queued.Step(Tick,new Commands{Tackle=true});
            queued.Step(Tick,new Commands{Switch=true});
            for(int i=0;i<5;i++) queued.Step(Tick,default);
            Require(!queued.Players[9].Tackle.Active && !queued.Players[queued.Selected].Tackle.Active,
                "switch cancels an uncommitted tackle");
        }

        static MatchModel RunningDuel(float lead,float width)
        {
            // Start a running phase with no stale read of a stationary carrier.
            var m=new MatchModel{State=Phase.Playing,Owner=9,Selected=9,LastTouch=0};
            for(int i=0;i<22;i++)
            {
                var p=m.Players[i];
                p.Position=new Vector2(i<11?-45:-38,(p.Slot-5)*4);
                p.Velocity=Vector2.Zero;
                p.Facing=Vector2.UnitX*p.Attack;
            }
            var runner=m.Players[9];
            var rival=m.Players[14];
            runner.Position=Vector2.Zero;
            m.Ball=Vector2.UnitX*.53f;
            m.Height=MatchModel.BallRadius;
            runner.Velocity=m.BallVelocity=Vector2.UnitX*7;
            rival.Position=runner.Position+new Vector2(-lead,width);
            rival.Facing=runner.Facing;
            rival.Velocity=runner.Velocity;
            runner.Dribble.Begin();
            return m;
        }

        static void CheckSprintPursuit()
        {
            foreach(int side in new[]{-1,1})
            {
                var m=RunningDuel(2.5f,.9f*side);
                var runner=m.Players[9];
                var rival=m.Players[14];
                var sprint=new Commands{Move=Vector2.UnitX*.9f,Sprint=true,TouchAssist=true};
                float longest=0;
                for(int i=0;i<180;i++)
                {
                    m.Step(Tick,sprint);
                    longest=Math.Max(longest,Vector2.Distance(m.Ball,runner.Position));
                    Require(m.Owner==9 && runner.Position.X-rival.Position.X>1,
                        "a straight chase cannot erase a clear lead in three seconds");
                    Require(rival.Velocity.LengthSquared()<9.61f*9.61f,"pursuit respects sprint speed");
                }
                Require(runner.Position.X>27 && longest>1.05f && longest<1.4f,
                    "open sprint uses the outer stick band and a playable longer touch");
                for(int i=0;i<120 && m.Owner==9;i++) m.Step(Tick,default);
                Require(m.Owner!=9 && m.LastTouch==1,"stopping gives the chaser time to get around the hip");

                m=RunningDuel(.55f,side);
                for(int i=0;i<60;i++) m.Step(Tick,sprint);
                Require(m.Owner==9 && m.Players[9].Dribble.Shield>.2f &&
                    (m.Ball.Y-m.Players[9].Position.Y)*side<0,"protect the far foot in a shoulder race");

                m=RunningDuel(-.75f,side);
                for(int i=0;i<120 && m.Owner==9;i++) m.Step(Tick,sprint);
                Require(m.Owner!=9 && m.LastTouch==1,"a defender ahead can still step across a straight run");

                m=RunningDuel(-1.4f,1.35f*side);
                rival=m.Players[14];
                rival.Facing=-Vector2.UnitX;
                rival.Velocity=rival.Facing*6;
                rival.Tackle.Begin(rival,9,rival.Facing,false,m.Height);
                for(int i=0;i<26;i++) m.Step(Tick,sprint);
                Require(!rival.Tackle.Active && !rival.Tackle.PlayedBall && rival.Tackle.Recovery>.28f &&
                    rival.Velocity.Length()<3 && m.Owner==9 && m.Players[9].Position.X-rival.Position.X>2,
                    "a missed running tackle costs balance and time to turn");
            }
        }

        static void CheckRecoveryRuns()
        {
            CheckSprintPursuit();
            // Run at a settled line, then at one retreating from a turnover.
            foreach(bool counter in new[]{false,true})
            foreach(int side in new[]{-1,1})
            {
                var m=Fixture(new Vector2(-21,18),Vector2.Zero);
                for(int n=0;n<60;n++) m.Step(Tick,default);
                var runner=m.Players[9];
                if(counter) runner.Velocity=m.BallVelocity=Vector2.UnitX*7;
                for(int n=0;n<4;n++)
                {
                    var defender=m.Players[12+n];
                    defender.Position=new Vector2(14,(n-1.5f)*5+.6f*side);
                    defender.Velocity=counter?Vector2.UnitX*4:Vector2.Zero;
                }
                m.Players[17].Position=new Vector2(6,side);
                m.Players[18].Position=new Vector2(6,-3*side);
                for(int n=0;n<160 && m.Owner==9;n++)
                    m.Step(Tick,new Commands{Move=Vector2.UnitX,Sprint=true});
                Require(m.LastTouch==1 && runner.Position.X<14 && m.Fouls==0,
                    "a straight sprint is stopped by pressure or cover before the last line");
            }
        }

        static void CheckShoulderAndPass()
        {
            foreach(int side in new[]{-1,1})
            {
                var m=Fixture(new Vector2(-22,17),Vector2.Zero);
                var runner=m.Players[9];
                var rival=m.Players[14];
                runner.Velocity=Vector2.UnitX*7;
                rival.Facing=runner.Facing;
                rival.Position=new Vector2(.2f,.8f*side);
                rival.Velocity=new Vector2(7,-3*side);
                m.BallVelocity=runner.Velocity;
                m.Step(Tick,new Commands{Sprint=true,Move=Vector2.UnitX});
                Require(m.Fouls==0 && runner.Velocity.Y*side<0 && m.Owner==9,
                    "legal shoulder contact affects balance without awarding possession");

                // Face a low delivery, then repeat with the same ball behind the body.
                foreach(bool watching in new[]{false,true})
                {
                    m=ManualDuel(7,12);
                    m.Players[20].Velocity=Vector2.Zero;
                    m.Players[21].Position=new Vector2(-14,0);
                    m.Players[9].Facing=watching?Vector2.UnitX:-Vector2.UnitX;
                    m.Pass(20,-Vector2.UnitX);
                    Require(m.IntendedReceiver==21,"pass enters test lane");
                    m.Players[9].Position=new Vector2(-7,.67f*side);
                    for(int n=0;n<20 && m.Owner<0;n++)
                        m.Step(Tick,new Commands{Move=(watching?1:-1)*.06f*Vector2.UnitX});
                    Require(watching?m.Owner==9 && m.Players[9].Motion.Kind==MotionKind.Intercept :
                        m.Owner<0 && m.Ball.X< -8,"a reaching step requires sight of the pass");
                }
            }
        }

        static void CheckLaneBlock()
        {
            foreach(int side in new[]{-1,1})
            {
                var m=Fixture(new Vector2(35,0),new Vector2(4,0));
                m.Players[9].Position=new Vector2(25,24*side);
                m.Ball=m.Players[9].Position+Vector2.UnitX*.5f;
                m.Step(Tick,new Commands{Lob=true,LowShot=true,Move=-Vector2.UnitY*side});
                for(int n=0;n<6 && m.Owner>=0;n++) m.Step(Tick,default);
                Require(m.Crossing,"driven delivery launched");
                var axis=Vector2.Normalize(m.BallVelocity);
                var p=m.Players[14];
                p.Position=m.Ball+axis*6+new Vector2(-axis.Y,axis.X)*.48f;
                p.Facing=-axis;
                for(int n=0;n<25 && m.Crossing;n++) m.Step(Tick,default);
                Require(m.LastTouch==1 && !m.Crossing && p.Motion.Kind==MotionKind.Block,
                    "defender blocks a driven cross from either wing");
            }
            foreach(float width in new[]{.55f,1.65f})
            {
                var m=ShotFixture(24,50,2);
                m.Shoot(9,Vector2.UnitX,.75f,true);
                var axis=Vector2.Normalize(m.BallVelocity);
                var p=m.Players[14];
                p.Position=m.Ball+axis*8+new Vector2(-axis.Y,axis.X)*width;
                p.Facing=-axis;
                for(int n=0;n<24 && m.BallMode==BallState.Shot;n++) m.Step(Tick,default);
                Require(width<1 ? p.Motion.Kind==MotionKind.Block && m.LastTouch==1 :
                    m.LastTouch==0 && m.BallMode==BallState.Shot,"low shot only blocked within a reachable stride");
            }
        }
    }
}
