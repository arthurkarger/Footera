using UnityEngine;
using static Footera.GlassUI;

namespace Footera
{
    internal sealed partial class MainMenu
    {
        enum Symbol { Previous, Next, Uniform, Swap, League, Controller, Play, Check }
        readonly Texture2D badges=Resources.Load<Texture2D>("Menu/Clubs");
        readonly Texture2D symbols=Resources.Load<Texture2D>("Menu/ClubIcons");
        readonly Texture2D[] previews=new Texture2D[2];
        readonly Color32[] pixels=new Color32[Size*Size];
        const int Size=192;
        readonly int[] clubId=new int[2], shown={-1,-1};
        readonly bool[] away=new bool[2], inspecting=new bool[2];
        readonly float[] changed=new float[2];
        readonly Strip[] strips=new Strip[4];
        static readonly string[] presets={"Titular","Reserva","Goleiro"};

        internal Club ClubAt(int side) => Clubs.At(clubId[side]);
        internal string Team(int side) => ClubAt(side).Name;
        internal Strip Uniform(int index) => strips[index];
        internal static Color RGB(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        internal Color Board(int side) => Color.Lerp(Ink,RGB(strips[side].Shirt),.48f);

        void LoadClubs()
        {
            for(int i=0;i<2;i++)
            {
                int id=Clubs.Find(PlayerPrefs.GetString("Footera.Side."+i,i==0?"FLA":"RMA"));
                clubId[i]=id<0?i:id;
                away[i]=PlayerPrefs.GetInt("Footera.Away."+i,0)==1;
            }
            Dress();
        }

        void SaveClubs()
        {
            for(int i=0;i<2;i++)
            {
                PlayerPrefs.SetString("Footera.Side."+i,ClubAt(i).Code);
                PlayerPrefs.SetInt("Footera.Away."+i,away[i]?1:0);
            }
            // Keep existing shirt numbers, names and captain on the first
            // club chosen after the old two-colour menu. Leave old saves intact.
            if(PlayerPrefs.GetString("Footera.LegacyClub","")=="")
            {
                string old="Footera.Kit."+PlayerPrefs.GetInt("Footera.Menu.Kit",0)+".";
                string key=SquadKey;
                PlayerPrefs.SetInt(key+"Captain",PlayerPrefs.GetInt(old+"Captain",2));
                for(int i=0;i<11;i++)
                {
                    PlayerPrefs.SetInt(key+"Number"+i,PlayerPrefs.GetInt(old+"Number"+i,i+1));
                    PlayerPrefs.SetString(key+"Player"+i,PlayerPrefs.GetString(old+"Player"+i,""));
                }
                PlayerPrefs.SetString("Footera.LegacyClub",ClubAt(0).Code);
            }
            PlayerPrefs.Save();
            LoadSquad();
        }

        // Compare large visible panels, including black/white stripes. A player
        // can override the suggested pairing even for a same-club match.
        static int Contrast(int a,int b)
        {
            int r=(a>>16)-(b>>16),g=((a>>8)&255)-((b>>8)&255),b0=(a&255)-(b&255);
            return 3*r*r+5*g*g+2*b0*b0;
        }

        static int Secondary(Strip u) => u.Pattern==Pattern.Stripes || u.Pattern==Pattern.Hoops ||
            u.Pattern==Pattern.Tricolour?u.Accent:u.Shirt;
        static int Contrast(Strip a,Strip b)
        {
            int direct=Contrast(a.Shirt,b.Shirt)+Contrast(Secondary(a),Secondary(b));
            int reverse=Contrast(a.Shirt,Secondary(b))+Contrast(Secondary(a),b.Shirt);
            return System.Math.Min(direct,reverse)+Contrast(a.Shorts,b.Shorts)/4;
        }

        static readonly int[] spare={0xFF8D26,0x24CEDB,0xDD50AF,0xCBEF36,0x603CA8};
        void Dress()
        {
            for(int i=0;i<2;i++) strips[i]=away[i]?ClubAt(i).Away:ClubAt(i).Home;
            for(int i=0;i<2;i++)
            {
                var keeper=ClubAt(i).Keeper;
                int best=-1;
                for(int n=-1;n<spare.Length;n++)
                {
                    var kit=n<0?keeper:new Strip(spare[n],0x151820,spare[n],spare[n]);
                    int score=System.Math.Min(Contrast(kit,strips[0]),Contrast(kit,strips[1]));
                    if(i==1) score=System.Math.Min(score,Contrast(kit,strips[2]));
                    if(score>best) {best=score;strips[2+i]=kit;}
                    if(n<0 && best>95000) break;
                }
            }
        }

        void Change(int side,int step,bool league)
        {
            clubId[side]=Clubs.Cycle(clubId[side],step,league);
            inspecting[side]=away[side]=false;
            changed[side]=Time.unscaledTime;
            Dress();
            if(Contrast(strips[0],strips[1])<110000 &&
                Contrast(ClubAt(side).Away,strips[1-side])>Contrast(strips[0],strips[1]))
            {
                away[side]=true;
                Dress();
            }
        }

        void Badge(int side,float x,float y,float size)
        {
            if(Event.current.type!=EventType.Repaint || !badges) return;
            int n=ClubAt(side).Badge;
            float row=badges.width/(5f*badges.height);
            GUI.DrawTextureWithTexCoords(new Rect(x-size/2,y-size/2,size,size),badges,
                new Rect(n%5*.2f,1-(n/5+1)*row,.2f,row));
        }

        void SymbolAt(Symbol icon,float x,float y,float size,Color color)
        {
            if(Event.current.type!=EventType.Repaint || !symbols) return;
            int n=(int)icon;
            var old=GUI.color;
            GUI.color=old*color;
            GUI.DrawTextureWithTexCoords(new Rect(x-size/2,y-size/2,size,size),symbols,
                new Rect(n%4*.25f,.5f-n/4*.5f,.25f,.5f));
            GUI.color=old;
        }

        bool Arrow(float x,float y,Symbol symbol)
        {
            var rect=new Rect(x-32,y-31,64,62);
            bool hit=ui.Hit(rect,out float hover);
            Box(rect,new Color(1,1,1,.035f+hover*.13f),14);
            Box(rect,new Color(1,1,1,.09f+hover*.38f),14,1);
            SymbolAt(symbol,x,y,26+3*hover,Paper);
            return hit;
        }

        void Teams()
        {
            Header("ESCOLHA OS CLUBES");
            float width=(W-188)*.5f;
            for(int i=0;i<2;i++) TeamCard(i,i==0?52:W-52-width,width);
            float mid=W*.5f;
            ui.Center(new Rect(mid-41,292,82,64),"VS",37,Silver,Face.Display);
            if(Arrow(mid,399,Symbol.Swap))
            {
                int before=clubId[0];clubId[0]=clubId[1];clubId[1]=before;
                bool kit=away[0];away[0]=away[1];away[1]=kit;
                inspecting[0]=inspecting[1]=false;
                changed[0]=changed[1]=Time.unscaledTime;
                Dress();
            }
            bool similar=Contrast(strips[0],strips[1])<110000;
            ui.Text(new Rect(56,603,W-505,76),similar?"Uniformes parecidos. Experimente trocar a camisa.":
                "11 × 11     /     4 minutos de bola em jogo",21,Silver);
            var start=new Rect(W-416,603,364,76);
            if(ui.Hit(start,out float glow))
            {
                SaveClubs();
                command=Action.Start;
            }
            Box(start,Color.Lerp(Silver,Color.white,.63f+.37f*glow),15);
            SymbolAt(Symbol.Play,start.x+46,641,30,Ink);
            ui.Text(new Rect(start.x+84,603,270,76),"Entrar em campo",26,Ink,Face.Bold);
        }

        void TeamCard(int side,float x,float w)
        {
            Panel(new Rect(x,129,w,450));
            SymbolAt(side==0?Symbol.Controller:Symbol.Uniform,x+38,159,25,Paper);
            ui.Text(new Rect(x+61,138,170,42),side==0?"VOCÊ":"COMPUTADOR",17,Paper,Face.Bold);
            if(Arrow(x+49,219,Symbol.Previous)) Change(side,-1,true);
            if(Arrow(x+w-49,219,Symbol.Next)) Change(side,1,true);
            if(Arrow(x+49,451,Symbol.Previous)) Change(side,-1,false);
            if(Arrow(x+w-49,451,Symbol.Next)) Change(side,1,false);
            var c=ClubAt(side);
            ui.Text(new Rect(x+212,138,w-239,42),c.Description,17,Silver,Face.Book,TextAnchor.MiddleRight);
            SymbolAt(Symbol.League,x+113,219,23,Silver);
            ui.Center(new Rect(x+126,190,w-225,58),c.League,20,Paper);
            float t=Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.unscaledTime-changed[side])/.18f));
            float offset=(1-t)*9;
            Badge(side,x+w*.205f,336+offset,130+9*t);
            Shirt(side,x+w*.515f,337+offset,145+10*t);
            float stat=x+w*.81f;
            ui.Center(new Rect(stat-73,273,146,41),"OVR",18,Silver);
            ui.Center(new Rect(stat-73,300,146,96),c.Rating,78,Paper,Face.Display);
            ui.Center(new Rect(x+85,412+offset,w-170,76),c.Name,c.Name.Length>15?35:41,Paper,Face.Display);
            Box(new Rect(x+17,495,w-34,68),new Color(0,0,0,.29f),14);
            for(int j=0;j<3;j++)
            {
                float width=(w-46)/3;
                var b=new Rect(x+23+width*j,500,width,58);
                if(ui.Hit(b,out float light))
                {
                    inspecting[side]=j==2;
                    if(j<2) away[side]=j==1;
                    changed[side]=Time.unscaledTime;
                    Dress();
                }
                bool wearing=j==(away[side]?1:0), selected=inspecting[side]?j==2:wearing;
                Box(b,selected?Paper:new Color(1,1,1,.13f*light),11);
                var color=selected?Ink:Paper;
                if(wearing) SymbolAt(Symbol.Check,b.center.x-47,529,18,color);
                b.x+=wearing?10:0;
                ui.Center(b,presets[j],19,color);
            }
        }

        // One reusable thumbnail per side, redrawn only on kit changes.
        void Shirt(int side,float x,float y,float size)
        {
            if(Event.current.type!=EventType.Repaint) return;
            var kit=strips[side+(inspecting[side]?2:0)];
            int key=clubId[side]*4+(inspecting[side]?2:away[side]?1:0);
            if(shown[side]!=key || inspecting[side] && keeperColor[side]!=kit.Shirt)
            {
                if(!previews[side]) previews[side]=new Texture2D(Size,Size,TextureFormat.RGBA32,false);
                PaintShirt(kit);
                previews[side].SetPixels32(pixels);
                previews[side].Apply(false,false);
                shown[side]=key;
                keeperColor[side]=kit.Shirt;
            }
            GUI.DrawTexture(new Rect(x-size/2,y-size/2,size,size),previews[side],ScaleMode.StretchToFill);
            Badge(side,x+size*.14f,y-size*.226f,size*.099f);
        }
        readonly int[] keeperColor=new int[2];

        void PaintShirt(Strip u)
        {
            Color main=RGB(u.Shirt),accent=RGB(u.Accent),trim=RGB(u.Trim);
            for(int j=0;j<Size;j++)
            for(int i=0;i<Size;i++)
            {
                int index=(Size-1-j)*Size+i;
                float x=(i+.5f)/Size-.5f,y=(j+.5f)/Size,a=Mathf.Abs(x);
                float collar=a*a*6;
                bool sleeve=a>.26f+.06f*(.38f-y);
                if(y<.015f+.32f*Mathf.Max(0,a-.11f) || y<.086f-collar || y>.98f-a*a*.16f ||
                    a>.345f+.46f*(y-.089f) || sleeve && (a>.485f || y>.49f-a*.33f))
                { pixels[index]=default;continue; }
                Color c=main;
                if(sleeve)
                {
                    if(u.Pattern==Pattern.Sleeves) c=accent;
                    if(y>.456f-a*.33f) c=u.Pattern==Pattern.Sleeves?main:trim;
                }
                else
                {
                    if(u.Pattern==Pattern.Hoops && (int)(y*8)%2==1) c=accent;
                    if(u.Pattern==Pattern.Stripes || u.Pattern==Pattern.Tricolour)
                    {
                        float band=(a+.055f)%.22f;
                        if(band>.11f) c=accent;
                        if(u.Pattern==Pattern.Tricolour && (band<.015f || Mathf.Abs(band-.11f)<.015f)) c=trim;
                    }
                    if(u.Pattern==Pattern.Centre && a<.088f) c=a<.068f?accent:trim;
                    if(u.Pattern==Pattern.Band && y>.32f && y<.47f) c=y<.386f?accent:y>.404f?trim:main;
                    if(a<.128f && y<.117f-collar) c=trim;
                }
                float shade=.91f-.25f*y+.15f*Mathf.Cos(14*x)+.042f*Mathf.Cos(70*x+4*y);
                if(sleeve) shade=.83f+.12f*Mathf.Cos(28*x);
                if(y>.95f-a*a*.16f) shade*=.7f;
                float rim=.041f+.23f*Mathf.Max(0,1-Mathf.Abs(a-(.26f+.06f*(.38f-y)))*45);
                pixels[index]=new Color(c.r*shade+rim,c.g*shade+rim,c.b*shade+rim,1);
            }
        }

        internal void DisposePreviews()
        {
            foreach(var texture in previews) if(texture) Object.Destroy(texture);
        }
    }
}
