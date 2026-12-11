using System;
using System.Numerics;

namespace Footera
{
    public enum Phase { Playing, Restart, Finished, Celebrating }
    public enum BallState { Possession, Carry, GroundPass, LoftPass, ThroughPass, Receive, Shot, Loose, Contest }
    public struct Commands
    {
        public Vector2 Move;
        public bool Pass, Through, Shoot, Tackle, Switch, Sprint, Protect, LowShot, Finesse, Lob, Chip, Pressure;
        public float ShotPower;
    }

    public sealed class Footballer
    {
        public Vector2 Position, Facing, Velocity, Anchor;
        public int Team, Slot;
        public PlayerMotion Motion;
        public StickDribble Dribble;
        public TackleAttempt Tackle;
        public float KickPose, ReceivePose, TacklePose, SavePose;
        public Vector2 ContactDirection, PreviousPosition;
        public int Attack => Team == 0 ? 1 : -1;
    }

    public sealed class MatchModel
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
        bool diveCommitted;
        float diveLeft;
        Vector2 diveDirection;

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
                p.Motion.Mark(MotionKind.None, p.Position, BallRadius);
                p.Position = new Vector2(Math.Min(-2, p.Anchor.X * p.Attack) * p.Attack, p.Anchor.Y);
                p.Velocity = Vector2.Zero;
                p.KickPose = p.ReceivePose = p.TacklePose = p.SavePose = 0;
                p.Facing = new Vector2(p.Attack, 0);
            }
            int taker = team * 11 + 9;
            Players[taker].Position = new Vector2(-.7f * Players[taker].Attack, 0);
            Selected = 9;
            Restart(taker, notice);
        }

        void Restart(int taker, string notice)
        {
            Control(taker,Vector2.Zero);
            BallVelocity=Vector2.Zero;
            intent=default;
            foreach(var player in Players) player.Tackle=default;
            selectLock = receiveTime = 0;
            protecting = false;
            Height = BallRadius;
            Ball = Players[taker].Position + Players[taker].Facing * .60f;
            BallMode = BallState.Possession;
            FlightTime = diveLeft = 0;
            diveCommitted = false;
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
            Remaining = Math.Max(0, Remaining - dt);
            if (Remaining == 0) { State = Phase.Finished; Notice = "Fim de jogo"; return; }

            possessionTime += dt;
            challengeLock -= dt;
            reclaimDelay -= dt;
            selectLock -= dt;
            receiveTime = Math.Max(0, receiveTime - dt);
            Vector2 aim = Limit(input.Move,1);
            if(Attacking) intent.Read(input,aim,Owner,intendedReceiver,PassTimeLeft,dt);
            else intent=default;

            if (!Attacking && input.Switch)
            {
                Selected = Nearest(0, Ball, Selected, true);
                selectLock = .85f;
            }
            else if (!Attacking && selectLock <= 0 && !(BallMode == BallState.Shot && LastTouch == 0))
            {
                int candidate = Nearest(0, Ball + BallVelocity * .12f, -1, true);
                if (Vector2.Distance(Players[candidate].Position, Ball) + 2.5f <
                    Vector2.Distance(Players[Selected].Position, Ball)) Selected = candidate;
            }

            protecting = input.Protect && Owner == Selected;
            if (Owner < 0) FlightTime += dt;
            brain.Plan(this, dt);
            if(PreparingPass && intent.ContactIn<=.0001f) ExecuteIntent(Owner,false,Height);
            if (!Attacking && input.Tackle && Players[Selected].Tackle.Recovery<=0)
            {
                var defender=Players[Selected];
                defender.Tackle.Begin(defender,Owner,aim.LengthSquared()>.03f?aim:defender.Facing,
                    input.Sprint,Height);
            }

            int nearestMarker=Owner>=0?Nearest(1-Players[Owner].Team,Ball):-1;
            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                bool manual = i == Selected;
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
                    var manualOffset=manual ? aim*MatchTuning.ManualArrivalOffset : Vector2.Zero;
                    var approach=(displacement+manualOffset)/available;
                    if(BallMode==BallState.ThroughPass || p.Velocity.LengthSquared()>1)
                    {
                        var run=BallMode==BallState.ThroughPass ? Unit(displacement,p.Facing) : Unit(p.Velocity,p.Facing);
                        float momentum=Math.Max(Vector2.Dot(receiverMomentum,run),Vector2.Dot(p.Velocity,run));
                        approach+=run*Math.Max(0,momentum*.82f-Vector2.Dot(approach,run));
                    }
                    direction=Limit(approach/MatchTuning.Sprint,1);
                }
                else if (manual && !Attacking && input.Pressure && aim.LengthSquared()<.02f)
                {
                    direction = Limit((brain.PressurePoint-p.Position)*.75f,1);
                }
                else if (manual && Owner < 0 && !Attacking && aim.LengthSquared() < .02f && BallMode == BallState.Loose)
                    direction = Limit((Ball - p.Position) * .55f, 1);

                float speed = i == Owner ? MatchTuning.Dribble : MatchTuning.Run;
                if (manual && input.Sprint || receiving)
                    speed = i == Owner ? MatchTuning.SprintCarry : MatchTuning.Sprint;
                if (protecting && i == Owner) speed *= .65f;
                bool keeperShot = p.Slot == 0 && BallMode == BallState.Shot && p.Team != LastTouch;
                if (keeperShot)
                {
                    direction = Vector2.Zero;
                    float arrival = Math.Abs(BallVelocity.X) < .1f ? -1 : (p.Position.X - Ball.X) / BallVelocity.X;
                    float lateralError=Ball.Y+BallVelocity.Y*arrival-p.Position.Y;
                    float wrongFoot=Bound(-Math.Sign(lateralError)*p.Velocity.Y,0,4);
                    float reaction=MatchTuning.Reaction+wrongFoot*.018f;
                    if (!diveCommitted && FlightTime >= reaction && arrival >= 0 && arrival < MatchTuning.DiveTime)
                    {
                        diveCommitted = true;
                        diveLeft = MatchTuning.DiveTime;
                        diveDirection = new Vector2(0, Bound(lateralError / 1.35f, -1, 1));
                        p.ContactDirection = diveDirection;
                        p.Motion.Mark(MotionKind.Dive,new Vector2(p.Position.X,Ball.Y+BallVelocity.Y*arrival),Height);
                        p.SavePose = diveLeft;
                    }
                    if (diveLeft > 0) { direction = diveDirection; diveLeft -= dt; }
                    speed = MatchTuning.DiveSpeed;
                }
                if(p.Tackle.Active && !receiving && Owner!=i)
                {
                    direction=p.Tackle.Direction;
                    speed=Math.Min(3.4f,p.Velocity.Length()+.7f);
                }
                var desired = direction * speed;
                float acceleration = desired.LengthSquared() < p.Velocity.LengthSquared()
                    ? MatchTuning.Braking : MatchTuning.Acceleration;
                if (Vector2.Dot(desired,p.Velocity) < 0) acceleration = MatchTuning.Turning;
                bool marking=Owner>=0 && p.Team!=Players[Owner].Team && !keeperShot;
                if(marking && p.Velocity.LengthSquared()>12 && Vector2.Dot(p.Velocity,desired)<0)
                    acceleration=21;
                if(marking && p.Tackle.Recovery>0) acceleration=Math.Min(acceleration,17);
                if(i==Owner)
                {
                    var carryVelocity=StickDribble.Move(p.Velocity,direction,speed,dt);
                    float coast=manual && aim.LengthSquared()<.015f ? Bound(receiveTime/MatchTuning.CushionTime,0,1):0;
                    p.Velocity=Vector2.Lerp(carryVelocity,p.Velocity,coast);
                }
                else p.Velocity += Limit(desired - p.Velocity, dt * acceleration);
                p.PreviousPosition = p.Position;
                p.Position = ClampField(p.Position + p.Velocity * dt, .45f);
                p.Velocity = (p.Position - p.PreviousPosition) / dt;
                bool waitingToIntercept = !manual && intendedReceiver >= 0 && p.Team != LastTouch &&
                    brain.Presser[p.Team] == i && Vector2.DistanceSquared(p.Position,Ball)<42;
                if(i==Owner)
                    p.Facing=p.Dribble.Turn(p.Facing,direction,p.Velocity.Length(),dt);
                else if (waitingToIntercept) p.Facing = Unit(Ball-p.Position,p.Facing);
                else if (!keeperShot && p.KickPose <= .04f && p.Velocity.LengthSquared() > .12f)
                    p.Facing = Unit(p.Velocity, p.Facing);
            }
            SeparatePlayers();

            if (Owner >= 0)
            {
                var previousBall=Ball;
                int marker=nearestMarker;
                UpdateCarry(marker,aim,dt);
                int carrier = Owner;
                if (Players[carrier].Team != 0 && possessionTime >= nextDecision)
                {
                    nextDecision = possessionTime + MatchTuning.TacticalInterval;
                    brain.PlayBall(this, carrier, possessionTime);
                }
                if (Owner >= 0)
                {
                    ReadChallenge(marker,dt);
                    for(int i=(1-Players[Owner].Team)*11, end=i+11;i<end;i++)
                        if(Players[i].Tackle.Active && ResolveChallenge(i,previousBall,dt)) break;
                }
            }
            AdvanceBall(dt,aim);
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

        void ReadChallenge(int marker,float dt)
        {
            var p=Players[marker];
            var delta=Ball-p.Position;
            bool balanced=Vector2.Dot(p.Velocity,Unit(delta,p.Facing))>-.8f;
            bool canRead=marker!=Selected && challengeLock<=0 && p.Tackle.Recovery<=0 && balanced &&
                delta.LengthSquared()<1.55f*1.55f && Vector2.Dot(p.Facing,Unit(delta,p.Facing))>.58f;
            if(!canRead) { p.Tackle.ReadTime=0; return; }
            p.Tackle.ReadTime+=dt;
            if(p.Tackle.ReadTime>=MatchTuning.Reaction)
                p.Tackle.Begin(p,Owner,delta,false,Height);
        }

        bool ResolveChallenge(int id,Vector2 previousBall,float dt)
        {
            var defender=Players[id];
            if(challengeLock>0 || defender.Tackle.Carrier!=Owner ||
                !defender.Tackle.Hits(defender,Players[Owner],previousBall,Ball,dt)) return false;
            Players[Owner].Motion.Mark(MotionKind.Bump,Ball,Height);
            pokedFrom=Owner;
            Owner=intendedReceiver=-1;
            BallMode=BallState.Contest;
            BallVelocity=defender.Tackle.Direction*3.8f+defender.Velocity*.24f;
            kicker=id;
            LastTouch=defender.Team;
            reclaimDelay=.09f;
            challengeLock=.40f;
            defender.Tackle.Left=0;
            return true;
        }

        void AdvanceBall(float dt,Vector2 aim)
        {
            var previous = Ball;
            if (Owner >= 0) return;
            bool passing = intendedReceiver >= 0;
            bool airborne = Height > BallRadius || verticalSpeed > 0;
            float drag = airborne ? MatchTuning.AirDrag : MatchTuning.RollDrag;
            var nextVelocity = BallVelocity - Limit(BallVelocity, dt * drag);
            Ball += (BallVelocity + nextVelocity) * (.5f * dt);
            BallVelocity = nextVelocity;
            float oldHeight = Height;
            Height += verticalSpeed * dt - .5f * MatchTuning.Gravity * dt * dt;
            verticalSpeed -= MatchTuning.Gravity * dt;
            if (Height <= BallRadius)
            {
                if(oldHeight>BallRadius+.08f && verticalSpeed < -3) BounceSoundSequence++;
                Height = BallRadius;
                verticalSpeed = verticalSpeed < -3 && !passing ? -verticalSpeed * .27f : 0;
            }
            if (passing) passElapsed += dt;
            int contact = ContactPlayer(previous, Ball, oldHeight, out float fraction);
            if (contact >= 0)
            {
                var p = Players[contact];
                bool blindsided = passing && p.Team != LastTouch && p.Slot != 0 &&
                    Vector2.Dot(p.Facing,Unit(-BallVelocity,p.Facing)) < -.35f && BallVelocity.LengthSquared() > 144;
                Ball = Vector2.Lerp(previous,Ball,fraction);
                float impactHeight=oldHeight+(Height-oldHeight)*fraction;
                p.ContactDirection = Unit(Ball - p.Position,p.Facing);
                bool fastShot = BallMode == BallState.Shot && BallVelocity.LengthSquared() > 225;
                bool bodyHit = !passing && Height > 1 && p.Slot != 0;
                if (fastShot || bodyHit || blindsided)
                {
                    var normal = Unit(Ball - Vector2.Lerp(p.PreviousPosition,p.Position,fraction),-Unit(BallVelocity,p.Facing));
                    float retained=p.Slot==0?MatchTuning.Parry:MatchTuning.Deflection;
                    BallVelocity=(BallVelocity-2*Vector2.Dot(BallVelocity,normal)*normal)*retained;
                    verticalSpeed = Math.Max(.8f,Math.Abs(verticalSpeed)*.30f);
                    bool deliberate = p.Slot != 0 && p.Team != LastTouch && FlightTime >= MatchTuning.Reaction &&
                        p.Tackle.Active && Vector2.Dot(p.ContactDirection,normal)>.2f;
                    if (deliberate)
                    {
                        p.TacklePose = .22f;
                        BallVelocity = BallVelocity*.65f + new Vector2(p.Attack,Math.Sign(p.Position.Y)) * 2;
                    }
                    p.Motion.Mark(p.Slot==0 ? MotionKind.Parry : deliberate ? MotionKind.Block : MotionKind.Bump,Ball,impactHeight);
                    LastTouch = p.Team;
                    kicker = contact;
                    reclaimDelay = .18f;
                    intendedReceiver = -1;
                    BallMode = BallState.Contest;
                    return;
                }
                p.ReceivePose = .23f;
                bool firstTime=intent.Type!=KickType.None && contact==intent.Player;
                p.Motion.Mark(p.Slot==0?MotionKind.Catch:p.Team!=LastTouch?MotionKind.Intercept:MotionKind.Receive,Ball,impactHeight);
                var exit=contact==Selected && aim.LengthSquared()>.025f?aim:Unit(p.Velocity,p.Facing);
                Control(contact,exit);
                Height=impactHeight;
                if(firstTime) ExecuteIntent(contact,true,impactHeight);
                return;
            }
            if ((passing && passElapsed > passDuration + .18f) ||
                (BallMode == BallState.Contest && reclaimDelay <= 0) || BallVelocity.LengthSquared() < .04f)
            {
                intendedReceiver = -1;
                BallMode = BallState.Loose;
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
                    PostSoundSequence++;
                    Ball = new Vector2(end*(HalfLength-frameRadius),z);
                    BallVelocity = new Vector2(-BallVelocity.X*.62f,BallVelocity.Y*.78f);
                    if (bar) verticalSpeed = -Math.Abs(verticalSpeed)*.65f;
                    intendedReceiver = -1;
                    BallMode = BallState.Loose;
                    return;
                }
                if (Math.Abs(z) < GoalHalf - BallRadius && crossingHeight < 2.44f - BallRadius)
                {
                    BeginCelebration(end > 0 ? 0 : 1, end, z, crossingHeight);
                }
                else
                {
                    if(BallMode==BallState.Shot && kicker>=0) Players[kicker].Motion.Mark(MotionKind.Miss,Ball,Height);
                    int defending = end > 0 ? 1 : 0;
                    bool corner = LastTouch == defending;
                    int team = corner ? 1 - defending : defending;
                    var spot = new Vector2(end * (corner ? HalfLength - 1 : HalfLength - 5.5f),
                        corner ? (z >= 0 ? 1 : -1) * (HalfWidth - 1) : 0);
                    SetPiece(corner ? Nearest(team, spot, -1, true) : team * 11, spot,
                        corner ? "Escanteio" : "Tiro de meta");
                }
                return;
            }
            if (Math.Abs(Ball.Y) > HalfWidth)
            {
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
                if ((i == kicker || (BallMode==BallState.Contest && i==pokedFrom)) && reclaimDelay > 0) continue;
                var p = Players[i];
                bool receiver = i == intendedReceiver;
                bool pass = intendedReceiver >= 0;
                if (pass && !receiver && p.Team == LastTouch) continue;
                bool keeper = p.Slot == 0 && p.Position.X*p.Attack < -36 && Math.Abs(p.Position.Y)<20;
                bool ready = FlightTime >= MatchTuning.Reaction;
                bool facing = Vector2.Dot(p.Facing, Unit(from-p.Position,p.Facing)) > .20f;
                bool block = BallMode == BallState.Shot && p.Team != LastTouch && ready &&
                    p.TacklePose > 0 && facing;
                float reach=receiver ? MatchTuning.ReceivingReach + (MatchTuning.FirstTouchReach-MatchTuning.ReceivingReach)*
                    Bound(Vector2.Dot(p.Facing,Unit(from-p.Position,p.Facing)),0,1) : MatchTuning.BodyRadius;
                bool diving = keeper && BallMode == BallState.Shot && p.Team != LastTouch && diveLeft > 0 && ready;
                if (keeper) reach = diving ? .63f + MatchTuning.KeeperReach*Bound((MatchTuning.DiveTime-diveLeft)/.15f,0,1) : .63f;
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
                float a=delta.LengthSquared(), b=Vector2.Dot(offset,delta), c=offset.LengthSquared()-reach*reach;
                float t=0;
                if (c>0)
                {
                    float discriminant=b*b-a*c;
                    if(a<.000001f || b>=0 || discriminant<0) continue;
                    t=(-b-(float)Math.Sqrt(discriminant))/a;
                }
                if (t<0 || t>earliest) continue;
                float height=oldHeight+(Height-oldHeight)*t;
                if(height>(keeper ? (diving ? 2.18f : 1.82f) : pass ? 1.05f : 1.65f)) continue;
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
        }

        void Control(int id,Vector2 exit)
        {
            var p = Players[id];
            if (intent.Player != id) intent=default;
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
            if (Owner != id) return;
            var p = Players[id];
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
            brain.Reset();
        }

        public void Shoot(int id, Vector2 aim, float power = .65f, bool low = false, bool finesse = false, bool chip = false)
        {
            if (Owner != id) return;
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
            FlightTime = diveLeft = 0;
            diveCommitted = false;
            Height = BallRadius;
            Owner = -1;
            protecting = false;
            intendedReceiver = -1;
            kicker = id;
            reclaimDelay = .32f;
            LastTouch = p.Team;
            BallMode = BallState.Shot;
            intent=default;
        }

        void SeparatePlayers()
        {
            for (int i = 0; i < Players.Length; i++)
            for (int j = i + 1; j < Players.Length; j++)
            {
                var a = Players[i]; var b = Players[j];
                var diff = a.Position - b.Position;
                float sq = diff.LengthSquared();
                if (sq >= .64f) continue;
                float distance = (float)Math.Sqrt(sq);
                var axis = distance > .001f ? diff / distance : new Vector2(0, 1);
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
                if (i == exclude) continue;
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
