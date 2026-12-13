using System;
using System.Numerics;

namespace Footera
{
    // The reel owns its clock, RNG and kinematics. No match, controllers,
    // animation events or colliders are involved in a menu performance.
    internal enum Trick { Walk, Juggle, Cut, Cushion, Strike, Bicycle }

    internal sealed class MenuMotion
    {
        const float R=MatchModel.BallRadius, Rad=.01745329252f;
        static readonly float[] length={4.2f,4.76f,3.8f,4.04f,2.65f,3.28f};
        readonly Random random;
        readonly Trick[] order=new Trick[6];
        int cursor=6,foot;
        float time,tempo,travel,spin;
        internal int ClubIndex { get; private set; }=-1;
        internal int Slot { get; private set; }
        internal bool Away { get; private set; }
        internal int Take { get; private set; }
        internal Trick Action => order[cursor];
        internal float Duration => length[(int)Action];
        internal float Time => time;
        internal float Fade { get; private set; }
        internal float Clock { get; private set; }
        internal readonly Quaternion[] Rotation=new Quaternion[15];
        internal Vector3 Hip, Ball;
        internal Quaternion BallRotation;
        internal float Wide, Focus;
        Vector3 left,right;
        float chest,yaw,roll,arm,spread,neck,stance,turn;

        internal MenuMotion(int seed)
        {
            random=new Random(seed);
            Next();
            Sample();
        }

        void Next()
        {
            if(++cursor>=order.Length)
            {
                // Shuffle the four linked moves, inserting one finish between
                // groups. The last finish gives us a clean wardrobe change.
                cursor=0;
                for(int i=0;i<4;i++)
                {
                    int j=random.Next(i+1);
                    order[i]=order[j];order[j]=(Trick)i;
                }
                order[4]=order[2];
                bool bike=random.Next(2)==0;
                order[2]=bike?Trick.Bicycle:Trick.Strike;
                order[5]=bike?Trick.Strike:Trick.Bicycle;
                int pick=random.Next(Clubs.Count-1);
                ClubIndex=ClubIndex<0?random.Next(Clubs.Count):pick>=ClubIndex?pick+1:pick;
                Away=random.Next(2)==0;
                Slot=random.Next(1,11);
                Take++;
            }
            if(cursor%3==0)
            {
                foot=random.Next(2)*2-1;
                travel=spin=0;
                tempo=.93f+(float)random.NextDouble()*.12f;
            }
        }

        internal void Advance(float dt)
        {
            float step=Math.Min(.08f,Math.Max(0,dt))*tempo;
            Clock+=step;
            time+=step;
            if(time>=Duration)
            {
                time-=Duration;
                if(Action==Trick.Walk) {travel+=Stride*4;spin+=Stride*4/R;}
                Next();
            }
            Sample();
        }

        static float S(float a,float b,float t)
        {
            float u=Math.Max(0,Math.Min(1,(t-a)/(b-a)));
            return u*u*(3-2*u);
        }
        static float Pulse(float a,float b,float c,float t) => S(a,b,t)-S(b,c,t);
        static float Sin(float a) => (float)Math.Sin(a);
        static Quaternion Q(float pitch,float yaw=0,float bank=0) =>
            Quaternion.CreateFromYawPitchRoll(yaw*Rad,pitch*Rad,bank*Rad);
        static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);
        static Vector3 Rotate(Vector3 v,Quaternion q) => Vector3.Transform(v,q);
        static Vector3 Rest(int f) => V(.16f*f,.10f,0);
        static Vector3 Touch(int f) => V(.16f*f,.54f,.713f);
        static Vector3 Air(Vector3 start,Vector3 end,float seconds,float t)
        {
            float u=t/seconds;
            return Vector3.Lerp(start,end,u)+Vector3.UnitY*(.5f*MatchTuning.Gravity*t*(seconds-t));
        }
        void Boot(int f,Vector3 p) { if(f<0) left=p;else right=p; }

        void Sample()
        {
            float t=time;
            Fade=cursor%3==0?1-S(.025f,.39f,t):0;
            if(cursor%3==2) Fade=S(Duration-.43f,Duration-.035f,t);
            Wide=Focus=0;
            Hip=V(0,.90f+.008f*Sin(Clock*3.6f),0);
            Ball=V(.16f*foot,R,.50f);
            left=Rest(-1);right=Rest(1);
            turn=stance=roll=yaw=arm=0;chest=5;spread=10;neck=17;
            float rotation=spin;
            switch(Action)
            {
                case Trick.Walk: Walk(t,ref rotation);break;
                case Trick.Cut: Cut(t,ref rotation);break;
                case Trick.Cushion: case Trick.Juggle: KeepUp(t,ref rotation);break;
                case Trick.Strike: Shoot(t,ref rotation);break;
                case Trick.Bicycle: Bike(t,ref rotation);break;
            }
            Hip.Z+=travel;Ball.Z+=travel;
            left.Z+=travel;right.Z+=travel;
            BallRotation=Quaternion.CreateFromAxisAngle(Vector3.UnitX,rotation)*BallRotationSide;
            Rotation[0]=Q(stance,turn);
            Rotation[1]=Q(chest,yaw,roll);
            Rotation[2]=Q(neck,yaw*.35f,roll*.45f);
            for(int side=-1;side<=1;side+=2)
            {
                int i=side<0?9:12;
                Rotation[i]=Q(chest+arm*side,yaw,roll+side*spread);
                Rotation[i+1]=Rotation[i]*Q(-24-Math.Abs(arm)*.5f);
                Rotation[i+2]=Rotation[i+1];
                if(Action!=Trick.Bicycle || t<1.45f) Leg(side,side<0?left:right);
                if(Action==Trick.Bicycle && t>1.25f) FlyLeg(side,t);
            }
            BallRotationSide=Quaternion.Identity;
        }
        Quaternion BallRotationSide=Quaternion.Identity;

        // Two-link leg IK, retaining the bind-pose lengths and knee direction.
        static Quaternion Aim(Vector3 bind,Vector3 dir)
        {
            var a=Vector3.Normalize(bind);var b=Vector3.Normalize(dir);
            return Quaternion.Normalize(new Quaternion(Vector3.Cross(a,b),1+Vector3.Dot(a,b)));
        }
        void Leg(int f,Vector3 ankle)
        {
            int i=f<0?3:6;
            Vector3 origin=Hip+Rotate(Vector3.UnitX*(f*.16f),Rotation[0]);
            var axis=ankle-origin;
            float d=axis.Length();
            axis/=d;
            float along=Math.Min(.42145f,(d*d+.0164f)/(2*d));
            var pole=V(f*.18f,0,1);
            var knee=axis*along+Vector3.Normalize(pole-axis*Vector3.Dot(pole,axis))*
                (float)Math.Sqrt(Math.Max(0,.177625f-along*along));
            Rotation[i]=Aim(V(0,-.42f,.035f),knee);
            Rotation[i+1]=Aim(V(0,-.4f,-.035f),ankle-origin-knee);
            Rotation[i+2]=Q(0,turn*.7f);
        }

        // Off-axis tracking leaves a stable column for the title and controls.
        // Pull back before the bicycle toss, then ease down with the landing.
        internal void Frame(float aspect,float anchor,out Vector3 eye,out Vector3 forward,out float fov)
        {
            float yawAngle=foot*(1.05f+.71f*Sin(.46f*Clock+.6f)+Wide*.27f);
            float tilt=.066f+.091f*Sin(.71f*Clock)+.065f*Wide;
            float height=Action==Trick.Cushion?Pulse(0,2.02f,Duration,time):0;
            float half=(1.43f+.19f*height+.065f*Sin(.83f*Clock)+.97f*Wide+.17f*Math.Abs(Focus))*
                Math.Max(1,1.64f/aspect);
            fov=32+3*Sin(.52f*Clock)+Wide*4;
            var camera=Q(tilt/Rad,yawAngle/Rad+180);
            forward=Rotate(Vector3.UnitZ,camera);
            var right=Rotate(Vector3.UnitX,camera);
            var target=V(0,1.02f+.23f*height+.95f*Wide-.33f*Math.Max(0,-Focus),Hip.Z+.16f+Focus*.51f);
            eye=target-forward*(half/(float)Math.Tan(fov*Rad*.5f))-right*((anchor-.5f)*2*aspect*half);
        }

        const float Stride=.84f;
        void Walk(float t,ref float rotation)
        {
            float u=4*S(0,Duration,t);
            int n=Math.Min(3,(int)u);
            float phase=u-n,w=Sin(phase*6.283185f);
            float a=S(0,.5f,phase),b=S(.5f,1,phase);
            // Stagger the plants by half a stride. A support boot stays at a
            // fixed world point until the opposite foot has passed the hips.
            float lead=n==0?.75f*a:n-.25f+a;
            float trail=n==0?1.25f*b:n+.25f+(n==3?.75f:1)*b;
            if(n==3) lead+=.25f*b;
            Boot(foot,Rest(foot)+V(0,.085f*Sin(a*3.141593f),lead*Stride));
            Boot(-foot,Rest(-foot)+V(0,.085f*Sin(b*3.141593f),trail*Stride));
            Hip+=V(-foot*.058f*w,-.038f*w*w,u*Stride);
            float push=Math.Min(1,Math.Max(0,(phase-(n==0?.096f:.189f))/.47f));
            float rollDistance=(n+push*(2-push))*Stride;
            Ball.Z+=rollDistance;
            rotation+=rollDistance/R;
            arm=foot*23*w;
            yaw=foot*11*w;turn=-yaw*.46f;roll=foot*3*w;
            neck-=11*Pulse(.25f,1.9f,3.86f,t);
        }

        void Cut(float t,ref float rotation)
        {
            // Sole roll across the body, then the other foot takes it back.
            int f=t<1.9f?foot:-foot;
            float u=t<1.9f?t:t-1.9f;
            float shift=S(.58f,1.12f,u);
            float up=Pulse(.05f,.55f,1.77f,u);
            float reach=Pulse(.06f,.58f,1.76f,u);
            float lift=S(.08f,.53f,u)-S(1.20f,1.76f,u);
            float clear=Pulse(.12f,.4f,.58f,u)+Pulse(1.12f,1.32f,1.71f,u);
            float across=.16f*f*(1-2*shift);
            Ball.X=across;
            BallRotationSide=Q(0,0,(foot*.16f-across)/R/Rad);
            Boot(f,V(f*.16f-2*.16f*f*shift*(1-S(1.16f,1.7f,u)),
                .10f+.42f*lift+.102f*clear,.38f*(S(.21f,.58f,u)-S(1.13f,1.55f,u))));
            Hip+=V(-f*.10f*lift,-.054f*up,.073f*reach);
            yaw=f*28*Sin(shift*3.141593f);roll=f*8*reach;arm=f*23*lift;spread+=19*lift;
        }

        // The boot meets the ball at the same timestamp and position used by
        // the ballistic arcs. A final touch absorbs the descent and rolls it down.
        void Pop(float u)
        {
            float lift=S(.31f,.70f,u);
            float draw=Pulse(.04f,.27f,.43f,u);
            // Roll around the front edge of the shoe before lift-off.
            float angle=.183f+1.237f*lift;
            float rise=(Sin(angle)-.182f)/.8067f;
            Ball=Vector3.Lerp(Ball,Touch(foot),lift);
            Ball.Y=R+.32f*rise;
            float reach=Ball.Z-.22f-R*Sin(1.570796f-angle);
            Boot(foot,V(.16f*foot,Ball.Y-.08f-R*Sin(angle),reach*S(.24f,.31f,u)-.18f*draw));
            Hip+=V(-foot*.058f*S(.08f,.5f,u),-.069f*draw,.024f*lift);
            arm=foot*22*lift;spread+=13*lift;
        }
        void KeepUp(float t,ref float rotation)
        {
            bool thigh=Action==Trick.Cushion;
            float end=Duration-.70f;
            rotation+=3.5f*Pulse(.3f,Duration*.54f,Duration-.3f,t);
            if(t<=.70f || t>=end) { Pop(Math.Min(t,Duration-t));return; }
            float step=(end-.70f)/(thigh?3:4);
            int n=(int)((t-.70f)/step);
            float local=t-.70f-step*n;
            int f=n%2==0?foot:-foot;
            Vector3 start=Touch(f),finish=Touch(-f);
            if(thigh)
            {
                var knee=V(.16f*foot,1.209f,.472f);
                var other=V(-.16f*foot,1.209f,.472f);
                start=n==0?Touch(foot):n==1?knee:other;
                finish=n==0?knee:n==1?other:Touch(foot);
            }
            Ball=Air(start,finish,step,local);
            float sway=0;
            for(int j=0;j<=(thigh?3:4);j++)
            {
                int side=(thigh?(j==2):(j%2!=0))?-foot:foot;
                float beat=.70f+j*step;
                float weight=Pulse(beat-.32f,beat+.018f,beat+.31f,t);
                if(weight<=0) continue;
                bool knee=thigh && (j==1 || j==2);
                var toe=knee?V(side*.16f,.51f,.38f):V(side*.16f,.24f,.46f);
                Boot(side,Vector3.Lerp(Rest(side),toe,weight));
                sway+=side*weight;
            }
            Hip+=V(-.058f*sway,-.028f*Sin(local/step*3.141593f),.024f*Math.Abs(sway));
            spread+=13+8*Sin(local/step*3.141593f);arm=22*sway;
            roll=5*sway;chest-=6*(Ball.Y-.54f);
            neck=17-19*(Ball.Y-.54f);
        }

        void Shoot(float t,ref float rotation)
        {
            float prep=Pulse(.06f,.89f,1.30f,t);
            float swing=S(.99f,1.48f,t);
            float recover=S(1.55f,2.34f,t);
            float pace=S(.46f,1.35f,t);
            Hip+=V(-foot*.112f*pace,-.09f*prep-.045f*pace,.16f*pace);
            turn=foot*(22*prep-27*swing);
            yaw=foot*(-27*prep+36*swing);arm=foot*(43*prep-26*swing);
            spread+=28*Pulse(.24f,1.12f,2.38f,t);roll=-foot*14*pace;neck-=16*swing;
            Boot(-foot,Rest(-foot)+V(0,.09f*Pulse(.36f,.61f,.87f,t),.14f*S(.36f,.87f,t)));
            float back=Pulse(.31f,.97f,1.24f,t);
            float drive=S(1.22f,1.49f,t)-S(1.53f,2.28f,t);
            Boot(foot,V(.16f*foot,.1f+.31f*back+.47f*drive,.059f*pace-.46f*back+.62f*drive+.32f*recover));
            float flight=Math.Max(0,t-1.24f)*.54f;
            Ball+=V(-foot*1.1f*flight,4.5f*flight-.5f*MatchTuning.Gravity*flight*flight,14*flight);
            rotation+=flight*18;
            Focus=S(1.15f,2.34f,t);
        }

        // Rotation of the two thighs is staggered. The striking shin unfolds
        // after the counter-leg has supplied the upward impulse.
        void FlyLeg(int f,float t)
        {
            bool kick=f==foot;
            int i=f<0?3:6;
            float launch=S(1.05f,1.78f,t),snap=S(1.62f,2.18f,t);
            float land=S(2.15f,kick?3.14f:2.58f,t);
            float thigh=-10-(kick?103:154)*launch+(kick?-102:106)*snap;
            float knee=19+(kick?62:12)*launch+(kick?-70:5)*snap;
            thigh+=(kick?101:-54)*land;
            knee+=36*land;
            float lift=S(1.25f,1.45f,t);
            Rotation[i]=Quaternion.Slerp(Rotation[i],Q(thigh),lift);
            Rotation[i+1]=Quaternion.Slerp(Rotation[i+1],Q(thigh+knee),lift);
            Rotation[i+2]=Quaternion.Slerp(Rotation[i+2],Q(thigh+knee+6*S(1.08f,1.66f,t)),lift);
        }

        void Bike(float t,ref float rotation)
        {
            const float hit=2.0f;
            Wide=Pulse(0,1.23f,3.21f,t);
            float flight=Math.Max(0,t-hit)*.51f;
            rotation+=5*Pulse(.32f,hit,3.28f,t)-flight*21;
            if(t<.70f) { Pop(t);return; }
            if(t<=1.05f)
            {
                float down=1-S(.70f,1.05f,t);
                Boot(foot,Vector3.Lerp(Rest(foot),V(.16f*foot,.24f,.46f),down));
                Hip+=V(-foot*.058f*down,0,.024f*down);
                spread+=13*down;arm=foot*22*down;
            }
            float coil=Pulse(1.03f,1.25f,1.54f,t),jump=S(1.26f,1.95f,t),land=S(1.99f,2.71f,t);
            Hip+=V(0,-.115f*coil+.38f*jump-.99f*land,-.43f*S(1.28f,2.56f,t));
            stance=-91*S(1.27f,2.19f,t);
            chest+=18*coil-97*S(1.23f,2.13f,t)+15*S(2.53f,3.21f,t);
            neck-=93*S(1.05f,2.12f,t)-24*land;
            spread+=57*Pulse(1.04f,2,3.15f,t);
            arm+=foot*21*Pulse(1.2f,1.89f,2.60f,t);
            var strike=V(.16f*foot,2.25f,-.604f);
            Ball=t<hit?Air(Touch(foot),strike,hit-.7f,t-.7f):
                strike+V(-foot*flight,1.4f*flight-.5f*MatchTuning.Gravity*flight*flight,-13*flight);
            Focus=-S(1.91f,2.98f,t);
        }
    }
}
