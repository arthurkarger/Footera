using System;
using System.Numerics;

namespace Footera
{
    public sealed class TeamBrain
    {
        public readonly Vector2[] Target = new Vector2[22];
        float untilPlan;
        public void Reset() => untilPlan = 0;

        public void Plan(MatchModel m, float dt)
        {
            untilPlan -= dt;
            if (untilPlan > 0) return;
            untilPlan = .10f;
            var ball = m.Ball;
            for (int team = 0; team < 2; team++)
            {
                int carrierId = m.Owner >= 0 ? m.Owner : m.IntendedReceiver;
                bool ourBall = carrierId >= 0 && m.Players[carrierId].Team == team;
                var intercept = MatchModel.ClampField(ball + m.BallVelocity * .22f, .6f);
                int press = m.Nearest(team, intercept, -1, true);
                for (int i = team * 11; i < team * 11 + 11; i++)
                {
                    var p = m.Players[i];
                    Vector2 target;
                    if (p.Slot == 0)
                    {
                        bool canCollect = !ourBall && m.Owner < 0 && intercept.X * p.Attack < -44 && Math.Abs(intercept.Y) < 8;
                        float goalX = -49.8f * p.Attack;
                        float keeperZ = MatchModel.Bound(ball.Y * .22f, -2.75f, 2.75f);
                        if (!ourBall && m.BallVelocity.X * p.Attack < -8 && Math.Abs(m.BallVelocity.X) > .01f)
                        {
                            float t = (goalX - ball.X) / m.BallVelocity.X;
                            if (t > 0 && t < 1.1f)
                                keeperZ = MatchModel.Bound(ball.Y + m.BallVelocity.Y * t, -3.2f, 3.2f);
                        }
                        target = canCollect ? intercept : new Vector2(goalX, keeperZ);
                    }
                    else if (i == m.Owner)
                    {
                        var defender = m.Players[m.Nearest(1 - team, p.Position)];
                        float gap = Vector2.Distance(p.Position, defender.Position);
                        float dodge = gap < 5 ? (p.Position.Y >= defender.Position.Y ? 3 : -3) : 0;
                        target = p.Position + new Vector2(7 * p.Attack, dodge - p.Position.Y * .13f);
                    }
                    else if (m.Owner < 0 && i == m.IntendedReceiver) target = m.ReceivePoint;
                    else if (!ourBall && i == press) target = intercept;
                    else
                    {
                        float advance = ball.X * .57f + (ourBall ? 13 : -4) * p.Attack;
                        target = p.Anchor + new Vector2(advance, ball.Y * .27f);
                        if (ourBall && p.Slot > 4)
                        {
                            var carrier = m.Players[carrierId];
                            float side = p.Anchor.Y >= carrier.Position.Y ? 1 : -1;
                            float forward = p.Slot > 8 ? 10 : p.Slot % 2 == 0 ? -5 : 5;
                            var support = carrier.Position + new Vector2(forward * p.Attack, side * (6 + p.Slot % 3 * 2));
                            if (Vector2.DistanceSquared(carrier.Position, target) < 320)
                                target = Vector2.Lerp(target, support, .68f);
                            if (i == m.LastPasser && m.Owner >= 0 && m.Owner != i)
                                target = Vector2.Lerp(target, carrier.Position + new Vector2(9 * p.Attack, side * 5), .65f);
                            var rival = m.Players[m.Nearest(1 - team, target)];
                            if (Vector2.DistanceSquared(target, rival.Position) < 16)
                                target += new Vector2(2.5f * p.Attack, side * 3);
                        }
                        if (!ourBall && p.Slot <= 4)
                        {
                            var rival = m.Players[m.Nearest(1 - team, target, -1, true)];
                            target = Vector2.Lerp(target, rival.Position - new Vector2(3 * p.Attack, 0), .35f);
                        }
                    }
                    Target[i] = MatchModel.ClampField(target, 1);
                }
            }
        }

        public int Receiver(MatchModel m, int id, Vector2 aim, bool through = false)
        {
            var p = m.Players[id];
            bool directed = aim.LengthSquared() > .05f;
            aim = MatchModel.Unit(aim, p.Facing);
            float best = float.NegativeInfinity;
            int result = id;
            for (int i = p.Team * 11; i < p.Team * 11 + 11; i++)
            {
                if (i == id) continue;
                var mate = m.Players[i];
                var delta = mate.Position - p.Position;
                float range = delta.Length();
                var unit = MatchModel.Unit(delta, aim);
                float dot = Vector2.Dot(aim, unit);
                float ideal = through ? 19 : 9;
                float score = dot * (directed ? 42 : 16) - Math.Abs(range - ideal) * (through ? .34f : .72f);
                if (directed && dot < .2f) score -= 25;
                if (range < 2) score -= 14;
                if (mate.Slot == 0 && p.Slot > 4) score -= 15;
                if (through) score += Vector2.Dot(mate.Velocity, unit) * .45f + delta.X * p.Attack * .16f;
                float pressure = Vector2.Distance(mate.Position, m.Players[m.Nearest(1 - p.Team, mate.Position)].Position);
                score += Math.Min(pressure, 5) * .65f;
                for (int j = (1 - p.Team) * 11; j < (2 - p.Team) * 11; j++)
                {
                    var rival = m.Players[j].Position - p.Position;
                    float along = Vector2.Dot(rival, unit);
                    if (along > .5f && along < range && (rival - along * unit).LengthSquared() < 1.6f)
                        score -= directed ? 3 : 7;
                }
                if (score > best) { best = score; result = i; }
            }
            return result;
        }

        public void PlayBall(MatchModel m, int id, float held)
        {
            var p = m.Players[id];
            var rival = m.Players[m.Nearest(1 - p.Team, p.Position)];
            float gap = Vector2.Distance(p.Position, rival.Position);
            if (p.Position.X * p.Attack > 33 && Math.Abs(p.Position.Y) < 18)
            {
                var keeper = m.Players[(1 - p.Team) * 11];
                m.Shoot(id, new Vector2(p.Attack, keeper.Position.Y >= 0 ? -1 : 1));
            }
            else if (p.Slot == 0 || gap < 3.4f || held > 2.6f)
                m.Pass(id, new Vector2(p.Attack, -p.Position.Y * .022f));
        }
    }
}
