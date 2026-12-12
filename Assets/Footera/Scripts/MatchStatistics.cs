using System;
using System.Numerics;

namespace Footera
{
    // Event counters for the match report. Nothing in simulation reads these values.
    public struct TeamTotals
    {
        public float PossessionSeconds { get; internal set; }
        public int Shots { get; internal set; }
        public int OnTarget { get; internal set; }
        public int Passes { get; internal set; }
        public int Tackles { get; internal set; }
        public int Fouls { get; internal set; }
        public int Corners { get; internal set; }
    }

    public sealed partial class MatchModel
    {
        readonly TeamTotals[] report=new TeamTotals[2];
        public TeamTotals Totals(int team) => report[team];
        int pendingShot=-1;

        void RecordShot(int team)
        {
            report[team].Shots++;
            pendingShot=team;
        }

        void RecordOnTarget(int team)
        {
            if(pendingShot!=team) return;
            report[team].OnTarget++;
            pendingShot=-1;
        }

        // Only on actual keeper contact. A goalkeeper can also catch a wide shot.
        // Continue a copy of the incoming trajectory up to the goal, before a
        // parry changes velocity. The same shot cannot count twice on a rebound.
        void RecordSave(int keeperTeam)
        {
            if(pendingShot!=1-keeperTeam || BallMode!=BallState.Shot) return;
            int sign=keeperTeam==0?-1:1;
            var position=Ball;
            var velocity=BallVelocity;
            var spin=bend;
            float height=Height, lift=verticalSpeed;
            for(int i=0;i<90 && velocity.X*sign>0;i++)
            {
                var last=position;
                float old=height;
                IntegrateBall(ref position,ref velocity,ref height,ref lift,ref spin,1f/30,dip);
                if(position.X*sign<HalfLength) continue;
                float t=Bound((HalfLength-sign*last.X)/Math.Max(.00001f,sign*(position.X-last.X)),0,1);
                const float frame=BallRadius+.055f;
                if(Math.Abs(last.Y+(position.Y-last.Y)*t)<GoalHalf-frame &&
                    old+(height-old)*t<GoalHeight-frame) RecordOnTarget(1-keeperTeam);
                break;
            }
        }
    }
}
