using System;
using System.Numerics;

namespace Footera
{
    public enum Phase { Playing, Restart, Finished, Celebrating }
    public enum BallState { Possession, Carry, GroundPass, LoftPass, ThroughPass, Receive, Shot, Loose, Contest }
    public struct Commands
    {
        public Vector2 Move, Contact;
        public bool Charge, Skip, TouchAssist;
        public bool Pass, Through, Shoot, Tackle, Switch, Sprint, Protect, LowShot, Finesse, Lob, Chip, Pressure;
        public float ShotPower;
        public bool SuperShot;
        public KickType Delivery;
        public KickType Requested => Shoot?KickType.Shot:Delivery!=KickType.None?Delivery:
            Lob?KickType.Loft:Through?KickType.Through:Pass?KickType.Pass:KickType.None;

        // An input frame may arrive between fixed ticks. Keep the release and all its modifiers together.
        public void Queue(Commands input)
        {
            Contact=input.Contact;
            Charge|=input.Charge;
            Skip|=input.Skip;
            // Keep the tackle direction and slide modifier until the next simulation tick.
            if(!Tackle || input.Tackle) { Sprint=input.Sprint; TouchAssist=input.TouchAssist; }
            if(input.Tackle || input.Requested!=KickType.None || (!Tackle && Requested==KickType.None))
                Move=input.Move;
            Protect=input.Protect;
            Pressure=input.Pressure;
            Tackle|=input.Tackle;
            Switch|=input.Switch;
            if(input.Requested==KickType.None) return;
            Delivery=input.Delivery;
            Pass=input.Pass; Through=input.Through; Lob=input.Lob; Shoot=input.Shoot;
            ShotPower=input.ShotPower; LowShot=input.LowShot; Finesse=input.Finesse;
            Chip=input.Chip; SuperShot=input.SuperShot;
        }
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
        public KeeperAction KeeperState { get; internal set; }
        internal float KeeperDiveLeft, KeeperRecovery, KeeperRead, KeeperScan;
        internal Vector2 KeeperTarget, ObservedVelocity, ObservedCurve;
        internal int ReadCarrier=-1;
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
        float delay, possessionTime, challengeLock, verticalSpeed, reclaimDelay;
        int kicker, intendedReceiver = -1, pokedFrom = -1;
        float manualLeft, selectLock, autoSwitchDelay, receiveTime, passDuration, passElapsed;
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
            Array.Clear(report,0,report.Length);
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
            ClearBoundary();
            CornerReady=false;
            foreach(var p in Players) p.Jump=default;
            Control(taker,Vector2.Zero);
            BallVelocity=Vector2.Zero;
            intent=default;
            foreach(var player in Players) player.Tackle=default;
            manualLeft = selectLock = autoSwitchDelay = receiveTime = 0;
            protecting = false;
            Height = BallRadius;
            Ball = Players[taker].Position + Players[taker].Facing * .60f;
            BallMode = BallState.Possession;
            FlightTime = 0;
            foreach (var player in Players)
            {
                player.KeeperDiveLeft = player.KeeperRecovery = 0;
                player.KeeperCommitted = false;
                player.KeeperState=KeeperAction.Set;
                player.KeeperRead=0;
                player.KeeperScan=0;
                player.KeeperTarget=player.Position;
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
            if(State!=Phase.Playing || TakingKick || Stage!=BoundaryStage.None) queuedDefender=-1;
            MoveReferee(dt);
            if(Stage!=BoundaryStage.None) { BoundaryStep(dt,input); return; }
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
            // Count controlled time and passes in flight, excluding loose balls and stoppages.
            int possession=Owner>=0?Players[Owner].Team:intendedReceiver>=0?LastTouch:-1;
            if(possession>=0) report[possession].PossessionSeconds+=Math.Min(dt,Remaining);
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
            autoSwitchDelay-=dt;
            if(penaltyKeeper==0) Selected=0;
            else if(!Attacking) SelectDefender(input,aim);

            if(PreparingPass && intent.ContactIn<=.0001f && Height<.52f) ExecuteIntent(Owner,false,Height);
            protecting = input.Protect && Owner == Selected;
            manualLeft=aim.LengthSquared()>.002f || input.Pressure || input.Tackle || input.Switch ? .16f : manualLeft-dt;
            bool manualDefense=!Attacking && (manualLeft>0 || selectLock>0 || penaltyKeeper==0 || AerialChance);
            int manualId=Attacking || manualDefense ? Selected : -1;
            brain.Plan(this,dt,manualDefense?Selected:-1,Owner>=0 && Owner==manualId);
            if(Owner>=0 && Owner!=manualId) protecting=brain.ProtectCarry(Owner);
            ObserveRun(dt);
            ReadManualChallenge(input,aim);

            float carrySpeed=0;
            var drive=aim;
            if(Owner>=0)
            {
                var runner=Players[Owner];
                bool run=input.Sprint;
                if(manualId!=Owner) drive=brain.Movement(this,Owner,out run);
                carrySpeed=runner.Dribble.RunSpeed(this,runner,drive,run,protecting,dt);
            }
            var beforeChallenge=Ball;
            int challenger=Owner>=0?brain.Presser[1-Players[Owner].Team]:-1;
            int nearestMarker=Owner>=0?Nearest(1-Players[Owner].Team,Ball):-1;
            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                if(p.SentOff) continue;
                p.Fallen=Math.Max(0,p.Fallen-dt);
                bool manual = i == manualId;
                p.PreviousLift=p.Jump.Height;
                PrepareJump(p,i);
                p.Jump.Step(dt);
                p.Tackle.Tick(dt);
                TrackCarrier(p,dt);
                p.KickPose = Math.Max(0, p.KickPose - dt);
                p.ReceivePose = Math.Max(0, p.ReceivePose - dt);
                p.TacklePose = Math.Max(0, p.TacklePose - dt);
                p.SavePose = Math.Max(0, p.SavePose - dt);
                bool sprint=false;
                Vector2 direction = i==Owner ? drive : manual ? aim : brain.Movement(this,i,out sprint);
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
                else if(manual && !Attacking && input.Pressure)
                {
                    direction=Owner>=0 && !KeeperDistributing ? Contain(p,aim,true,input.Sprint) :
                        Limit((brain.PressurePoint-p.Position)*.88f+aim*.65f,1);
                }
                else if(manual && !Attacking && Owner>=0 && !input.Sprint)
                    direction=AssistApproach(p,aim,input.TouchAssist);
                else if (manual && Owner < 0 && !Attacking && aim.LengthSquared() < .02f && BallMode == BallState.Loose)
                    direction = Limit((Ball - p.Position) * .55f, 1);

                bool sprinting=manual && input.Sprint || receiving || sprint;
                float speed=sprinting?MatchTuning.Sprint:MatchTuning.Run;
                // Leave fine stick control intact below the sprint band.
                if(manual && input.Sprint && !receiving && !input.Pressure && !protecting && !HighBall)
                    direction=Limit(direction*(1+.11f*Bound((direction.Length()-.64f)/.26f,0,1)),1);
                if(i==Owner) speed=protecting?carrySpeed*.65f:carrySpeed;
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
                        else KeeperMovement(p,dt,out direction, out speed);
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
                if(manual && i!=Owner && !receiving && !keeperAI && !p.Tackle.Active)
                {
                    if(desired.LengthSquared()<.01f) acceleration=67;
                    else if(Vector2.Dot(desired,p.Velocity)<.45f*p.Velocity.LengthSquared()) acceleration=60;
                }
                else if(marking && !p.Tackle.Active)
                {
                    // A plant can shed speed quickly, but it cannot turn braking
                    // force into sideways acceleration or a backwards sprint.
                    float motion=p.Velocity.LengthSquared();
                    float along=Vector2.Dot(desired,p.Velocity);
                    if(motion>12 && along<.72f*motion && desired.LengthSquared()>4)
                        acceleration=Math.Min(acceleration,along<0?21:MatchTuning.Acceleration);
                    float forward=Vector2.Dot(p.Facing,desired);
                    desired=Limit(desired,5.2f+Math.Max(0,forward)*.55f);
                }
                if(!keeperAI && !p.Tackle.Active && p.Tackle.Recovery>0 && (marking || p.Tackle.Missed))
                {
                    acceleration=Math.Min(acceleration,17);
                    if(p.Tackle.Missed)
                    {
                        float plant=Bound((p.Tackle.Recovery-.16f)*4,0,1);
                        desired*=1-.82f*plant;
                        if(plant>.45f && desired.LengthSquared()<p.Velocity.LengthSquared())
                            acceleration=MatchTuning.Braking;
                    }
                }
                if(p.Slot==0 && p.KeeperDiveLeft>0) acceleration=46;
                else if(p.Jump.Height>0) acceleration=2.4f;
                else if(p.Jump.Landing>0) acceleration*=.54f;
                if(i==Owner)
                {
                    var carryVelocity=StickDribble.Move(p.Velocity,direction,speed,dt);
                    float coast=manual && aim.LengthSquared()<.015f ? .35f*Bound(receiveTime/MatchTuning.CushionTime,0,1):0;
                    p.Velocity=Vector2.Lerp(carryVelocity,p.Velocity,coast);
                }
                else p.Velocity += Limit(desired - p.Velocity, dt * acceleration);
                p.PreviousPosition = p.Position;
                float margin=penaltyKeeper==i?0:Math.Min(.45f,Math.Min(HalfLength-Math.Abs(p.Position.X),HalfWidth-Math.Abs(p.Position.Y)));
                p.Position = ClampField(p.Position + p.Velocity * dt, margin);
                p.Velocity = (p.Position - p.PreviousPosition) / dt;
                bool waitingToIntercept = !manual && intendedReceiver >= 0 && p.Team != LastTouch &&
                    brain.Presser[p.Team] == i && Vector2.DistanceSquared(p.Position,Ball)<42;
                if(i==Owner)
                    p.Facing=p.Dribble.Turn(p.Facing,direction,p.Velocity.Length(),dt);
                else if (keeperAI)
                {
                    if(p.KeeperDiveLeft<=0 && p.KeeperRecovery<.25f) p.Facing=Unit(Ball-p.Position,p.Facing);
                }
                else if(p.Tackle.Active) p.Facing=p.Tackle.Direction;
                else if(marking && !manual && direction.LengthSquared()>.5f && p.Velocity.LengthSquared()>1)
                    p.Facing=p.Dribble.Turn(p.Facing,desired,p.Velocity.Length(),dt);
                else if((BallMode==BallState.Shot && p.Team!=LastTouch &&
                    Vector2.DistanceSquared(Ball,p.Position)<100 && Vector2.Dot(Ball-p.Position,BallVelocity)<0) ||
                    (manual && input.Pressure) || waitingToIntercept || (marking && manual && !input.Sprint &&
                    Vector2.DistanceSquared(Ball,p.Position)<13 && Vector2.Dot(aim,Unit(Ball-p.Position,p.Facing))>-.4f) ||
                    (i==challenger && Vector2.DistanceSquared(Ball,p.Position)<12) ||
                    (HighBall && Vector2.DistanceSquared(Ball,p.Position)<30))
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

            if(!Players[0].SentOff) MoveGloves(Players[0],dt);
            if(!Players[11].SentOff) MoveGloves(Players[11],dt);
            if (Owner >= 0)
            {
                int marker=nearestMarker;
                if(exemptPasser==Owner && (aim.LengthSquared()>.05f && Owner==Selected || possessionTime>1.2f)) exemptPasser=-1;
                UpdateCarry(marker,aim,dt);
                if(CollectExposedBall()) return;
                int blocker=CarryContact(beforeChallenge,out float arrival);
                if(ResolveChallenges(beforeChallenge,dt,arrival)) return;
                if(blocker>=0)
                {
                    StopCarry(blocker,Vector2.Lerp(beforeChallenge,Ball,arrival));
                    return;
                }
                int carrier = Owner;
                if(carrier!=manualId && Height<.52f) brain.PlayBall(this,carrier,possessionTime);
                if(Owner>=0 && Height<.6f && challenger>=0 && challenger!=manualId)
                    ReadChallenge(challenger);
            }
            if(TakingKick || State==Phase.Finished || Interference()) return;
            AdvanceBall(dt,aim);
        }

        void SelectDefender(Commands input,Vector2 aim)
        {
            var current=Players[Selected];
            bool unavailable=current.Slot==0 || current.SentOff || current.Fallen>0;
            bool automatic=!input.Switch && !unavailable;
            if(automatic)
            {
                if(selectLock>0 || autoSwitchDelay>0 || queuedDefender==Selected || input.Tackle || current.Tackle.Active ||
                    current.Jump.Active || AerialChance || (BallMode==BallState.Shot && LastTouch==0)) return;
                if((aim.LengthSquared()>.002f || input.Pressure || manualLeft>0) &&
                    Vector2.DistanceSquared(current.Position,Ball)<196) return;
            }

            // Follow the carrier rather than the oscillating dribble touches.
            var point=Owner>=0 ? Ball+Players[Owner].Velocity*.14f :
                HighBall && FlightTime>.2f && BallMode!=BallState.Shot ? Ball+Limit(drop-Ball,12) :
                Ball+BallVelocity*(intendedReceiver>=0?Math.Min(.20f,PassTimeLeft):.12f);
            float best=automatic ? Vector2.Distance(current.Position+current.Velocity*.10f,point)-2.2f : float.MaxValue;
            int candidate=Selected;
            for(int i=1;i<11;i++)
            {
                var p=Players[i];
                if(i==Selected || p.SentOff || p.Fallen>0 || p.Tackle.Active) continue;
                float distance=Vector2.Distance(p.Position+p.Velocity*.10f,point);
                if(distance>=best) continue;
                candidate=i;
                best=distance;
            }
            if(candidate==Selected) return;
            Selected=candidate;
            selectLock=input.Switch?.85f:0;
            autoSwitchDelay=.30f;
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

        void BeginCelebration(int team, float end, float z, float crossingHeight)
        {
            scoringTeam = team;
            CelebratingPlayer = kicker >= 0 && Players[kicker].Team == team && Players[kicker].Slot != 0
                ? kicker : Nearest(team, new Vector2(end * HalfLength, z), -1, true);
            CelebrationElapsed = 0;
            RecordOnTarget(team);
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
            if(kick.Type==KickType.Shot)
            {
                Shoot(player,kick.Aim,kick.Power,kick.Low,kick.Finesse,kick.Chip,kick.SuperShot);
                if(firstTime) Players[player].Motion.Mark(impactHeight>.50f?MotionKind.Volley:MotionKind.FirstShot,Ball,impactHeight);
            }
            else
            {
                bool low=kick.Type==KickType.LowCross;
                bool manualCross=kick.Type==KickType.Cross || low && CanCrossLow;
                bool autoCross=kick.Type==KickType.Loft && OnWing;
                if((manualCross || autoCross) && Cross(player,kick.Aim,kick.Power,low || kick.Low,
                    high:kick.Type==KickType.Cross || kick.Chip,explicitCross:manualCross)) return;
                bool through=kick.Type==KickType.Through || kick.Type==KickType.ThroughLoft;
                bool loft=kick.Type==KickType.Loft || kick.Type==KickType.HighPass ||
                    kick.Type==KickType.Cross || kick.Type==KickType.ThroughLoft;
                ReleasePass(player,kick.Aim,through,loft,-1,kick.Power,kick.Type);
            }
            if(firstTime) Height=impactHeight;
        }

        void UpdateCarry(int marker,Vector2 lastMove,float dt)
        {
            var p=Players[Owner];
            if(collectedByHand && Owner==Selected && lastMove.LengthSquared()>.025f)
                collectedByHand=false;
            if(collectedByHand && p.Slot==0 && possessionTime<.46f)
            {
                float lower=PreparingPass?1:Smooth((possessionTime-.24f)/.22f);
                var target=p.Position+p.Facing*(.28f+.25f*lower);
                BallVelocity=p.Velocity+Limit((target-Ball)*12,5);
                Ball=ClampField(Ball+BallVelocity*dt,BallRadius);
                float hold=.99f+(BallRadius-.99f)*lower+p.Jump.Height-.48f*Keepers[p.Team].Extension;
                Height=Math.Max(BallRadius,Height+Bound(hold-Height,-dt*7,dt*7));
                BallMode=BallState.Receive;
                return;
            }
            if(receiveTime>0)
            {
                var exit=Owner==Selected && lastMove.LengthSquared()>.025f?lastMove:receiveIntent;
                // Cushion on the free side when a rival is already shoulder to shoulder.
                var side=Players[marker].Position-p.Position;
                var direction=Unit(exit,p.Facing);
                if(side.LengthSquared()<1.3f && Vector2.Dot(direction,side)>.15f)
                {
                    var normal=Unit(side,p.Facing);
                    var tangent=new Vector2(-normal.Y,normal.X);
                    float flank=Vector2.Dot(Ball-p.Position,tangent);
                    direction=Unit(direction-normal*Vector2.Dot(normal,direction)+tangent*(flank>0?.55f:-.55f),direction);
                }
                var foot=p.Position+direction*(.42f+.22f*Bound(p.Velocity.Length()/8,0,1));
                var desired=p.Velocity+Limit((foot-Ball)*10,6);
                BallVelocity=Vector2.Lerp(BallVelocity,desired,Bound(dt*21,0,1));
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

        void MoveFreeBall(float dt)
        {
            bool bounce=verticalSpeed-MatchTuning.Gravity*dt < -3;
            IntegrateBall(ref Ball,ref BallVelocity,ref Height,ref verticalSpeed,ref bend,dt,dip);
            if(Height<=BallRadius) dip=0;
            if(Height<=BallRadius && bounce) BounceSoundSequence++;
        }

        void AdvanceBall(float dt,Vector2 aim)
        {
            var previous = Ball;
            if (Owner >= 0) return;
            bool passing = intendedReceiver >= 0;
            if(Height<=.52f) cushionedBy=-1;
            float oldHeight=Height;
            MoveFreeBall(dt);
            if (passing) passElapsed += dt;
            int contact = ContactPlayer(previous, Ball, oldHeight, out float fraction,out bool leg,out var keeperHit);
            float endTime=LineTime(previous.X,Ball.X,HalfLength+BallRadius);
            float sideTime=LineTime(previous.Y,Ball.Y,HalfWidth+BallRadius);
            float exitTime=Math.Min(endTime,sideTime);
            if(ResolveChallenges(previous,dt,Math.Min(fraction,exitTime))) return;
            if (contact >= 0 && fraction<=exitTime)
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
                Height=impactHeight;
                if(keeperHit!=KeeperPart.None)
                {
                    RecordSave(p.Team);
                    ResetDelivery();
                    ResolveKeeperSave(contact,keeperHit,Vector2.Lerp(p.PreviousPosition,p.Position,fraction));
                    return;
                }
                if(Crossing && p.Team==0 && intendedReceiver>=0 && intent.Type!=KickType.None &&
                    intent.Player==intendedReceiver && Vector2.DistanceSquared(Ball,passPoint)<6.25f)
                {
                    // A teammate may beat the selected runner to the same delivery.
                    intent.Player=Selected=contact;
                }
                bool legBlock=leg && (BallMode==BallState.Shot || Crossing || impactHeight>.53f ||
                    (BallVelocity-p.Velocity).LengthSquared()>1050);
                ResetDelivery();
                if(!legBlock && !blindsided && AerialTouch(contact,impactHeight)) return;
                bool fastShot = BallMode == BallState.Shot && BallVelocity.LengthSquared() > 225;
                bool bodyHit=(!passing || FlightTime<.11f || p.Slot==0) && impactHeight>1;
                bool keeperBlock=p.Slot==0 && LastTouch!=p.Team &&
                    BallVelocity.LengthSquared()>36;
                if (legBlock || fastShot || bodyHit || blindsided || keeperBlock)
                {
                    var normal = Unit(Ball - Vector2.Lerp(p.PreviousPosition,p.Position,fraction),-Unit(BallVelocity,p.Facing));
                    BallVelocity=(BallVelocity-2*Vector2.Dot(BallVelocity,normal)*normal)*MatchTuning.Deflection;
                    verticalSpeed = Math.Max(.8f,Math.Abs(verticalSpeed)*.30f);
                    bool deliberate = p.Slot != 0 && p.Team != LastTouch && FlightTime >= MatchTuning.Reaction &&
                        (leg || p.Tackle.Active || fastShot && Vector2.Dot(p.Facing,normal)>.35f);
                    if (deliberate)
                    {
                        p.TacklePose = .22f;
                        BallVelocity = BallVelocity*.65f + new Vector2(p.Attack,Math.Sign(p.Position.Y)) * 2;
                    }
                    p.Motion.Mark(deliberate ? MotionKind.Block : MotionKind.Bump,Ball,impactHeight);
                    LastTouch = p.Team;
                    cushionedTackle=false;
                    kicker = contact;
                    reclaimDelay = .18f;
                    intendedReceiver = -1;
                    BallMode = BallState.Contest;
                    return;
                }
                p.ReceivePose = .23f;
                bool firstTime=intent.Type!=KickType.None && contact==intent.Player;
                p.Motion.Mark(p.Team!=LastTouch?MotionKind.Intercept:MotionKind.Receive,Ball,impactHeight);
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
            // The frame is at the goal plane. The ball only goes out one radius later.
            if(Math.Abs(previous.X)<=HalfLength && Math.Abs(Ball.X)>HalfLength)
            {
                float plane=LineTime(previous.X,Ball.X,HalfLength);
                float z=previous.Y+(Ball.Y-previous.Y)*plane;
                float h=oldHeight+(Height-oldHeight)*plane;
                const float frame=BallRadius+.055f;
                bool post=Math.Abs(Math.Abs(z)-GoalHalf)<=frame && h<=GoalHeight+frame;
                bool bar=Math.Abs(h-GoalHeight)<=frame && Math.Abs(z)<=GoalHalf+frame;
                if(post || bar)
                {
                    CompleteAdvantage(false);
                    penaltyKeeper=-1;
                    PostSoundSequence++;
                    Ball=new Vector2(Math.Sign(Ball.X)*(HalfLength-.005f),z);
                    BallVelocity=new Vector2(-BallVelocity.X*.62f,BallVelocity.Y*.78f);
                    if(bar) verticalSpeed=-Math.Abs(verticalSpeed)*.65f;
                    intendedReceiver=-1;
                    Crossing=false;
                    bend=Vector2.Zero;
                    BallMode=BallState.Loose;
                    return;
                }
            }
            if(exitTime>1) return;
            var crossing=Vector2.Lerp(previous,Ball,exitTime);
            float crossingHeight=oldHeight+(Height-oldHeight)*exitTime;
            bool endLine=endTime<=sideTime;
            bool inside=endLine && Math.Abs(crossing.Y)<GoalHalf && crossingHeight<GoalHeight;
            bool directOwnGoal=restartKicker>=0 && Players[restartKicker].Attack*crossing.X<0;
            bool goal=inside && indirectKicker<0 && !directOwnGoal;
            if(!goal && BallMode!=BallState.Shot && RecallAdvantage()) return;
            CompleteAdvantage(goal);
            ApplyDeferred();
            if(State==Phase.Finished) return;
            if(goal)
            {
                penaltyKeeper=-1;
                BeginCelebration(crossing.X>0?0:1,Math.Sign(crossing.X),crossing.Y,crossingHeight);
                return;
            }
            if(BallMode==BallState.Shot && kicker>=0) Players[kicker].Motion.Mark(MotionKind.Miss,Ball,Height);
            BeginBoundary(crossing,endLine);
        }

        int ContactPlayer(Vector2 from, Vector2 to, float oldHeight, out float earliest,out bool leg,out KeeperPart keeperHit)
        {
            keeperHit=KeeperPart.None;
            earliest = 1;
            leg=false;
            int best = -1;
            for (int i = 0; i < Players.Length; i++)
            {
                if(Players[i].SentOff || Players[i].Fallen>0) continue;
                if(i==cushionedBy && oldHeight>.52f) continue;
                if(reclaimDelay>0 && (i==kicker || BallMode==BallState.Contest && i==pokedFrom))
                {
                    if(i!=kicker || BallMode!=BallState.Contest || !cushionedTackle) continue;
                }
                var p = Players[i];
                bool receiver = i == intendedReceiver;
                bool pass = intendedReceiver >= 0;
                if (restartKicker<0 && pass && !receiver && p.Team == LastTouch && !Crossing && oldHeight<.53f) continue;
                bool keeper=p.Slot==0 && InKeeperArea(p,p.Position) && !(pass && LastTouch==p.Team);
                if(keeper && (InKeeperArea(p,from) || InKeeperArea(p,to)))
                {
                    var part=KeeperSweep(p,from,to,oldHeight,out float when);
                    if(part!=KeeperPart.None && when<=earliest && InKeeperArea(p,Vector2.Lerp(from,to,when)))
                    {
                        best=i; earliest=when; leg=false; keeperHit=part;
                    }
                    continue;
                }
                float reach=receiver ? MatchTuning.ReceivingReach + (MatchTuning.FirstTouchReach-MatchTuning.ReceivingReach)*
                    Bound(Vector2.Dot(p.Facing,Unit(from-p.Position,p.Facing)),0,1) : MatchTuning.BodyRadius;
                if (BallMode == BallState.Shot)
                {
                    // A planted foot or head presents less width than the torso.
                    float h=(oldHeight+Height)*.5f;
                    reach = h < .55f ? .30f : h > 1.4f ? .27f : MatchTuning.BodyRadius;
                }
                else if (!pass && BallMode != BallState.Shot) reach = .85f;
                // Earliest entry into the moving player's contact circle, relative to the ball.
                var offset = from-p.PreviousPosition;
                var delta = to-from-(p.Position-p.PreviousPosition);
                const float low=-BallRadius;
                float high=pass ? 1.05f : 1.65f;
                bool elevated=Math.Max(oldHeight,Height)>.53f && BallMode!=BallState.Shot;
                if(elevated)
                {
                    high=1.96f;
                    reach=oldHeight>1.42f?.405f:oldHeight>1.02f?.46f:.64f;
                }
                if((WallMask&(1<<i))!=0) {reach=.45f;high=1.95f;}
                if(p.Jump.Height>.08f) reach=Math.Min(reach,.46f);
                bool body=SweepBody(offset,delta,reach,oldHeight-p.PreviousLift,Height-p.Jump.Height,low,high,out float t);
                bool boot=false;
                if(p.Team!=LastTouch && (pass || BallMode==BallState.Shot) &&
                    StepAcross(p,offset,delta,oldHeight,out float toe) && (!body || toe<t))
                {
                    t=toe;
                    boot=true;
                }
                if((!body && !boot) || t>earliest) continue;
                var point=from+(to-from)*t;
                if(Math.Abs(point.X)>HalfLength+BallRadius || Math.Abs(point.Y)>HalfWidth+BallRadius) continue;
                best=i; earliest=t; leg=boot; keeperHit=KeeperPart.None;
            }
            return best;
        }

        bool collectedByHand;
        internal bool KeeperDistributing => Owner>=0 && Players[Owner].Slot==0 &&
            (collectedByHand || exemptPasser==Owner) && possessionTime<1.2f &&
            Players[Owner].Velocity.LengthSquared()<2.25f && InKeeperArea(Players[Owner],Ball);

        void Control(int id,Vector2 exit,bool caught=false)
        {
            pendingShot=-1;
            collectedByHand=caught;
            cushionedTackle=false;
            var p = Players[id];
            if (intent.Player != id) intent=default;
            ResetDelivery();
            OffsideMask=0;
            Owner = id;
            protecting = false;
            intendedReceiver = -1;
            LastTouch = p.Team;
            if (LastTouch == 0)
            {
                Selected=id;
                selectLock=autoSwitchDelay=0;
            }
            possessionTime = verticalSpeed = 0;
            Height = BallRadius;
            receiveIntent=exit;
            // Absorb glancing contacts more than a pass running straight into the feet.
            var incoming=BallVelocity-p.Velocity;
            float direct=Bound(Vector2.Dot(Unit(incoming,Vector2.Zero),Unit(p.Position-Ball,p.Facing)),0,1);
            BallVelocity=p.Velocity+Limit(incoming*MatchTuning.CushionRetention,3+4*direct);
            p.Dribble.Begin();
            pokedFrom=-1;
            receiveTime = MatchTuning.CushionTime;
            BallMode = BallState.Receive;
            challengeLock = MatchTuning.Reaction;
        }

        public void Pass(int id, Vector2 aim, bool through = false, bool loft = false)
            => ReleasePass(id,aim,through,loft,-1);

        internal void ReleasePass(int id,Vector2 aim,bool through,bool loft,int chosen,
            float charge=0,KickType style=KickType.None)
        {
            if (Owner != id || Stage!=BoundaryStage.None || TakingKick) return;
            ResetDelivery();
            var p = Players[id];
            if(style==KickType.None && loft && chosen<0 && OnWing && Cross(id,aim,.58f,false)) return;
            int target;
            if (through && (!loft || style==KickType.ThroughLoft))
            {
                var run = AttackingKicks.Through(this,id,aim,chosen,charge,loft);
                target = run.Player;
                passPoint = run.Point;
                passDuration = run.Seconds;
            }
            else if(!loft)
            {
                var ground=AttackingKicks.Ground(this,id,aim,chosen,charge,style==KickType.Driven);
                target=ground.Player; passPoint=ground.Point; passDuration=ground.Seconds;
            }
            else
            {
                target=chosen>=0?chosen:brain.LoftReceiver(this,id,aim,through,charge);
                var mate=Players[target];
                float pace=charge>0?15+charge*9:MatchTuning.LoftSpeed;
                float travel=Bound(Vector2.Distance(Ball,mate.Position)/pace,.15f,3.4f);
                var lead=style==KickType.HighPass?mate.Velocity*travel*.78f:
                    mate.Velocity*travel*(through?.85f:.52f)+new Vector2(p.Attack*travel*3.2f,0);
                passPoint=ClampField(mate.Position+Limit(lead,travel*6),.85f);
                passDuration=Math.Max(charge>0?1.19f-.24f*charge:.15f,Vector2.Distance(Ball,passPoint)/pace);
            }
            float distance = Vector2.Distance(Ball,passPoint);
            passElapsed = FlightTime = 0;
            p.Facing = Unit(passPoint-Ball,p.Facing);
            p.ContactDirection = p.Facing;
            var passMotion=style==KickType.Driven?MotionKind.DrivenPass:
                style==KickType.ThroughLoft?MotionKind.LoftThrough:
                style==KickType.HighPass?MotionKind.Loft:loft ? (Math.Abs(p.Position.Y)>17 && Math.Abs(passPoint.Y)<14 ? MotionKind.Cross : MotionKind.Loft)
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
            report[p.Team].Passes++;
            BallMode = loft ? BallState.LoftPass : through ? BallState.ThroughPass : BallState.GroundPass;
            if (p.Team == 0) Selected = target;
            RecordPlay(id);
            brain.Reset();
        }

        public void Shoot(int id, Vector2 aim, float power = .65f, bool low = false, bool finesse = false, bool chip = false,bool superShot=false)
        {
            if (Owner != id || Stage!=BoundaryStage.None || TakingKick) return;
            ResetDelivery();
            var p = Players[id];
            power = Bound(power <= 0 ? .35f : power, .15f, 1);
            strikeSeed = unchecked(strikeSeed * 1664525u + 1013904223u);
            float variation = (strikeSeed >> 8) / 8388607.5f - 1;
            var strike = AttackingKicks.Finish(this,id,aim,power,low,finesse,chip,variation,superShot);
            BallVelocity = strike.Velocity;
            verticalSpeed = strike.Lift;
            if(finesse && !low && !chip)
            {
                // Start outside the selected line, then bend back towards the assisted target.
                float flight=Bound(Math.Abs(HalfLength*p.Attack-Ball.X)/Math.Max(.1f,Math.Abs(BallVelocity.X)),.08f,1.55f);
                float side=Math.Abs(aim.Y)>.12f?Math.Sign(aim.Y):Ball.Y>0?-1:1;
                bend=new Vector2(0,side*(4.2f+power*2.1f));
                BallVelocity-=bend*(.5f*flight);
            }
            p.Facing = Unit(BallVelocity,p.Facing);
            p.ContactDirection = p.Facing;
            p.Motion.Mark(superShot?MotionKind.PowerShot:chip?MotionKind.Chip:low?MotionKind.Low:finesse?MotionKind.Inside:MotionKind.Drive,Ball,Height);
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
            RecordShot(p.Team);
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
