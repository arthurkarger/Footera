using System;
using System.Collections.Generic;
using System.Numerics;
using static Footera.MatchModel;

namespace Footera
{
    // Local-space cord lattice. Weld the panel seams and store each link once.
    // One shared topology, no scene objects or allocations per knot during a goal.
    internal sealed class NetCloth
    {
        const int D=8,H=9,W=26;
        internal static readonly Vector3[] Rest;
        internal static readonly int[] A,B;
        static readonly bool[] pinned;
        readonly Vector3[] offset=new Vector3[Rest.Length], previous=new Vector3[Rest.Length];
        readonly Vector3[] velocity=new Vector3[Rest.Length], force=new Vector3[Rest.Length];
        Vector3 lastBall;
        bool tracking;
        internal bool Moving { get; private set; }

        static NetCloth()
        {
            var nodes=new List<Vector3>();
            var fixedPoints=new List<bool>();
            var starts=new List<int>();
            var ends=new List<int>();
            var grid=new int[D+1,H+1,W+1];
            for(int x=0;x<=D;x++)
            for(int y=0;y<=H;y++)
            for(int z=0;z<=W;z++)
            {
                if(x!=D && y!=H && z!=0 && z!=W) continue;
                int index=nodes.Count;
                grid[x,y,z]=index+1;
                // The first free strand lies below the centre of a rolling ball.
                float height=y==0?0:.012f+(GoalHeight-.012f)*(y-1)/(H-1);
                nodes.Add(new Vector3(GoalDepth*x/D,height,GoalHalf*(2f*z/W-1)));
                fixedPoints.Add(x==0 || y==0 || ((z==0 || z==W) && (x==D || y==H)));
                void Join(int other)
                {
                    if(other==0) return;
                    starts.Add(other-1);
                    ends.Add(index);
                }
                if(x>0) Join(grid[x-1,y,z]);
                if(y>0) Join(grid[x,y-1,z]);
                if(z>0) Join(grid[x,y,z-1]);
            }
            Rest=nodes.ToArray();
            pinned=fixedPoints.ToArray();
            A=starts.ToArray();
            B=ends.ToArray();
        }

        internal Vector3 Sample(int i,float alpha) => Rest[i]+Vector3.Lerp(previous[i],offset[i],alpha);

        internal void Reset()
        {
            tracking=Moving=false;
            Array.Clear(offset,0,offset.Length);
            Array.Clear(previous,0,previous.Length);
            Array.Clear(velocity,0,velocity.Length);
        }

        internal void Step(Vector3 ball,float dt)
        {
            if(!tracking) lastBall=ball;
            tracking=true;
            bool touching=ball.X>GoalDepth-BallRadius || ball.Y>GoalHeight-BallRadius ||
                Math.Abs(ball.Z)>GoalHalf-BallRadius;
            if(!Moving && !touching) { lastBall=ball;return; }
            Moving=true;
            Array.Copy(offset,previous,offset.Length);
            int steps=Math.Max(1,(int)Math.Ceiling(dt*120f));
            for(int i=1;i<=steps;i++) Solve(Vector3.Lerp(lastBall,ball,i/(float)steps),dt/steps);
            lastBall=ball;
            // Stop solving and uploading the mesh once the last ripple dies out.
            if(touching) return;
            for(int i=0;i<offset.Length;i++)
                if(offset[i].LengthSquared()>1e-6f || velocity[i].LengthSquared()>1e-4f) return;
            Reset();
        }

        void Solve(Vector3 ball,float h)
        {
            // Tension moves along connected strands, with extra damping for short
            // wavelengths. The spring to rest keeps the whole sheet from drifting.
            Array.Clear(force,0,force.Length);
            for(int i=0;i<A.Length;i++)
            {
                int a=A[i],b=B[i];
                var tension=(offset[b]-offset[a])*1160+(velocity[b]-velocity[a])*2.3f;
                force[a]+=tension;
                force[b]-=tension;
            }
            var centre=new Vector3(Math.Min(ball.X,GoalDepth),Math.Min(ball.Y,GoalHeight),
                Bound(ball.Z,-GoalHalf,GoalHalf));
            var stretch=new Vector3(Math.Max(0,ball.X+BallRadius-GoalDepth),
                Math.Max(0,ball.Y+BallRadius-GoalHeight),
                Math.Sign(ball.Z)*Math.Max(0,Math.Abs(ball.Z)+BallRadius-GoalHalf));
            for(int i=0;i<Rest.Length;i++)
            {
                if(pinned[i]) continue;
                var v=velocity[i]+(force[i]-offset[i]*54-velocity[i]*7.4f)*h;
                var delta=offset[i]+v*h;
                var node=Rest[i];
                // The ball presses a rounded pocket, not a single vertex. Let
                // the mesh move freely once it has passed the surface of the ball.
                float r2=Vector3.DistanceSquared(node,centre);
                if(r2<1.44f)
                {
                    float weight=Bound((1.44f-r2)/1.32f,0,1);
                    var depth=stretch*(weight*weight*weight*1.026f);
                    if(node.X==GoalDepth) delta.X=Math.Max(delta.X,depth.X+Math.Min(0,ball.X+BallRadius-GoalDepth));
                    if(node.Y==GoalHeight) delta.Y=Math.Max(delta.Y,depth.Y+Math.Min(0,ball.Y+BallRadius-GoalHeight));
                    if(Math.Abs(node.Z)==GoalHalf)
                    {
                        float sign=Math.Sign(node.Z);
                        float gap=Math.Min(0,Math.Abs(ball.Z)+BallRadius-GoalHalf);
                        delta.Z=sign*Math.Max(delta.Z*sign,depth.Z*sign+gap);
                    }
                    v+=(delta-offset[i]-v*h)*(.45f/h);
                }
                offset[i]=delta;
                velocity[i]=v;
            }
        }
    }
}
