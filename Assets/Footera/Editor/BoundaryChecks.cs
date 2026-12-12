using System;
using System.Numerics;

namespace Footera.Editor
{
    public static partial class GameplayChecks
    {
        static MatchModel ExitFixture(int team,int side,BoundaryKind kind,bool high=false)
        {
            var m=new MatchModel();
            for(int i=0;i<75;i++) m.Step(Tick,default);
            int end=(team==0?1:-1)*(kind==BoundaryKind.Corner?1:-1);
            bool lateral=kind==BoundaryKind.ThrowIn;
            m.LastTouch=1-team;
            m.Owner=-1;
            m.Ball=lateral?new Vector2(6,34*side):new Vector2(end*52.5f,side*18);
            m.BallVelocity=lateral?new Vector2(3,side*9):new Vector2(9*end,side*2);
            m.Height=high?2.8f:MatchModel.BallRadius;
            for(int i=0;i<22;i++)
            {
                var p=m.Players[i];
                if(p.Slot==0) { p.Velocity=new Vector2(0,5); continue; }
                p.Position=new Vector2(lateral?i-11:end*(30+i%8),(p.Slot-5)*4);
                p.Velocity=new Vector2(5,0);
            }
            m.Players[team*11+7].Position=lateral?new Vector2(4,27*side):new Vector2(41*end,26*side);
            m.Step(Tick,default);
            Require(!m.SettingUp && m.State==Phase.Playing,"partial crossing remains in play");
            m.Step(Tick,default);
            Require(m.SettingUp && m.Stage==BoundaryStage.Exit && m.Boundary==kind,"exit classification");
            Require(m.Players[m.BoundaryTaker].Team==team && side*m.RestartSpot.Y>0,"team and restart side");
            if(lateral) Require(Math.Abs(m.RestartSpot.X-6-MatchModel.BallRadius/3)<.001f,"interpolated throw location");
            return m;
        }

        static void CheckBoundaryFlow(int team,int side,BoundaryKind kind,bool skip)
        {
            var m=ExitFixture(team,side,kind,true);
            int id=m.BoundaryTaker;
            var p=m.Players[id];
            var clock=m.Remaining;
            uint whistles=m.Whistles;
            var ball=m.Ball;
            var speed=p.Velocity.Length();
            int ticks=0, stages=0;
            float signal=0, reach=0, place=0;
            while(m.SettingUp && ++ticks<310)
            {
                stages|=1<<(int)m.Stage;
                Require(m.Owner==-1 && m.IntendedReceiver==-1 && !m.CornerReady,"no contest before setup");
                var before=m.Ball;
                var runner=p.Position;
                m.Step(Tick,new Commands{Skip=skip && ticks==1,Switch=true,Pass=true,Shoot=true,Tackle=true});
                Require(m.Remaining==clock && m.Fouls==0 && !p.Tackle.Active,"clock and challenges locked");
                Require(Vector2.Distance(runner,p.Position)<(skip?.8f:.3f),"continuous taker approach");
                Require(Vector2.Distance(before,m.Ball)<(skip?2.4f:.8f),"continuous return");
                if(ticks==1) Require(m.Ball!=ball && m.Height>2 && p.Velocity.Length()>0 &&
                    p.Velocity.Length()<speed,"outgoing flight and gradual brake");
                if(!skip && ticks==60) Require(m.Stage==BoundaryStage.Preparation && m.BounceSoundSequence>0,
                    "full second of loose flight including bounce");
                signal=Math.Max(signal,m.SignalWeight);
                reach=Math.Max(reach,m.ReachWeight);
                place=Math.Max(place,m.PlaceWeight);
            }
            const int expected=(1<<(int)BoundaryStage.Exit) | (1<<(int)BoundaryStage.Stoppage) |
                (1<<(int)BoundaryStage.Preparation) | (1<<(int)BoundaryStage.Positioning);
            Require(stages==expected && signal>.8f && reach>.8f && m.Whistles==whistles+1,"ordered stages and one signal");
            Require(m.Stage==BoundaryStage.Ready && m.Owner==id && m.BallVelocity==Vector2.Zero,"only the taker is ready");
            Require(skip?ticks<100:ticks>=120 && ticks<=240,"normal and expedited duration");
            if(kind==BoundaryKind.ThrowIn)
                Require(p.Position.Y*side>34 && m.Height>2 && m.SignalDirection.X==p.Attack,"two hands above head outside line");
            else Require(m.Height==MatchModel.BallRadius && Vector2.Distance(m.Ball,m.RestartSpot)<.001f &&
                place>.75f && (kind==BoundaryKind.Corner || p.Slot==0),"placed corner or keeper restart");
            foreach(var other in m.Players)
            {
                if(other.Team==team || other.SentOff) continue;
                if(kind==BoundaryKind.GoalKick)
                    Require(other.Position.X*other.Attack<36 || Math.Abs(other.Position.Y)>20.16f,"opponents outside penalty area");
                else Require(Vector2.Distance(m.RestartSpot,other.Position)>=(kind==BoundaryKind.Corner?9.15f:2),
                    "opponents respect restart distance");
            }
            m.Pass(id,Vector2.UnitX);
            m.Shoot(id,Vector2.UnitX);
            m.Step(Tick,default);
            Require(m.Owner==id && m.Stage==BoundaryStage.Ready,"skip and direct actions cannot release ball");
            for(int i=0;i<80 && m.Stage!=BoundaryStage.None;i++)
                m.Step(Tick,new Commands{Pass=team==0,Move=-Vector2.UnitY*side});
            Require(m.Stage==BoundaryStage.None && m.LastPasser==id && m.Owner==-1 &&
                m.IntendedReceiver>=0 && m.OffsideMask==0 && m.Remaining==clock,"legal restart exactly once");
            if(kind==BoundaryKind.ThrowIn)
                Require(p.Motion.Kind==MotionKind.ThrowIn && m.Height>1.6f && m.BallVelocity.Y*side<0,"overhead throw travels inward");
            var position=p.Position;
            m.Step(Tick,default);
            Require(m.Remaining<clock && m.Whistles==whistles+1 && Vector2.Distance(position,p.Position)<.3f,
                "smooth return to play with no duplicate whistle");
        }

        static float CheckNetReturn(int end,float speed,float height)
        {
            var m=Fixture(Vector2.Zero,Vector2.Zero);
            m.Owner=-1;
            m.LastTouch=end>0?0:1;
            m.Ball=new Vector2(end*(MatchModel.HalfLength-.05f),0);
            m.BallVelocity=new Vector2(end*speed,0);
            m.Height=height;
            for(int i=0;i<3 && m.State==Phase.Playing;i++) m.Step(Tick,default);
            Require(m.State==Phase.Celebrating && m.NetImpactSequence==0,"line crossing precedes net contact");
            const float contact=MatchModel.HalfLength+MatchModel.GoalDepth-MatchModel.BallRadius;
            float peak=0;
            for(int i=0;i<100;i++)
            {
                m.Step(Tick,default);
                float stretch=m.Ball.X*end-contact;
                if(stretch>0) Require(m.NetImpactSequence==1,"one impact during compression");
                peak=Math.Max(peak,stretch);
            }
            Require(peak>.1f && peak<1.4f && m.NetImpactSequence==1 && m.NetImpactNormal.X*end>.99f &&
                m.Ball.X*end<contact && m.Ball.X*end>MatchModel.HalfLength &&
                m.Goals[0]+m.Goals[1]==1,"net yields and returns the ball inside the goal");
            return peak;
        }

        static void CheckGoalLine(int end)
        {
            float hard=CheckNetReturn(end,30,1.27f);
            Require(hard>CheckNetReturn(end,14,1.27f)+.35f && hard>CheckNetReturn(end,30,MatchModel.BallRadius),
                "net yields more to a stronger shot away from the anchors");
            foreach(float h in new[]{MatchModel.BallRadius,MatchModel.GoalHeight,3.5f})
            {
                var m=Fixture(Vector2.Zero,Vector2.Zero);
                m.Owner=-1;
                m.LastTouch=end==1?0:1;
                m.Ball=new Vector2(end*52.45f,0);
                m.BallVelocity=new Vector2(end*11,0);
                m.Height=h;
                m.Step(Tick,default);
                Require(m.State==Phase.Playing && m.Stage==BoundaryStage.None,"ball overlaps goal line");
                m.Step(Tick,default);
                if(h==MatchModel.GoalHeight)
                    Require(m.PostSoundSequence==1 && m.BallVelocity.X*end<0 && !m.SettingUp,"bar rebounds before exit");
                else if(h>MatchModel.GoalHeight)
                    Require(m.Boundary==BoundaryKind.GoalKick,"above the bar");
                else Require(m.State==Phase.Celebrating && m.Goals[m.LastTouch]==1 && m.Stage==BoundaryStage.None,
                    "legal goal retains celebration");
            }
            var thrown=ExitFixture(0,1,BoundaryKind.ThrowIn);
            for(int n=0;n<150 && thrown.Stage!=BoundaryStage.None;n++)
                thrown.Step(Tick,new Commands{Skip=true,Pass=true});
            Require(thrown.LastPasser>=0 && !thrown.IndirectSignal,"throw is not an indirect free kick");
            // Force the next swept segment to enter either goal without an intervening touch.
            thrown.Ball=new Vector2(52.45f*end,0);
            thrown.BallVelocity=new Vector2(21*end,0);
            thrown.Height=1;
            thrown.Step(Tick,default);
            Require(thrown.Boundary==(end>0?BoundaryKind.GoalKick:BoundaryKind.Corner) &&
                thrown.Goals[0]+thrown.Goals[1]==0,"no goal directly from a throw");
        }

        static void CheckBoundaries()
        {
            CheckGoalLine(1);
            CheckGoalLine(-1);
            foreach(var kind in new[]{BoundaryKind.ThrowIn,BoundaryKind.GoalKick,BoundaryKind.Corner})
            {
                for(int team=0;team<2;team++)
                foreach(int side in new[]{-1,1})
                foreach(bool skip in new[]{false,true}) CheckBoundaryFlow(team,side,kind,skip);
                var idle=ExitFixture(0,1,kind);
                for(int n=0;n<1040 && idle.Stage!=BoundaryStage.None;n++) idle.Step(Tick,default);
                Require(idle.Stage==BoundaryStage.None && idle.LastPasser>=0,"idle taker has a bounded recovery");
                var reset=ExitFixture(1,-1,kind);
                reset.NewMatch();
                Require(reset.Stage==BoundaryStage.None && reset.BoundaryTaker<0 && reset.Remaining==MatchModel.Duration,
                    "new match clears pending placement");
            }
            foreach(int end in new[]{-1,1})
            foreach(int side in new[]{-1,1})
            foreach(bool lateral in new[]{false,true})
            {
                var m=Fixture(Vector2.Zero,Vector2.Zero);
                m.Owner=-1;
                m.LastTouch=end>0?1:0;
                m.Ball=new Vector2(end*(52.5f+(lateral?0:.1f)),side*(34+(lateral?.1f:0)));
                m.BallVelocity=new Vector2(20*end,20*side);
                m.Step(Tick,default);
                Require(m.Boundary==(lateral?BoundaryKind.ThrowIn:BoundaryKind.Corner),"earliest full crossing at flag");
            }
        }
    }
}
