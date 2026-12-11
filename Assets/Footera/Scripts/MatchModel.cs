using System;
using System.Numerics;

namespace Footera
{
    public enum Phase { Playing, Restart, Finished, Celebrating }
    public enum BallState { Possession, Carry, GroundPass, LoftPass, ThroughPass, Receive, Shot, Loose, Contest }
    public struct Commands
    {
        public Vector2 Move, Contact;
        public bool Charge;
        public bool Pass, Through, Shoot, Tackle, Switch, Sprint, Protect, LowShot, Finesse, Lob, Chip, Pressure;
        public float ShotPower;
    }

    public sealed class Footballer
    {
        public Vector2 Position, Facing, Velocity, Anchor;
        public int Team, Slot, Cautions;
        public bool SentOff;
        public float Fallen;
        public PlayerMotion Motion;
        public JumpState Jump;
        internal float PreviousLift;
        public StickDribble Dribble;
        public TackleAttempt Tackle;
        public float KickPose, ReceivePose, TacklePose, SavePose;
        public Vector2 ContactDirection, PreviousPosition;
        internal float KeeperDiveLeft, KeeperRecovery;
        internal bool KeeperCommitted;
        internal Vector2 KeeperDiveDirection;
        public int Attack => Team == 0 ? 1 : -1;
    }

    public sealed partial class MatchModel
    {
        public const float HalfLength = 52.5f, HalfWidth = 34f, GoalHalf = 3.66f;
        public const float Duration = 240f, BallRadius = .22f;
        public readonly Footballer[] Players = new Footballer[22];
        public readonly int[] Goals = new int[2];
        public Vector2 Ball, BallVelocity;
        public float Height, Remaining;
        public int IntendedReceiver => intendedReceiver;
        public BallState BallMode { get; private set; }
        public bool Attacking => Owner >= 0 ? Players[Owner].Team == 0 : intendedReceiver >= 0 && Players[intendedReceiver].Team == 0;
        public Vector2 ReceivePoint => passPoint;
        public float FlightTime { get; private set; }
        public int LastPasser => kicker;
        public float PassTimeLeft => Math.Max(0, passDuration - passElapsed);
        public float ShotPowerPreview;
        // Presentation-only counters; they do not affect simulation or random outcomes.
        public uint PostSoundSequence { get; private set; }
        public uint BounceSoundSequence { get; private set; }
        public uint NetImpactSequence { get; private set; }
        public Vector3 NetImpactPoint { get; private set; }
        public Vector3 NetImpactNormal { get; private set; }
        public float NetImpactStrength { get; private set; }
        public float NetImpactAge { get; private set; } = 10;
        bool netTouched;
        public const float GoalDepth = 2f, GoalHeight = 2.44f;
        public int Owner = -1, Selected, LastTouch;
        public Phase State;
        public string Notice;
        public const float CelebrationDuration = 3.6f;
        public int CelebratingPlayer { get; private set; } = -1;
        public float CelebrationElapsed { get; private set; }
        int scoringTeam;
        Vector2 celebrationTarget;
        readonly bool[] celebrationMates = new bool[22];
        readonly TeamBrain brain = new TeamBrain();
        float delay, nextDecision, possessionTime, challengeLock, verticalSpeed, reclaimDelay;
        int kicker, intendedReceiver = -1, pokedFrom = -1;
        float selectLock, receiveTime, passDuration, passElapsed;
        KickIntent intent;
        public bool PreparingPass => Owner>=0 && intent.Type!=KickType.None && intent.Player==Owner;
        bool protecting;
        Vector2 passPoint, receiveIntent, receiverMomentum;
        uint strikeSeed = 317;

        public MatchModel()
        {
            for (int i = 0; i < Players.Length; i++)
            {
                var p = new Footballer { Team = i / 11, Slot = i % 11 };
                int slot = p.Slot;
                float x = slot == 0 ? -49 : slot <= 4 ? -29 : slot <= 8 ? -10 : 12;
                float z = slot == 0 ? 0 : slot <= 4 ? (slot - 2.5f) * 14 :
                    slot <= 8 ? (slot - 6.5f) * 14 : (slot - 9.5f) * 16;
                p.Anchor = new Vector2(x, z) * p.Attack;
                Players[i] = p;
            }
            NewMatch();
        }

        public void NewMatch()
        {
            ResetRules();
            Goals[0] = Goals[1] = 0;
            Remaining = Duration;
            Kickoff(0, "Saída de bola");
        }

        void Kickoff(int team, string notice)
        {
            CelebratingPlayer = -1;
            CelebrationElapsed = 0;
            foreach (var p in Players)
            {
                if(p.SentOff) continue;
                p.Motion.Mark(MotionKind.None, p.Position, BallRadius);
                p.Position = new Vector2(Math.Min(-2, p.Anchor.X * p.Attack) * p.Attack, p.Anchor.Y);
                p.Velocity = Vector2.Zero;
                p.KickPose = p.ReceivePose = p.TacklePose = p.SavePose = 0;
                p.Facing = new Vector2(p.Attack, 0);
            }
            int taker = team * 11 + 9;
            if(Players[taker].SentOff) taker=Nearest(team,Vector2.Zero,-1,true);
            Players[taker].Position = new Vector2(-.7f * Players[taker].Attack, 0);
            Selected = Nearest(0,Vector2.Zero,-1,true);
            Restart(taker, notice);
        }

        void Restart(int taker, string notice)
        {
            ClearRestart();
            CornerReady=false;
            foreach(var p in Players) p.Jump=default;
            Control(taker,Vector2.Zero);
            BallVelocity=Vector2.Zero;
            intent=default;
            foreach(var player in Players) player.Tackle=default;
            selectLock = receiveTime = 0;
            protecting = false;
            Height = BallRadius;
            Ball = Players[taker].Position + Players[taker].Facing * .60f;
            BallMode = BallState.Possession;
            FlightTime = 0;
            foreach (var player in Players)
            {
                player.KeeperDiveLeft = player.KeeperRecovery = 0;
                player.KeeperCommitted = false;
                player.KeeperDiveDirection = Vector2.Zero;
            }
            kicker = -1;
            State = Phase.Restart;
            Notice = notice;
            delay = 1.15f;
            challengeLock = .85f;
            brain.Restart();
        }

        public void Step(float dt, Commands input)
        {
            if (State == Phase.Finished) return;
            MoveReferee(dt);
            if(TakingKick) { SetPlayStep(dt,input); return; }
            if (State == Phase.Celebrating)
            {
                Celebrate(dt);
                return;
            }
            if (State == Phase.Restart)
            {
                delay -= dt;
                if (delay <= 0) State = Phase.Playing;
                return;
            }
            if(CornerReady)
            {
                CornerStep(dt,input);
                return;
            }
            Remaining = Math.Max(0, Remaining - dt);
            if (Remaining == 0 && penaltyKeeper<0)
            {
                if(RecallAdvantage()) return;
                ApplyDeferred();
                State=Phase.Finished;
                Notice="Fim de jogo";
                return;
            }

            CheckAdvantage(dt);
            if(TakingKick || State==Phase.Finished) return;
            wallTime=Math.Max(0,wallTime-dt);
            if(wallTime==0) WallMask=0;
            possessionTime += dt;
            challengeLock -= dt;
            reclaimDelay -= dt;
            selectLock -= dt;
            receiveTime = Math.Max(0, receiveTime - dt);
            Vector2 aim = Limit(input.Move,1);
            if(Attacking) intent.Read(input,aim,Owner,intendedReceiver,PassTimeLeft,dt);
            else if(AerialChance) intent.Read(input,aim,-1,Selected,dropTime,dt);
            else intent=default;

            if (Owner < 0) FlightTime += dt;
            if(penaltyKeeper>=0 && FlightTime>1.5f) penaltyKeeper=-1;
            ReadFlight(dt);
            if (penaltyKeeper!=Selected && Players[Selected].Slot == 0 && Owner != Selected && intendedReceiver != Selected)
                Selected = Nearest(0, Ball, -1, true);

            if(penaltyKeeper==0) Selected=0;
            else if (!Attacking && input.Switch)
            {
                Selected = Nearest(0, Ball, Selected, true);
                selectLock = .85f;
            }
            else if (!Attacking && selectLock <= 0 && !(BallMode == BallState.Shot && LastTouch == 0))
            {
                var selectionPoint=HighBall && FlightTime>.2f && BallMode!=BallState.Shot ?
                    Ball+Limit(drop-Ball,12) : Ball+BallVelocity*.12f;
                int candidate = Nearest(0, selectionPoint, -1, true);
                if (Vector2.Distance(Players[candidate].Position, selectionPoint) + 2.5f <
                    Vector2.Distance(Players[Selected].Position, selectionPoint)) Selected = candidate;
            }

            protecting = input.Protect && Owner == Selected;
            brain.Plan(this, dt);
            if(PreparingPass && intent.ContactIn<=.0001f && Height<.52f) ExecuteIntent(Owner,false,Height);
            if (!Attacking && !HighBall && input.Tackle && Players[Selected].Slot!=0 && Players[Selected].Tackle.Recovery<=0)
            {
                var defender=Players[Selected];
                defender.Tackle.Begin(defender,Owner,aim.LengthSquared()>.03f?aim:defender.Facing,
                    input.Sprint,Height);
            }

            var beforeChallenge=Ball;
            int nearestMarker=Owner>=0?Nearest(1-Players[Owner].Team,Ball):-1;
            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                if(p.SentOff) continue;
                p.Fallen=Math.Max(0,p.Fallen-dt);
                bool manual = i == Selected;
                p.PreviousLift=p.Jump.Height;
                PrepareJump(p,i);
                p.Jump.Step(dt);
                p.Tackle.Tick(dt);
                if(Owner<0 || i!=nearestMarker) p.Tackle.ReadTime=0;
                p.KickPose = Math.Max(0, p.KickPose - dt);
                p.ReceivePose = Math.Max(0, p.ReceivePose - dt);
                p.TacklePose = Math.Max(0, p.TacklePose - dt);
                p.SavePose = Math.Max(0, p.SavePose - dt);
                Vector2 direction = manual ? aim : Limit((brain.Target[i] - p.Position) * .65f, 1);
                bool receiving = Owner < 0 && i == intendedReceiver;
                if (receiving)
                {
                    float available=Math.Max(.085f,PassTimeLeft);
                    var displacement=passPoint-p.Position;
                    var manualOffset=manual && !Crossing ? aim*MatchTuning.ManualArrivalOffset : Vector2.Zero;
                    var approach=(displacement+manualOffset)/available;
                    if(BallMode==BallState.ThroughPass || p.Velocity.LengthSquared()>1)
                    {
                        var run=BallMode==BallState.ThroughPass ? Unit(displacement,p.Facing) : Unit(p.Velocity,p.Facing);
                        float momentum=Math.Max(Vector2.Dot(receiverMomentum,run),Vector2.Dot(p.Velocity,run));
                        approach+=run*Math.Max(0,momentum*.82f-Vector2.Dot(approach,run));
                    }
                    direction=Limit(approach/MatchTuning.Sprint,1);
                }
                else if(manual && HighBall && BallMode!=BallState.Shot && aim.LengthSquared()<.03f &&
                    Vector2.DistanceSquared(p.Position,drop)<64)
                    direction=Limit((drop-p.Position)*1.2f,1);
                else if (manual && !Attacking && input.Pressure)
                {
                    var screen=brain.PressurePoint-new Vector2(p.Attack*1.35f,0);
                    direction=Limit((screen-p.Position)*.88f+aim*.65f,.86f);
                }
                else if (manual && Owner < 0 && !Attacking && aim.LengthSquared() < .02f && BallMode == BallState.Loose)
                    direction = Limit((Ball - p.Position) * .55f, 1);

                float speed = i == Owner ? MatchTuning.Dribble : MatchTuning.Run;
                if (manual && input.Sprint || receiving)
                    speed = i == Owner ? MatchTuning.SprintCarry : MatchTuning.Sprint;
                if (protecting && i == Owner) speed *= .65f;
                bool keeperAI = p.Slot == 0 && i != Owner && !receiving;
                if (p.Slot == 0)
                {
                    p.KeeperDiveLeft = Math.Max(0, p.KeeperDiveLeft - dt);
                    p.KeeperRecovery = Math.Max(0, p.KeeperRecovery - dt);
                    if (keeperAI)
                    {
                        if(penaltyKeeper==i)
                        {
                            direction=p.KeeperDiveLeft>0?p.KeeperDiveDirection:Vector2.Zero;
                            speed=MatchTuning.DiveSpeed*1.12f;
                        }
                        else KeeperMovement(p, out direction, out speed);
                        p.Tackle = default;
                    }
                    else if (i == Owner && !manual) direction = Vector2.Zero;
                }
                if(p.Tackle.Active && !receiving && Owner!=i)
                {
                    direction=p.Tackle.Direction;
                    speed=p.Tackle.Speed;
                }
                if((WallMask&(1<<i))!=0 || p.Fallen>0) direction=Vector2.Zero;
                var desired = direction * speed;
                float acceleration = desired.LengthSquared() < p.Velocity.LengthSquared()
                    ? MatchTuning.Braking : MatchTuning.Acceleration;
                if (Vector2.Dot(desired,p.Velocity) < 0) acceleration = MatchTuning.Turning;
                bool marking=Owner>=0 && p.Team!=Players[Owner].Team && !keeperAI;
                if(marking && p.Velocity.LengthSquared()>12 && Vector2.Dot(p.Velocity,desired)<0)
                    acceleration=21;
                if(marking && p.Tackle.Recovery>0) acceleration=Math.Min(acceleration,17);
                if(penaltyKeeper==i && p.KeeperDiveLeft>0) acceleration=46;
                else if(p.Jump.Height>0) acceleration=2.4f;
                else if(p.Jump.Landing>0) acceleration*=.54f;
                if(i==Owner)
                {
                    var carryVelocity=StickDribble.Move(p.Velocity,direction,speed,dt);
                    float coast=manual && aim.LengthSquared()<.015f ? Bound(receiveTime/MatchTuning.CushionTime,0,1):0;
                    p.Velocity=Vector2.Lerp(carryVelocity,p.Velocity,coast);
                }
                else p.Velocity += Limit(desired - p.Velocity, dt * acceleration);
                p.PreviousPosition = p.Position;
                float margin=penaltyKeeper==i?0:Math.Min(.45f,HalfLength-Math.Abs(p.Position.X));
                p.Position = ClampField(p.Position + p.Velocity * dt, margin);
                p.Velocity = (p.Position - p.PreviousPosition) / dt;
                bool waitingToIntercept = !manual && intendedReceiver >= 0 && p.Team != LastTouch &&
                    brain.Presser[p.Team] == i && Vector2.DistanceSquared(p.Position,Ball)<42;
                if(i==Owner)
                    p.Facing=p.Dribble.Turn(p.Facing,direction,p.Velocity.Length(),dt);
                else if (keeperAI || waitingToIntercept || (manual && input.Pressure && !p.Tackle.Active)) p.Facing = Unit(Ball-p.Position,p.Facing);
                else if(HighBall && Vector2.DistanceSquared(Ball,p.Position)<30)
                {
                    var watch=Unit(Ball-p.Position,p.Facing);
                    float turn=(float)Math.Atan2(p.Facing.X*watch.Y-p.Facing.Y*watch.X,Vector2.Dot(p.Facing,watch));
                    float radians=Bound(turn,-dt*9,dt*9);
                    p.Facing=p.Facing*(float)Math.Cos(radians)+new Vector2(-p.Facing.Y,p.Facing.X)*(float)Math.Sin(radians);
                }
                else if (!keeperAI && p.KickPose <= .04f && p.Velocity.LengthSquared() > .12f)
                    p.Facing = Unit(p.Velocity, p.Facing);
            }
            SeparatePlayers();
            if(TakingKick || State==Phase.Finished) return;

            if (Owner >= 0)
            {
                int marker=nearestMarker;
                if(exemptPasser==Owner && (aim.LengthSquared()>.05f && Owner==Selected || possessionTime>1.2f)) exemptPasser=-1;
                UpdateCarry(marker,aim,dt);
                int carrier = Owner;
                if (Players[carrier].Team != 0 && possessionTime >= nextDecision && Height<.52f)
                {
                    nextDecision = possessionTime + MatchTuning.TacticalInterval;
                    brain.PlayBall(this, carrier, possessionTime);
                }
                if (Owner >= 0 && Height<.6f)
                {
                    ReadChallenge(marker,dt);
                }
            }
            if(Owner>=0 && ResolveChallenges(beforeChallenge,dt)) return;
            if(TakingKick || State==Phase.Finished || Interference()) return;
            AdvanceBall(dt,aim);
        }

        static bool InKeeperArea(Footballer p, Vector2 point)
        {
            float depth = HalfLength + point.X * p.Attack;
            return depth >= 0 && depth <= 16.5f && Math.Abs(point.Y) <= 20.16f;
        }

        // Predict observable ball motion using the same drag, gravity and bounce as AdvanceBall.
        static void IntegrateBall(ref Vector2 position, ref Vector2 velocity, ref float height, ref float lift, ref Vector2 spin, float dt,float extraGravity=0)
        {
            float drag = height > BallRadius || lift > 0 ? MatchTuning.AirDrag : MatchTuning.RollDrag;
            var next = velocity - Limit(velocity, dt * drag);
            if(height>BallRadius || lift>0) next+=spin*dt;
            position += (velocity + next) * (.5f * dt);
            velocity = next;
            float gravity=MatchTuning.Gravity+extraGravity;
            height += lift * dt - .5f * gravity * dt * dt;
            lift -= gravity * dt;
            if (height <= BallRadius)
            {
                height = BallRadius;
                if(lift < -3) velocity*=.88f;
                lift = lift < -3 ? -lift * .27f : 0;
                spin=Vector2.Zero;
            }
        }

        bool ShotArrival(Footballer p, out Vector2 point, out float height, out float time)
        {
            point = Ball; height = Height; time = 0;
            if (BallVelocity.X * p.Attack >= -.1f || (Ball.X-p.Position.X)*p.Attack < 0) return false;
            var pos = Ball;
            var vel = BallVelocity;
            var spin = bend;
            float h = Height, lift = verticalSpeed;
            const float step = .04f;
            for (int n = 0; n < 38; n++)
            {
                var previous = pos;
                float before = h;
                IntegrateBall(ref pos, ref vel, ref h, ref lift, ref spin, step,dip);
                if ((pos.X-p.Position.X)*p.Attack <= 0)
                {
                    float dx=pos.X-previous.X;
                    float f = Math.Abs(dx)<.00001f ? 0 : Bound((p.Position.X-previous.X)/dx,0,1);
                    point = Vector2.Lerp(previous,pos,f);
                    height = before+(h-before)*f;
                    time = (n+f)*step;
                    return Math.Abs(point.Y) < GoalHalf+1.5f && height < GoalHeight+.25f;
                }
                if (vel.LengthSquared() < .04f) break;
            }
            return false;
        }

        bool SafeInterception(Footballer p, out Vector2 target)
        {
            target = Ball;
            if (Owner >= 0 || (LastTouch == p.Team && intendedReceiver >= 0) ||
                FlightTime < MatchTuning.Reaction || HalfLength+Ball.X*p.Attack > 24) return false;
            var pos=Ball;
            var vel=BallVelocity;
            var spin=bend;
            float h=Height, lift=verticalSpeed;
            const float step=.08f;
            for (int n=1;n<=16;n++)
            {
                IntegrateBall(ref pos,ref vel,ref h,ref lift,ref spin,step,dip);
                float depth=HalfLength+pos.X*p.Attack;
                if (!InKeeperArea(p,pos) || depth>12 || Math.Abs(pos.Y)>10 || h>(HighBall?2.32f:1.65f)) continue;
                float distance=Vector2.Distance(p.Position,pos);
                float t=distance/5.8f+.12f;
                if (t>n*step+.05f || distance>8.5f) continue;
                int opponent=Nearest(1-p.Team,pos,-1,true);
                int teammate=Nearest(p.Team,pos,-1,true);
                float rival=Vector2.Distance(Players[opponent].Position,pos)/MatchTuning.Sprint;
                float ally=Vector2.Distance(Players[teammate].Position,pos)/MatchTuning.Run;
                if((t+.22f<rival && t+.08f<ally) || (h>1.55f && t<rival+.08f && t<ally && distance<5)) { target=pos; return true; }
            }
            return false;
        }

        void KeeperMovement(Footballer p, out Vector2 direction, out float speed)
        {
            direction=Vector2.Zero;
            speed=4.3f;
            if (p.KeeperDiveLeft>0)
            {
                direction=p.KeeperDiveDirection;
                speed=MatchTuning.DiveSpeed;
                return;
            }
            if (p.KeeperRecovery>.16f) return;

            var goal=new Vector2(-HalfLength*p.Attack,0);
            var forward=new Vector2(p.Attack,0);
            float depth=Bound(HalfLength+Ball.X*p.Attack,0,105);
            bool ownBall=Owner>=0 && Players[Owner].Team==p.Team;
            bool enemyShot=BallMode==BallState.Shot && LastTouch!=p.Team;
            if (enemyShot && ShotArrival(p,out var arrival,out float height,out float seconds))
            {
                float lateral=arrival.Y-p.Position.Y;
                float wrongFoot=Bound(-Math.Sign(lateral)*p.Velocity.Y,0,4);
                float reaction=MatchTuning.Reaction+wrongFoot*.025f;
                if (FlightTime<reaction) return;
                if (!p.KeeperCommitted && p.KeeperRecovery<=0 &&
                    seconds<=MatchTuning.DiveTime && Math.Abs(lateral)>.42f &&
                    Math.Abs(lateral)<.82f+seconds*MatchTuning.DiveSpeed &&
                    height<=2.25f && InKeeperArea(p,p.Position))
                {
                    p.KeeperCommitted=true;
                    p.KeeperDiveLeft=MatchTuning.DiveTime;
                    p.KeeperRecovery=MatchTuning.DiveTime+.36f;
                    p.KeeperDiveDirection=new Vector2(0,Math.Sign(lateral));
                    p.ContactDirection=p.KeeperDiveDirection;
                    p.Motion.Mark(MotionKind.Dive,arrival,height);
                    p.SavePose=p.KeeperDiveLeft;
                    direction=p.KeeperDiveDirection;
                    speed=MatchTuning.DiveSpeed;
                    return;
                }
                direction=new Vector2(0,Bound(lateral/Math.Max(.45f,seconds*speed),-1,1));
                return;
            }
            // An airborne shot beyond reach is not a reason to charge forward.
            if (enemyShot)
            {
                if (FlightTime>=MatchTuning.Reaction && Height>1.8f && BallVelocity.X*p.Attack<0)
                    direction=Limit((goal+forward*1.1f-p.Position)*.85f,1);
                return;
            }
            // Cover the angular bisector of the visible goal; react to actual ball motion only.
            var threat=Ball+Limit(BallVelocity*.12f,1.1f);
            var left=goal+new Vector2(0,-GoalHalf);
            var right=goal+new Vector2(0,GoalHalf);
            var bisector=Unit(Unit(threat-left,forward)+Unit(threat-right,forward),forward);
            float advance=ownBall?3.0f:Bound(5.0f-depth*.19f,1.35f,4.8f);
            if (Owner>=0 && !ownBall && depth<17 && Math.Abs(Ball.Y)<11)
            {
                float defender=Vector2.Distance(Ball,Players[Nearest(p.Team,Ball,-1,true)].Position);
                if (defender>3.0f && Vector2.Distance(p.Position,Ball)<12)
                    advance=Bound(depth*.48f,advance,7.3f);
            }
            advance=Math.Min(advance,Math.Max(.65f,depth-.8f));
            var target=goal+bisector*(advance/Math.Max(.40f,bisector.X*p.Attack));
            target.Y=Bound(target.Y,-GoalHalf+.45f,GoalHalf-.45f);
            if (!enemyShot && SafeInterception(p,out var intercept))
            {
                target=intercept;
                speed=5.8f;
            }
            if (p.KeeperRecovery>0) speed*=.55f;
            var offset=target-p.Position;
            if(offset.LengthSquared()>.045f) direction=Limit(offset*1.05f,1);
        }

        void BeginCelebration(int team, float end, float z, float crossingHeight)
        {
            scoringTeam = team;
            CelebratingPlayer = kicker >= 0 && Players[kicker].Team == team && Players[kicker].Slot != 0
                ? kicker : Nearest(team, new Vector2(end * HalfLength, z), -1, true);
            CelebrationElapsed = 0;
            Goals[team]++;
            State = Phase.Celebrating;
            Notice = team == 0 ? "Gol do Azul!" : "Gol do Coral!";
            Owner = intendedReceiver = -1;
            intent = default;
            protecting = false;
            ShotPowerPreview = 0;
            BallMode = BallState.Loose;
            Ball = new Vector2(end * (HalfLength + BallRadius), z);
            Height = Math.Max(BallRadius, crossingHeight);
            BallVelocity *= .90f;
            netTouched = false;
            NetImpactAge = 10;

            var scorer = Players[CelebratingPlayer];
            float side = scorer.Position.Y < 0 ? -1 : 1;
            celebrationTarget = ClampField(scorer.Position + new Vector2(-end * 4.0f, side * 8f), 1.5f);
            Array.Clear(celebrationMates, 0, celebrationMates.Length);
            celebrationMates[CelebratingPlayer] = true;
            // Only the three nearest outfield teammates join the scorer.
            for (int n = 0; n < 3; n++)
            {
                int best = -1;
                float distance = 18f * 18f;
                for (int i = team * 11 + 1; i < team * 11 + 11; i++)
                {
                    if (celebrationMates[i]) continue;
                    float d = Vector2.DistanceSquared(Players[i].Position, scorer.Position);
                    if (d < distance) { best = i; distance = d; }
                }
                if (best < 0) break;
                celebrationMates[best] = true;
            }
            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                p.Tackle = default;
                p.KickPose = p.ReceivePose = p.TacklePose = p.SavePose = 0;
                p.Motion.Mark(celebrationMates[i] ? MotionKind.Celebrate :
                    p.Team != team ? MotionKind.Miss : MotionKind.None, Ball, Height);
            }
        }

        void RegisterNetContact(Vector3 point, Vector3 normal, float speed)
        {
            if (speed < .35f || (netTouched && NetImpactAge < .30f)) return;
            netTouched = true;
            NetImpactPoint = point;
            NetImpactNormal = normal;
            NetImpactStrength = Bound(speed / 26f, .045f, 1f);
            NetImpactAge = 0;
            NetImpactSequence++;
        }

        void AdvanceGoalBall(float dt)
        {
            NetImpactAge += dt;
            float end = scoringTeam == 0 ? 1 : -1;
            // Carry shot momentum into the goal, rather than stopping on the line.
            BallVelocity *= Math.Max(0, 1 - dt * (netTouched ? 3.6f : .45f));
            verticalSpeed -= MatchTuning.Gravity * dt;
            var next = Ball + BallVelocity * dt;
            float y = Height + verticalSpeed * dt;
            float depth = next.X * end;
            float z = next.Y;
            float back = HalfLength + GoalDepth - BallRadius;
            float side = GoalHalf - BallRadius;
            float roof = GoalHeight - BallRadius;
            // First contact with a net panel emits an impulse at its actual contact point.
            // The soft restitution absorbs most of the ball's momentum.
            if (depth > back && BallVelocity.X * end > 0)
            {
                float speed = BallVelocity.X * end;
                RegisterNetContact(new Vector3(end * (HalfLength + GoalDepth), Bound(y, BallRadius, roof), Bound(z, -side, side)),
                    new Vector3(end, 0, 0), speed);
                depth = back;
                BallVelocity.X *= -.16f;
                BallVelocity.Y *= .52f;
                verticalSpeed *= .55f;
            }
            if (Math.Abs(z) > side && BallVelocity.Y * z > 0)
            {
                float sign = Math.Sign(z);
                RegisterNetContact(new Vector3(end * Bound(depth, HalfLength, HalfLength + GoalDepth), Bound(y, BallRadius, roof), sign * GoalHalf),
                    new Vector3(0, 0, sign), Math.Abs(BallVelocity.Y));
                z = sign * side;
                BallVelocity.Y *= -.16f;
                BallVelocity.X *= .55f;
            }
            if (y > roof && verticalSpeed > 0)
            {
                RegisterNetContact(new Vector3(end * Bound(depth, HalfLength, HalfLength + GoalDepth), GoalHeight, Bound(z, -side, side)),
                    Vector3.UnitY, verticalSpeed);
                y = roof;
                verticalSpeed *= -.18f;
                BallVelocity *= .6f;
            }
            if (y <= BallRadius)
            {
                y = BallRadius;
                verticalSpeed = verticalSpeed < -2f ? -verticalSpeed * .18f : 0;
                BallVelocity *= Math.Max(0, 1 - dt * 2.8f);
            }
            if (depth < HalfLength + BallRadius) { depth = HalfLength + BallRadius; BallVelocity.X = 0; }
            Ball = new Vector2(end * Bound(depth, HalfLength + BallRadius, back), Bound(z, -side, side));
            Height = Bound(y, BallRadius, roof);
        }

        void Celebrate(float dt)
        {
            CelebrationElapsed += dt;
            AdvanceGoalBall(dt);

            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                if(p.SentOff) continue;
                p.Jump.Step(dt);
                Vector2 desired = Vector2.Zero;
                if (celebrationMates[i] && CelebrationElapsed < CelebrationDuration - .45f)
                {
                    Vector2 target = celebrationTarget;
                    if (i != CelebratingPlayer)
                    {
                        float angle = (i % 11) * 2.399963f;
                        target = ClampField(Players[CelebratingPlayer].Position +
                            new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * 1.7f, 1f);
                    }
                    desired = Limit((target - p.Position) * 2.1f, i == CelebratingPlayer ? 4.5f : 5.5f);
                }
                p.Velocity += Limit(desired - p.Velocity, dt * 15f);
                p.PreviousPosition = p.Position;
                p.Position = ClampField(p.Position + p.Velocity * dt, .45f);
                p.Velocity = (p.Position - p.PreviousPosition) / dt;
                if (p.Velocity.LengthSquared() > .1f) p.Facing = Unit(p.Velocity, p.Facing);
                else if (celebrationMates[i] && i != CelebratingPlayer)
                    p.Facing = Unit(Players[CelebratingPlayer].Position - p.Position, p.Facing);
            }
            SeparatePlayers();
            if (CelebrationElapsed >= CelebrationDuration)
                Kickoff(1 - scoringTeam, "Saída de bola");
        }

        void ExecuteIntent(int player,bool firstTime,float impactHeight)
        {
            var kick=intent;
            intent=default;
            if(!firstTime && OnWing && kick.Type==KickType.Loft &&
                Cross(player,kick.Aim,kick.Power,kick.Low,high:kick.Chip)) return;
            if(kick.Type==KickType.Shot)
            {
                Shoot(player,kick.Aim,kick.Power,kick.Low,kick.Finesse,kick.Chip);
                if(firstTime) Players[player].Motion.Mark(impactHeight>.50f?MotionKind.Volley:MotionKind.FirstShot,Ball,impactHeight);
            }
            else Pass(player,kick.Aim,kick.Type==KickType.Through,kick.Type==KickType.Loft);
            if(firstTime) Height=impactHeight;
        }

        void UpdateCarry(int marker,Vector2 lastMove,float dt)
        {
            var p=Players[Owner];
            if(receiveTime>0)
            {
                var exit=Owner==Selected && lastMove.LengthSquared()>.025f?lastMove:receiveIntent;
                var foot=p.Position+Unit(exit,p.Facing)*(.42f+.22f*Bound(p.Velocity.Length()/8,0,1));
                var desired=p.Velocity+Limit((foot-Ball)*10,6);
                BallVelocity=Vector2.Lerp(BallVelocity,desired,Bound(dt*16,0,1));
                Ball=ClampField(Ball+BallVelocity*dt,BallRadius);
                Height=Math.Max(BallRadius,Height-dt*6);
            }
            else
            {
                p.Dribble.Advance(this,p,Players[marker],protecting,dt);
                Height=BallRadius;
            }
            BallMode=receiveTime>0?BallState.Receive:p.Velocity.LengthSquared()>.09f?BallState.Carry:BallState.Possession;
        }

        void AdvanceBall(float dt,Vector2 aim)
        {
            var previous = Ball;
            if (Owner >= 0) return;
            bool passing = intendedReceiver >= 0;
            if(Height<=.52f) cushionedBy=-1;
            float oldHeight=Height;
            bool bounce=verticalSpeed-MatchTuning.Gravity*dt < -3;
            IntegrateBall(ref Ball,ref BallVelocity,ref Height,ref verticalSpeed,ref bend,dt,dip);
            if(Height<=BallRadius) dip=0;
            if(Height<=BallRadius && bounce) BounceSoundSequence++;
            if (passing) passElapsed += dt;
            int contact = ContactPlayer(previous, Ball, oldHeight, out float fraction);
            if(ResolveChallenges(previous,dt,fraction)) return;
            if (contact >= 0)
            {
                if(IndirectOffence(contact,Vector2.Lerp(previous,Ball,fraction))) return;
                restartKicker=indirectKicker=penaltyKeeper=-1;
                if(BallMode==BallState.Shot) CompleteAdvantage(false);
                var p = Players[contact];
                bool blindsided = passing && p.Team != LastTouch && p.Slot != 0 &&
                    Vector2.Dot(p.Facing,Unit(-BallVelocity,p.Facing)) < -.35f && BallVelocity.LengthSquared() > 144;
                Ball = Vector2.Lerp(previous,Ball,fraction);
                float impactHeight=oldHeight+(Height-oldHeight)*fraction;
                p.ContactDirection = Unit(Ball - p.Position,p.Facing);
                bool keeperHands = p.Slot==0 && InKeeperArea(p,Ball) && InKeeperArea(p,p.Position) &&
                    !(passing && LastTouch==p.Team) && FlightTime>=MatchTuning.Reaction &&
                    Vector2.Dot(p.Facing,Unit(previous-p.Position,p.Facing))>.20f &&
                    (p.KeeperRecovery<=.16f || p.KeeperDiveLeft>0);
                Height=impactHeight;
                if(Crossing && p.Team==0 && intendedReceiver>=0 && intent.Type!=KickType.None &&
                    intent.Player==intendedReceiver && Vector2.DistanceSquared(Ball,passPoint)<6.25f)
                {
                    // A teammate may beat the selected runner to the same delivery.
                    intent.Player=Selected=contact;
                }
                ResetDelivery();
                if(!blindsided && AerialTouch(contact,impactHeight,keeperHands)) return;
                bool fastShot = BallMode == BallState.Shot && BallVelocity.LengthSquared() > 225;
                bool difficultCatch=keeperHands && (BallVelocity.LengthSquared()>256 ||
                    p.KeeperDiveLeft>0 && BallVelocity.LengthSquared()>100 ||
                    Math.Abs(verticalSpeed)>7);
                bool bodyHit = (!passing || FlightTime<.11f || p.Slot==0) && impactHeight>1 && !keeperHands;
                bool keeperBlock=p.Slot==0 && !keeperHands && LastTouch!=p.Team &&
                    BallVelocity.LengthSquared()>36;
                if (fastShot || difficultCatch || bodyHit || blindsided || keeperBlock)
                {
                    var normal = Unit(Ball - Vector2.Lerp(p.PreviousPosition,p.Position,fraction),-Unit(BallVelocity,p.Facing));
                    float retained=keeperHands?MatchTuning.Parry:MatchTuning.Deflection;
                    var reflected=(BallVelocity-2*Vector2.Dot(BallVelocity,normal)*normal)*retained;
                    if (keeperHands)
                    {
                        var left=Unit(new Vector2(p.Attack*.7f,-1),p.Facing);
                        var right=Unit(new Vector2(p.Attack*.7f,1),p.Facing);
                        float l=Vector2.DistanceSquared(Ball+left*5,Players[Nearest(1-p.Team,Ball+left*5)].Position);
                        float r=Vector2.DistanceSquared(Ball+right*5,Players[Nearest(1-p.Team,Ball+right*5)].Position);
                        var safe=l>r?left:right;
                        reflected=Vector2.Lerp(reflected,safe*reflected.Length(),.28f);
                        p.KeeperRecovery=Math.Max(p.KeeperRecovery,.36f);
                        p.SavePose=Math.Max(p.SavePose,.25f);
                    }
                    BallVelocity=reflected;
                    verticalSpeed = Math.Max(.8f,Math.Abs(verticalSpeed)*.30f);
                    bool deliberate = p.Slot != 0 && p.Team != LastTouch && FlightTime >= MatchTuning.Reaction &&
                        p.Tackle.Active && Vector2.Dot(p.ContactDirection,normal)>.2f;
                    if (deliberate)
                    {
                        p.TacklePose = .22f;
                        BallVelocity = BallVelocity*.65f + new Vector2(p.Attack,Math.Sign(p.Position.Y)) * 2;
                    }
                    p.Motion.Mark(keeperHands ? MotionKind.Parry : deliberate ? MotionKind.Block : MotionKind.Bump,Ball,impactHeight);
                    if (keeperHands) FlightTime=0;
                    LastTouch = p.Team;
                    kicker = contact;
                    reclaimDelay = .18f;
                    intendedReceiver = -1;
                    BallMode = BallState.Contest;
                    return;
                }
                p.ReceivePose = .23f;
                bool firstTime=intent.Type!=KickType.None && contact==intent.Player;
                p.Motion.Mark(keeperHands?MotionKind.Catch:p.Team!=LastTouch?MotionKind.Intercept:MotionKind.Receive,Ball,impactHeight);
                if (keeperHands) p.KeeperRecovery=Math.Max(p.KeeperRecovery,.30f);
                var exit=contact==Selected && aim.LengthSquared()>.025f?aim:Unit(p.Velocity,p.Facing);
                Control(contact,exit);
                Height=impactHeight;
                if(impactHeight>.55f) receiveTime=Math.Max(receiveTime,(impactHeight-BallRadius)/6+.04f);
                if(firstTime) ExecuteIntent(contact,true,impactHeight);
                return;
            }
            if ((passing && passElapsed > passDuration + .18f) ||
                (BallMode == BallState.Contest && !passing && reclaimDelay <= 0) || BallVelocity.LengthSquared() < .04f)
            {
                intendedReceiver = -1;
                Crossing=false;
                BallMode = BallState.Loose;
            }
            if(Math.Abs(Ball.X)>HalfLength || Math.Abs(Ball.Y)>HalfWidth)
            {
                if(BallMode!=BallState.Shot && RecallAdvantage()) return;
            }
            if (Math.Abs(Ball.X) > HalfLength)
            {
                float end = Math.Sign(Ball.X);
                float dx = Ball.X - previous.X;
                float t = Math.Abs(dx) < .00001f ? 1 : Bound((end * HalfLength - previous.X) / dx, 0, 1);
                float z = previous.Y + (Ball.Y - previous.Y) * t;
                float crossingHeight = oldHeight+(Height-oldHeight)*t;
                float frameRadius = BallRadius + .055f;
                bool post = Math.Abs(Math.Abs(z)-GoalHalf) <= frameRadius && crossingHeight <= 2.44f + frameRadius;
                bool bar = Math.Abs(crossingHeight-2.44f) <= frameRadius && Math.Abs(z) <= GoalHalf + frameRadius;
                if (post || bar)
                {
                    CompleteAdvantage(false);
                    penaltyKeeper=-1;
                    PostSoundSequence++;
                    Ball = new Vector2(end*(HalfLength-.005f),z);
                    BallVelocity = new Vector2(-BallVelocity.X*.62f,BallVelocity.Y*.78f);
                    if (bar) verticalSpeed = -Math.Abs(verticalSpeed)*.65f;
                    intendedReceiver = -1;
                    Crossing=false;
                    bend=Vector2.Zero;
                    BallMode = BallState.Loose;
                    return;
                }
                if (Math.Abs(z) < GoalHalf - BallRadius && crossingHeight < 2.44f - BallRadius)
                {
                    CompleteAdvantage(true);
                    ApplyDeferred();
                    if(State==Phase.Finished) return;
                    penaltyKeeper=-1;
                    if(indirectKicker>=0)
                    {
                        int defending=end>0?1:0;
                        if(Players[indirectKicker].Team==defending)
                            SetCorner(1-defending,new Vector2(end*(HalfLength-1),z>=0?HalfWidth-1:1-HalfWidth));
                        else SetPiece(defending*11,new Vector2(end*(HalfLength-5.5f),0),"Tiro de meta");
                        return;
                    }
                    BeginCelebration(end > 0 ? 0 : 1, end, z, crossingHeight);
                }
                else
                {
                    CompleteAdvantage(false);
                    ApplyDeferred();
                    if(State==Phase.Finished) return;
                    if(BallMode==BallState.Shot && kicker>=0) Players[kicker].Motion.Mark(MotionKind.Miss,Ball,Height);
                    int defending = end > 0 ? 1 : 0;
                    bool corner = LastTouch == defending;
                    int team = corner ? 1 - defending : defending;
                    var spot = new Vector2(end * (corner ? HalfLength - 1 : HalfLength - 5.5f),
                        corner ? (z >= 0 ? 1 : -1) * (HalfWidth - 1) : 0);
                    if(corner) SetCorner(team,spot);
                    else SetPiece(team*11,spot,"Tiro de meta");
                }
                return;
            }
            if (Math.Abs(Ball.Y) > HalfWidth)
            {
                CompleteAdvantage(false);
                ApplyDeferred();
                if(State==Phase.Finished) return;
                var spot = ClampField(Ball, 1);
                SetPiece(Nearest(1 - LastTouch, spot, -1, true), spot, "Lateral");
                return;
            }
        }

        int ContactPlayer(Vector2 from, Vector2 to, float oldHeight, out float earliest)
        {
            earliest = 1;
            int best = -1;
            for (int i = 0; i < Players.Length; i++)
            {
                if(Players[i].SentOff || Players[i].Fallen>0) continue;
                if(i==cushionedBy && oldHeight>.52f) continue;
                if ((i == kicker || (BallMode==BallState.Contest && i==pokedFrom)) && reclaimDelay > 0) continue;
                var p = Players[i];
                bool receiver = i == intendedReceiver;
                bool pass = intendedReceiver >= 0;
                if (restartKicker<0 && pass && !receiver && p.Team == LastTouch && !Crossing && oldHeight<.53f) continue;
                bool keeper = p.Slot == 0 && InKeeperArea(p,p.Position) && InKeeperArea(p,from) &&
                    !(pass && LastTouch==p.Team);
                bool ready = FlightTime >= MatchTuning.Reaction;
                bool facing = Vector2.Dot(p.Facing, Unit(from-p.Position,p.Facing)) > .20f;
                bool block = BallMode == BallState.Shot && p.Team != LastTouch && ready &&
                    p.TacklePose > 0 && facing;
                float reach=receiver ? MatchTuning.ReceivingReach + (MatchTuning.FirstTouchReach-MatchTuning.ReceivingReach)*
                    Bound(Vector2.Dot(p.Facing,Unit(from-p.Position,p.Facing)),0,1) : MatchTuning.BodyRadius;
                bool diving = keeper && p.Team != LastTouch && p.KeeperDiveLeft > 0 && ready;
                bool handsReady=keeper && ready && facing && (p.KeeperRecovery<=.16f || diving);
                if (keeper)
                {
                    float extension=diving && Vector2.Dot(Unit(from-p.Position,p.Facing),p.KeeperDiveDirection)>-.1f
                        ? MatchTuning.KeeperReach*Bound(((penaltyKeeper==i?.54f:MatchTuning.DiveTime)-p.KeeperDiveLeft)/.15f,0,1):0;
                    reach=handsReady ? .63f+extension : MatchTuning.BodyRadius;
                }
                else if (BallMode == BallState.Shot)
                {
                    // A planted foot or head presents less width than the torso.
                    float h=(oldHeight+Height)*.5f;
                    reach = h < .55f ? .30f : h > 1.4f ? .27f : MatchTuning.BodyRadius;
                    if (block && h < .8f) reach += .21f;
                }
                else if (pass && !receiver && facing && ready) reach = MatchTuning.BlockReach;
                else if (!pass && BallMode != BallState.Shot) reach = .85f;
                // Earliest entry into the moving player's contact circle, relative to the ball.
                var offset = from-p.PreviousPosition;
                var delta = to-from-(p.Position-p.PreviousPosition);
                const float low=-BallRadius;
                float high=handsReady ? (diving ? 2.18f : 1.82f) : pass ? 1.05f : 1.65f;
                bool elevated=Math.Max(oldHeight,Height)>.53f && BallMode!=BallState.Shot;
                if(elevated && !handsReady)
                {
                    high=1.96f;
                    reach=oldHeight>1.42f?.405f:oldHeight>1.02f?.46f:.64f;
                }
                if(handsReady && p.Jump.Height>0)
                {
                    high=2.16f;
                    reach=.59f;
                }
                if((WallMask&(1<<i))!=0) {reach=.45f;high=1.95f;}
                if(!keeper && p.Jump.Height>.08f) reach=Math.Min(reach,.46f);
                if(penaltyKeeper==i && diving)
                {
                    high=Math.Min(high,1.78f+.51f*diveInput.Y);
                    if(diveInput.Y>.45f && oldHeight<.45f) reach=MatchTuning.BodyRadius;
                }
                if(!SweepBody(offset,delta,reach,oldHeight-p.PreviousLift,Height-p.Jump.Height,low,high,out float t)
                    || t>earliest) continue;
                var point=from+(to-from)*t;
                if(Math.Abs(point.X)>HalfLength || Math.Abs(point.Y)>HalfWidth) continue;
                best=i; earliest=t;
            }
            return best;
        }

        void SetPiece(int id, Vector2 spot, string title)
        {
            foreach (var p in Players) p.Velocity = Vector2.Zero;
            Players[id].Position = spot;
            Players[id].Facing = Unit(-spot, new Vector2(Players[id].Attack, 0));
            Restart(id, title);
            exemptPasser=id;
        }

        void Control(int id,Vector2 exit)
        {
            var p = Players[id];
            if (intent.Player != id) intent=default;
            ResetDelivery();
            OffsideMask=0;
            Owner = id;
            protecting = false;
            intendedReceiver = -1;
            LastTouch = p.Team;
            if (LastTouch == 0) Selected = id;
            possessionTime = verticalSpeed = 0;
            nextDecision = .30f;
            Height = BallRadius;
            receiveIntent=exit;
            BallVelocity=p.Velocity+Limit((BallVelocity-p.Velocity)*MatchTuning.CushionRetention,8f);
            p.Dribble.Begin();
            pokedFrom=-1;
            receiveTime = MatchTuning.CushionTime;
            BallMode = BallState.Receive;
            challengeLock = .42f;
        }

        public void Pass(int id, Vector2 aim, bool through = false, bool loft = false)
        {
            if (Owner != id || CornerReady || TakingKick) return;
            ResetDelivery();
            var p = Players[id];
            if(loft && OnWing && Cross(id,aim,.58f,false)) return;
            int target;
            if (through && !loft)
            {
                var run = AttackingKicks.Through(this,id,aim);
                target = run.Player;
                passPoint = run.Point;
                passDuration = run.Seconds;
            }
            else if(!loft)
            {
                var ground=AttackingKicks.Ground(this,id,aim);
                target=ground.Player; passPoint=ground.Point; passDuration=ground.Seconds;
            }
            else
            {
                target=brain.LoftReceiver(this,id,aim,through);
                var mate=Players[target];
                float travel=Bound(Vector2.Distance(Ball,mate.Position)/MatchTuning.LoftSpeed,.15f,3.4f);
                var lead=mate.Velocity*travel*(through?.85f:.52f)+new Vector2(p.Attack*travel*3.2f,0);
                passPoint=ClampField(mate.Position+Limit(lead,travel*6),.85f);
                passDuration=Math.Max(.15f,Vector2.Distance(Ball,passPoint)/MatchTuning.LoftSpeed);
            }
            float distance = Vector2.Distance(Ball,passPoint);
            passElapsed = FlightTime = 0;
            p.Facing = Unit(passPoint-Ball,p.Facing);
            p.ContactDirection = p.Facing;
            var passMotion=loft ? (Math.Abs(p.Position.Y)>17 && Math.Abs(passPoint.Y)<14 ? MotionKind.Cross : MotionKind.Loft)
                : through ? MotionKind.Through : p.ReceivePose>.09f ? MotionKind.FirstPass : MotionKind.Pass;
            p.Motion.Mark(passMotion,Ball,Height);
            p.KickPose = .28f;
            float drag = loft ? MatchTuning.AirDrag : MatchTuning.RollDrag;
            BallVelocity = p.Facing * (distance/passDuration + .5f*drag*passDuration);
            Height = BallRadius;
            verticalSpeed = loft ? MatchTuning.Gravity * passDuration * .5f : 0;
            Owner = -1;
            protecting = false;
            intendedReceiver = target;
            receiverMomentum=Players[target].Velocity;
            kicker = id;
            reclaimDelay = passDuration + .05f;
            LastTouch = p.Team;
            BallMode = loft ? BallState.LoftPass : through ? BallState.ThroughPass : BallState.GroundPass;
            if (p.Team == 0) Selected = target;
            RecordPlay(id);
            brain.Reset();
        }

        public void Shoot(int id, Vector2 aim, float power = .65f, bool low = false, bool finesse = false, bool chip = false)
        {
            if (Owner != id || CornerReady || TakingKick) return;
            ResetDelivery();
            var p = Players[id];
            power = Bound(power <= 0 ? .35f : power, .15f, 1);
            strikeSeed = unchecked(strikeSeed * 1664525u + 1013904223u);
            float variation = (strikeSeed >> 8) / 8388607.5f - 1;
            var strike = AttackingKicks.Finish(this,id,aim,power,low,finesse,chip,variation);
            BallVelocity = strike.Velocity;
            verticalSpeed = strike.Lift;
            p.Facing = Unit(BallVelocity,p.Facing);
            p.ContactDirection = p.Facing;
            p.Motion.Mark(chip?MotionKind.Chip:low?MotionKind.Low:finesse?MotionKind.Inside:MotionKind.Drive,Ball,Height);
            p.KickPose = .28f;
            brain.Reset();
            FlightTime = 0;
            foreach (var player in Players) player.KeeperCommitted=false;
            Height = BallRadius;
            Owner = -1;
            protecting = false;
            intendedReceiver = -1;
            kicker = id;
            reclaimDelay = .32f;
            LastTouch = p.Team;
            BallMode = BallState.Shot;
            RecordPlay(id);
            intent=default;
        }

        void SeparatePlayers()
        {
            for (int i = 0; i < Players.Length; i++)
            for (int j = i + 1; j < Players.Length; j++)
            {
                var a = Players[i]; var b = Players[j];
                if(a.SentOff || b.SentOff) continue;
                var diff = a.Position - b.Position;
                float sq = diff.LengthSquared();
                if (sq >= .64f) continue;
                float distance = (float)Math.Sqrt(sq);
                var axis = distance > .001f ? diff / distance : new Vector2(0, 1);
                if(a.Jump.Height>0 || b.Jump.Height>0)
                {
                    float closing=Vector2.Dot(b.Velocity-a.Velocity,axis);
                    if(closing>0)
                    {
                        a.Velocity+=axis*(closing*.52f);
                        b.Velocity-=axis*(closing*.52f);
                    }
                }
                else ShoulderContact(i,j,axis);
                var push = axis * ((.8f - distance) * .5f);
                a.Position = ClampField(a.Position + push, .35f);
                b.Position = ClampField(b.Position - push, .35f);
            }
        }

        public int Nearest(int team, Vector2 point, int exclude = -1, bool outfield = false)
        {
            int best = team * 11;
            float distance = float.MaxValue;
            for (int i = team * 11 + (outfield ? 1 : 0); i < (team + 1) * 11; i++)
            {
                if (i == exclude || Players[i].SentOff) continue;
                float d = Vector2.DistanceSquared(Players[i].Position, point);
                if (d < distance) { best = i; distance = d; }
            }
            return best;
        }

        public static float Bound(float v, float min, float max) => Math.Max(min, Math.Min(max, v));
        public static Vector2 ClampField(Vector2 p, float margin) => new Vector2(
            Bound(p.X, -HalfLength + margin, HalfLength - margin),
            Bound(p.Y, -HalfWidth + margin, HalfWidth - margin));
        public static Vector2 Unit(Vector2 v, Vector2 fallback) => v.LengthSquared() > .0001f ? Vector2.Normalize(v) : fallback;
        public static Vector2 Limit(Vector2 v, float max) => v.LengthSquared() > max * max ? Vector2.Normalize(v) * max : v;
    }
}
