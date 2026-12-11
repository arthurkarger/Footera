using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace Footera
{
    internal sealed class MatchControls
    {
        int stickFinger = -1, shotFinger = -1, sprintFinger = -1, protectFinger = -1;
        float chargeStart;
        bool keyboardCharge, lowCharge;
        Vector2 stick;
        Rect safe;
        float scale;
        Rect pad, pass, action, swap, again, sprint, protect;
        GUIStyle label;
        Texture2D disc;
        string clock = "00:00", score = "";
        int previousSecond = -1, previousScore = -1;

        void Layout()
        {
            var screen = Screen.safeArea;
            safe = new Rect(screen.x, Screen.height-screen.yMax, screen.width, screen.height);
            scale = Mathf.Max(.1f,Mathf.Min(safe.width/860f,safe.height/440f));
            float w=safe.width/scale, h=safe.height/scale;
            pad=new Rect(18,h-152,136,136);
            pass=new Rect(w-180,h-94,76,76);
            action=new Rect(w-88,h-131,80,80);
            swap=new Rect(w-177,h-173,66,66);
            sprint=new Rect(w-86,h-222,68,68);
            protect=new Rect(w-258,h-103,64,64);
            again=new Rect(w/2-90,h/2+14,180,48);
        }

        public Commands Read(MatchModel model, out bool replay)
        {
            Layout();
            replay = Input.GetKeyDown(KeyCode.Return);
            if(model.State==Phase.Celebrating)
            {
                keyboardCharge=false;
                stickFinger=shotFinger=sprintFinger=protectFinger=-1;
                stick=Vector2.zero;
                model.ShotPowerPreview=0;
                return new Commands();
            }
            var cmd = new Commands {
                Pass=Input.GetKeyDown(KeyCode.Space),
                Tackle=Input.GetKeyDown(KeyCode.K),
                Switch=Input.GetKeyDown(KeyCode.Tab),
                Sprint=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift),
                Protect=Input.GetKey(KeyCode.L)
            };
            bool possession=(model.Attacking || model.AerialChance) && model.State==Phase.Playing;
            cmd.Through=Input.GetKeyDown(KeyCode.E);
            cmd.Lob=Input.GetKeyDown(KeyCode.R);
            cmd.Pressure=Input.GetKey(KeyCode.K);
            if(Input.GetKeyDown(KeyCode.J)||Input.GetKeyDown(KeyCode.I))
            {
                if(possession) { keyboardCharge=true; chargeStart=Time.unscaledTime; lowCharge=Input.GetKeyDown(KeyCode.I); }
                else cmd.Tackle=true;
            }
            if(keyboardCharge && !possession) keyboardCharge=false;
            if(keyboardCharge && (Input.GetKeyUp(KeyCode.J)||Input.GetKeyUp(KeyCode.I)))
            {
                cmd.Shoot=true; cmd.ShotPower=Power(); cmd.LowShot=lowCharge; cmd.Finesse=cmd.Protect; cmd.Chip=Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl); keyboardCharge=false;
            }
            float x=(Held(KeyCode.D,KeyCode.RightArrow)?1:0)-(Held(KeyCode.A,KeyCode.LeftArrow)?1:0);
            float y=(Held(KeyCode.W,KeyCode.UpArrow)?1:0)-(Held(KeyCode.S,KeyCode.DownArrow)?1:0);
            if(!Application.isMobilePlatform && x==0 && y==0)
            {
                x=Input.GetAxisRaw("Horizontal");
                y=Input.GetAxisRaw("Vertical");
            }
            bool tracking=false;
            for(int i=0;i<Input.touchCount;i++)
            {
                var touch=Input.GetTouch(i);
                var point=new Vector2(touch.position.x-safe.x, Screen.height-touch.position.y-safe.y)/scale;
                if(touch.phase==TouchPhase.Began)
                {
                    if(model.State==Phase.Finished && again.Contains(point)) replay=true;
                    else if(pad.Contains(point) && stickFinger<0) stickFinger=touch.fingerId;
                    else if(pass.Contains(point)) { if(possession) cmd.Pass=true; else protectFinger=touch.fingerId; }
                    else if(action.Contains(point))
                    {
                        if(possession && shotFinger<0) { shotFinger=touch.fingerId; chargeStart=Time.unscaledTime; }
                        else if(!possession) cmd.Tackle=true;
                    }
                    else if(sprint.Contains(point)) sprintFinger=touch.fingerId;
                    else if(protect.Contains(point) && possession) protectFinger=touch.fingerId;
                    else if(swap.Contains(point))
                    {
                        if(!possession) cmd.Switch=true;
                        else if(sprintFinger>=0 && !model.CornerReady) cmd.Lob=true;
                        else cmd.Through=true;
                    }
                }
                bool ended=touch.phase==TouchPhase.Ended || touch.phase==TouchPhase.Canceled;
                if(touch.fingerId==shotFinger && ended)
                {
                    if(possession && touch.phase==TouchPhase.Ended)
                    {
                        cmd.Shoot=true; cmd.ShotPower=Power();
                        cmd.LowShot=point.y-action.center.y>30;
                        cmd.Chip=point.y-action.center.y < -68;
                        cmd.Finesse=!cmd.Chip && point.y-action.center.y < -30;
                    }
                    shotFinger=-1;
                }
                if(touch.fingerId==sprintFinger && ended) sprintFinger=-1;
                if(touch.fingerId==protectFinger && ended) protectFinger=-1;
                if(touch.fingerId!=stickFinger || touch.phase==TouchPhase.Ended || touch.phase==TouchPhase.Canceled) continue;
                tracking=true;
                stick=Vector2.ClampMagnitude((point-pad.center)/(pad.width*.36f),1);
                x=stick.x; y=-stick.y;
            }
            if(!tracking) { stickFinger=-1; stick=Vector2.zero; }
            if(!possession) shotFinger=-1;
            if(Input.touchCount==0) { shotFinger=sprintFinger=protectFinger=-1; }
            cmd.Sprint |= sprintFinger>=0;
            cmd.Protect |= protectFinger>=0 && possession;
            cmd.Pressure |= protectFinger>=0 && !possession;
            if(model.OnWing && cmd.Through && cmd.Protect)
            {
                cmd.Through=false;
                cmd.Lob=true;
            }
            // R or sprint + through from a wing. Protect drives it low, a chip modifier adds loft.
            if(cmd.Lob && (model.OnWing || model.CornerReady))
            {
                cmd.LowShot=cmd.Protect;
                cmd.Chip=!cmd.LowShot && (Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl));
            }
            var raw=MatchModel.Limit(new V2(x,y),1);
            float magnitude=raw.Length();
            cmd.Move=magnitude<=.12f?V2.Zero:raw*((magnitude-.12f)/(.88f*magnitude));
            if(!tracking && (Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt)))
                cmd.Move*=.43f;
            model.ShotPowerPreview=(keyboardCharge||shotFinger>=0)?Power():0;
            return cmd;
        }

        float Power() => Mathf.Clamp(.22f+(Time.unscaledTime-chargeStart)*.95f,.22f,1f);

        static bool Held(KeyCode a,KeyCode b) => Input.GetKey(a)||Input.GetKey(b);

        public void Draw(MatchModel m)
        {
            if(Event.current.type!=EventType.Repaint) return;
            Layout();
            if(label==null)
            {
                label=new GUIStyle(GUI.skin.label) {alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
                label.normal.textColor=Color.white;
                disc=new Texture2D(64,64,TextureFormat.RGBA32,false);
                var pixels=new Color32[64*64];
                for(int y=0;y<64;y++) for(int x=0;x<64;x++)
                {
                    float distance=Vector2.Distance(new Vector2(x,y),new Vector2(31.5f,31.5f));
                    pixels[y*64+x]=new Color(1,1,1,Mathf.Clamp01(31.5f-distance));
                }
                disc.SetPixels32(pixels); disc.Apply(false,true);
                disc.wrapMode=TextureWrapMode.Clamp;
            }
            var previous=GUI.matrix;
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.x,safe.y,0),Quaternion.identity,new Vector3(scale,scale,1));
            float w=safe.width/scale,h=safe.height/scale;
            var navy=new Color(.035f,.085f,.12f,.91f);
            int elapsed=Mathf.FloorToInt((MatchModel.Duration-m.Remaining)*5400f/MatchModel.Duration);
            if(elapsed!=previousSecond)
            {
                clock=(elapsed/60).ToString("00")+":"+(elapsed%60).ToString("00");
                previousSecond=elapsed;
            }
            int signature=m.Goals[0]*1000+m.Goals[1];
            if(signature!=previousScore) { score=m.Goals[0]+"  –  "+m.Goals[1]; previousScore=signature; }
            Panel(new Rect(12,12,58,34),"AZU",new Color(.09f,.31f,.68f),15);
            Panel(new Rect(70,12,72,34),score,navy,18);
            Panel(new Rect(142,12,58,34),"COR",new Color(.72f,.20f,.14f),15);
            Panel(new Rect(200,12,74,34),clock,navy,16);
            if(m.State!=Phase.Playing)
                Panel(new Rect(w/2-115,m.State==Phase.Finished?h/2-44:18,230,40),m.Notice,navy,20);
            if(m.State==Phase.Finished)
                Panel(again,Application.isMobilePlatform?"Jogar novamente":"Enter · Nova partida",navy,17);
            else if(m.State==Phase.Celebrating) { /* Hide match controls during the cutscene. */ }
            else if(Application.isMobilePlatform)
            {
                Panel(pad,"",new Color(.04f,.08f,.10f,.46f),15,true);
                var center=pad.center+stick*pad.width*.36f;
                Panel(new Rect(center.x-25,center.y-25,50,50),"",new Color(1,1,1,.48f),15,true);
                bool attack=m.Attacking || m.AerialChance;
                bool corner=m.CornerReady && attack;
                Panel(pass,corner?"Curto":attack?"Passe":"Pressão",navy,15,true);
                Panel(action,corner?"Cruzar":attack?"Chute":"Desarme",navy,16,true);
                string contextual=corner || (m.OnWing && protectFinger>=0)?"Rasteiro":
                    m.OnWing && sprintFinger>=0?"Cruzar":"Enfiada";
                Panel(swap,attack?contextual:"Trocar",navy,13,true);
                Panel(sprint,"Correr",sprintFinger>=0?new Color(.15f,.45f,.65f):navy,14,true);
                if(m.Attacking) Panel(protect,"Proteger",protectFinger>=0?new Color(.15f,.45f,.65f):navy,12,true);
            }
            else Panel(new Rect(w/2-284,h-35,568,28),
                m.CornerReady && m.Attacking?"WASD mirar · Espaço curto · J segure e solte para cruzar · I rasteiro · Ctrl + J alto":
                m.OnWing && m.Attacking?"R cruzar · L + R rasteiro · Ctrl + R alto · Espaço passe · J chute":
                "WASD · Espaço passe · E enfiada · J chute · I rasteiro · K pressão · Shift correr · L proteger · Tab troca",navy,11);
            if(m.ShotPowerPreview>0)
            {
                Panel(new Rect(w/2-66,h-67,132,13),"",navy,12);
                Panel(new Rect(w/2-63,h-64,126*m.ShotPowerPreview,7),"",Color.Lerp(new Color(.25f,.8f,.35f),new Color(1,.35f,.12f),m.ShotPowerPreview),12);
            }
            GUI.matrix=previous;
        }

        void Panel(Rect r,string text,Color color,int size,bool round=false)
        {
            GUI.color=color;
            GUI.DrawTexture(r,round?disc:Texture2D.whiteTexture);
            GUI.color=Color.white;
            if(text.Length==0) return;
            label.fontSize=size;
            GUI.Label(r,text,label);
        }

        public void Dispose() { if(disc!=null) Object.Destroy(disc); }
    }
}
