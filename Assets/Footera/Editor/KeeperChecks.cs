using System;
using System.Numerics;

namespace Footera.Editor
{
    public static partial class GameplayChecks
    {
        // Use a real strike for the release, then remove aim assist so both ends
        // see the same incoming ball. Keep outfield players out of the shot lane.
        static MatchModel KeeperLane(int team,float distance,float speed,float lane,float height)
        {
            int id=team*11, shooter=(1-team)*11+9, sign=team==1?1:-1;
            var m=Fixture(Vector2.Zero,Vector2.Zero);
            for(int i=0;i<22;i++) m.Players[i].Position=new Vector2(-26+2*(i/11),4*(i%11-5))*sign;
            var g=m.Players[id];
            g.Position=new Vector2(50,0)*sign;
            g.Facing=-Vector2.UnitX*sign;
            m.Owner=shooter;
            m.Ball=new Vector2(MatchModel.HalfLength-distance,0)*sign;
            m.Players[shooter].Position=m.Ball-Vector2.UnitX*(sign*.54f);
            m.Shoot(shooter,Vector2.UnitX*sign,.6f,low:true);
            m.BallVelocity=Vector2.Normalize(new Vector2(distance,lane))*(speed*sign);
            m.Height=height;
            return m;
        }

        static void RunKeeperLane(MatchModel m,int team)
        {
            var g=m.Players[team*11];
            for(int n=0;n<120 && m.BallMode==BallState.Shot && m.State==Phase.Playing && !m.SettingUp;n++)
            {
                var before=g.Position;
                m.Step(Tick,default);
                Require(Vector2.Distance(before,g.Position)<.13f,"continuous keeper movement");
                if(n<6) Require(g.KeeperState!=KeeperAction.Dive,"no pre-emptive dive");
            }
        }

        static void CheckKeeperBackpass(int team)
        {
            int id=team*11, sign=team==1?1:-1;
            var m=Fixture(Vector2.Zero,Vector2.Zero);
            for(int i=0;i<22;i++) m.Players[i].Position=new Vector2(-25+i/11,4*(i%11-5))*sign;
            m.Owner=id+2;
            m.Players[id].Position=Vector2.UnitX*(49*sign);
            m.Players[id+2].Position=Vector2.UnitX*(37*sign);
            m.Ball=Vector2.UnitX*(37.5f*sign);
            m.Pass(id+2,Vector2.UnitX*sign);
            Require(m.IntendedReceiver==id,"backpass selects the keeper");
            for(int n=0;n<60 && m.Owner<0;n++) m.Step(Tick,default);
            Require(m.Owner==id && m.Players[id].Motion.Kind==MotionKind.Receive,
                "deliberate backpass is received at the feet");
        }

        static void CheckKeeperContacts()
        {
            for(int team=0;team<2;team++)
            {
                CheckKeeperBackpass(team);
                int id=team*11;
                var m=KeeperLane(team,12,14,0,MatchModel.BallRadius);
                RunKeeperLane(m,team);
                Require(m.Owner==id && m.SaveType(team)==KeeperSave.Low &&
                    m.Players[id].Motion.Kind==MotionKind.Catch,"secure a weak low shot");
                if(team==0)
                {
                    for(int n=0;n<25 && m.Owner==id;n++)
                        m.Step(Tick,n==4?new Commands{Pass=true,Move=Vector2.UnitX}:default);
                    Require(m.LastPasser==id && m.Owner<0,"manual release survives catch animation");
                }

                m=KeeperLane(team,6,42,0,MatchModel.BallRadius);
                RunKeeperLane(m,team);
                Require(m.LastTouch==team && m.SaveType(team)==KeeperSave.Feet &&
                    m.Owner<0 && m.Goals[1-team]==0,"fast shot cannot tunnel through planted feet");

                m=KeeperLane(team,6,32,0,3.30f);
                RunKeeperLane(m,team);
                Require(m.LastTouch!=team && m.Goals[1-team]==0 && m.Boundary==BoundaryKind.GoalKick,
                    "an unreachable ball clears the keeper and crossbar");

                m=KeeperLane(team,11,28,0,1.35f);
                RunKeeperLane(m,team);
                Require(m.LastTouch==team && m.Owner<0 && m.Players[id].Motion.Kind==MotionKind.Parry &&
                    Math.Abs(m.BallVelocity.Y)>3 && m.BallVelocity.X*m.Players[id].Attack>0,
                    "redirect a hard central shot away from goal");

                foreach(int side in new[]{-1,1})
                {
                    m=KeeperLane(team,8,34,side*3.1f,MatchModel.BallRadius);
                    RunKeeperLane(m,team);
                    Require(m.Goals[1-team]==1,"no remote save on a close shot into the corner");
                    m=KeeperLane(team,18,25,side*2.8f,MatchModel.BallRadius);
                    RunKeeperLane(m,team);
                    Require(m.LastTouch==team && m.Players[id].KeeperState==KeeperAction.Recover &&
                        m.Goals[1-team]==0,"enough flight time to reach a placed shot");
                    for(int n=0;n<10;n++) m.Step(Tick,default);
                    Require(m.Players[id].KeeperState==KeeperAction.Recover,"land before a second dive");
                }
            }
        }
    }
}
