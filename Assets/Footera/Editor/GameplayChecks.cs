using System;
using Vector2 = System.Numerics.Vector2;
using UnityEditor;
using UnityEngine;

namespace Footera.Editor
{
    public static partial class GameplayChecks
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
            Require(m.Totals(0).Passes==1 && m.Totals(1).Passes==0,"report counts each delivery once");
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
            Require(m.Totals(0).Shots==1 && m.Totals(0).OnTarget==1,"goal is one shot on target");

            m=ShotFixture(43,49,0);
            m.Shoot(9,Vector2.UnitX,.65f,true);
            // Put keeper on the actual shot line. A hard shot should be parried.
            m.Players[11].Position=new Vector2(49,m.Ball.Y+(49-m.Ball.X)*m.BallVelocity.Y/m.BallVelocity.X);
            for(int i=0;i<30 && m.BallMode==BallState.Shot;i++) m.Step(Tick,default);
            Require(m.LastTouch==1 && m.Owner<0 && m.Goals[0]==0,"keeper parries reachable shot");
            Require(m.Totals(0).Shots==1 && m.Totals(0).OnTarget==1,"parried goal-bound shot");

            m=ShotFixture(24,50,2);
            m.Shoot(9,Vector2.UnitX,.75f,true);
            var blocker=m.Players[14];
            blocker.Position=m.Ball+Vector2.Normalize(m.BallVelocity)*4;
            for(int i=0;i<22 && m.BallMode==BallState.Shot;i++) m.Step(Tick,default);
            Require(m.BallMode==BallState.Contest && m.Owner<0 && m.LastTouch==1,"body contact rebounds without possession");
            Require(m.Totals(0).Shots==1 && m.Totals(0).OnTarget==0,"blocked shot is not a save");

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
            // Keep the runner onside, with two opponents well outside the passing lane.
            for(int i=11;i<22;i++) m.Players[i].Position=new Vector2(i<13?46:-25,(i-16)*4);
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

        static void CheckAnimationTiming()
        {
            var m=Fixture(new Vector2(12,0),Vector2.Zero);
            var origin=m.Ball;
            m.Pass(9,Vector2.UnitX);
            var pass=m.Players[9].Motion;
            Require(pass.Kind==MotionKind.Pass && pass.Point==origin && m.Owner<0,"pass cue at release");
            m.Step(Tick,new Commands {Shoot=true,LowShot=true,ShotPower=.7f});
            for(int i=0;i<180 && m.BallMode==BallState.GroundPass;i++) m.Step(Tick,default);
            var finish=m.Players[10].Motion;
            Require(m.BallMode==BallState.Shot && finish.Kind==MotionKind.FirstShot && finish.Point==m.Ball,
                "first-time contact and shot on same tick");
            // Sample the same bone curves used to bake the Blend Tree at running cadence.
            foreach(var direction in new[]{new Vector2(0,2.4f),new Vector2(0,6.2f),new Vector2(0,9.6f),
                new Vector2(0,-6),new Vector2(-5,0),new Vector2(5,0)})
            {
                for(int joint=0;joint<15;joint++)
                {
                    var start=LocomotionCurves.Pose((Joint)joint,0,direction.X,direction.Y);
                    var previous=start;
                    for(int frame=1;frame<=48;frame++)
                    {
                        var sample=LocomotionCurves.Pose((Joint)joint,frame*(float)Math.PI/24,direction.X,direction.Y);
                        Require((sample-previous).Length()<10,"continuous gait samples");
                        previous=sample;
                    }
                    Require((start-previous).Length()<.001f,"stride wraps continuously");
                }
            }
            foreach(float speed in new[]{.5f,2.4f,6.2f,9.6f})
            {
                float stanceDistance=StrideMath.Length(speed)*StrideMath.Duty(speed);
                float lead=StrideMath.Lead(speed);
                // At either end of stance, can a foot remain at its field coordinate?
                float height=.92f-.105f-StrideMath.HipDrop(speed);
                foreach(float offset in new[]{lead,lead-stanceDistance})
                {
                    float distance=(float)Math.Sqrt(height*height+offset*offset);
                    StrideMath.Knee(.422f,.402f,distance,out float reach,out float along,out float bend);
                    Require(Math.Abs(distance-reach)<.012f,"planted boot within leg reach");
                    Require(Math.Abs(along*along+bend*bend-.422f*.422f)<.0001f &&
                        Math.Abs((reach-along)*(reach-along)+bend*bend-.402f*.402f)<.0001f,"IK preserves segment lengths");
                }
            }
        }

        static int CheckCut(float angle,bool sprint)
        {
            var m=Fixture(new Vector2(-20,22),Vector2.Zero);
            float amplitude=sprint?1:.55f;
            var input=new Commands {Move=Vector2.UnitX*amplitude,Sprint=sprint};
            for(int i=0;i<60;i++) m.Step(Tick,input);
            float radians=angle*(float)Math.PI/180;
            var heading=new Vector2((float)Math.Cos(radians),(float)Math.Sin(radians));
            input.Move=heading*amplitude;
            int aligned=0;
            var before=m.Players[9].Velocity;
            for(int i=0;i<60;i++)
            {
                var oldBall=m.Ball;
                m.Step(Tick,input);
                var velocity=m.Players[9].Velocity;
                if(i==0) Require(Vector2.Distance(velocity,before)>.01f,"cut responds on first step");
                if(aligned==0 && Vector2.Dot(MatchModel.Unit(velocity,Vector2.Zero),heading)>.97f)
                    aligned=i+1;
                Require(m.Owner==9 && Vector2.Distance(m.Ball,m.Players[9].Position)<1.45f,"cut keeps ball in reach");
                Require(Vector2.Distance(m.Ball,oldBall)<.25f,"cut rolls ball continuously");
            }
            Require(aligned>0 && aligned<35,"turn completes");
            return aligned;
        }

        static void CheckChangeOfPace()
        {
            var m=Fixture(new Vector2(-20,22),Vector2.Zero);
            for(int i=11;i<22;i++) m.Players[i].Position=new Vector2(-45,15+(i-11));
            var carrier=m.Players[9];
            float[] speeds=new float[3],gaps=new float[3];
            for(int stage=0;stage<3;stage++)
            {
                var input=new Commands {Move=Vector2.UnitX*(stage==1?1:.25f),Sprint=stage==1};
                for(int i=0;i<90;i++)
                {
                    m.Step(Tick,input);
                    Require(m.Owner==9,"change of pace retains possession");
                    if(i>=60) gaps[stage]+=Vector2.Distance(m.Ball,carrier.Position)/30;
                }
                speeds[stage]=carrier.Velocity.Length();
            }
            Require(speeds[1]>7 && speeds[0]<2 && speeds[2]<2,"stick controls acceleration and braking");
            Require(gaps[0]<.65f && gaps[1]>gaps[0]+.18f && gaps[2]<.65f,"long sprint touch and close walking touch");
        }

        static void CheckShield()
        {
            foreach(int side in new[]{-1,1})
            {
                var m=Fixture(new Vector2(-20,22),Vector2.Zero);
                var runner=m.Players[9];
                m.Players[16].Position=runner.Position+new Vector2(-1,side*.85f);
                for(int i=0;i<11;i++) m.Step(Tick,default);
                Require(m.Owner==9 && runner.Dribble.Shield>.2f,"nearby pressure engages shielding");
                Require((m.Ball.Y-runner.Position.Y)*side<0,"carrier keeps ball on far side");
            }
        }

        static void CheckDuel(bool cut)
        {
            var m=new MatchModel();
            while(m.State==Phase.Restart) m.Step(Tick,default);
            for(int i=0;i<22;i++)
                m.Players[i].Position=new Vector2(i<11?-37:39,(i%11-5)*5);
            var runner=m.Players[9];
            runner.Position=Vector2.Zero;
            runner.Facing=Vector2.UnitX;
            m.Ball=new Vector2(.4f,0);
            for(int i=0;i<70;i++) m.Step(Tick,new Commands {Move=Vector2.UnitX*.24f});
            var marker=m.Players[16];
            marker.Position=m.Ball+new Vector2(1.42f,0);
            marker.Facing=-Vector2.UnitX;
            marker.Velocity=Vector2.Zero;
            int committed=-1;
            Vector2 direction=Vector2.Zero;
            for(int i=0;i<65 && m.Owner==9;i++)
            {
                if(marker.Tackle.Active && committed<0)
                {
                    committed=i;
                    direction=marker.Tackle.Direction;
                }
                if(marker.Tackle.Active && i-committed<16)
                    Require(marker.Tackle.Direction==direction,"committed foot keeps its direction");
                var move=cut && committed>=0?Vector2.UnitY:Vector2.UnitX;
                m.Step(Tick,new Commands {Move=move*(committed>=0?1:.24f)});
            }
            Require(committed>=9,"defender reads the carrier before tackling");
            Require(cut ? m.Owner==9 && runner.Position.Y>marker.Position.Y+1 :
                m.Owner<0 && m.BallMode==BallState.Contest,"cut escapes, exposed ball can be poked free");
        }

        static void CheckLateDirection()
        {
            var m=Fixture(new Vector2(12,0),Vector2.Zero);
            m.Players[8].Position=new Vector2(0,11);
            m.Step(Tick,new Commands{Pass=true,Move=Vector2.UnitX});
            Require(m.Owner==9 && m.PreparingPass,"kick can still be redirected before plant");
            for(int i=0;i<4 && m.Owner==9;i++) m.Step(Tick,new Commands{Move=Vector2.UnitY});
            Require(m.IntendedReceiver==8 && m.BallMode==BallState.GroundPass,"final stick direction selects teammate");

            m=Fixture(new Vector2(12,0),Vector2.Zero);
            m.Step(Tick,new Commands{Pass=true,Move=Vector2.UnitX});
            m.Step(Tick,new Commands{Shoot=true,ShotPower=.7f,Move=Vector2.UnitY});
            Require(m.BallMode==BallState.Shot && !m.PreparingPass,"shot can interrupt pass preparation");
        }

        static void CheckFirstTimeChain()
        {
            var m=Fixture(new Vector2(10,0),Vector2.Zero);
            m.Pass(9,Vector2.UnitX);
            for(int link=0;link<3;link++)
            {
                int next=m.IntendedReceiver;
                int previous=m.LastPasser;
                var aim=m.Players[previous].Position-m.Players[next].Position;
                m.Step(Tick,new Commands{Pass=true,Move=MatchModel.Unit(aim,Vector2.UnitX)});
                for(int i=0;i<120 && m.LastPasser!=next;i++) m.Step(Tick,default);
                Require(m.Owner<0 && m.LastPasser==next && m.IntendedReceiver==previous,
                    "one-touch combination releases at contact");
                Require(m.Players[next].Motion.Kind==MotionKind.FirstPass,"contact cue on one-touch pass");
            }
        }

        static float MovingTouch(bool through,float side)
        {
            var m=Fixture(new Vector2(12,0),new Vector2(3,0));
            m.Pass(9,Vector2.UnitX,through);
            float initial=m.BallVelocity.Length();
            var steer=new Commands{Move=new Vector2(.65f,side*.70f)};
            for(int i=0;i<180 && m.Owner<0;i++) m.Step(Tick,steer);
            Require(m.Owner==10 && m.BallMode==BallState.Receive,"moving receiver makes contact");
            float speed=m.BallVelocity.Length();
            Require(speed>1 && speed<initial && m.Players[10].Velocity.X>1,"impact retains forward momentum and cushions ball");
            float lateral=m.Players[10].Position.Y;
            for(int i=0;i<12;i++)
            {
                var previous=m.Ball;
                m.Step(Tick,steer);
                Require(m.Owner==10 && Vector2.Distance(previous,m.Ball)<.25f,"continuous oriented touch");
            }
            Require(m.BallVelocity.Y*side>.3f,"first touch follows exit direction");
            return lateral;
        }

        static void CheckGroundControl()
        {
            var m=Fixture(new Vector2(12,0),new Vector2(9.6f,0));
            m.Step(Tick,new Commands{Pass=true,Move=Vector2.UnitX});
            m.Step(Tick,default);
            Require(m.IntendedReceiver==10 && m.PassTimeLeft<.72f,"prompt pass into a full-speed run");
            for(int i=0;i<50 && m.Owner<0;i++) m.Step(Tick,new Commands{Move=Vector2.UnitY});
            Require(m.Owner==10 && m.Selected==10,"lateral input preserves reception in stride");

            m=Fixture(new Vector2(-20,22),Vector2.Zero);
            for(int i=0;i<60;i++) m.Step(Tick,new Commands{Move=Vector2.UnitX,Sprint=true});
            var carrier=m.Players[9];
            float start=carrier.Position.X;
            for(int i=0;i<12;i++) m.Step(Tick,default);
            Require(carrier.Velocity.Length()<.05f && carrier.Position.X-start<.68f &&
                Vector2.Distance(carrier.Position,m.Ball)<.85f,"sprint stop brings the ball under control");

            foreach(float gap in new[]{.45f,1.2f})
            {
                m=Fixture(new Vector2(-3.5f,gap),Vector2.Zero);
                m.Players[10].Facing=Vector2.UnitX;
                m.Players[9].Position=new Vector2(-12,0);
                m.Players[20].Position=Vector2.Zero;
                m.Players[21].Position=new Vector2(-13,0);
                m.Ball=new Vector2(-.6f,0);
                m.Owner=20;
                m.Selected=10;
                m.Pass(20,-Vector2.UnitX);
                for(int n=0;n<12 && m.Owner<0;n++) m.Step(Tick,new Commands{Move=Vector2.UnitX*.07f});
                Require(gap<1 ? m.Owner==10 : m.Owner<0 && m.Ball.X< -5,
                    "short pass can be intercepted only within reach");
            }
        }

        static void CheckDefenderSwitch()
        {
            var m=Fixture(new Vector2(3,0),Vector2.Zero);
            m.Owner=20;
            m.LastTouch=1;
            m.Players[20].Position=Vector2.UnitX;
            m.Players[9].Position=new Vector2(-10,0);
            m.Players[8].Position=new Vector2(0,1);
            m.Players[8].Fallen=.5f;
            m.Step(Tick,new Commands{Pressure=true});
            Require(m.Selected==9,"pressure stays with the controlled defender");
            m.Step(Tick,new Commands{Switch=true});
            Require(m.Selected==10,"manual switch skips a fallen defender");
            m.Players[9].Position=new Vector2(-1,0);
            m.Players[10].Position=new Vector2(10,0);
            m.Step(Tick,default);
            Require(m.Selected==10,"automatic switch respects manual choice");
            m.Players[10].Fallen=.5f;
            m.Step(Tick,default);
            Require(m.Selected==9,"unavailable defender releases selection lock");

            m=Fixture(new Vector2(3,0),Vector2.Zero);
            m.Owner=20;
            m.LastTouch=1;
            m.Players[20].Position=Vector2.UnitX;
            m.Players[9].Position=new Vector2(-10,0);
            m.Step(Tick,default);
            Require(m.Selected==10,"idle control follows the better placed defender");
            m.Players[9].Position=new Vector2(-1,0);
            m.Players[10].Position=new Vector2(6,0);
            m.Step(Tick,default);
            Require(m.Selected==10,"a single frame cannot reverse the automatic change");

            Commands queued=default;
            queued.Queue(new Commands{Tackle=true,Sprint=true,Move=Vector2.UnitX});
            queued.Queue(default);
            Require(queued.Tackle && queued.Sprint && queued.Move==Vector2.UnitX,
                "a slide between simulation ticks retains its direction and modifier");
        }

        static void CheckCollectiveAI()
        {
            var m=Fixture(new Vector2(14,4),Vector2.Zero);
            var brain=new TeamBrain();
            brain.Plan(m,Tick);
            int pressCount=0;
            for(int i=11;i<22;i++)
            {
                Require(!float.IsNaN(brain.Target[i].X) && !float.IsNaN(brain.Target[i].Y),"finite tactical target");
                if(brain.Roles[i]==TeamBrain.Role.Press)pressCount++;
            }
            Require(pressCount==1 && brain.Presser[1]>11,"one outfield presser");
            m.Owner=16;
            m.Ball=m.Players[16].Position;
            brain.Plan(m,Tick);
            Require(brain.Roles[16]==TeamBrain.Role.Carry,"possession transition assigns carrier immediately");
            Require(brain.Roles[brain.Presser[0]]==TeamBrain.Role.Press,"opponent transition appoints presser");
            brain.Restart();
            m.Owner=9;
            brain.Plan(m,Tick);
            Require(brain.Roles[9]==TeamBrain.Role.Carry,"restart clears tactical commitments");
        }

        static MatchModel CornerFixture(int end,int side)
        {
            var m=Fixture(new Vector2(15,2),Vector2.Zero);
            m.Owner=-1;
            m.LastTouch=end>0?1:0;
            // Start from an active attack, with a striker closer to the flag than the winger.
            for(int i=0;i<22;i++)
            {
                var p=m.Players[i];
                float depth=p.Team==m.LastTouch?42:34;
                p.Position=new Vector2(end*(depth-i%4),(p.Slot-5)*4);
                if(p.Slot==0) p.Position=new Vector2(-p.Attack*49,0);
            }
            int attack=(1-m.LastTouch)*11;
            m.Players[attack+10].Position=new Vector2(44*end,26*side);
            m.Players[attack+9].Position=new Vector2(37*end,22*side);
            m.Ball=new Vector2(end*52.46f,side*20);
            m.BallVelocity=new Vector2(end*8,0);
            m.Step(Tick,default);
            Require(m.State==Phase.Playing,"partial crossing keeps play live");
            for(int n=0;n<5 && m.State==Phase.Playing;n++) m.Step(Tick,default);
            Require(m.Boundary==BoundaryKind.Corner && m.SettingUp,"deflection beyond goal line awards a corner");
            for(int n=0;n<240 && m.State==Phase.Restart;n++) m.Step(Tick,default);
            Require(m.CornerReady && m.State==Phase.Playing && m.Players[m.Owner].Attack==end,"correct corner taker");
            Require(m.Totals(attack/11).Corners==1 && m.Totals(1-attack/11).Corners==0,"one corner awarded to the attacking team");
            return m;
        }

        static void CheckCorners()
        {
            foreach(int side in new[]{-1,1})
            {
                var m=CornerFixture(1,side);
                var spot=m.Ball;
                int runner=-1;
                for(int i=1;i<=10;i++)
                    if(Math.Abs(m.Players[i].Position.Y)<10 && (runner<0 || m.Players[i].Position.X>m.Players[runner].Position.X))
                        runner=i;
                Require(runner>=0,"corner has a target inside the box");
                var start=m.Players[runner].Position;
                float clock=m.Remaining;
                for(int n=0;n<30;n++) m.Step(Tick,default);
                Require(m.Ball==spot && m.Remaining==clock && m.Players[runner].Position!=start && Math.Abs(start.Y)<10,
                    "set-piece runs begin before ball is in play");
                m.Step(Tick,new Commands{Pass=true});
                int receiver=m.IntendedReceiver;
                Require(receiver>0 && m.PassTimeLeft<.8f && m.BallMode==BallState.GroundPass,"short corner");
                for(int n=0;n<70 && m.Owner<0;n++) m.Step(Tick,default);
                Require(m.Owner==receiver,"short option can receive the ball");

                m=CornerFixture(1,side);
                m.Step(Tick,new Commands{Through=true});
                Require(m.Crossing && m.BallMode==BallState.GroundPass && m.BallVelocity.Y*side<0,
                    "driven low corner enters field");

                m=CornerFixture(-1,side);
                for(int n=0;n<120 && m.CornerReady;n++) m.Step(Tick,default);
                Require(!m.CornerReady && m.IntendedReceiver>11 && m.LastTouch==1,"opponent takes corner");
            }
            var near=CornerFixture(1,1);
            var far=CornerFixture(1,1);
            near.Step(Tick,new Commands{Shoot=true,ShotPower=.24f,Move=-Vector2.UnitY});
            far.Step(Tick,new Commands{Shoot=true,ShotPower=.9f,Move=-Vector2.UnitY,Chip=true});
            Require(near.ReceivePoint.Y>far.ReceivePoint.Y && far.BallMode==BallState.LoftPass,
                "charge reaches the far side");
            float peak=0;
            int jumps=0;
            var line=far.ReceivePoint-far.Ball;
            var origin=far.Ball;
            float curve=0;
            for(int n=0;n<160 && far.Crossing;n++)
            {
                var previous=far.Ball;
                far.Step(Tick,new Commands{Shoot=n==8,ShotPower=.7f});
                Require(Vector2.Distance(previous,far.Ball)<.65f,"continuous cross through contact");
                peak=Math.Max(peak,far.Height);
                var offset=far.Ball-origin;
                curve=Math.Max(curve,Math.Abs(offset.X*line.Y-offset.Y*line.X)/line.Length());
                foreach(var player in far.Players) if(player.Jump.Height>.1f) jumps|=1<<player.Team;
            }
            Require(peak>3 && curve>.35f && jumps==3,"curved cross prompts jumps on both teams");
            for(int n=0;n<60;n++) far.Step(Tick,default);
            foreach(var p in far.Players) Require(p.Jump.Height>=0 && p.Jump.Height<.65f,"bounded jump");
        }

        static MatchModel HighTouch(float contactHeight,int player,Commands input,float speed=12)
        {
            var m=Fixture(new Vector2(38,6),Vector2.Zero);
            m.Owner=-1;
            m.Selected=9;
            m.LastTouch=0;
            var spot=new Vector2(player==11?49:player==14?37:30,0);
            m.Players[player].Position=spot;
            m.Players[player].Facing=-Vector2.UnitX;
            m.Ball=spot-new Vector2(.55f+.25f*speed,0);
            m.BallVelocity=new Vector2(speed,0);
            m.Height=contactHeight+.34f;
            int sequence=(int)m.Players[player].Motion.Sequence;
            for(int i=0;i<30 && m.Players[player].Motion.Sequence==sequence;i++)
                m.Step(Tick,i==5?input:default);
            return m;
        }

        static void CheckAirContacts()
        {
            var shoot=new Commands{Shoot=true,ShotPower=.74f};
            var m=HighTouch(1.72f,9,shoot);
            Require(m.Players[9].Motion.Kind==MotionKind.Header && m.BallMode==BallState.Shot &&
                m.Height>1.47f && m.Ball==m.Players[9].Motion.Point,"shot command heads a reachable high ball");
            m=HighTouch(.86f,9,shoot);
            Require(m.Players[9].Motion.Kind==MotionKind.Volley && m.BallMode==BallState.Shot,"waist-high volley");
            m=HighTouch(1.76f,9,default);
            Require(m.Players[9].Motion.Kind==MotionKind.HeadControl,"soft header");
            m=HighTouch(1.24f,9,default);
            Require(m.Players[9].Motion.Kind==MotionKind.Chest && m.Owner<0,"chest touch leaves ball live");
            m=HighTouch(.82f,9,default);
            Require(m.Players[9].Motion.Kind==MotionKind.Thigh,"thigh cushion");
            m=HighTouch(1.72f,14,default);
            Require(m.Players[14].Motion.Kind==MotionKind.Header && m.BallVelocity.X<0 && m.Owner<0,
                "defensive header clears without possession");
            m=HighTouch(1.72f,9,new Commands{Pass=true,Move=Vector2.UnitX});
            Require(m.Players[9].Motion.Kind==MotionKind.Header && m.IntendedReceiver==10,
                "header redirects to a nearby teammate");
            m=HighTouch(1.48f,11,default);
            Require(m.Owner==11 && m.Players[11].Motion.Kind==MotionKind.Catch,"keeper catches manageable ball");
            m=HighTouch(1.48f,11,default,21);
            Require(m.Owner<0 && m.LastTouch==1 && m.Players[11].Motion.Kind==MotionKind.Punch &&
                m.BallVelocity.X<0,"keeper punches fast delivery away from goal");
            m=HighTouch(4.1f,9,shoot);
            Require(m.Ball.X>31 && m.Owner<0 && m.BallMode!=BallState.Shot,"no contact above reach");
        }

        static void CheckWingPlay()
        {
            foreach(bool low in new[]{false,true})
            {
                var m=Fixture(new Vector2(35,0),new Vector2(4,0));
                m.Players[9].Position=new Vector2(25,24);
                m.Ball=m.Players[9].Position+Vector2.UnitX*.5f;
                m.Step(Tick,new Commands{Lob=true,LowShot=low,Move=-Vector2.UnitY});
                for(int n=0;n<6 && m.Owner>=0;n++) m.Step(Tick,default);
                Require(m.Crossing && m.IntendedReceiver==10 && m.ReceivePoint.X>35,
                    "early cross anticipates the runner");
                Require(m.Players[9].Motion.Kind==MotionKind.Cross,"cross cue at release");
                var point=m.ReceivePoint;
                m.Players[10].Position=new Vector2(-30,-20);
                for(int i=11;i<22;i++) m.Players[i].Position=new Vector2(-42,(i-16)*4);
                float peak=0;
                for(int n=0;n<160 && m.PassTimeLeft>Tick;n++)
                {
                    m.Step(Tick,default);
                    peak=Math.Max(peak,m.Height);
                }
                Require(Vector2.Distance(m.Ball,point)<.65f && m.Owner<0,"flight stays independent of receiver");
                Require(low?peak<.3f:peak>2.5f,"driven and lofted delivery profiles");
                if(!low)
                {
                    uint count=m.BounceSoundSequence;
                    for(int n=0;n<40 && m.BounceSoundSequence==count;n++) m.Step(Tick,default);
                    Require(m.BounceSoundSequence>count,"missed cross bounces");
                    m.Step(Tick,default);
                    Require(m.Height>MatchModel.BallRadius,"ball rises after bounce");
                }
            }
        }

        static MatchModel Trip(float x,bool slide,bool clear=false,int sign=1,int cautions=0,bool sideOn=false)
        {
            var m=Fixture(new Vector2(-15,18),Vector2.Zero);
            int carrier=sign>0?9:20;
            int defender=sign>0?14:3;
            int defending=m.Players[defender].Team;
            for(int i=0;i<22;i++)
            {
                var p=m.Players[i];
                float depth=p.Team==defending && (!clear || p.Slot==0)?48:2;
                p.Position=new Vector2(depth*sign,(p.Slot-5)*3);
                p.Velocity=Vector2.Zero;
            }
            var runner=m.Players[carrier];
            runner.Position=new Vector2(x*sign,0);
            runner.Facing=Vector2.UnitX*sign;
            var marker=m.Players[defender];
            var approach=sideOn?Vector2.UnitY:runner.Facing;
            marker.Position=runner.Position-approach*1.15f;
            marker.Facing=approach;
            marker.Cautions=cautions;
            if(sign<0) marker.Velocity=runner.Facing*6;
            m.Owner=carrier;
            m.Selected=sign>0?carrier:defender;
            m.LastTouch=runner.Team;
            m.Ball=runner.Position+runner.Facing*.51f;
            marker.Tackle.Begin(marker,carrier,approach,slide,m.Height);
            for(int n=0;n<25 && !m.TakingKick;n++) m.Step(Tick,default);
            Require(m.TakingKick,"late foot catches runner before ball");
            return m;
        }

        static void WaitForKick(MatchModel m)
        {
            for(int n=0;n<900 && !m.Ready;n++)
            {
                var start=m.Ball;
                m.Step(Tick,default);
                Require(Vector2.Distance(m.Ball,start)<.33f,"dead ball returns continuously");
            }
            Require(m.Ready && m.Ball==m.KickSpot,"restart formation ready");
        }

        static void CheckAdvantageAndCards()
        {
            var m=Fixture(new Vector2(-10,12),Vector2.Zero);
            var runner=m.Players[9];
            var marker=m.Players[14];
            runner.Velocity=Vector2.UnitX*3;
            marker.Position=new Vector2(-.88f,0);
            marker.Facing=Vector2.UnitX;
            marker.Velocity=Vector2.UnitX*4;
            marker.Tackle.Begin(marker,9,Vector2.UnitX,false,m.Height);
            for(int n=0;n<20 && !m.Advantage;n++)
                m.Step(Tick,new Commands{Move=Vector2.UnitX*.53f});
            Require(m.Advantage && !m.TakingKick,"advantage when the runner stays up");
            m.Owner=15;
            m.Step(Tick,default);
            Require(!m.Advantage && m.Kick==RestartType.Direct,"advantage recalled on immediate turnover");

            m=Trip(12,true,false,1,1);
            Require(m.Players[14].SentOff && m.Players[14].Cautions==2 && m.Card==Sanction.Red,
                "second yellow sends off offender");
            WaitForKick(m);
            m.Step(Tick,new Commands{Pass=true});
            for(int n=0;n<90 && m.TakingKick;n++) m.Step(Tick,default);
            Require(m.IntendedReceiver>=0 && m.BallMode==BallState.GroundPass,
                "short free kick after dismissal");
            for(int n=0;n<120;n++)
            {
                m.Step(Tick,default);
                Require(m.Owner!=14 && m.IntendedReceiver!=14 && m.Nearest(1,m.Players[14].Position)!=14,
                    "dismissed player excluded from active play");
            }
        }

        static void CheckDiscipline()
        {
            var m=Trip(26,true);
            Require(m.Kick==RestartType.Direct && m.Card==Sanction.Yellow &&
                m.Players[14].Cautions==1,"reckless slide cautioned");
            WaitForKick(m);
            Require(m.WallCount>=3,"wall in shooting range");
            foreach(var p in m.Players)
                if(p.Team==1 && !p.SentOff)
                    Require(Vector2.Distance(m.KickSpot,p.Position)>=9.14f,"defenders respect free-kick distance");
            m.Step(Tick,new Commands{Contact=new Vector2(.7f,-.45f)});
            var curve=m.Preview(.35f,.64f);
            m.Step(Tick,new Commands{Shoot=true,ShotPower=.64f,Contact=new Vector2(.7f,-.45f)});
            for(int n=0;n<80 && m.TakingKick;n++) m.Step(Tick,default);
            Require(m.BallMode==BallState.Shot && m.Ball==m.KickSpot,"run-up releases at spot");
            for(int n=0;n<21 && m.BallMode==BallState.Shot;n++) m.Step(Tick,default);
            Require(m.BallMode!=BallState.Shot || Math.Abs(m.Ball.Y-curve.Z)<.08f,"spin matches preview");

            m=Trip(28,false,true);
            Require(m.Players[14].SentOff && m.Card==Sanction.Red,"denied clear chance outside area");
            Require(m.Totals(1).Fouls==1 && m.Totals(0).Fouls==0,"report attributes the offence");
            m.NewMatch();
            Require(!m.Players[14].SentOff && m.Players[14].Cautions==0,"new match clears sanctions");
            Require(m.Totals(1).Fouls==0 && m.Totals(0).PossessionSeconds==0,"new match clears the report");
            m=Trip(38,false,true,sideOn:true);
            Require(m.Kick==RestartType.Penalty && m.Card==Sanction.Yellow && !m.Players[14].SentOff,
                "denial in the box while challenging for the ball is cautioned");
            m=Trip(38,false,true);
            Require(m.Kick==RestartType.Penalty && m.Card==Sanction.Red,"denial from behind with no play on ball");
        }

        static void CheckOffside()
        {
            var m=Fixture(new Vector2(41,0),Vector2.Zero);
            m.Players[9].Position=new Vector2(28,0);
            m.Ball=new Vector2(28.5f,0);
            for(int i=11;i<22;i++) m.Players[i].Position=new Vector2(i==11?49:35,17+i%11);
            m.Pass(9,Vector2.UnitX);
            Require((m.OffsideMask&(1<<10))!=0 && !m.TakingKick,"position alone does not stop play");
            for(int i=11;i<22;i++) m.Players[i].Position.X=48;
            for(int n=0;n<80 && !m.TakingKick;n++) m.Step(Tick,default);
            Require(m.Offsides==1 && m.Kick==RestartType.Indirect && m.LastTouch==1,
                "intervention judged against the line at release");
            WaitForKick(m);
            for(int n=0;n<150 && m.TakingKick;n++) m.Step(Tick,default);
            Require(m.IntendedReceiver>=11,"opponent plays indirect restart");
            m=Fixture(new Vector2(38,0),Vector2.Zero);
            m.Pass(9,Vector2.UnitX);
            Require(m.OffsideMask==0,"level attacker is onside");
        }

        static void CheckPenalties()
        {
            foreach(int sign in new[]{1,-1})
            {
                var m=Trip(39,sign<0,false,sign);
                Require(m.Kick==RestartType.Penalty,"inside-area trip awards penalty");
                WaitForKick(m);
                int keeper=sign>0?11:0;
                Require(Math.Abs(m.Players[keeper].Position.X-sign*MatchModel.HalfLength)<.06f &&
                    Math.Abs(m.KickSpot.X-sign*41.5f)<.001f,"goal line and penalty mark");
                for(int i=0;i<22;i++)
                    if(i!=m.Owner && i!=keeper)
                        Require(m.Players[i].Position.X*sign<41.5f &&
                            Vector2.Distance(m.KickSpot,m.Players[i].Position)>=9.15f,"penalty exclusion");
                var aim=new Vector2(.8f,.25f);
                for(int n=0;n<33;n++) m.Step(Tick,new Commands{Move=aim});
                m.Step(Tick,new Commands{Charge=true,Move=aim});
                if(sign>0) Require(m.Precision<.01f,"small timing ring captured on press");
                for(int n=0;n<120 && m.TakingKick;n++)
                    m.Step(Tick,new Commands{Move=aim,Shoot=n==12,ShotPower=.7f});
                Require(m.BallMode==BallState.Shot && m.BallVelocity.X*sign>0,"penalty runs up and strikes forward");
                if(sign<0) Require(m.Players[0].Motion.Kind==MotionKind.Dive,"manual goalkeeper commits");
                for(int n=0;n<90 && m.BallMode==BallState.Shot;n++) m.Step(Tick,default);
                Require(m.BallMode!=BallState.Shot,"penalty resolves");
            }
        }

        static void CheckManualSave()
        {
            foreach(int side in new[]{-1,0,1})
            {
                var m=Trip(39,true,false,-1);
                WaitForKick(m);
                for(int n=0;n<180 && (m.TakingKick || m.BallMode==BallState.Shot);n++)
                    m.Step(Tick,new Commands{Move=new Vector2(side,0)});
                if(side<0) Require(m.LastTouch==0 && m.Owner<0 && m.Goals[1]==0,
                    "well-directed dive parries a reachable penalty");
                else Require(m.Goals[1]==1,"keeper cannot correct a wrong commitment in flight");
            }
        }

        static void CheckWallAndDelivery()
        {
            var m=Trip(25,false);
            WaitForKick(m);
            int wall=m.WallMask;
            m.Step(Tick,new Commands {Shoot=true,ShotPower=.7f,Move=-Vector2.UnitY});
            bool jumped=false;
            for(int n=0;n<140 && (m.TakingKick || m.BallMode==BallState.Shot);n++)
            {
                m.Step(Tick,default);
                for(int i=0;i<22;i++)
                    if((wall&(1<<i))!=0 && m.Players[i].Jump.Height>.06f) jumped=true;
            }
            Require(jumped && m.LastTouch==1 && (wall&(1<<m.LastPasser))!=0,
                "a low free kick meets a jumping wall physically");

            m=Trip(20,false);
            WaitForKick(m);
            m.Step(Tick,new Commands{Lob=true});
            for(int n=0;n<100 && m.TakingKick;n++)m.Step(Tick,default);
            Require(m.BallMode==BallState.LoftPass && m.IntendedReceiver>=0,
                "lofted delivery from a stationary free kick");
        }

        [MenuItem("Footera/Run gameplay checks")]
        public static void Run()
        {
            CheckClubs();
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
            CheckAnimationTiming();
            CheckAnticipation();
            CheckSplitRun();
            CheckCrossGoal(1,false);
            CheckCrossGoal(-1,true);
            CheckFirstTimeFinish();
            foreach(float angle in new[]{45f,90f,180f})
                Require(CheckCut(angle,false)<CheckCut(angle,true),"close control turns faster than sprint");
            CheckLateDirection();
            CheckGroundControl();
            CheckDefenderSwitch();
            CheckFirstTimeChain();
            MovingTouch(false,1);
            Require(MovingTouch(true,1)>MovingTouch(true,-1)+.12f,"manual adjustment changes through-ball approach");
            CheckChangeOfPace();
            CheckShield();
            CheckDuel(false);
            CheckDuel(true);
            CheckManualChallenge();
            CheckRecoveryRuns();
            CheckLaneBlock();
            CheckShoulderAndPass();
            CheckCollectiveAI();
            CheckMobileGestures();
            CheckTeamShape();
            CheckCrowdedFormation();
            CheckCollectivePlan();
            CheckHelper();
            CheckAttackingChoices();
            CheckContextualPlay();
            CheckKeeperInitiative();
            CheckKeeperContacts();
            CheckCorners();
            CheckBoundaries();
            CheckAirContacts();
            CheckWingPlay();
            CheckDiscipline();
            CheckAdvantageAndCards();
            CheckOffside();
            CheckPenalties();
            CheckManualSave();
            CheckWallAndDelivery();
            Debug.Log("Footera gameplay checks passed.");
        }
    }
}
