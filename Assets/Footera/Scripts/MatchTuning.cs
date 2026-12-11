namespace Footera
{
    // Distances in pitch metres, speeds in m/s and timers in seconds.
    internal static class MatchTuning
    {
        public const float Run = 7.8f, Dribble = 6.8f, Sprint = 9.6f, SprintCarry = 8.4f;
        public const float Acceleration = 28, Braking = 49, Turning = 56;
        public const float RollDrag = 4.6f, AirDrag = .65f, Gravity = 9.81f;
        public const float GroundSpeed = 21, DrivenGroundSpeed = 30, LoftSpeed = 23;
        public const float DrivenBoost=5.8f, PowerShotBoost=6, PowerShotSpread=1.55f;
        public const float PassChargeMin=.22f, PassChargeRate=.95f;
        public const float Buffer = .42f, TacticalInterval = .13f;
        public const float PassPreparation=.045f, ManualArrivalOffset=.82f, LaneOffset=1.05f;
        public const float ThroughArrivalMin=10.5f, ThroughArrivalMax=16;
        public const float CushionTime=.16f, CushionRetention=.48f, FirstTouchReach=1.24f;
        public const float CloseTurn=53, SprintTurn=23, TightTouchInterval=.19f;
        public const float Deflection=.26f, Parry=.43f, KeeperReach=.34f;
        public const float TeamScan=.08f, Transition=2.6f, SweepSpeed=6.5f;
        public const float BodyRadius = .37f, BlockReach = .72f, ReceivingReach = 1.14f;
        public const float Reaction = .19f, DiveTime = .34f, DiveSpeed = 5.4f;
    }
}
