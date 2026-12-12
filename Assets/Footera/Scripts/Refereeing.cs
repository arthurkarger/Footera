using System;
using System.Numerics;

namespace Footera
{
    public enum Sanction { None, Yellow, Red }
    public enum RestartType { None, Direct, Indirect, Penalty }

    public sealed partial class MatchModel
    {
        public readonly Footballer Referee=new Footballer { Slot=12,Team=2 };
        public uint Whistles { get; private set; }
        public Sanction Card { get; private set; }
        public Sanction DisplayCard => Card==Sanction.Red && Booked>=0 &&
            Players[Booked].Cautions==2 && CardTime>1.16f?Sanction.Yellow:Card;
        public int Booked { get; private set; }=-1;
        public float CardTime { get; private set; }
        public bool Advantage => advantageTime>0;
        public bool IndirectSignal => Kick==RestartType.Indirect || (indirectKicker>=0 && !fromThrow);
        public int OffsideMask { get; private set; }
        public int Fouls { get; private set; }
        public int Offsides { get; private set; }
        readonly int[] deferred=new int[22];
        int exemptPasser=-1, indirectKicker=-1, restartKicker=-1;
        float advantageTime;
        Foul pendingFoul;

        struct Foul
        {
            public int Player, Team;
            public Vector2 Spot;
            public bool Penalty, Denial, Promising, Challenge, Reckless, Dangerous;
            public Sanction PenaltyCard(bool playedOn,bool scored)
            {
                if(Dangerous) return Sanction.Red;
                if(Denial && !playedOn && !(Penalty && Challenge)) return Sanction.Red;
                if(Reckless || (Denial && !scored) || (Promising && !playedOn && !(Penalty && Challenge)))
                    return Sanction.Yellow;
                return Sanction.None;
            }
        }

        void ResetRules()
        {
            foreach(var p in Players)
            {
                p.SentOff=false;
                p.Cautions=0;
                p.Fallen=0;
            }
            Array.Clear(deferred,0,deferred.Length);
            Array.Clear(priorSide,0,priorSide.Length);
            Referee.Position=new Vector2(-6,-7);
            Referee.Facing=Vector2.UnitX;
            Referee.Velocity=Vector2.Zero;
            Referee.Motion=default;
            Offsides=Fouls=OffsideMask=0;
            CardTime=advantageTime=0;
            Card=Sanction.None;
            Booked=-1;
            ClearRestart();
        }

        void MoveReferee(float dt)
        {
            CardTime=Math.Max(0,CardTime-dt);
            var sight=CardTime>0?Players[Booked].Position:Ball;
            var target=CardTime>0?sight+new Vector2(-2,2):
                ClampField(Ball+new Vector2(-Math.Sign(Ball.X)*6,Ball.Y>0?-8:8),3);
            Referee.Velocity+=Limit(Limit((target-Referee.Position)*1.6f,7.7f)-Referee.Velocity,18*dt);
            Referee.Position+=Referee.Velocity*dt;
            foreach(var p in Players)
            {
                if(!p.SentOff || Math.Abs(p.Position.Y)>HalfWidth+2) continue;
                p.Facing=new Vector2(0,p.Position.Y>=0?1:-1);
                p.Velocity=p.Facing*4;
                p.Position+=p.Velocity*dt;
            }
            Referee.Facing=Unit(sight-Referee.Position,Referee.Facing);
        }

        void ShowCard(int id,Sanction sanction)
        {
            if(sanction==Sanction.None || Players[id].SentOff) return;
            var p=Players[id];
            if(sanction==Sanction.Yellow && ++p.Cautions==2) sanction=Sanction.Red;
            Booked=id;
            Card=sanction;
            CardTime=2.15f;
            Referee.Motion.Mark(MotionKind.Card,p.Position,2);
            if(sanction!=Sanction.Red) return;
            p.SentOff=true;
            p.Velocity=Vector2.Zero;
            p.Tackle=default;
            if(Selected==id) Selected=Nearest(0,Ball,-1,true);
            int count=0;
            foreach(var mate in Players) if(mate.Team==p.Team && !mate.SentOff) count++;
            if(count<7)
            {
                State=Phase.Finished;
                Notice="Equipe com menos de 7";
            }
            brain.Restart();
        }

        void ApplyDeferred()
        {
            for(int i=0;i<22;i++)
            {
                while(deferred[i]>0)
                {
                    ShowCard(i,Sanction.Yellow);
                    deferred[i]--;
                }
            }
        }

        void Penalize(Foul foul)
        {
            advantageTime=0;
            ApplyDeferred();
            ShowCard(foul.Player,foul.PenaltyCard(false,false));
            if(State!=Phase.Finished)
                AwardKick(foul.Team,foul.Spot,foul.Penalty?RestartType.Penalty:RestartType.Direct);
        }

        void ReportFoul(int id,int victim,Vector2 point,bool challenge,bool reckless,bool dangerous)
        {
            var attacker=Players[victim];
            var offender=Players[id];
            int sign=attacker.Attack;
            var goal=new Vector2(sign*HalfLength,0);
            var line=goal-point;
            var axis=Unit(line,new Vector2(sign,0));
            float distance=line.Length();
            int cover=0;
            for(int i=offender.Team*11;i<offender.Team*11+11;i++)
            {
                var defender=Players[i];
                if(i==id || defender.SentOff) continue;
                var delta=defender.Position-point;
                float along=Vector2.Dot(delta,axis);
                if(along>0 && along<=distance+1 && (delta-axis*along).Length()<2+along*.27f) cover++;
            }
            bool control=Owner==victim || (LastTouch==attacker.Team && Vector2.DistanceSquared(Ball,point)<4);
            bool forward=Vector2.Dot(Unit(attacker.Velocity,attacker.Facing),axis)>.46f;
            var foul=new Foul {
                Player=id, Team=attacker.Team, Spot=point, Challenge=challenge,
                Penalty=InKeeperArea(offender,point), Reckless=reckless, Dangerous=dangerous,
                Denial=control && forward && distance<34 && cover<=1 && Math.Abs(point.Y)<19,
                Promising=control && forward && distance<45 && cover<=3
            };
            report[offender.Team].Fouls++;
            Fouls++;
            if(Advantage) CompleteAdvantage(false);
            bool liveShot=BallMode==BallState.Shot && LastTouch==attacker.Team;
            bool outlet=intendedReceiver>=0 && LastTouch==attacker.Team && (passPoint.X-point.X)*sign>2;
            bool continues=Owner==victim && forward && attacker.Velocity.LengthSquared()>6 && !reckless;
            bool dismissal=dangerous || ((reckless || foul.Denial) && offender.Cautions>0);
            if(!dismissal && (liveShot || (!foul.Penalty && (outlet || continues))))
            {
                pendingFoul=foul;
                advantageTime=2;
                Referee.Motion.Mark(MotionKind.Advantage,point,1);
                return;
            }
            attacker.Motion.Mark(MotionKind.Fall,point,0);
            attacker.Fallen=.84f;
            Penalize(foul);
        }

        void CompleteAdvantage(bool goal)
        {
            if(!Advantage) return;
            var foul=pendingFoul;
            if(foul.PenaltyCard(true,goal)==Sanction.Yellow) deferred[foul.Player]++;
            advantageTime=0;
        }

        bool RecallAdvantage()
        {
            if(!Advantage) return false;
            Penalize(pendingFoul);
            return true;
        }

        void CheckAdvantage(float dt)
        {
            if(!Advantage) return;
            var foul=pendingFoul;
            if(BallMode==BallState.Shot && LastTouch==foul.Team) return;
            if(Owner>=0 && Players[Owner].Team!=foul.Team) { RecallAdvantage(); return; }
            if(Owner>=0 && (Ball.X-foul.Spot.X)*Players[Owner].Attack>3) CompleteAdvantage(false);
            else if(advantageTime<=dt)
            {
                if(Owner>=0 && (Ball.X-foul.Spot.X)*Players[Owner].Attack>0) CompleteAdvantage(false);
                else RecallAdvantage();
            }
            else advantageTime-=dt;
        }

        internal float OnsideDepth(Footballer p)
        {
            float first=-HalfLength, second=-HalfLength;
            foreach(var rival in Players)
            {
                if(rival.SentOff || rival.Team==p.Team) continue;
                float depth=rival.Position.X*p.Attack;
                if(depth>first) {second=first;first=depth;}
                else second=Math.Max(second,depth);
            }
            return Math.Max(0,Math.Max(second,Ball.X*p.Attack));
        }

        // Freeze eligibility at the teammate's touch. A deflection or save keeps this snapshot.
        void RecordPlay(int id)
        {
            OffsideMask=0;
            bool exempt=id==exemptPasser;
            exemptPasser=-1;
            if(exempt) return;
            var p=Players[id];
            float limit=OnsideDepth(p);
            for(int i=p.Team*11;i<(p.Team+1)*11;i++)
                if(i!=id && !Players[i].SentOff && Players[i].Position.X*p.Attack>limit+.001f)
                    OffsideMask|=1<<i;
        }

        bool IndirectOffence(int id,Vector2 point)
        {
            bool offside=(OffsideMask&(1<<id))!=0;
            if(!offside && restartKicker!=id) return false;
            if(RecallAdvantage()) return true;
            if(offside) Offsides++;
            ApplyDeferred();
            if(State!=Phase.Finished) AwardKick(1-Players[id].Team,point,RestartType.Indirect);
            return true;
        }

        bool Interference()
        {
            if(OffsideMask==0 || Owner>=0) return false;
            for(int i=0;i<22;i++)
            {
                if((OffsideMask&(1<<i))==0) continue;
                var p=Players[i];
                if(Height<2.2f && Vector2.DistanceSquared(Ball,p.Position)<1.15f &&
                    Vector2.DistanceSquared(p.Position,Players[Nearest(1-p.Team,p.Position)].Position)<1.44f &&
                    (p.Jump.Active || Vector2.Dot(p.Velocity,Ball-p.Position)>.4f))
                    return IndirectOffence(i,p.Position);
                if(BallMode!=BallState.Shot || FlightTime>.24f) continue;
                var keeper=Players[(1-p.Team)*11];
                var view=Ball-keeper.Position;
                float along=Vector2.Dot(p.Position-keeper.Position,view)/Math.Max(.01f,view.LengthSquared());
                if(along>0 && along<1 && Vector2.DistanceSquared(p.Position,keeper.Position)<16 &&
                   Vector2.DistanceSquared(p.Position,keeper.Position+view*along)<.14f)
                    return IndirectOffence(i,p.Position);
            }
            return false;
        }
    }
}
