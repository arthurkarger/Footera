using System.Numerics;

namespace Footera
{
    public enum Joint { Hips, Chest, Head, LeftThigh, LeftShin, LeftBoot, RightThigh, RightShin, RightBoot,
        LeftArm, LeftForearm, LeftHand, RightArm, RightForearm, RightHand }

    public enum MotionKind { None, Touch, Receive, Intercept, Pass, FirstPass, DrivenPass, Through, Loft, LoftThrough, Cross, LowCross,
        Drive, PowerShot, Inside, Low, Chip, Volley, FirstShot, Tackle, Slide, Bump, Block, Dive, Catch, Parry,
        Celebrate, Miss, Header, HeadControl, Chest, Thigh, Punch, Fall, Card, Advantage, ThrowIn }

    // Presentation snapshot. One per player; the fixed-step model never reads it to resolve play.
    public struct PlayerMotion
    {
        public uint Sequence;
        public MotionKind Kind;
        public Vector2 Point;
        public float Height;
        public void Mark(MotionKind kind,Vector2 point,float height)
        {
            Sequence++; Kind=kind; Point=point; Height=height;
        }
    }
}
