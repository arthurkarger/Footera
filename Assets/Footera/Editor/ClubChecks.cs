using System;
using System.Numerics;
using UnityEditor;
using Debug=UnityEngine.Debug;

namespace Footera.Editor
{
    public static partial class GameplayChecks
    {
        static void CheckClubs()
        {
            Require(Clubs.Count>=20,"club catalogue");
            for(int i=0;i<Clubs.Count;i++)
            {
                var c=Clubs.At(i);
                Require(Clubs.Find(c.Code)==i && c.Ovr>=1 && c.Ovr<=99,"unique club code and valid OVR");
                Require(c.Home.Shirt!=c.Away.Shirt && c.Keeper.Shirt!=c.Home.Shirt,"distinct kit options");
                for(int j=0;j<i;j++) Require(c.Badge!=Clubs.At(j).Badge,"unique crest");
                Require(Clubs.Cycle(Clubs.Cycle(i,1,false),-1,false)==i,"club picker wraps within league");
                int first=Clubs.Cycle(i,1,true);
                Require(Clubs.At(first).League!=c.League && Clubs.At(Clubs.Cycle(first,-1,true)).League==c.League,
                    "league navigation");
                var m=new MatchModel(c,c);
                for(int j=0;j<11;j++)
                    Require(m.Players[j].Anchor==-m.Players[j+11].Anchor,"formation mirrors across sides");
            }
            // Identical inputs in clear space must yield identical running mechanics.
            var strong=Clubs.At(Clubs.Find("ARS"));
            var lower=Clubs.At(Clubs.Find("CHA"));
            var a=new MatchModel(strong,lower);
            var b=new MatchModel(lower,strong);
            for(int i=0;i<2;i++)
            {
                var m=i==0?a:b;
                for(int n=0;n<75;n++) m.Step(Tick,default);
                for(int id=0;id<22;id++) if(id!=9)
                    m.Players[id].Position=new Vector2(id<11?-40:40,(id%11-5)*5);
                m.Owner=m.Selected=9;
                m.Players[9].Position=Vector2.Zero;
                m.Players[9].Velocity=Vector2.Zero;
                m.Ball=new Vector2(.6f,0);
            }
            var input=new Commands{Move=Vector2.UnitX,Sprint=true};
            for(int n=0;n<70;n++)
            {
                a.Step(Tick,input); b.Step(Tick,input);
                Require(a.Owner==9 && b.Owner==9 && a.Selected==9 && b.Selected==9 &&
                    Vector2.DistanceSquared(a.Players[9].Position,b.Players[9].Position)<.0001f,
                    "OVR cannot accelerate or steer the manual runner");
            }
        }

#if UNITY_EDITOR
        [MenuItem("Footera/Compare club ratings")]
        public static void CompareClubs()
        {
            // Same tactic, same seed per pair, alternate the team taking kick-off.
            // Keep results descriptive. No team must win an individual match.
            foreach(string code in new[]{"ARS","CHA","RMA","FLA"})
            {
                var basis=Clubs.At(Clubs.Find(code));
                var high=basis.WithTestRating(90);
                var low=basis.WithTestRating(65);
                int[] shots=new int[2], goals=new int[2], wins=new int[2], passes=new int[2], onTarget=new int[2];
                for(int n=0;n<32;n++)
                {
                    int home=n%2;
                    var m=new MatchModel(home==0?high:low,home==0?low:high,(uint)(19937+n/2*83724311)){SimulateBoth=true};
                    for(int t=0;t<40000 && m.State!=Phase.Finished;t++) m.Step(Tick,default);
                    Require(m.State==Phase.Finished && !float.IsNaN(m.Ball.X),"club match finishes");
                    for(int side=0;side<2;side++)
                    {
                        int rank=home^side;
                        var stats=m.Totals(side);
                        shots[rank]+=stats.Shots;
                        passes[rank]+=stats.Passes;
                        onTarget[rank]+=stats.OnTarget;
                        goals[rank]+=m.Goals[side];
                        if(m.Goals[side]>m.Goals[1-side]) wins[rank]++;
                    }
                }
                Debug.Log($"{basis.StyleName} 90 × 65, 32 jogos. Vitórias {wins[0]}–{wins[1]}, gols {goals[0]}–{goals[1]}, " +
                    $"finalizações {shots[0]}–{shots[1]}, no alvo {onTarget[0]}–{onTarget[1]}, passes {passes[0]}–{passes[1]}.");
                Require(shots[0]>shots[1] && shots[1]>0 && onTarget[0]>onTarget[1],"OVR changes chance creation");
            }
        }
#endif
    }
}
