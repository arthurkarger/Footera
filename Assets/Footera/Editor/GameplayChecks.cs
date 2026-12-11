using System;
using Vector2 = System.Numerics.Vector2;
using UnityEditor;
using UnityEngine;

namespace Footera.Editor
{
    public static class GameplayChecks
    {
        const float Tick = 1f/60f;
        static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException("Footera gameplay check: " + message); }

        static MatchModel Fixture(Vector2 receiver, Vector2 velocity)
        {
            var m = new MatchModel();
            for(int i=0;i<75;i++) m.Step(Tick, new Commands());
            for(int i=0;i<22;i++)
            {
                m.Players[i].Position = new Vector2(i<11 ? -35 : 38, (i%11-5)*5);
                m.Players[i].Velocity = Vector2.Zero;
            }
            m.Players[9].Position = Vector2.Zero;
            m.Players[9].Facing = Vector2.UnitX;
            m.Players[10].Position = receiver;
            m.Players[10].Velocity = velocity;
            m.Owner = m.Selected = 9;
            m.Ball = new Vector2(.6f,0);
            return m;
        }

        static void PassCase(Vector2 target, Vector2 velocity, bool through)
        {
            var m = Fixture(target, velocity);
            m.Pass(9, target, through);
            Require(m.IntendedReceiver == 10, "direction selects expected receiver");
            float initial = m.PassTimeLeft;
            for(int i=0;i<Math.Ceiling((initial+.1f)/Tick) && m.Owner<0;i++)
                m.Step(Tick, new Commands {Move = -Vector2.UnitX});
            Require(m.Owner==10 && m.Selected==10, "unopposed pass reaches moving receiver despite stick input");
        }

        static void CheckCounterAndReturn()
        {
            var m=Fixture(new Vector2(16,6),new Vector2(4,0));
            m.Pass(9,new Vector2(1,.35f),true);
            Require(m.ReceivePoint.X>16 && m.BallMode==BallState.ThroughPass,"counter leads runner into space");
            while(m.Owner<0 && m.PassTimeLeft>.22f) m.Step(Tick,default);
            m.Step(Tick,new Commands {Pass=true,Move=m.Players[9].Position-m.Ball});
            for(int i=0;i<160 && m.Owner!=9;i++) m.Step(Tick,default);
            Require(m.Owner==9 && m.LastPasser==10,"one-two returns to original passer");
        }

        static MatchModel ShotFixture(float x,float keeperX,float keeperZ)
        {
            var m=Fixture(new Vector2(0,20),Vector2.Zero);
            for(int i=11;i<22;i++) m.Players[i].Position=new Vector2(-25,(i-16)*4);
            m.Players[11].Position=new Vector2(keeperX,keeperZ);
            m.Players[9].Position=new Vector2(x,0);
            m.Ball=new Vector2(x+.54f,0);
            return m;
        }

        static void CheckShots()
        {
            var m=ShotFixture(44,50,-2.8f);
            m.Shoot(9,Vector2.UnitY,.68f,true);
            for(int i=0;i<60 && m.State==Phase.Playing;i++) m.Step(Tick,default);
            Require(m.Goals[0]==1,"exposed far corner beats wrong-footed keeper");

            m=ShotFixture(43,49,0);
            m.Shoot(9,Vector2.UnitX,.65f,true);
            // Put keeper on the actual shot line. A hard shot should be parried.
            m.Players[11].Position=new Vector2(49,m.Ball.Y+(49-m.Ball.X)*m.BallVelocity.Y/m.BallVelocity.X);
            for(int i=0;i<30 && m.BallMode==BallState.Shot;i++) m.Step(Tick,default);
            Require(m.LastTouch==1 && m.Owner<0 && m.Goals[0]==0,"keeper parries reachable shot");

            m=ShotFixture(24,50,2);
            m.Shoot(9,Vector2.UnitX,.75f,true);
            var blocker=m.Players[14];
            blocker.Position=m.Ball+Vector2.Normalize(m.BallVelocity)*4;
            for(int i=0;i<22 && m.BallMode==BallState.Shot;i++) m.Step(Tick,default);
            Require(m.BallMode==BallState.Contest && m.Owner<0 && m.LastTouch==1,"body contact rebounds without possession");

            m=ShotFixture(35,42,0);
            m.Shoot(9,Vector2.UnitX,.7f,chip:true);
            float apex=0;
            for(int i=0;i<120 && m.State==Phase.Playing;i++)
            { m.Step(Tick,default); apex=Math.Max(apex,m.Height); }
            Require(apex>2 && m.Goals[0]==1,"chip clears advancing goalkeeper and drops inside goal");
        }

        static void CheckAnticipation()
        {
            var m=Fixture(new Vector2(14,4),Vector2.Zero);
            m.Players[9].Position=new Vector2(2,4);
            m.Players[9].Velocity=new Vector2(5,0);
            m.Ball=m.Players[9].Position+Vector2.UnitX;
            m.Players[14].Position=new Vector2(19,1);
            m.Players[15].Position=new Vector2(20,8);
            var brain=new TeamBrain();
            brain.Plan(m,Tick);
            var predicted=brain.Target[10];
            Require(predicted.X>20 && predicted.Y>1 && predicted.Y<8,
                "striker starts beyond the gap while the carrier still has possession");
        }

        static void CheckSplitRun()
        {
            var m=Fixture(new Vector2(13,0),new Vector2(4,0));
            m.Players[14].Position=new Vector2(9,.3f);
            m.Players[15].Position=new Vector2(12,7);
            m.Pass(9,Vector2.UnitX,through:true);
            Require(m.IntendedReceiver==10 && m.ReceivePoint.X>16 && m.ReceivePoint.Y < -1,
                "runner attacks open side of split instead of passing into the marker");
            for(int i=0;i<200 && m.Owner<0;i++) m.Step(Tick,default);
            Require(m.Owner==10 && m.Players[10].Velocity.X>2,"runner collects beyond pressure in stride");
        }

        static void CheckCrossGoal(int side,bool finesse)
        {
            var m=ShotFixture(41,50,2.4f*side);
            m.Players[9].Position.Y=8*side;
            m.Ball.Y=8*side;
            m.Shoot(9,new Vector2(1,-.85f*side),.72f,low:!finesse,finesse:finesse);
            float crossing=m.Ball.Y + m.BallVelocity.Y*(MatchModel.HalfLength-m.Ball.X)/m.BallVelocity.X;
            Require(crossing*side<-.7f && Math.Abs(crossing)<MatchModel.GoalHalf,"cross-goal intent reaches far side");
            float peak=m.Height;
            for(int i=0;i<100 && m.State==Phase.Playing;i++)
            { m.Step(Tick,default); peak=Math.Max(peak,m.Height); }
            Require(m.Goals[0]==1 && (finesse ? peak>.75f : peak<.24f),"free corner and correct vertical profile");
        }

        static void CheckFirstTimeFinish()
        {
            var m=Fixture(new Vector2(40,5),new Vector2(2,0));
            m.Players[9].Position=new Vector2(28,4);
            m.Ball=new Vector2(28.6f,4);
            for(int i=11;i<22;i++) m.Players[i].Position=new Vector2(-25,(i-16)*4);
            m.Pass(9,Vector2.UnitX,true);
            m.Step(Tick,new Commands{Shoot=true,LowShot=true,ShotPower=.72f,Move=-Vector2.UnitY});
            for(int i=0;i<180 && m.BallMode==BallState.ThroughPass;i++) m.Step(Tick,default);
            Require(m.Owner<0 && m.LastPasser==10 && m.BallMode==BallState.Shot,
                "buffered finish is released on contact");
        }

        static void CheckLoft()
        {
            var m=Fixture(new Vector2(28,0),new Vector2(2,0));
            m.Players[14].Position=new Vector2(14,0);
            m.Pass(9,Vector2.UnitX,loft:true);
            Require(m.BallMode==BallState.LoftPass,"loft released");
            float peak=0;
            for(int i=0;i<180 && m.Owner<0;i++)
            {m.Step(Tick,default); peak=Math.Max(peak,m.Height);}
            Require(peak>1.5f && m.Owner==10,"loft clears central defender and reaches runner");
        }

        [MenuItem("Footera/Run gameplay checks")]
        public static void Run()
        {
            PassCase(new Vector2(6,0),Vector2.Zero,false);
            PassCase(new Vector2(24,4),Vector2.Zero,false);
            PassCase(new Vector2(12,11),new Vector2(3,1),false);
            PassCase(new Vector2(16,-7),new Vector2(3,-2),true);
            var m=Fixture(new Vector2(12,0),Vector2.Zero);
            m.Pass(9, Vector2.UnitX);
            m.Step(Tick,new Commands {Pass=true,Move=-Vector2.UnitX});
            bool next=false;
            for(int i=0;i<70;i++)
            {
                m.Step(Tick,new Commands());
                if(m.LastPasser==10 && m.Owner<0) {next=true;break;}
            }
            Require(next,"buffered first-touch pass executes");
            m=Fixture(new Vector2(12,0),Vector2.Zero);
            for(int i=0;i<60;i++)
            {
                m.Step(Tick,new Commands {Move=i%10<5?Vector2.UnitX:-Vector2.UnitX,Sprint=true});
                Require(m.Owner==9 && Vector2.Distance(m.Ball,m.Players[9].Position)<1.5f,"ball stays within dribbling reach");
            }
            m=Fixture(new Vector2(12,0),Vector2.Zero);
            m.Players[15].Position=new Vector2(5,0);
            m.Players[15].Facing=-Vector2.UnitX;
            m.Pass(9,Vector2.UnitX);
            for(int i=0;i<50 && m.Owner<0;i++) m.Step(Tick,new Commands());
            Require(m.Owner>=11,"defender can intercept an assisted pass");
            m=Fixture(new Vector2(12,0),Vector2.Zero);
            m.Shoot(9,Vector2.UnitX,.6f,true);
            Require(m.BallMode==BallState.Shot && m.Owner==-1 && m.BallVelocity.X>20,"charged shot releases ball");
            CheckCounterAndReturn();
            CheckLoft();
            CheckShots();
            CheckAnticipation();
            CheckSplitRun();
            CheckCrossGoal(1,false);
            CheckCrossGoal(-1,true);
            CheckFirstTimeFinish();
            Debug.Log("Footera gameplay checks passed.");
        }
    }
}
