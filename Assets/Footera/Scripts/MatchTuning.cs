namespace Footera
{
    // Distances in pitch metres, speeds in m/s and timers in seconds.
    internal static class MatchTuning
    {
        public const float Run = 7.8f, Dribble = 6.8f, Sprint = 9.6f, SprintCarry = 8.4f;
        public const float Acceleration = 28, Braking = 49, Turning = 56;
        public const float RollDrag = 4.6f, AirDrag = .65f, Gravity = 9.81f;
        public const float GroundSpeed = 17, ThroughSpeed = 20, LoftSpeed = 23;
        public const float Buffer = .42f, TacticalInterval = .13f;
        public const float BodyRadius = .37f, BlockReach = .72f, ReceivingReach = 1.14f;
        public const float Reaction = .19f, DiveTime = .34f, DiveSpeed = 5.4f;
    }
}
