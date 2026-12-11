using System;
using System.Numerics;

namespace Footera
{
    public enum Phase { Playing, Restart, Finished }
    public struct Commands
    {
        public Vector2 Move;
        public bool Pass, Shoot, Tackle, Switch;
    }

    public sealed class Footballer
    {
        public Vector2 Position, Facing, Velocity, Anchor;
        public int Team, Slot;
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
        public int Owner = -1, Selected, LastTouch;
        public Phase State;
        public string Notice;
        readonly TeamBrain brain = new TeamBrain();
        float delay, possessionTime, challengeLock, verticalSpeed, reclaimDelay;
        int kicker, intendedReceiver = -1;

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
            if (input.Switch && (Owner < 0 || Players[Owner].Team != 0))
                Selected = Nearest(0, Ball, Selected, true);
            brain.Plan(this, dt);
            var user = Players[Selected];
            Vector2 aim = Limit(input.Move, 1);
            if (aim.LengthSquared() > .01f) user.Facing = Vector2.Normalize(aim);
            if (Owner == Selected)
            {
                if (input.Shoot) Shoot(Selected, aim);
                else if (input.Pass) Pass(Selected, aim.LengthSquared() > .01f ? aim : user.Facing);
            }
            else if (input.Tackle) Challenge(Selected);

            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                bool manual = i == Selected;
                Vector2 direction = manual ? aim : Limit(brain.Target[i] - p.Position, 1);
                if (manual && Owner < 0 && i == intendedReceiver && aim.LengthSquared() < .01f)
                    direction = Limit(Ball + BallVelocity * .12f - p.Position, 1);
                float speed = i == Owner ? 7.3f : 8.3f;
                p.Velocity += Limit(direction * speed - p.Velocity, dt * 52);
                p.Position = ClampField(p.Position + p.Velocity * dt, .35f);
                if (p.Velocity.LengthSquared() > .25f) p.Facing = Vector2.Normalize(p.Velocity);
            }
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

        void Challenge(int id)
        {
            if (Owner < 0 || Players[id].Team == Players[Owner].Team || challengeLock > 0) return;
            var p = Players[id];
            float reach = p.Slot == 0 ? 2.25f : 1.55f;
            if (Vector2.DistanceSquared(p.Position, Ball) <= reach * reach)
            {
                Control(id);
                challengeLock = .85f;
            }
        }

        void AdvanceBall(float dt)
        {
            var previous = Ball;
            if (Owner >= 0)
            {
                var p = Players[Owner];
                Ball = p.Position + p.Facing * .82f;
            }
            else
            {
                Ball += BallVelocity * dt;
                BallVelocity -= Limit(BallVelocity, dt * 5.8f);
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
                float dist = Vector2.DistanceSquared(p.Position, Ball);
                float reach = keeper ? 1.7f : .96f;
                if (dist < reach * reach && dist < nearest) { nearest = dist; best = i; }
            }
            if (best >= 0) Control(best);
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
            intendedReceiver = -1;
            LastTouch = Players[id].Team;
            if (LastTouch == 0) Selected = id;
            possessionTime = verticalSpeed = 0;
            Height = BallRadius;
            BallVelocity = Vector2.Zero;
            challengeLock = .65f;
        }

        public void Pass(int id, Vector2 aim)
        {
            int target = brain.Receiver(this, id, aim);
            var mate = Players[target];
            var delta = ClampField(mate.Position + mate.Velocity * .24f, 1) - Players[id].Position;
            Kick(id, delta, Bound(10 + delta.Length() * .5f, 13, 27), 0);
            intendedReceiver = target;
            if (Players[id].Team == 0) Selected = target;
        }

        public void Shoot(int id, Vector2 aim)
        {
            var p = Players[id];
            float z = Bound(p.Position.Y * .10f + aim.Y * 2.6f, -3.1f, 3.1f);
            var delta = new Vector2(HalfLength * p.Attack, z) - p.Position;
            Kick(id, delta, 31, 3.7f);
        }

        void Kick(int id, Vector2 delta, float speed, float lift)
        {
            var p = Players[id];
            p.Facing = Unit(delta, p.Facing);
            Ball = p.Position + p.Facing * .86f;
            BallVelocity = p.Facing * speed;
            verticalSpeed = lift;
            Owner = -1;
            intendedReceiver = -1;
            kicker = id;
            reclaimDelay = .26f;
            LastTouch = p.Team;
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
