using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace Footera
{
    internal sealed class MatchControls
    {
        int stickFinger = -1, shotFinger = -1, sprintFinger = -1, protectFinger = -1;
        int contactFinger=-1;
        V2 contact;
        Rect contactArea;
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
            contactArea=new Rect(w-254,h-199,84,84);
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
            bool aiming=model.TakingKick && model.Attacking && model.Kick!=RestartType.Penalty;
            if(!aiming) { contact=V2.Zero; contactFinger=-1; }
            var cmd = new Commands {
                Pass=Input.GetKeyDown(KeyCode.Space),
                Tackle=Input.GetKeyDown(KeyCode.K),
                Switch=Input.GetKeyDown(KeyCode.Tab),
                Sprint=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift),
                Protect=Input.GetKey(KeyCode.L)
            };
            bool possession=(model.Attacking || model.AerialChance) && model.State==Phase.Playing &&
                (!model.TakingKick || (model.Ready && !model.RunningUp));
            cmd.Through=Input.GetKeyDown(KeyCode.E);
            cmd.Lob=Input.GetKeyDown(KeyCode.R);
            cmd.Pressure=Input.GetKey(KeyCode.K) || (!possession && cmd.Protect);
            if(Input.GetKeyDown(KeyCode.J)||Input.GetKeyDown(KeyCode.I))
            {
                if(possession) { cmd.Charge=true; keyboardCharge=true; chargeStart=Time.unscaledTime; lowCharge=Input.GetKeyDown(KeyCode.I); }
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
                    else if(aiming && contactArea.Contains(point)) contactFinger=touch.fingerId;
                    else if(pad.Contains(point) && stickFinger<0) stickFinger=touch.fingerId;
                    else if(pass.Contains(point)) { if(possession) cmd.Pass=true; else protectFinger=touch.fingerId; }
                    else if(action.Contains(point) && (!model.TakingKick || model.Ready))
                    {
                        if(possession && shotFinger<0) { cmd.Charge=true; shotFinger=touch.fingerId; chargeStart=Time.unscaledTime; }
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
                if(touch.fingerId==contactFinger)
                {
                    SetContact(point);
                    if(ended) contactFinger=-1;
                }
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
            if(aiming && !Application.isMobilePlatform && Input.GetMouseButton(0))
            {
                var mouse=Input.mousePosition;
                var point=new Vector2(mouse.x-safe.x,Screen.height-mouse.y-safe.y)/scale;
                if(contactArea.Contains(point)) SetContact(point);
            }
            cmd.Contact=contact;
            if(!model.TakingKick && model.OnWing && cmd.Through && cmd.Protect)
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

        void SetContact(Vector2 point)
        {
            var offset=(point-contactArea.center)/42;
            contact=MatchModel.Limit(new V2(offset.x,-offset.y),1);
        }

        float Power() => Mathf.Clamp(.22f+(Time.unscaledTime-chargeStart)*.95f,.22f,1f);

        static bool Held(KeyCode a,KeyCode b) => Input.GetKey(a)||Input.GetKey(b);

        public void Draw(MatchModel m,Camera camera)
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
            if(m.CardTime>0)
            {
                bool caution=m.DisplayCard==Sanction.Yellow;
                Panel(new Rect(14,55,21,30),"",caution?Color.yellow:Color.red,12);
                Panel(new Rect(37,55,147,30),m.Booked<11?(caution?"Azul · Amarelo":"Azul · Expulsão"):
                    (caution?"Coral · Amarelo":"Coral · Expulsão"),navy,14);
            }
            if(m.Advantage) Panel(new Rect(w/2-65,16,130,32),"Vantagem",navy,16);
            if(m.TakingKick)
            {
                Panel(new Rect(w/2-108,12,216,30),m.Ready?m.Notice:"Organizando cobrança",navy,15);
                if(m.Attacking && m.Ready && !m.RunningUp) DrawAim(m,camera,navy);
            }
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
                bool penalty=m.Kick==RestartType.Penalty;
                bool free=m.TakingKick && !penalty;
                if(!penalty && (!free || attack)) Panel(pass,corner?"Curto":attack?"Passe":"Pressão",navy,15,true);
                if(!m.DefendingPenalty && (!free || attack || m.WallCount>0))
                    Panel(action,corner?"Cruzar":attack?"Chute":free?"Pular":sprintFinger>=0?"Carrinho":"Desarme",navy,16,true);
                string contextual=corner || (m.OnWing && protectFinger>=0)?"Rasteiro":
                    m.OnWing && sprintFinger>=0?"Cruzar":"Enfiada";
                if(!penalty && (!free || attack)) Panel(swap,free?"Cruzar":attack?contextual:"Trocar",navy,13,true);
                if(!m.TakingKick)
                {
                    Panel(sprint,"Correr",sprintFinger>=0?new Color(.15f,.45f,.65f):navy,14,true);
                    if(m.Attacking) Panel(protect,"Proteger",protectFinger>=0?new Color(.15f,.45f,.65f):navy,12,true);
                }
                if(m.TakingKick && attack && m.Ready && !m.RunningUp)
                    Panel(new Rect(w/2-136,47,272,23),penalty?"Aperte Chute com o círculo pequeno":"Arraste o ponto vermelho para dar efeito",navy,12);
                if(m.DefendingPenalty) Panel(new Rect(18,h-190,142,32),"Lado do mergulho",navy,14);
            }
            else Panel(new Rect(w/2-284,h-35,568,28),
                m.DefendingPenalty?"A/D para escolher o mergulho · Centro para ficar":
                m.Kick==RestartType.Penalty?"WASD mirar · Segure J com o círculo pequeno e solte para chutar":
                m.TakingKick && !m.Attacking?"K para saltar com a barreira":
                m.TakingKick?"WASD mirar · Mouse na bola para efeito · J chute · Espaço passe · R cruzar":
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

        void DrawAim(MatchModel m,Camera camera,Color navy)
        {
            if(m.Kick==RestartType.Penalty)
            {
                var ball=camera.WorldToScreenPoint(new Vector3(m.KickSpot.X,m.Height,m.KickSpot.Y));
                var center=new Vector2(ball.x-safe.x,Screen.height-ball.y-safe.y)/scale;
                float radius=12+29*m.Precision;
                var color=Color.Lerp(Color.green,Color.red,m.Precision);
                for(int i=0;i<36;i++)
                {
                    float a=i*Mathf.PI/18;
                    Panel(new Rect(center.x+radius*Mathf.Cos(a)-2,center.y+radius*Mathf.Sin(a)-2,4,4),"",color,10,true);
                }
                var aim=camera.WorldToScreenPoint(new Vector3(MatchModel.HalfLength,1.1f+1.14f*m.SetAim.Y,-3.45f*m.SetAim.X));
                Panel(new Rect((aim.x-safe.x)/scale-5,(Screen.height-aim.y-safe.y)/scale-5,10,10),"",Color.white,10,true);
                return;
            }
            Panel(contactArea,"",new Color(.94f,.95f,.96f,.86f),10,true);
            var c=contactArea.center;
            Panel(new Rect(c.x-36,c.y-1,72,2),"",navy,10);
            Panel(new Rect(c.x-1,c.y-36,2,72),"",navy,10);
            Panel(new Rect(c.x+contact.X*38-6,c.y-contact.Y*38-6,12,12),"",Color.red,10,true);
            for(int i=1;i<=12;i++)
            {
                var point=m.Preview(i*.032f,m.ShotPowerPreview>0?m.ShotPowerPreview:.66f);
                var screen=camera.WorldToScreenPoint(new Vector3(point.X,point.Y,point.Z));
                if(screen.z<=0) continue;
                Panel(new Rect((screen.x-safe.x)/scale-2,(Screen.height-screen.y-safe.y)/scale-2,5,5),"",Color.yellow,10,true);
            }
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
