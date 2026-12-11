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
                bool ourBall = m.Owner >= 0 && m.Players[m.Owner].Team == team;
                var intercept = MatchModel.ClampField(ball + m.BallVelocity * .22f, .6f);
                int press = m.Nearest(team, intercept, -1, true);
                for (int i = team * 11; i < team * 11 + 11; i++)
                {
                    var p = m.Players[i];
                    Vector2 target;
                    if (p.Slot == 0)
                    {
                        bool canCollect = !ourBall && intercept.X * p.Attack < -44 && Math.Abs(intercept.Y) < 9;
                        target = canCollect ? intercept : new Vector2(-49.8f * p.Attack,
                            MatchModel.Bound(ball.Y * .3f, -3.2f, 3.2f));
                    }
                    else if (i == m.Owner)
                    {
                        var defender = m.Players[m.Nearest(1 - team, p.Position)];
                        float gap = Vector2.Distance(p.Position, defender.Position);
                        float dodge = gap < 5 ? (p.Position.Y >= defender.Position.Y ? 3 : -3) : 0;
                        target = p.Position + new Vector2(7 * p.Attack, dodge - p.Position.Y * .13f);
                    }
                    else if (!ourBall && i == press) target = intercept;
                    else
                    {
                        float advance = ball.X * .57f + (ourBall ? 13 : -4) * p.Attack;
                        target = p.Anchor + new Vector2(advance, ball.Y * .27f);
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

        public int Receiver(MatchModel m, int id, Vector2 aim)
        {
            var p = m.Players[id];
            aim = MatchModel.Unit(aim, p.Facing);
            float best = float.NegativeInfinity;
            int result = id;
            for (int i = p.Team * 11; i < p.Team * 11 + 11; i++)
            {
                if (i == id) continue;
                var delta = m.Players[i].Position - p.Position;
                float range = delta.Length();
                var unit = MatchModel.Unit(delta, aim);
                float score = Vector2.Dot(aim, unit) * 18 - Math.Abs(range - 13) * .37f;
                for (int j = (1 - p.Team) * 11; j < (2 - p.Team) * 11; j++)
                {
                    var rival = m.Players[j].Position - p.Position;
                    float along = Vector2.Dot(rival, unit);
                    if (along > 1 && along < range + 1 && (rival - along * unit).LengthSquared() < 3)
                        score -= 6;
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
            else if (p.Slot == 0 || gap < 3.6f || held > 3.1f)
                m.Pass(id, new Vector2(p.Attack, -p.Position.Y * .022f));
        }
    }
}
