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
            Debug.Log("Footera gameplay checks passed.");
        }
    }
}
