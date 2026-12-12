using System;
using Vector2=System.Numerics.Vector2;

namespace Footera.Editor
{
    public static partial class GameplayChecks
    {
        static void CheckCollectivePlan()
        {
            for(int team=0;team<2;team++)
            foreach(int side in new[]{-1,1})
            {
                var m=new MatchModel();
                var b=new TeamBrain();
                int sign=team==0?1:-1, start=11*team, opposition=11-start;
                m.Owner=start+(side*sign>0?8:5);
                m.LastTouch=team;
                m.Ball=new Vector2(42*sign,23*side);
                for(int n=1;n<11;n++)
                {
                    // Begin with overlapping runs rather than a pre-spaced fixture.
                    m.Players[start+n].Position=new Vector2((n<5?16:40)*sign,n*.17f);
                    m.Players[opposition+n].Position=new Vector2(46*sign,-n*.23f);
                }
                m.Players[m.Owner].Position=m.Ball;
                int manual=opposition+1;
                m.Players[manual].Position=new Vector2(37*sign,11*side);
                b.Plan(m,Tick,manual,true);
                int occupied=0,press=0,mask=0;
                var previous=(TeamBrain.Station[])b.Stations.Clone();
                for(int i=0;i<22;i++)
                {
                    var z=b.Stations[i];
                    if(z!=TeamBrain.Station.None)
                    {
                        int bit=1<<(int)z;
                        Require((occupied&bit)==0,"one owner per tactical station");
                        occupied|=bit;
                    }
                    if(b.Roles[i]==TeamBrain.Role.Press) press++;
                    if(b.Marked[i]>=0)
                    {
                        int bit=1<<b.Marked[i];
                        Require((mask&bit)==0,"exclusive marking");
                        mask|=bit;
                    }
                    if(i==manual || m.Players[i].Slot==0) continue;
                    for(int j=i+1;j<(i/11+1)*11;j++)
                        Require(Vector2.DistanceSquared(b.Target[i],b.Target[j])>8.9f,"separate box destinations");
                }
                foreach(var z in new[]{TeamBrain.Station.NearPost,TeamBrain.Station.FarPost,
                    TeamBrain.Station.Edge,TeamBrain.Station.Spot,TeamBrain.Station.Switch})
                    Require((occupied&(1<<(int)z))!=0,"missing complementary run");
                Require(press==1 && b.Roles[manual]==TeamBrain.Role.Manual &&
                    b.Target[manual]==m.Players[manual].Position,"one presser and manual autonomy");
                for(int n=0;n<25;n++)
                {
                    m.Ball.Y+=n%2==0?.04f:-.04f;
                    b.Plan(m,Tick,manual,true);
                }
                for(int i=start+1;i<start+11;i++)
                    Require(previous[i]==b.Stations[i],"short fluctuations preserve runs");
                var kick=CornerFixture(sign,side);
                for(int n=0;n<24;n++) kick.Step(Tick,default);
                Require(!CrowdedBox(kick,sign),"corner runs leave distinct lanes");
            }
        }

        // Measure positions after movement, not the planner's destinations.
        // Exclude the keeper and the deliberate proximity of the free-kick wall.
        static bool CrowdedBox(MatchModel m,int sign)
        {
            for(int i=0;i<22;i++)
            {
                var p=m.Players[i];
                if(p.SentOff || p.Slot==0 || p.Position.X*sign<36 || Math.Abs(p.Position.Y)>20.16f ||
                    (m.WallMask&(1<<i))!=0) continue;
                int count=0;
                for(int j=p.Team*11+1;j<p.Team*11+11;j++)
                {
                    if(i==j || m.Players[j].SentOff || (m.WallMask&(1<<j))!=0) continue;
                    if(Vector2.DistanceSquared(p.Position,m.Players[j].Position)<16 && ++count>=2)
                        return true;
                }
            }
            return false;
        }
    }
}
