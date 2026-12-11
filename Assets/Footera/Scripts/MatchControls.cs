using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace Footera
{
    internal sealed class MatchControls
    {
        int stickFinger = -1;
        Vector2 stick;
        Rect safe;
        float scale;
        Rect pad, pass, action, swap, again;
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
            again=new Rect(w/2-90,h/2+14,180,48);
        }

        public Commands Read(MatchModel model, out bool replay)
        {
            Layout();
            replay = Input.GetKeyDown(KeyCode.Return);
            var cmd = new Commands {
                Pass=Input.GetKeyDown(KeyCode.Space),
                Shoot=Input.GetKeyDown(KeyCode.J), Tackle=Input.GetKeyDown(KeyCode.K),
                Switch=Input.GetKeyDown(KeyCode.Tab)
            };
            float x=(Held(KeyCode.D,KeyCode.RightArrow)?1:0)-(Held(KeyCode.A,KeyCode.LeftArrow)?1:0);
            float y=(Held(KeyCode.W,KeyCode.UpArrow)?1:0)-(Held(KeyCode.S,KeyCode.DownArrow)?1:0);
            bool tracking=false;
            for(int i=0;i<Input.touchCount;i++)
            {
                var touch=Input.GetTouch(i);
                var point=new Vector2(touch.position.x-safe.x, Screen.height-touch.position.y-safe.y)/scale;
                if(touch.phase==TouchPhase.Began)
                {
                    if(model.State==Phase.Finished && again.Contains(point)) replay=true;
                    else if(pad.Contains(point) && stickFinger<0) stickFinger=touch.fingerId;
                    else if(pass.Contains(point)) cmd.Pass=true;
                    else if(action.Contains(point))
                    {
                        if(model.Owner==model.Selected) cmd.Shoot=true;
                        else cmd.Tackle=true;
                    }
                    else if(swap.Contains(point)) cmd.Switch=true;
                }
                if(touch.fingerId!=stickFinger || touch.phase==TouchPhase.Ended || touch.phase==TouchPhase.Canceled) continue;
                tracking=true;
                stick=Vector2.ClampMagnitude((point-pad.center)/(pad.width*.36f),1);
                x=stick.x; y=-stick.y;
            }
            if(!tracking) { stickFinger=-1; stick=Vector2.zero; }
            cmd.Move=MatchModel.Limit(new V2(x,y),1);
            return cmd;
        }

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
            else if(Application.isMobilePlatform)
            {
                Panel(pad,"",new Color(.04f,.08f,.10f,.46f),15,true);
                var center=pad.center+stick*pad.width*.36f;
                Panel(new Rect(center.x-25,center.y-25,50,50),"",new Color(1,1,1,.48f),15,true);
                Panel(pass,"Passe",navy,16,true);
                Panel(action,m.Owner==m.Selected?"Chute":"Desarme",navy,16,true);
                Panel(swap,"Trocar",navy,15,true);
            }
            else Panel(new Rect(w/2-284,h-35,568,28),
                "WASD / setas   ·   Espaço  passe   ·   J  chute   ·   K  desarme   ·   Tab  troca",navy,14);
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
