using System;
using System.Numerics;

namespace Footera
{
    public enum Phase { Playing, Restart, Finished }
    public enum BallState { Possession, Carry, GroundPass, ThroughPass, Receive, Shot, Loose, Contest }
    public struct Commands
    {
        public Vector2 Move;
        public bool Pass, Through, Shoot, Tackle, Switch, Sprint, Protect, LowShot, Finesse, Pressure;
        public float ShotPower;
    }

    public sealed class Footballer
    {
        public Vector2 Position, Facing, Velocity, Anchor;
        public int Team, Slot;
        public float KickPose, ReceivePose, TacklePose, SavePose;
        public Vector2 ContactDirection;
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
        public int LastPasser => kicker;
        public float PassTimeLeft => Math.Max(0, passDuration - passElapsed);
        public float ShotPowerPreview;
        public int Owner = -1, Selected, LastTouch;
        public Phase State;
        public string Notice;
        readonly TeamBrain brain = new TeamBrain();
        float delay, possessionTime, challengeLock, verticalSpeed, reclaimDelay;
        int kicker, intendedReceiver = -1;
        float bufferedTime, bufferedPower, tackleCooldown, selectLock, receiveTime, carryPhase, passDuration, passElapsed, passStartSpeed, passEndSpeed;
        int bufferedAction, bufferPlayer = -1;
        bool bufferedLow, bufferedFinesse, protecting;
        Vector2 bufferedAim, passOrigin, passPoint, receiveOffset;
        const float RollDrag = 5.2f;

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
            foreach (var p in Players)
            {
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
            Control(taker);
            ClearCommand();
            tackleCooldown = selectLock = receiveTime = 0;
            protecting = false;
            Height = BallRadius;
            Ball = Players[taker].Position + Players[taker].Facing * .60f;
            BallMode = BallState.Possession;
            State = Phase.Restart;
            Notice = notice;
            delay = 1.15f;
            challengeLock = .85f;
            brain.Reset();
        }

        public void Step(float dt, Commands input)
        {
            if (State == Phase.Finished) return;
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
            tackleCooldown = Math.Max(0, tackleCooldown - dt);
            receiveTime = Math.Max(0, receiveTime - dt);
            bufferedTime -= dt;
            if (bufferedTime <= 0) ClearCommand();
            Vector2 aim = Limit(input.Move, 1);
            if (Attacking && (input.Pass || input.Through || input.Shoot))
            {
                bufferedAction = input.Shoot ? 3 : input.Through ? 2 : 1;
                bufferedTime = Owner < 0 ? Math.Max(.45f, PassTimeLeft + .25f) : .30f;
                bufferPlayer = Owner >= 0 ? Owner : intendedReceiver;
                bufferedAim = aim;
                bufferedPower = input.ShotPower;
                bufferedLow = input.LowShot;
                bufferedFinesse = input.Finesse;
            }
            if (!Attacking) ClearCommand();

            if (!Attacking && input.Switch)
            {
                Selected = Nearest(0, Ball, Selected, true);
                selectLock = .85f;
            }
            else if (!Attacking && selectLock <= 0)
            {
                int candidate = Nearest(0, Ball + BallVelocity * .12f, -1, true);
                if (Vector2.Distance(Players[candidate].Position, Ball) + 2.5f <
                    Vector2.Distance(Players[Selected].Position, Ball)) Selected = candidate;
            }

            protecting = input.Protect && Owner == Selected;
            brain.Plan(this, dt);
            if (Owner == Selected && bufferPlayer == Owner && bufferedAction != 0 && receiveTime < .045f)
            {
                int action = bufferedAction;
                var direction = bufferedAim;
                float power = bufferedPower;
                bool low = bufferedLow, finesse = bufferedFinesse;
                ClearCommand();
                if (action == 3) Shoot(Selected, direction, power, low, finesse);
                else Pass(Selected, direction, action == 2);
            }
            if (!Attacking && input.Tackle && tackleCooldown <= 0)
            {
                tackleCooldown = .48f;
                Players[Selected].TacklePose = .26f;
                Players[Selected].ContactDirection = Unit(Ball - Players[Selected].Position, Players[Selected].Facing);
            }

            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                bool manual = i == Selected;
                p.KickPose = Math.Max(0, p.KickPose - dt);
                p.ReceivePose = Math.Max(0, p.ReceivePose - dt);
                p.TacklePose = Math.Max(0, p.TacklePose - dt);
                p.SavePose = Math.Max(0, p.SavePose - dt);
                Vector2 direction = manual ? aim : Limit((brain.Target[i] - p.Position) * .65f, 1);
                bool receiving = Owner < 0 && i == intendedReceiver;
                if (receiving)
                {
                    // The stick queues the next move, it cannot pull the receiver out of a committed pass.
                    var offset = passPoint - p.Position;
                    float available = Math.Max(.10f, PassTimeLeft);
                    direction = Limit(offset / (available * 9.4f), 1);
                    if (offset.LengthSquared() < .035f) direction = Vector2.Zero;
                }
                else if (manual && !Attacking && (input.Pressure || p.TacklePose > 0))
                {
                    var chase = Limit((Ball - p.Position) * .75f, 1);
                    direction = aim.LengthSquared() < .04f ? chase : Limit(aim * .55f + chase * .65f, 1);
                }
                else if (manual && Owner < 0 && !Attacking && aim.LengthSquared() < .02f && BallMode == BallState.Loose)
                    direction = Limit((Ball - p.Position) * .55f, 1);

                float speed = i == Owner ? 7.7f : 8.8f;
                if (receiving) speed = 9.4f;
                if (manual && input.Sprint && !receiving) speed *= i == Owner ? 1.23f : 1.27f;
                if (i == Owner && protecting) speed *= .68f;
                if (p.Slot == 0 && !manual && !receiving) speed *= .85f;
                var desired = direction * speed;
                if (manual && !receiving && direction.LengthSquared() > .02f && Vector2.Dot(p.Velocity, desired) < 0)
                    p.Velocity *= .30f;
                float acceleration = direction.LengthSquared() < .01f ? 110 : 85;
                p.Velocity += Limit(desired - p.Velocity, dt * acceleration);
                if (desired.LengthSquared() < .0001f && p.Velocity.LengthSquared() < .04f) p.Velocity = Vector2.Zero;
                var old = p.Position;
                p.Position = ClampField(p.Position + p.Velocity * dt, .45f);
                p.Velocity = (p.Position - old) / dt;
                if (p.KickPose <= .04f && direction.LengthSquared() > .025f)
                    p.Facing = Unit(direction, p.Facing);
            }
            SeparatePlayers();

            if (Owner >= 0)
            {
                UpdateCarry(dt);
                int carrier = Owner;
                if (Players[carrier].Team != 0 && possessionTime > .30f) brain.PlayBall(this, carrier, possessionTime);
                if (Owner >= 0)
                {
                    if (!Attacking && Players[Selected].TacklePose > 0) Challenge(Selected, true);
                    if (Owner >= 0 && challengeLock <= 0)
                    {
                        int defender = Nearest(1 - Players[Owner].Team, Ball);
                        if (defender != Selected) Challenge(defender);
                    }
                }
            }
            AdvanceBall(dt);
        }

        void ClearCommand()
        {
            bufferedAction = 0;
            bufferPlayer = -1;
            bufferedTime = 0;
        }

        void UpdateCarry(float dt)
        {
            var p = Players[Owner];
            float speed = p.Velocity.Length();
            carryPhase += speed * dt * 5.4f;
            var side = new Vector2(-p.Facing.Y, p.Facing.X);
            float toe = protecting ? .45f : .55f + Math.Min(speed / 10, 1) * .19f;
            float touch = (float)Math.Sin(carryPhase) * Math.Min(speed / 8, 1) * .075f;
            var controlled = p.Position + p.Facing * (toe + touch) + side * .09f;
            if (receiveTime > 0)
                controlled += receiveOffset * (receiveTime / .115f);
            Ball = ClampField(controlled, BallRadius);
            BallVelocity = p.Velocity;
            Height = BallRadius;
            BallMode = receiveTime > 0 ? BallState.Receive : speed > .3f ? BallState.Carry : BallState.Possession;
        }

        void Challenge(int id, bool manual = false)
        {
            if (Owner < 0 || Players[id].Team == Players[Owner].Team || challengeLock > 0) return;
            var p = Players[id];
            var carrier = Players[Owner];
            float reach = p.Slot == 0 ? 1.85f : manual ? 1.55f : 1.00f;
            if (protecting) reach *= .80f;
            var toBall = Ball - p.Position;
            if (toBall.LengthSquared() > reach * reach) return;
            if (p.Slot != 0 && Vector2.Dot(p.Facing, Unit(toBall, p.Facing)) < (manual ? -.25f : .25f)) return;
            if (!manual && p.Slot != 0 && possessionTime < .48f) return;
            p.TacklePose = .24f;
            p.ContactDirection = Unit(toBall, p.Facing);
            BallMode = BallState.Contest;
            Control(id);
            challengeLock = .55f;
        }

        void AdvanceBall(float dt)
        {
            var previous = Ball;
            if (Owner >= 0) return;
            bool passing = intendedReceiver >= 0 && (BallMode == BallState.GroundPass || BallMode == BallState.ThroughPass);
            if (passing)
            {
                passElapsed = Math.Min(passDuration, passElapsed + dt);
                float u = passElapsed / passDuration;
                // Integrate a planned, decelerating trajectory with exact arrival at the meeting point.
                float fraction = (passStartSpeed * u + .5f * (passEndSpeed - passStartSpeed) * u * u)
                    / ((passStartSpeed + passEndSpeed) * .5f);
                Ball = Vector2.Lerp(passOrigin, passPoint, Bound(fraction, 0, 1));
                BallVelocity = Unit(passPoint - passOrigin, Vector2.UnitX) *
                    (passStartSpeed + (passEndSpeed - passStartSpeed) * u);
                Height = BallRadius;
            }
            else
            {
                Ball += BallVelocity * dt;
                BallVelocity -= Limit(BallVelocity, dt * (Height > BallRadius + .05f ? .65f : RollDrag));
                Height = Math.Max(BallRadius, Height + verticalSpeed * dt);
                verticalSpeed = Height <= BallRadius ? 0 : verticalSpeed - 9.81f * dt;
                if (BallVelocity.LengthSquared() < 1) BallMode = BallState.Loose;
            }
            // Resolve swept contact before goal/out-of-play, so defenders can save shots on the line.
            int contact = ContactPlayer(previous, Ball, passing);
            if (contact >= 0)
            {
                BallMode = BallState.Receive;
                var p = Players[contact];
                p.ContactDirection = Unit(Ball - p.Position, p.Facing);
                p.ReceivePose = .23f;
                if (p.Slot == 0 && BallVelocity.LengthSquared() > 100) p.SavePose = .32f;
                Control(contact);
                return;
            }
            if (passing && passElapsed >= passDuration)
            {
                intendedReceiver = -1;
                ClearCommand();
                BallMode = BallState.Loose;
                BallVelocity *= .35f;
            }
            if (Math.Abs(Ball.X) > HalfLength)
            {
                float end = Math.Sign(Ball.X);
                float dx = Ball.X - previous.X;
                float t = Math.Abs(dx) < .00001f ? 1 : Bound((end * HalfLength - previous.X) / dx, 0, 1);
                float z = previous.Y + (Ball.Y - previous.Y) * t;
                if (Math.Abs(z) < GoalHalf - BallRadius && Height < 2.44f - BallRadius)
                {
                    int scoring = end > 0 ? 0 : 1;
                    Goals[scoring]++;
                    Kickoff(1 - scoring, scoring == 0 ? "Gol do Azul!" : "Gol do Coral!");
                }
                else
                {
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

        int ContactPlayer(Vector2 from, Vector2 to, bool passing)
        {
            int best = -1;
            float earliest = float.MaxValue;
            var segment = to - from;
            float lengthSq = segment.LengthSquared();
            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                if (i == kicker && reclaimDelay > 0) continue;
                bool receiver = passing && i == intendedReceiver;
                bool keeper = p.Slot == 0 && p.Position.X * p.Attack < -36 && Math.Abs(p.Position.Y) < 12;
                if (Height > (keeper ? 2.3f : .95f)) continue;
                // Other teammates do not steal a deliberately targeted pass.
                if (passing && !receiver && p.Team == Players[intendedReceiver].Team) continue;
                float reach = keeper ? 1.40f : receiver ? 1.10f : .66f;
                if (receiver && passElapsed >= passDuration - .001f) reach = 1.35f;
                var offset = p.Position - from;
                float along = lengthSq > .000001f ? Bound(Vector2.Dot(offset, segment) / lengthSq, 0, 1) : 0;
                float distance = Vector2.DistanceSquared(p.Position, from + segment * along);
                if (distance > reach * reach) continue;
                if (!receiver && !keeper && passing &&
                    Vector2.Dot(p.Facing, Unit(to - p.Position, p.Facing)) < -.45f &&
                    distance > .35f * .35f) continue;
                float first = along;
                if (lengthSq > .000001f)
                    first = Bound(along - (float)Math.Sqrt(Math.Max(0, reach * reach - distance) / lengthSq), 0, 1);
                if (first < earliest - .0001f || (Math.Abs(first - earliest) < .0001f && receiver))
                { earliest = first; best = i; }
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

        void Control(int id)
        {
            var p = Players[id];
            if (bufferPlayer != id) ClearCommand();
            Owner = id;
            protecting = false;
            intendedReceiver = -1;
            LastTouch = p.Team;
            if (LastTouch == 0) Selected = id;
            possessionTime = verticalSpeed = 0;
            Height = BallRadius;
            BallVelocity = Vector2.Zero;
            var foot = p.Position + p.Facing * .55f;
            receiveOffset = Limit(Ball - foot, .85f);
            receiveTime = .115f;
            BallMode = BallState.Receive;
            challengeLock = .42f;
        }

        public void Pass(int id, Vector2 aim, bool through = false)
        {
            if (Owner != id) return;
            int target = brain.Receiver(this, id, aim, through);
            var p = Players[id];
            var mate = Players[target];
            float range = Vector2.Distance(Ball, mate.Position);
            float travel = Bound(range / (through ? 23f : 25f), .16f, 2.35f);
            var lead = Limit(mate.Velocity * travel * (through ? .85f : .48f), travel * 6f);
            if (through) lead += new Vector2(p.Attack, 0) * Math.Min(4.5f, travel * 4f);
            var predicted = ClampField(mate.Position + Limit(lead, travel * 7f), .85f);
            var origin = Ball;
            var direction = Unit(predicted - origin, p.Facing);
            var meeting = ClampField(predicted - direction * .35f, .85f);
            float distance = Vector2.Distance(origin, meeting);
            passDuration = Bound(distance / (through ? 23f : 25f), .16f, 2.4f);
            // Keep the rendezvous within the receiver's running budget.
            meeting = ClampField(mate.Position + Limit(meeting - mate.Position, passDuration * 6.0f), .85f);
            distance = Vector2.Distance(origin, meeting);
            passDuration = Bound(distance / (through ? 23f : 25f), .16f, 2.4f);
            p.Facing = Unit(meeting - origin, p.Facing);
            p.ContactDirection = p.Facing;
            p.KickPose = .28f;
            passOrigin = origin;
            passPoint = meeting;
            passElapsed = 0;
            float average = Math.Max(.1f, distance / passDuration);
            passStartSpeed = average * 1.20f;
            passEndSpeed = average * .80f;
            BallVelocity = p.Facing * passStartSpeed;
            Height = BallRadius;
            verticalSpeed = 0;
            Owner = -1;
            protecting = false;
            intendedReceiver = target;
            kicker = id;
            reclaimDelay = passDuration + .05f;
            LastTouch = p.Team;
            BallMode = through ? BallState.ThroughPass : BallState.GroundPass;
            if (p.Team == 0) Selected = target;
            brain.Reset();
        }

        public void Shoot(int id, Vector2 aim, float power = .65f, bool low = false, bool finesse = false)
        {
            if (Owner != id) return;
            var p = Players[id];
            power = Bound(power <= 0 ? .35f : power, .15f, 1);
            float distance = Vector2.Distance(p.Position, new Vector2(HalfLength * p.Attack, 0));
            float pressure = Vector2.Distance(p.Position, Players[Nearest(1 - p.Team, p.Position)].Position);
            float z = Bound(p.Position.Y * .05f + aim.Y * 2.9f, -3.15f, 3.15f);
            if (finesse) z = (Math.Abs(aim.Y) > .15f ? Math.Sign(aim.Y) : p.Position.Y >= 0 ? -1 : 1) * 3.0f;
            float error = Math.Max(0, power - .82f) * (distance * .16f + Math.Max(0, 2.0f - pressure));
            z += (z >= 0 ? 1 : -1) * error;
            var target = new Vector2(HalfLength * p.Attack, z);
            p.Facing = Unit(target - Ball, p.Facing);
            p.ContactDirection = p.Facing;
            p.KickPose = .28f;
            BallVelocity = p.Facing * (finesse ? 24 + 9 * power : 23 + 17 * power);
            verticalSpeed = low ? 0 : finesse ? 4.5f : 2.1f + power * 2.6f;
            Height = BallRadius;
            Owner = -1;
            protecting = false;
            intendedReceiver = -1;
            kicker = id;
            reclaimDelay = .32f;
            LastTouch = p.Team;
            BallMode = BallState.Shot;
            ClearCommand();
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
