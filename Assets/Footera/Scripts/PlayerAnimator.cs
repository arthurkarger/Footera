using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace Footera
{
    internal sealed class PlayerAnimator
    {
        static readonly int Side=Animator.StringToHash("Side"), Forward=Animator.StringToHash("Forward"),
            Stride=Animator.StringToHash("Stride");
        public readonly Transform Root;
        public Transform CardHand => bones[(int)Joint.RightHand];
        readonly Transform[] bones;
        readonly PlayableGraph graph;
        readonly AnimatorControllerPlayable gait;
        readonly Vector3[] plant=new Vector3[2], liftOff=new Vector3[2];
        readonly bool[] supporting=new bool[2];
        readonly Quaternion[] outgoing=new Quaternion[PlayerSkeleton.Count];
        float phase,elapsed,age,duration,blendAge=1,prep,lean,turn;
        Vector3 previous,velocity,contact,supportAtImpact,impactOrigin,ballContact;
        float breath;
        uint sequence;
        MotionKind action;
        int activeFoot, meetingFoot;
        float meetingWeight;
        Vector3 meetingBall;
        bool initialized,bootInMotion;

        public PlayerAnimator(string name,Transform parent,Mesh mesh,Material material,RuntimeAnimatorController controller,int id)
        {
            Root=new GameObject(name).transform;
            Root.SetParent(parent,false);
            bones=PlayerSkeleton.Create(Root);
            var renderer=Root.gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh=mesh;
            renderer.bones=bones;
            renderer.rootBone=bones[0];
            renderer.sharedMaterial=material;
            renderer.quality=SkinQuality.Bone1;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.localBounds=new Bounds(new Vector3(0,0,0),new Vector3(3.7f,5.4f,3.7f));
            var animator=Root.gameObject.AddComponent<Animator>();
            animator.applyRootMotion=false;
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            graph=PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            gait=AnimatorControllerPlayable.Create(graph,controller);
            var output=AnimationPlayableOutput.Create(graph,"Skeleton",animator);
            output.SetSourcePlayable(gait);
            graph.Play();
            phase=(id*.37f)%1; breath=id*.83f;
        }

        static Vector3 World(System.Numerics.Vector2 p,float h=0) => new Vector3(p.X,h,p.Y);
        static bool Kick(MotionKind k) => k>=MotionKind.Pass && k<=MotionKind.FirstShot;
        static bool Strike(MotionKind k) => k>=MotionKind.Drive && k<=MotionKind.FirstShot;
        static float Length(MotionKind k)
        {
            if(k==MotionKind.Celebrate) return MatchModel.CelebrationDuration;
            if(k==MotionKind.Card) return 2.15f;
            if(k==MotionKind.Advantage) return 1.4f;
            if(k==MotionKind.Fall) return .84f;
            if(k==MotionKind.Miss) return 1.05f;
            if(k==MotionKind.Slide || k==MotionKind.Dive) return .66f;
            if(k==MotionKind.Punch || k==MotionKind.Parry || k==MotionKind.Catch) return .48f;
            if(k==MotionKind.PowerShot) return .5f;
            if(k==MotionKind.DrivenPass) return .29f;
            if(k==MotionKind.Touch) return .14f;
            return Strike(k)?.44f:.32f;
        }

        public void Sample(MatchModel match,int id,Vector3 position,Vector3 ball,Vector3 camera,float dt)
        {
            var p=id==22?match.Referee:match.Players[id];
            ballContact=ball;
            var gloves=(id==0 || id==11) && match.State==Phase.Playing?match.Keepers[p.Team]:default;
            var motion=p.Motion;
            bool fresh=motion.Sequence!=sequence;
            var travel=position-previous;
            bool reset=!initialized || travel.sqrMagnitude>4;
            if(reset) { travel=Vector3.zero; initialized=true; }
            previous=position;
            var v=(match.State==Phase.Playing || match.SettingUp || match.State==Phase.Celebrating)?World(p.Velocity):Vector3.zero;
            float speed=v.magnitude;
            var facing=World(p.Facing);
            var sight=ball-position; sight.y=0;
            bool tracking=p.Slot==0 || (match.Owner!=id && sight.sqrMagnitude<45 && (speed<5.4f || (sight.sqrMagnitude<22 && Vector3.Dot(v,sight)<0)));
            bool taker=id==match.BoundaryTaker;
            float signal=id==22 && match.CardTime<=0?match.SignalWeight:0;
            if(signal>0) facing=World(match.SignalDirection);
            else if(tracking && !taker && gloves.Extension<=0 && match.State!=Phase.Celebrating && sight.sqrMagnitude>.05f) facing=sight.normalized;
            if(p.Tackle.Active) facing=World(p.Tackle.Direction);
            var rotation=Quaternion.LookRotation(facing);
            float yaw=Mathf.DeltaAngle(Root.eulerAngles.y,rotation.eulerAngles.y);
            Root.SetPositionAndRotation(position,reset?rotation:Quaternion.RotateTowards(Root.rotation,rotation,dt*510));
            phase=Mathf.Repeat(phase+travel.magnitude/StrideMath.Length(speed),1);
            if(!taker && match.Owner==id && match.State==Phase.Playing && match.BallMode!=BallState.Receive)
            {
                float phaseError=Mathf.Repeat(p.Dribble.Phase-phase+.5f,1)-.5f;
                phase=Mathf.Repeat(phase+Mathf.Clamp(phaseError,-dt*3,dt*3),1);
            }
            breath+=dt*3.6f;
            if(reset)
            {
                for(int f=0;f<2;f++) plant[f]=liftOff[f]=Ground(Root.TransformPoint(new Vector3(f==0?-.16f:.16f,.1f,0)));
                if(!fresh) action=MotionKind.None;
            }
            float accel=dt>.0001f?Vector3.Dot(v-velocity,Root.forward)/dt:0;
            velocity=v;
            float smooth=1-Mathf.Exp(-12*dt);
            lean=Mathf.Lerp(lean,Mathf.Clamp(accel*.24f,-11,12),smooth);
            turn=Mathf.Lerp(turn,Mathf.Clamp(yaw*.32f,-14,14),smooth);
            bool incoming=match.IntendedReceiver==id && match.PassTimeLeft<.25f && match.Height<.85f;
            meetingWeight=incoming?Mathf.Clamp01((.22f-match.PassTimeLeft)/.22f):0;
            if(meetingWeight>0)
            {
                meetingBall=ball+World(match.BallVelocity)*Mathf.Min(.085f,match.PassTimeLeft);
                meetingFoot=Root.InverseTransformPoint(meetingBall).x>=0?1:0;
            }
            float winding=match.Owner==id?match.ShotPowerPreview:0;
            float setup=match.PreparingPass && match.Owner==id?.35f:0;
            prep=Mathf.MoveTowards(prep,Mathf.Max(setup,Mathf.Max(winding,incoming?.32f:0)),dt*10);
            age+=dt; blendAge+=dt;
            if(fresh)
            {
                sequence=motion.Sequence;
                if(motion.Kind!=MotionKind.Touch || age>=duration || action==MotionKind.Touch)
                {
                    for(int i=0;i<bones.Length;i++) outgoing[i]=bones[i].localRotation;
                    blendAge=0;
                    age=0; action=motion.Kind; duration=Length(action);
                    contact=World(motion.Point,motion.Height);
                    var local=Root.InverseTransformPoint(contact);
                    impactOrigin=position;
                    if(prep<.25f || !Kick(action)) activeFoot=Mathf.Abs(local.x)>.11f?(local.x<0?0:1):(phase<.5f?1:0);
                    if(action==MotionKind.Touch) activeFoot=p.Dribble.TouchFoot;
                    supportAtImpact=Ground(bones[activeFoot==0?8:5].position);
                }
            }
            bootInMotion=false;
            if(action==MotionKind.Tackle || action==MotionKind.Slide)
            {
                if(p.Tackle.PlayedBall) contact=World(motion.Point,motion.Height);
                else if(p.Tackle.Active)
                {
                    bootInMotion=true;
                    contact=position+World(p.Tackle.Boot)+Vector3.up*MatchModel.BallRadius;
                }
            }
            bool close=id==match.Selected || (ball-position).sqrMagnitude<115 || age<duration;
            float distance=(camera-position).sqrMagnitude;
            float interval=close?0:distance>3000?1f/15:1f/30;
            elapsed+=dt;
            if(!reset && !fresh && elapsed<interval) return;
            var localVelocity=Root.InverseTransformDirection(v);
            gait.SetFloat(Side,localVelocity.x); gait.SetFloat(Forward,localVelocity.z); gait.SetFloat(Stride,phase);
            graph.Evaluate(elapsed); elapsed=0;

            float t=duration>0?Mathf.Clamp01(age/duration):1;
            float fade=1-Mathf.SmoothStep(0,1,t);
            var jump=p.Jump;
            float liftWeight=Mathf.Clamp01(jump.Height/.34f);
            float compress=jump.Preparation>0?Mathf.Sin(Mathf.PI*jump.Preparation/.075f):
                Mathf.Sin(Mathf.PI*jump.Landing/.23f);
            bool heading=action==MotionKind.Header || action==MotionKind.HeadControl;
            bool save=action==MotionKind.Punch || action==MotionKind.Dive || action==MotionKind.Parry || action==MotionKind.Catch;
            bool modelled=gloves.Technique!=KeeperSave.None || gloves.Extension>0;
            bool reaching=gloves.Tracking || gloves.Spread>0 && (!save || fade<=0);
            bool feet=gloves.Technique==KeeperSave.Feet;
            float extension=gloves.Extension;
            float highSave=modelled?Mathf.Clamp01((gloves.AimHeight-1.2f)/.85f):0;
            float scoop=gloves.Tracking?Mathf.Clamp01(.98f-Mathf.Min(gloves.Left.Z,gloves.Right.Z)):
                save && !feet?fade*Mathf.Clamp01(1-contact.y):0;
            float drop=action==MotionKind.Slide?.54f*fade:(.40f-.34f*highSave)*extension;
            float keeper=p.Slot==0 && sight.sqrMagnitude<420?1:0;
            float flank=activeFoot==0?-1:1;
            if(gloves.Extension>0) flank=Mathf.Sign(-p.Attack*gloves.Lean);
            float carry=match.Owner==id && !taker?1:0;
            float place=taker?match.PlaceWeight:0;
            float crouch=.095f*keeper+.045f*prep+drop + .025f*carry
                + (modelled?.14f*gloves.Spread+.34f*scoop*(1-extension):0) + StrideMath.HipDrop(speed) + .009f*(1+Mathf.Sin(breath));
            var hips=bones[0];
            hips.localPosition=PlayerSkeleton.Bind[0]+new Vector3(0,-crouch-.026f*Mathf.Abs(Mathf.Sin(phase*Mathf.PI*2))*Mathf.Clamp01(speed/3),0);
            hips.localPosition+=Vector3.up*(jump.Height-.125f*compress-.39f*place);
            if(place>0) hips.localRotation*=Quaternion.Euler(53*place,0,0);
            if(modelled)
            {
                hips.localPosition+=new Vector3(flank*.32f*extension,.14f*highSave*extension,0);
                hips.localRotation*=Quaternion.Euler(12*extension,0,-flank*(67-42*highSave)*extension);
            }
            if(action==MotionKind.Fall)
            {
                float fall=Mathf.SmoothStep(0,1,t*4)*(1-Mathf.SmoothStep(0,1,(t-.54f)*2.2f));
                hips.localPosition-=Vector3.up*(fall*.67f);
                hips.localRotation*=Quaternion.Euler(67*fall,0,flank*32*fall);
            }
            var chest=bones[1];
            chest.localRotation*=Quaternion.Euler(lean+keeper*9+prep*7+carry*(3+speed*.45f),turn-prep*flank*19,turn*.45f);
            if(modelled) chest.localRotation*=Quaternion.Euler(32*scoop*(1-extension),0,0);
            if(carry>0 && p.Dribble.Shield>0)
                chest.localRotation*=Quaternion.Euler(3*p.Dribble.Shield,(p.Dribble.TouchFoot==1?-1:1)*18*p.Dribble.Shield,0);
            var look=Root.InverseTransformDirection(ball-bones[2].position);
            bones[2].localRotation*=Quaternion.Euler(Mathf.Clamp(-Mathf.Atan2(look.y,new Vector2(look.x,look.z).magnitude)*Mathf.Rad2Deg,-18,21),
                Mathf.Clamp(Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg,-45,45),0);
            chest.localRotation*=Quaternion.Euler(15*compress-12*liftWeight,0,0);
            if(fade>0)
            {
                if(heading)
                {
                    float nod=action==MotionKind.Header?26:10;
                    chest.localRotation*=Quaternion.Euler((nod+8)*fade,flank*12*fade,0);
                    bones[2].localRotation*=Quaternion.Euler(nod*fade,0,0);
                }
                if(action==MotionKind.Chest)
                    chest.localRotation*=Quaternion.Euler((-19+29*Mathf.Clamp01(t*3))*fade,flank*9*fade,0);
                if(action==MotionKind.Thigh)
                    chest.localRotation*=Quaternion.Euler(-10*fade,flank*14*fade,0);
                if(action==MotionKind.Cross || action==MotionKind.LowCross || action==MotionKind.Inside)
                    hips.localRotation*=Quaternion.Euler(0,flank*22*fade,flank*8*fade);
                if(action==MotionKind.PowerShot || action==MotionKind.DrivenPass)
                    hips.localRotation*=Quaternion.Euler(9*fade,flank*17*fade,0);
                if(action==MotionKind.Volley) hips.localRotation*=Quaternion.Euler(-15*fade,0,flank*24*fade);
                if(action==MotionKind.Receive || action==MotionKind.Intercept)
                    chest.localRotation*=Quaternion.Euler(9*fade,flank*16*fade,0);
                if(Kick(action)) chest.localRotation*=Quaternion.Euler(11*fade,flank*(Strike(action)?32:19)*fade,-flank*9*fade);
                if(action==MotionKind.Block || action==MotionKind.Tackle)
                    chest.localRotation*=Quaternion.Euler(12*fade,-flank*17*fade,-flank*10*fade);
                if(action==MotionKind.Slide || action==MotionKind.Bump)
                    hips.localRotation*=Quaternion.Euler((action==MotionKind.Slide?-53:-16)*fade,0,flank*16*fade);
            }
            for(int f=0;f<2;f++)
            {
                int arm=9+3*f;
                float sign=f==0?-1:1;
                bones[arm].localRotation*=Quaternion.Euler(-keeper*26,0,sign*(keeper*14+prep*18));
                float spread=liftWeight*52+compress*20+(heading || action==MotionKind.Chest?24*fade:0);
                bones[arm].localRotation*=Quaternion.Euler(-liftWeight*26,0,sign*spread);
                bones[arm+1].localRotation*=Quaternion.Euler(-liftWeight*32,0,0);
                bool indirect=id==22 && match.IndirectSignal && f==1 && match.CardTime<=0;
                if(indirect || (action==MotionKind.Card && f==1) || action==MotionKind.Advantage)
                {
                    float raise=indirect?1:Mathf.SmoothStep(0,1,t*7)*(1-Mathf.SmoothStep(0,1,(t-.83f)*6));
                    bones[arm].localRotation=Quaternion.Slerp(bones[arm].localRotation,
                        Quaternion.Euler(indirect || action==MotionKind.Card?-165:-87,0,sign*14),raise);
                    bones[arm+1].localRotation=Quaternion.Slerp(bones[arm+1].localRotation,Quaternion.identity,raise);
                }
                if(signal>0 && f==1)
                {
                    float angle=match.Boundary==BoundaryKind.Corner?-54:
                        match.Boundary==BoundaryKind.ThrowIn?-114:-90;
                    bones[arm].localRotation=Quaternion.Slerp(bones[arm].localRotation,Quaternion.Euler(angle,0,12),signal);
                    bones[arm+1].localRotation=Quaternion.Slerp(bones[arm+1].localRotation,Quaternion.identity,signal);
                }
                if(action==MotionKind.ThrowIn && fade>0)
                    bones[arm].localRotation=Quaternion.Slerp(bones[arm].localRotation,Quaternion.Euler(-120+66*t,0,0),fade);
                if(action==MotionKind.Fall) bones[arm].localRotation*=Quaternion.Euler(-85*fade,0,sign*28*fade);
                if(action==MotionKind.Celebrate || action==MotionKind.Miss)
                {
                    float lift=action==MotionKind.Celebrate
                        ? Mathf.SmoothStep(0,1,t/.14f)*(1-Mathf.SmoothStep(0,1,(t-.80f)/.20f))*(.88f+.12f*Mathf.Sin(age*7+f))
                        : Mathf.Sin(Mathf.PI*Mathf.Pow(t,.72f));
                    bones[arm].localRotation*=Quaternion.Euler(-26*lift,0,sign*(action==MotionKind.Celebrate?139:100)*lift);
                    bones[arm+1].localRotation*=Quaternion.Euler(-(action==MotionKind.Miss?92:25)*lift,0,0);
                }
                else if(Kick(action) || action==MotionKind.Block)
                    bones[arm].localRotation*=Quaternion.Euler(-sign*flank*18*fade,0,sign*35*fade);
            }
            if(blendAge<.075f && !heading && action!=MotionKind.Chest)
                for(int i=0;i<bones.Length;i++) bones[i].localRotation=Quaternion.Slerp(outgoing[i],bones[i].localRotation,.35f+.65f*blendAge/.075f);
            if(reaching || (save && fade>0 && !feet) || (p.Slot==0 && liftWeight>0))
                for(int f=0;f<2;f++)
                {
                    int arm=9+3*f;
                    var side=Root.right*(f==0?-1:1);
                    Vector3 reach;
                    float weight;
                    if(reaching)
                    {
                        var hand=f==0?gloves.Left:gloves.Right;
                        reach=position+new Vector3(hand.X,hand.Z,hand.Y);
                        weight=1;
                    }
                    else
                    {
                        bool rising=(!save || fade<=0) && liftWeight>0;
                        reach=(rising?ball:contact)+side*.12f;
                        weight=rising?liftWeight:fade;
                        if(action==MotionKind.Punch && !rising) reach+=Root.forward*(.25f*Mathf.Clamp01(t*4));
                        if(action==MotionKind.Catch && !rising)
                            reach=match.Owner==id?ball+side*.13f:chest.position+Root.forward*.21f+side*.13f;
                        if(gloves.Technique==KeeperSave.Tip && f!=activeFoot) weight=0;
                    }
                    Solve(bones[arm],bones[arm+1],bones[arm+2],Vector3.Lerp(bones[arm+2].position,reach,weight),-Root.forward+side);
                }
            if(taker && match.ReachWeight>0)
                for(int f=0;f<2;f++)
                {
                    int arm=9+3*f;
                    var side=Root.right*(f==0?-1:1);
                    var reach=Vector3.Lerp(bones[arm+2].position,ball+side*.17f,match.ReachWeight);
                    Solve(bones[arm],bones[arm+1],bones[arm+2],reach,side-Root.forward);
                }
            if(!close && distance>3000) return;
            for(int f=0;f<2;f++)
            {
                int thigh=3+3*f;
                if(jump.Height>0)
                {
                    supporting[f]=false;
                    plant[f]=liftOff[f]=Ground(bones[thigh+2].position);
                    float knee=(f==activeFoot?55:32)*liftWeight;
                    bones[thigh].localRotation=Quaternion.Euler(-knee,0,0);
                    bones[thigh+1].localRotation=Quaternion.Euler(knee*1.44f,0,0);
                }
                else Foot(f,v,speed,flank,fade,t,reset,gloves.Spread,feet);
                if(action==MotionKind.Thigh && f==activeFoot && fade>0)
                {
                    bones[thigh].localRotation=Quaternion.Slerp(bones[thigh].localRotation,Quaternion.Euler(-76,0,0),fade);
                    bones[thigh+1].localRotation=Quaternion.Slerp(bones[thigh+1].localRotation,Quaternion.Euler(82,0,0),fade);
                }
            }
        }

        static Vector3 Ground(Vector3 p) { p.y=.105f; return p; }

        void Foot(int f,Vector3 v,float speed,float flank,float fade,float t,bool reset,float spread,bool feet)
        {
            int hip=3+3*f;
            float cycle=Mathf.Repeat(phase+f*.5f,1);
            float duty=StrideMath.Duty(speed);
            var stance=Ground(Root.TransformPoint(new Vector3(f==0?-.16f:.16f,.015f)));
            bool onGround=cycle<duty || speed<.25f;
            Vector3 lead=v.normalized*StrideMath.Lead(speed);
            if(reset || (onGround && !supporting[f])) plant[f]=stance+lead;
            if(!onGround && supporting[f]) liftOff[f]=plant[f];
            supporting[f]=onGround;
            Vector3 target=plant[f];
            if(!onGround)
            {
                float swing=(cycle-duty)/(1-duty);
                target=Vector3.Lerp(liftOff[f],stance+lead,Mathf.SmoothStep(0,1,swing));
                target.y+=Mathf.Sin(swing*Mathf.PI)*Mathf.Lerp(.06f,.28f,speed/9.5f);
            }
            if(speed<.25f && (plant[f]-stance).sqrMagnitude>.055f)
                target=plant[f]=Vector3.MoveTowards(plant[f],stance,.065f);
            if(spread>0)
                target=Vector3.Lerp(target,stance+Root.right*(f==0?-.29f:.29f),spread);
            if(feet && action==MotionKind.Parry && f==activeFoot && fade>0)
                target=Vector3.Lerp(target,Ground(contact-Root.forward*.26f),fade);
            else if(meetingWeight>0 && f==meetingFoot)
            {
                var reach=meetingBall-Root.forward*.33f;
                reach.y=Mathf.Clamp(reach.y-.08f,.105f,.82f);
                target+=Vector3.ClampMagnitude(reach-target,.62f)*meetingWeight;
            }
            else if(prep>0 && f==activeFoot) target+=(-Root.forward*.28f+Vector3.up*.16f)*prep;
            bool reaching=Kick(action)||action==MotionKind.Receive||action==MotionKind.Intercept||
                action==MotionKind.Tackle||action==MotionKind.Slide||action==MotionKind.Block||action==MotionKind.Touch;
            if(reaching && fade>0)
            {
                if(f!=activeFoot) target=Vector3.Lerp(target,supportAtImpact,fade);
                else
                {
                    // Ankle is behind the toe; the toe meets the near surface of the ball.
                    var toward=contact-Root.position; toward.y=0; toward=toward.normalized;
                    Vector3 impact=contact-toward*.39f;
                    impact.y=Mathf.Max(.105f,contact.y-.085f);
                    float follow=Mathf.Sin(Mathf.Min(1,t*2)*Mathf.PI*.5f);
                    if(Kick(action))
                    {
                        float height=action==MotionKind.Low || action==MotionKind.LowCross?.09f:
                            action==MotionKind.DrivenPass?.14f:action==MotionKind.PowerShot?.60f:
                            action==MotionKind.LoftThrough?.43f:action==MotionKind.Chip?.37f:
                            action==MotionKind.Cross || action==MotionKind.Loft?.34f:Strike(action)?.49f:.20f;
                        impact+=(Root.position-impactOrigin)*follow;
                        impact+=(toward*.27f+Vector3.up*height)*follow;
                    }
                    else if(action==MotionKind.Receive || action==MotionKind.Intercept)
                        impact+=Vector3.ClampMagnitude(ballContact-toward*.32f-impact,.50f)*(follow*.70f)-toward*.12f*follow;
                    bool tackle=action==MotionKind.Tackle || action==MotionKind.Slide;
                    if(tackle)
                    {
                        // The simulation supplies the boot centre during extension, then the ball at impact.
                        impact=contact-toward*(bootInMotion?.15f:.33f);
                        impact.y=.11f;
                    }
                    target=Vector3.Lerp(target,impact,tackle?1-Mathf.SmoothStep(0,1,(t-.6f)/.4f):fade);
                }
            }
            Solve(bones[hip],bones[hip+1],bones[hip+2],target,Root.forward+Root.right*(f==0?-.13f:.13f));
            float open=(action==MotionKind.Inside || action==MotionKind.Pass || action==MotionKind.FirstPass)?38:
                action==MotionKind.Cross || action==MotionKind.LowCross?25:action==MotionKind.Through?12:0;
            bones[hip+2].rotation=Root.rotation*Quaternion.Euler(-8*Mathf.Sin(cycle*Mathf.PI*2)*Mathf.Clamp01(speed/4),
                f==activeFoot?flank*open*fade:0,0);
        }

        // Two-link analytic IK, shared by knees and elbows. Preserve lengths at unreachable targets.
        internal static void Solve(Transform upper,Transform lower,Transform end,Vector3 target,Vector3 pole)
        {
            Vector3 delta=target-upper.position;
            float a=lower.localPosition.magnitude,b=end.localPosition.magnitude;
            if(delta.sqrMagnitude<.000001f) return;
            Vector3 axis=delta.normalized;
            StrideMath.Knee(a,b,delta.magnitude,out float d,out float along,out float radius);
            Vector3 bend=Vector3.ProjectOnPlane(pole,axis);
            if(bend.sqrMagnitude<.00001f) bend=Vector3.ProjectOnPlane(Vector3.up,axis);
            Vector3 elbow=upper.position+along*axis+radius*bend.normalized;
            upper.rotation=Quaternion.FromToRotation(lower.position-upper.position,elbow-upper.position)*upper.rotation;
            lower.rotation=Quaternion.FromToRotation(end.position-lower.position,upper.position+d*axis-lower.position)*lower.rotation;
        }

        public void Dispose() { if(graph.IsValid()) graph.Destroy(); }
    }
}
