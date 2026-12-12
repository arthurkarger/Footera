using System;
using Vector2 = System.Numerics.Vector2;
using UnityEditor;
using UnityEngine;

namespace Footera.Editor
{
    public static partial class GameplayChecks
    {
        static void CheckTeamShape()
        {
            for(int team=0;team<2;team++)
            {
                int defence=team*11, attack=(1-team)*11;
                int sign=team==0?1:-1;
                var m=new MatchModel();
                var b=new TeamBrain();
                m.Owner=attack+9;
                m.Players[m.Owner].Position=new Vector2(-34,2)*sign;
                m.Ball=new Vector2(-34.6f,2)*sign;
                m.Players[attack+10].Position=new Vector2(-38,7)*sign;
                m.Players[attack+10].Velocity=new Vector2(-6,-1)*sign;
                m.Players[attack+7].Position=new Vector2(-35,-7)*sign;
                m.Players[defence+2].Position=new Vector2(-35,2)*sign;
                m.Players[defence+3].Position=new Vector2(-37,3)*sign;
                b.Plan(m,Tick,defence+2);
                int mask=0, cover=0, pressure=0, support=0;
                for(int n=1;n<=10;n++)
                {
                    int i=defence+n, rival=b.Marked[i];
                    if(b.Roles[i]==TeamBrain.Role.Cover)
                    {
                        cover++;
                        Require(b.Target[i].X*sign<m.Ball.X*sign,"cover stays goal side");
                    }
                    if(b.Roles[i]==TeamBrain.Role.Press) pressure++;
                    if(b.Roles[attack+n]==TeamBrain.Role.Support) support++;
                    if(rival<0) continue;
                    Require((mask & (1<<rival))==0,"no duplicate assignments");
                    mask|=1<<rival;
                    if(rival==attack+10)
                        Require(b.Target[i].X*sign< -38,"track the runner, not just the current ball");
                }
                Require(b.Presser[team]==defence+3 && b.Roles[defence+2]==TeamBrain.Role.Manual,
                    "manual defender leaves an autonomous challenger");
                Require(pressure==1 && cover==1 && (mask & (1<<(attack+10)))!=0 &&
                    (mask & (1<<(attack+7)))!=0,"cover and track both threats on either end");
                Require(support==2,"two outlets for a triangle");
                m.Owner=defence+3;
                m.Ball=m.Players[m.Owner].Position;
                b.Plan(m,Tick);
                Require(b.Phases[team]==TeamBrain.TeamPhase.Counter &&
                    b.Phases[1-team]==TeamBrain.TeamPhase.Recover && b.Presser[1-team]>=0,
                    "turnover immediately reverses duties");
                for(int n=0;n<180;n++) b.Plan(m,Tick);
                Require(b.Phases[team]==TeamBrain.TeamPhase.Build && b.Phases[1-team]==TeamBrain.TeamPhase.Defend,
                    "counter ends after the transition window");
            }
        }

        // Force several formation players to share one nominal lane, on both sides.
        // The tactical planner must spread their destinations rather than merely push bodies apart.
        static void CheckCrowdedFormation()
        {
            for(int team=0;team<2;team++)
            {
                int sign=team==0?1:-1, start=team*11;
                var m=new MatchModel();
                var b=new TeamBrain();
                m.Owner=start+9;
                m.Ball=new Vector2(5,0)*sign;
                for(int n=1;n<=10;n++)
                {
                    var p=m.Players[start+n];
                    p.Position=new Vector2(5,(n-5)*.1f)*sign;
                    p.Anchor=new Vector2(-20,0)*sign;
                    p.Velocity=Vector2.Zero;
                }
                b.Plan(m,Tick);
                int shape=0, spread=0;
                for(int i=start+1;i<=start+10;i++)
                {
                    if(b.Roles[i]!=TeamBrain.Role.Shape && b.Roles[i]!=TeamBrain.Role.Hold) continue;
                    shape++;
                    bool separate=true;
                    for(int j=start+1;j<=start+10;j++)
                    {
                        if(j==i || (b.Roles[j]!=TeamBrain.Role.Shape && b.Roles[j]!=TeamBrain.Role.Hold)) continue;
                        if(Vector2.DistanceSquared(b.Target[i],b.Target[j])<2.25f) separate=false;
                    }
                    if(separate) spread++;
                }
                Require(shape>=3 && spread>=shape-1,"formation targets spread instead of stacking in one lane");
                Require(b.Roles[m.Owner]==TeamBrain.Role.Carry,"spacing does not override the ball carrier");
            }
        }

        static void CheckAttackingChoices()
        {
            for(int team=0;team<2;team++)
            {
                int sign=team==0?1:-1, start=team*11, opposition=(1-team)*11;
                var m=Fixture(Vector2.Zero,Vector2.Zero);
                var brain=new TeamBrain();
                for(int n=0;n<11;n++)
                {
                    m.Players[start+n].Position=new Vector2(-44,5*(n-5))*sign;
                    m.Players[opposition+n].Position=new Vector2(26,5*(n-5))*sign;
                }
                m.Owner=start+9;
                m.LastTouch=team;
                m.Players[m.Owner].Position=new Vector2(0,13)*sign;
                m.Players[m.Owner].Facing=Vector2.UnitX*sign;
                m.Players[start+10].Position=new Vector2(7,8)*sign;
                m.Players[start+8].Position=new Vector2(0,22)*sign;
                m.Players[start+7].Position=new Vector2(30,0)*sign;
                m.Players[opposition+2].Position=new Vector2(0,14.25f)*sign;
                m.Ball=m.Players[m.Owner].Position+Vector2.UnitX*sign*.5f;
                brain.Plan(m,Tick);
                Require(brain.Roles[start+8]==TeamBrain.Role.Overlap &&
                    brain.Target[start+8].X*sign>7,"overlap into the open outside lane");
                brain.PlayBall(m,m.Owner,.5f);
                Require(m.IntendedReceiver==start+10,"play to the available forward under pressure");
                brain.Plan(m,Tick);
                Require(brain.Roles[start+9]==TeamBrain.Role.Return,"the passer moves for a return");

                // Open pitch: a striker should keep the ball rather than recycle it instantly.
                m=Fixture(Vector2.Zero,Vector2.Zero);
                brain.Restart();
                for(int n=0;n<11;n++)
                {
                    m.Players[start+n].Position=new Vector2(-20,5*(n-5))*sign;
                    m.Players[opposition+n].Position=new Vector2(36,5*(n-5))*sign;
                }
                m.Owner=start+9;
                m.LastTouch=team;
                m.Players[m.Owner].Position=Vector2.Zero;
                m.Players[m.Owner].Facing=Vector2.UnitX*sign;
                m.Players[start+10].Position=new Vector2(-5,8)*sign;
                m.Ball=Vector2.UnitX*sign*.5f;
                brain.Plan(m,Tick);
                brain.PlayBall(m,m.Owner,.45f);
                Require(m.Owner==start+9 && brain.Target[start+9].X*sign>2,
                    "open lane favours controlled forward dribbling on either team");

                // Block the direct path: the carry target must seek a lateral exit.
                m.Players[opposition+2].Position=new Vector2(3,0)*sign;
                brain.Restart();
                brain.Plan(m,Tick);
                Require(Math.Abs(brain.Target[start+9].Y)>1.2f,
                    "carrier chooses a side when a defender blocks the direct lane");

                m=ShotFixture(42,50,2);
                if(team==1)
                {
                    for(int i=0;i<11;i++)
                    {
                        var original=m.Players[i].Position;
                        m.Players[i].Position=-m.Players[i+11].Position;
                        m.Players[i+11].Position=-original;
                    }
                    m.Owner=20;
                    m.LastTouch=1;
                    m.Ball=-m.Ball;
                }
                brain.Restart();
                brain.Plan(m,Tick);
                brain.PlayBall(m,m.Owner,.45f);
                Require(m.BallMode==BallState.Shot && m.BallVelocity.X*sign>15,
                    "finish an open chance on either side");
            }
        }

        static void CheckContextualPlay()
        {
            for(int team=0;team<2;team++)
            {
                int start=team*11, other=(1-team)*11, sign=team==0?1:-1;
                var axis=Vector2.UnitX*sign;
                var m=Fixture(Vector2.Zero,Vector2.Zero);
                var brain=new TeamBrain();
                for(int n=0;n<11;n++)
                {
                    m.Players[start+n].Position=new Vector2(-40,5*(n-5))*sign;
                    m.Players[other+n].Position=new Vector2(40,5*(n-5))*sign;
                }
                int wing=start+8;
                var runner=m.Players[wing];
                m.Owner=wing;
                m.LastTouch=team;
                runner.Position=new Vector2(0,16)*sign;
                runner.Facing=axis;
                m.Ball=runner.Position+axis*.5f;
                var marker=m.Players[other+3];
                marker.Position=runner.Position+axis*3.8f;
                marker.Velocity=new Vector2(-2,1)*sign;
                brain.Plan(m,Tick);
                var feint=brain.Target[wing]-runner.Position;
                Require(brain.Roles[start+5]==TeamBrain.Role.Width &&
                    brain.Target[start+5].Y*sign< -15,"keep the far wing available for a switch");
                for(int tick=1;tick<=12;tick++)
                {
                    brain.Plan(m,Tick);
                    brain.PlayBall(m,wing,tick*Tick);
                }
                var cut=brain.Target[wing]-runner.Position;
                Require(m.Owner==wing && feint.Y*cut.Y<0 && cut.X*sign>0,
                    "winger shows one way then cuts past a closing marker");

                // The same keeper should prefer an open short outlet, then abandon it
                // if a defender steps across the lane during the preparation.
                m.Owner=start;
                var g=m.Players[start];
                g.Position=-axis*47;
                g.Facing=axis;
                m.Ball=g.Position+axis*.5f;
                for(int n=1;n<11;n++) m.Players[start+n].Position=new Vector2(-10,3*n-16)*sign;
                m.Players[start+2].Position=new Vector2(-32,0)*sign;
                marker.Position=axis*20;
                marker.Velocity=Vector2.Zero;
                brain.Restart();
                brain.Plan(m,Tick);
                brain.PlayBall(m,start,.10f);
                Require(m.Owner==start,"keeper looks up before releasing");
                brain.PlayBall(m,start,.6f);
                Require(m.IntendedReceiver==start+2 && m.BallMode==BallState.GroundPass,
                    "keeper uses an unmarked outlet");
                m.Owner=start;
                brain.Restart();
                brain.Plan(m,Tick);
                marker.Position=-axis*39;
                for(int tick=0;tick<45 && m.Owner==start;tick++)
                {
                    brain.Plan(m,Tick);
                    brain.PlayBall(m,start,tick*Tick);
                }
                Require(m.IntendedReceiver>=0 && m.IntendedReceiver!=start+2 &&
                    m.BallMode==BallState.LoftPass,"keeper changes the outlet when a lane closes");
            }

            var manual=ShotFixture(40,50,0);
            manual.Players[14].Position=new Vector2(45,0);
            for(int i=0;i<25;i++) manual.Step(Tick,default);
            Require(manual.Owner==9 && manual.Selected==9 && manual.Players[11].KeeperState!=KeeperAction.Rush,
                "no automatic finish or keeper rush through a covering defender");
            var shot=ShotFixture(31,50,0);
            shot.Shoot(9,Vector2.UnitY,.7f);
            for(int i=0;i<10;i++) shot.Step(Tick,default);
            Require(shot.Players[11].KeeperState!=KeeperAction.Dive &&
                Math.Abs(shot.Players[11].Velocity.Y)<.1f,"keeper does not read the shot direction instantly");
        }

        static void CheckHelper()
        {
            var m=Fixture(new Vector2(8,6),Vector2.Zero);
            m.Players[20].Position=new Vector2(4,3);
            m.Players[20].Facing=-Vector2.UnitX;
            m.Pass(9,new Vector2(8,6));
            for(int n=0;n<30 && m.Owner<0;n++) m.Step(Tick,default);
            Require(m.Owner==20,"turnover from an intercepted pass");
            var helper=m.Players[3];
            helper.Position=m.Ball-new Vector2(1.3f,0);
            helper.Facing=Vector2.UnitX;
            helper.Velocity=Vector2.Zero;
            for(int n=0;n<30 && !helper.Tackle.Active;n++)
            {
                m.Step(Tick,new Commands{Move=Vector2.UnitY*.3f});
                Require(m.Selected==10 && !m.Players[10].Tackle.Active,"manual control stays with user");
                if(n<9) Require(!helper.Tackle.Active,"no instant tackle");
            }
            Require(helper.Tackle.Active && helper.Tackle.Carrier==20,"unselected teammate challenges independently");
        }

        static void CheckKeeperInitiative()
        {
            var m=ShotFixture(40,50,0);
            var g=m.Players[11];
            for(int n=0;n<45;n++)
            {
                m.Step(Tick,default);
                if(n<9) Require(g.KeeperState!=KeeperAction.Rush,"keeper reads the approach");
            }
            Require(g.KeeperState==KeeperAction.Rush && g.Position.X<48,"close down the unprotected one-on-one");
            for(int n=0;n<90 && m.Owner==9;n++) m.Step(Tick,new Commands{Move=Vector2.UnitX});
            Require(m.Owner==11 && g.Motion.Kind==MotionKind.Catch &&
                Vector2.DistanceSquared(g.Position,m.Ball)<.41f,"reach the exposed touch without a remote steal");

            // A close catch must not start a cycle of immediate steals and recatches.
            var catcher=g.Motion.Sequence;
            for(int n=0;n<25;n++)
            {
                m.Step(Tick,default);
                Require(m.Owner==11 && !m.Players[9].Tackle.Active &&
                    (g.Motion.Kind!=MotionKind.Catch || g.Motion.Sequence==catcher),
                    "screen the release instead of tackling the keeper after a catch");
            }
            for(int n=0;n<65 && m.Owner==11;n++) m.Step(Tick,default);
            Require(m.Owner!=11 && m.LastPasser==11,"keeper restarts play after a close save");

            m=ShotFixture(30,49,0);
            g=m.Players[11];
            m.Owner=-1;
            m.LastTouch=0;
            m.Ball=new Vector2(42,1);
            m.BallVelocity=new Vector2(4,0);
            bool sweep=false;
            for(int n=0;n<90 && m.Owner<0;n++)
            {
                m.Step(Tick,default);
                sweep|=g.KeeperState==KeeperAction.Sweep;
            }
            Require(sweep && m.Owner==11,"win a reachable loose ball before the attacker");

            m=ShotFixture(43,49,0);
            g=m.Players[11];
            m.Shoot(9,Vector2.UnitX,.65f,true);
            g.Position.Y=m.Ball.Y+(49-m.Ball.X)*m.BallVelocity.Y/m.BallVelocity.X;
            for(int n=0;n<30 && m.BallMode==BallState.Shot;n++) m.Step(Tick,default);
            Require(g.Motion.Kind==MotionKind.Parry && m.Owner<0,"hard shot stays live");
            var brain=new TeamBrain();
            brain.Plan(m,Tick);
            Require(brain.Presser[0]>0 && brain.Presser[1]>11 &&
                brain.Phases[0]==TeamBrain.TeamPhase.Contest,"both sides chase the rebound");
            for(int n=0;n<8;n++) m.Step(Tick,default);
            Require(g.KeeperState==KeeperAction.Recover,"no second dive during recovery");
        }

        // This is a repeatable input stress test, not a player skill or difficulty benchmark.
        [MenuItem("Footera/Run full match checks")]
        public static void RunFullMatches()
        {
            int challenges=0, interceptions=0, shots=0;
            int boxSamples=0, crowded=0;
            for(int seed=0;seed<6;seed++)
            {
                var m=new MatchModel();
                var rng=new System.Random(seed);
                var seen=new uint[m.Players.Length];
                int ticks=0, waiting=0;
                while(m.State!=Phase.Finished && ++ticks<40000)
                {
                    var before=m.BallMode;
                    var command=new Commands {
                        Move=new Vector2(.72f,(float)Math.Sin(ticks*.016+seed)),
                        Sprint=ticks%250<100,Pass=rng.Next(105)==0,Through=rng.Next(178)==0,
                        Shoot=m.CornerReady || m.Crossing || m.Ready || rng.Next(320)==0,
                        ShotPower=.66f,Tackle=rng.Next(36)==0,
                        Lob=!m.CornerReady && (m.OnWing && m.Attacking || rng.Next(195)==0)
                    };
                    m.Step(Tick,command);
                    if(ticks%6==0 && m.State==Phase.Playing && !m.TakingKick &&
                        m.Stage==BoundaryStage.None && m.WallMask==0 && Math.Abs(m.Ball.X)>36 &&
                        Math.Abs(m.Ball.Y)<20.16f)
                    {
                        boxSamples++;
                        if(CrowdedBox(m,Math.Sign(m.Ball.X))) crowded++;
                    }
                    waiting=m.TakingKick?waiting+1:0;
                    Require(waiting<900,"restart stalled");
                    Require(Finite(m.Ball.X+m.Ball.Y+m.Height) && m.Height>=.21f,"invalid ball position");
                    if(before!=BallState.Shot && m.BallMode==BallState.Shot && m.LastTouch==1) shots++;
                    for(int id=0;id<m.Players.Length;id++)
                    {
                        var p=m.Players[id];
                        Require(Finite(p.Position.X+p.Position.Y+p.Jump.Height),"invalid player position");
                        Require(!p.SentOff || (id!=m.Selected && id!=m.Owner && id!=m.IntendedReceiver),
                            "dismissed player still in play");
                        if(seen[id]==p.Motion.Sequence || p.Team!=0) continue;
                        seen[id]=p.Motion.Sequence;
                        if(id!=m.Selected && (p.Motion.Kind==MotionKind.Tackle || p.Motion.Kind==MotionKind.Slide))
                            challenges++;
                        if(p.Motion.Kind==MotionKind.Intercept) interceptions++;
                    }
                }
                Require(m.State==Phase.Finished,"match did not finish");
                var home=m.Totals(0);
                var away=m.Totals(1);
                Require(home.Fouls+away.Fouls==m.Fouls && home.OnTarget<=home.Shots &&
                    away.OnTarget<=away.Shots && home.PossessionSeconds+away.PossessionSeconds<=MatchModel.Duration+.1f,
                    "match report totals agree with referee, clock and shots");
            }
            Require(challenges>0 && interceptions>0 && shots>0,"missing defensive or attacking activity");
            Debug.Log($"A player with two teammates within four metres in {crowded}/{boxSamples} box samples.");
            Require(boxSamples>0 && crowded*5<boxSamples,"persistent congestion in the penalty area");
            Debug.Log($"Six matches completed. Teammate challenges {challenges}, team interceptions {interceptions}, opposition shots {shots}.");
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
