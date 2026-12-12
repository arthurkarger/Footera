using System;
using System.Numerics;

namespace Footera
{
    public sealed partial class MatchModel
    {
        public MatchModel(Club home,Club visitor,uint seed=317)
        {
            strikeSeed=seed;
            for(int i=0;i<Players.Length;i++)
            {
                int slot=i%11;
                var club=i<11?home:visitor;
                var p=new Footballer {Team=i/11,Slot=slot,Club=club};
                if(club!=null) p.Anchor=club.Anchor(slot)*p.Attack;
                else
                {
                    // Neutral 4-4-2 used by the isolated mechanics fixtures.
                    float x=slot==0?-49:slot<=4?-29:slot<=8?-10:12;
                    float z=slot==0?0:slot<=4?(slot-2.5f)*14:slot<=8?(slot-6.5f)*14:(slot-9.5f)*16;
                    p.Anchor=new Vector2(x,z)*p.Attack;
                }
                Players[i]=p;
            }
            NewMatch();
        }

        public Club Side(int team) => Players[team*11].Club;
#if UNITY_EDITOR
        // Used by the paired full-match checks. No autoplay switch in a player build.
        public bool SimulateBoth { get; set; }
#else
        bool SimulateBoth => false;
#endif
        float Variation()
        {
            strikeSeed=unchecked(strikeSeed*1664525u+1013904223u);
            return (strikeSeed>>8)/8388607.5f-1;
        }

        // Apply placement error once, before solving the physical delivery. Close
        // ground passes under no pressure stay easy, even for modest teams.
        Vector2 PlacePass(Footballer p,Vector2 point,bool difficult)
        {
            if(p.Club==null) return point;
            var path=point-Ball;
            float distance=path.Length();
            if(distance<2) return point;
            var axis=path/distance;
            float turn=1-Vector2.Dot(p.Facing,axis);
            float space=Vector2.Distance(p.Position,Players[Nearest(1-p.Team,p.Position)].Position);
            float stress=Bound((3.4f-space)*.4f,0,1)+turn*.45f+p.Dribble.Imbalance;
            float spread=(.11f+distance*(difficult?.067f:.043f))*(.65f+stress)*(1.09f-p.Club.Skill);
            return ClampField(point+(new Vector2(-axis.Y,axis.X)*Variation()+axis*(Variation()*.48f))*
                Math.Min(spread,distance*.17f),.3f);
        }
    }
}
