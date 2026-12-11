using System;
using System.Numerics;

namespace Footera.Editor
{
    internal static class LocomotionCurves
    {
        internal static Vector3 Pose(Joint joint,float phase,float side,float forward)
        {
            float stride=Math.Min(1,(Math.Abs(forward)+Math.Abs(side))/9.6f);
            float wave=(float)Math.Sin(phase),turn=(float)Math.Cos(phase);
            if(joint==Joint.Hips) return new Vector3(0,turn*6*stride,wave*3*stride);
            if(joint==Joint.Chest) return new Vector3(2+stride*9,-turn*11*stride,-wave*3*stride);
            if(joint==Joint.Head) return new Vector3(-stride*6,turn*4*stride,0);
            int bone=(int)joint;
            bool arm=bone>=(int)Joint.LeftArm;
            int index=bone-(arm?(int)Joint.LeftArm:(int)Joint.LeftThigh);
            int sign=index<3?-1:1;
            float swing=wave*sign;
            if(arm)
            {
                if(index%3==0) return new Vector3(swing*forward*4.3f,0,sign*(8+5*stride));
                if(index%3==1) return new Vector3(-13-stride*46-Math.Max(0,-swing)*stride*13,0,0);
                return Vector3.Zero;
            }
            if(index%3==0) return new Vector3(-5-swing*forward*4.5f-9*stride,0,swing*side*4);
            if(index%3==1) return new Vector3(10+Math.Max(0,-turn*sign)*stride*66,0,0);
            return new Vector3(-4+turn*sign*stride*14,0,0);
        }
    }
}
