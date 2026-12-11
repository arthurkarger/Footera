using System;

namespace Footera
{
    // Distance of a full left-to-left stride. Contact distance must fit the actual two-link leg.
    public static class StrideMath
    {
        public static float Length(float speed) => (.40f+.95f*Math.Min(1,speed/2.4f))+2.30f*Math.Min(1,speed/9.5f);
        public static float Duty(float speed) => .40f-.15f*Math.Min(1,speed/9.5f);
        public static float Lead(float speed) => .5f*Length(speed)*Duty(speed);

        public static float HipDrop(float speed)
        {
            float reach=Lead(speed)+.022f;
            return Math.Max(0,.815f-(float)Math.Sqrt(.808f*.808f-reach*reach));
        }

        public static void Knee(float a,float b,float distance,out float reach,out float along,out float bend)
        {
            reach=Math.Max(Math.Abs(a-b)+.0001f,Math.Min(a+b-.0001f,distance));
            along=(a*a-b*b+reach*reach)/(2*reach);
            bend=(float)Math.Sqrt(Math.Max(0,a*a-along*along));
        }
    }
}
