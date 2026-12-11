using System;
using System.Numerics;

namespace Footera
{
    public enum Phase { Playing, Restart, Finished }
    public struct Commands
    {
        public Vector2 Move;
        public bool Pass, Shoot, Tackle, Switch, Sprint, Protect, LowShot;
        public float ShotPower;
    }

    public sealed class Footballer
    {
        public Vector2 Position, Facing, Velocity, Anchor;
        public int Team, Slot;
        public float KickPose, ReceivePose, TacklePose;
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
        public float ShotPowerPreview;
        public int Owner = -1, Selected, LastTouch;
        public Phase State;
        public string Notice;
        readonly TeamBrain brain = new TeamBrain();
        float delay, possessionTime, challengeLock, verticalSpeed, reclaimDelay;
        int kicker, intendedReceiver = -1;
        float passAge, bufferedPass, bufferedShot, bufferedPower, tackleCooldown;
        bool bufferedLow, protecting;
        Vector2 bufferedAim;
        const float RollDrag = 3.5f;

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
                p.KickPose = p.ReceivePose = p.TacklePose = 0;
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
            bufferedPass = bufferedShot = tackleCooldown = 0;
            protecting = false;
            Height = BallRadius;
            Ball = Players[taker].Position + Players[taker].Facing * .7f;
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
            tackleCooldown = Math.Max(0, tackleCooldown - dt);
            passAge += dt;
            bufferedPass = Math.Max(0, bufferedPass - dt);
            bufferedShot = Math.Max(0, bufferedShot - dt);
            protecting = input.Protect && Owner == Selected;
            if (input.Pass) { bufferedPass = .30f; bufferedAim = input.Move; }
            if (input.Shoot) { bufferedShot = .30f; bufferedPower = input.ShotPower; bufferedLow = input.LowShot; bufferedAim = input.Move; }
            if (Owner >= 0 && Players[Owner].Team != 0) { bufferedPass = bufferedShot = 0; }
            if (Owner < 0 && intendedReceiver < 0 && !input.Switch && aimless(input.Move))
                Selected = Nearest(0, Ball + BallVelocity * .14f, -1, true);
            if (input.Switch && (Owner < 0 || Players[Owner].Team != 0))
                Selected = Nearest(0, Ball, Selected, true);
            brain.Plan(this, dt);
            var user = Players[Selected];
            Vector2 aim = Limit(input.Move, 1);
            if (aim.LengthSquared() > .01f) user.Facing = Vector2.Normalize(aim);
            if (Owner == Selected)
            {
                if (bufferedShot > 0) { Shoot(Selected, bufferedAim, bufferedPower, bufferedLow); bufferedShot = bufferedPass = 0; }
                else if (bufferedPass > 0) { Pass(Selected, Unit(bufferedAim, user.Facing)); bufferedPass = 0; }
            }
            else if (input.Tackle && tackleCooldown <= 0)
            {
                tackleCooldown = .48f;
                user.TacklePose = .26f;
                Challenge(Selected, true);
            }

            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                bool manual = i == Selected;
                Vector2 direction = manual ? aim : Limit(brain.Target[i] - p.Position, 1);
                p.KickPose = Math.Max(0, p.KickPose - dt);
                p.ReceivePose = Math.Max(0, p.ReceivePose - dt);
                p.TacklePose = Math.Max(0, p.TacklePose - dt);
                if (Owner < 0 && i == intendedReceiver)
                {
                    var intercept = ReceiveTarget(p);
                    var assist = Limit((intercept - p.Position) * .9f, 1);
                    if (!manual || aim.LengthSquared() < .04f) direction = assist;
                    else if (Vector2.Dot(aim, assist) > -.15f) direction = Limit(aim * .7f + assist * .55f, 1);
                }
                if (manual && input.Tackle && p.TacklePose > 0 && Owner >= 0 && Players[Owner].Team != 0)
                    direction = Limit(direction + Unit(Ball - p.Position, p.Facing) * .5f, 1);
                float speed = i == Owner ? 8.0f : 9.0f;
                if (manual && input.Sprint) speed *= i == Owner ? 1.19f : 1.28f;
                if (i == Owner && protecting) speed *= .66f;
                if (p.Slot == 0 && !manual) speed *= .82f;
                float accel = direction.LengthSquared() < .01f ? 70 : Vector2.Dot(direction, p.Velocity) < 0 ? 76 : 58;
                p.Velocity += Limit(direction * speed - p.Velocity, dt * accel);
                p.Position = ClampField(p.Position + p.Velocity * dt, .35f);
                if (p.KickPose <= 0 && p.Velocity.LengthSquared() > .25f) p.Facing = Unit(p.Velocity, p.Facing);
            }
            SeparatePlayers();
            if (Owner >= 0)
            {
                var carrier = Players[Owner];
                if (Owner != Selected && possessionTime > .42f)
                    brain.PlayBall(this, Owner, possessionTime);
                if (Owner >= 0 && challengeLock <= 0)
                {
                    int defender = Nearest(1 - carrier.Team, carrier.Position);
                    if (defender != Selected) Challenge(defender);
                }
            }
            AdvanceBall(dt);
        }

        void Challenge(int id, bool manual = false)
        {
            if (Owner < 0 || Players[id].Team == Players[Owner].Team || challengeLock > 0) return;
            var p = Players[id];
            float reach = p.Slot == 0 ? 2.25f : manual ? 1.95f : 1.22f;
            if (protecting && !manual) reach *= .70f;
            var carrier = Players[Owner];
            if (!manual && p.Slot != 0 && Vector2.Dot(p.Facing, Unit(Ball - p.Position, p.Facing)) < -.15f) return;
            if (Vector2.DistanceSquared(p.Position, Ball) <= reach * reach)
            {
                p.TacklePose = .24f;
                Control(id);
                challengeLock = .55f;
            }
        }

        void AdvanceBall(float dt)
        {
            var previous = Ball;
            if (Owner >= 0)
            {
                var p = Players[Owner];
                var toe = p.Position + p.Facing * (protecting ? .55f : .77f);
                Ball += Limit(toe - Ball, dt * (p.Velocity.Length() + 15f));
            }
            else
            {
                Ball += BallVelocity * dt;
                BallVelocity -= Limit(BallVelocity, dt * (Height > BallRadius + .05f ? .8f : RollDrag));
                Height = Math.Max(BallRadius, Height + verticalSpeed * dt);
                verticalSpeed = Height <= BallRadius ? 0 : verticalSpeed - 9.81f * dt;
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
            if (Owner >= 0) return;

            int best = -1;
            float nearest = float.MaxValue;
            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                if (i == kicker && reclaimDelay > 0) continue;
                bool keeper = p.Slot == 0 && p.Position.X * p.Attack < -36 && Math.Abs(p.Position.Y) < 20;
                if (Height > (keeper ? 2.3f : 1.05f)) continue;
                var segment = Ball - previous;
                float along = Bound(Vector2.Dot(p.Position - previous, segment) / Math.Max(.00001f, segment.LengthSquared()), 0, 1);
                var contact = previous + segment * along;
                float dist = Vector2.DistanceSquared(p.Position, contact);
                bool receiving = i == intendedReceiver;
                float reach = keeper ? 1.95f : receiving ? 1.42f : .94f;
                if (dist < reach * reach)
                {
                    float score = dist / (reach * reach) + along * .6f;
                    if (score < nearest) { nearest = score; best = i; }
                }
            }
            if (best >= 0)
            {
                Players[best].ReceivePose = .23f;
                Control(best);
            }
            else if (passAge > 2.7f || BallVelocity.LengthSquared() < .5f) intendedReceiver = -1;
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
            Owner = id;
            protecting = false;
            intendedReceiver = -1;
            LastTouch = Players[id].Team;
            if (LastTouch == 0) Selected = id;
            possessionTime = verticalSpeed = 0;
            Height = BallRadius;
            BallVelocity = Vector2.Zero;
            challengeLock = .38f;
        }

        public void Pass(int id, Vector2 aim)
        {
            int target = brain.Receiver(this, id, aim);
            var mate = Players[target];
            var origin = Players[id].Position;
            float range = Vector2.Distance(origin, mate.Position);
            float speed = Bound(15 + range * .60f, 17, 33);
            float travel = Bound(range / Math.Max(1, speed - RollDrag * .45f), .10f, 1.25f);
            var lead = Limit(mate.Velocity * travel * .55f, 4.5f);
            var delta = ClampField(mate.Position + lead, .75f) - origin;
            Kick(id, delta, speed, 0);
            intendedReceiver = target;
            passAge = 0;
            if (Players[id].Team == 0) Selected = target;
        }

        public void Shoot(int id, Vector2 aim, float power = .65f, bool low = false)
        {
            var p = Players[id];
            power = Bound(power <= 0 ? .35f : power, .15f, 1);
            float z = Bound(p.Position.Y * .07f + aim.Y * 2.9f, -3.2f, 3.2f);
            if (power > .85f) z += aim.Y * (power - .85f) * 2;
            var delta = new Vector2(HalfLength * p.Attack, z) - p.Position;
            Kick(id, delta, 22 + 17 * power, low ? 0 : 2.0f + power * 2.7f);
        }

        void Kick(int id, Vector2 delta, float speed, float lift)
        {
            var p = Players[id];
            p.Facing = Unit(delta, p.Facing);
            p.KickPose = .28f;
            protecting = false;
            Height = BallRadius;
            Ball = p.Position + p.Facing * .86f;
            BallVelocity = p.Facing * speed;
            verticalSpeed = lift;
            Owner = -1;
            intendedReceiver = -1;
            kicker = id;
            reclaimDelay = .34f;
            LastTouch = p.Team;
        }

        static bool aimless(Vector2 v) => v.LengthSquared() < .025f;

        Vector2 ReceiveTarget(Footballer p)
        {
            var v = BallVelocity;
            float speed = v.Length();
            if (speed < .1f) return Ball;
            var axis = v / speed;
            float projected = Math.Max(0, Vector2.Dot(p.Position - Ball, axis));
            float t = Bound(projected / Math.Max(1, speed - RollDrag * .35f), 0, .85f);
            return ClampField(Ball + axis * Math.Max(0, speed * t - .5f * RollDrag * t * t), .6f);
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
