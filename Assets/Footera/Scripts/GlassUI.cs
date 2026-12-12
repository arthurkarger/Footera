using UnityEngine;

namespace Footera
{
    // One atlas, one built-in rounded rectangle material and three dynamic faces.
    // The live HUD only uses the pause glyph and never allocates a menu layout.
    internal sealed class GlassUI
    {
        internal enum Glyph { Play, Pause, Sliders, Pad, Shirt, Restart, Home, Info, Back, Next, Azul, Coral, Check, Swap, Chart, Mark, None }
        internal enum Face { Book, Bold, Display }
        internal static readonly Color Ink=new Color32(13,16,20,255);
        internal static readonly Color Paper=new Color32(242,245,248,255);
        internal static readonly Color Silver=new Color32(190,198,209,255);
        internal static readonly Color Line=new Color(1,1,1,.15f);
        internal static readonly Color Frost=new Color(.091f,.105f,.128f,.81f);
        readonly Texture2D glyphs=Resources.Load<Texture2D>("Menu/Glyphs");
        readonly Font[] fonts={
            Resources.Load<Font>("Menu/Manrope_400Regular"),
            Resources.Load<Font>("Menu/Manrope_700Bold"),
            Resources.Load<Font>("Menu/BarlowCondensed_700Bold_Italic")
        };
        readonly GUIStyle[] type=new GUIStyle[3];
        readonly float[] glow=new float[32];
        readonly bool[] enabled=new bool[32];
        int focus,count,pressed=-1,lastFrame=-1;
        bool accept,animate,keyboard;
        Matrix4x4 prior;
        Color tint;
        internal float Width { get; private set; }

        internal static Rect Safe
        {
            get
            {
                var r=Screen.safeArea;
                if(r.width<1 || r.height<1) return new Rect(0,0,Screen.width,Screen.height);
                return new Rect(r.x,Screen.height-r.yMax,r.width,r.height);
            }
        }

        internal static Rect PauseArea
        {
            get
            {
                var safe=Safe;
                float side=Mathf.Min(safe.width/1280f,safe.height/720f)*82;
                return new Rect(safe.xMax-side*1.16f,safe.y+side*.08f,side,side);
            }
        }

        internal void PauseButton()
        {
            if(Event.current.type!=EventType.Repaint) return;
            var r=PauseArea;
            var b=new Rect(r.x+r.width*.16f,r.y+r.height*.16f,r.width*.68f,r.height*.68f);
            Box(b,new Color(.035f,.04f,.055f,.70f),b.width*.5f);
            Box(b,Line,b.width*.5f,1);
            Icon(Glyph.Pause,r.center.x,r.center.y,r.width*.36f,Paper);
        }

        internal void Reset(int selected)
        {
            focus=selected;
            pressed=-1;
            accept=false;
            keyboard=true;
            System.Array.Clear(glow,0,glow.Length);
            glow[selected]=1;
            count=0;
        }

        internal void Begin(float progress)
        {
            prior=GUI.matrix;
            tint=GUI.color;
            var safe=Safe;
            float scale=Mathf.Max(.01f,Mathf.Min(safe.width/1280,safe.height/720));
            Width=Mathf.Min(1540,safe.width/scale);
            float x=safe.x+(safe.width-Width*scale)*.5f;
            float y=safe.y+(safe.height-720*scale)*.5f+(1-progress)*14*scale;
            GUI.matrix=Matrix4x4.TRS(new Vector3(x,y,0),Quaternion.identity,new Vector3(scale,scale,1));
            GUI.color=new Color(1,1,1,progress);
            animate=Event.current.type==EventType.Repaint && lastFrame!=Time.frameCount;
            if(animate) lastFrame=Time.frameCount;
            var e=Event.current;
            accept=false;
            if(e.type==EventType.KeyDown && GUIUtility.keyboardControl==0 && count>0)
            {
                int delta=0;
                switch(e.keyCode)
                {
                    case KeyCode.W: case KeyCode.A: case KeyCode.LeftArrow: case KeyCode.UpArrow: delta=-1;break;
                    case KeyCode.D: case KeyCode.S: case KeyCode.RightArrow: case KeyCode.DownArrow:
                    case KeyCode.Tab: delta=e.shift?-1:1;break;
                    case KeyCode.Return: case KeyCode.KeypadEnter: case KeyCode.Space: accept=true;break;
                }
                if(delta!=0 || accept)
                {
                    keyboard=true;
                    if(delta!=0) for(int i=0;i<count;i++)
                    {
                        focus=(focus+delta+count)%count;
                        if(enabled[focus]) break;
                    }
                    e.Use();
                }
            }
            count=0;
        }

        internal void End()
        {
            if(Event.current.rawType==EventType.MouseUp) pressed=-1;
            GUI.matrix=prior;
            GUI.color=tint;
        }

        internal static void Box(Rect r,Color c,float radius=0,float border=0)
        {
            if(Event.current.type!=EventType.Repaint || r.width<=0 || r.height<=0) return;
            GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,c,border,radius);
        }

        internal static void Panel(Rect r,float radius=20)
        {
            Box(new Rect(r.x-4,r.y+6,r.width+8,r.height+4),new Color(0,0,0,.14f),radius+4);
            Box(new Rect(r.x-1,r.y+3,r.width+2,r.height+2),new Color(0,0,0,.2f),radius+1);
            Box(r,Frost,radius);
            Box(r,Line,radius,1.3f);
            Box(new Rect(r.x+radius,r.y,r.width-radius*2,1),new Color(1,1,1,.15f));
        }

        internal void Icon(Glyph icon,float cx,float cy,float size,Color c)
        {
            if(icon==Glyph.None || !glyphs || Event.current.type!=EventType.Repaint) return;
            int id=(int)icon;
            var old=GUI.color;
            GUI.color=c*old;
            GUI.DrawTextureWithTexCoords(new Rect(cx-size*.5f,cy-size*.5f,size,size),glyphs,
                new Rect((id%4)*.25f,.75f-(id/4)*.25f,.25f,.25f));
            GUI.color=old;
        }

        internal GUIStyle Style(int size,Color c,Face face,TextAnchor align)
        {
            int index=(int)face;
            var style=type[index];
            if(style==null)
            {
                style=new GUIStyle(GUIStyle.none){font=fonts[index],richText=false,clipping=TextClipping.Clip};
                type[index]=style;
            }
            style.fontSize=size;
            style.alignment=align;
            style.normal.textColor=c;
            return style;
        }

        internal void Text(Rect r,string text,int size,Color c,Face face=Face.Book,TextAnchor align=TextAnchor.MiddleLeft)
        {
            if(Event.current.type==EventType.Repaint) GUI.Label(r,text,Style(size,c,face,align));
        }

        internal void Center(Rect r,string value,int size,Color c,Face face=Face.Bold)
            => Text(r,value,size,c,face,TextAnchor.MiddleCenter);

        internal bool Hit(Rect r,out float light,bool available=true)
        {
            int id=count++;
            enabled[id]=available;
            var e=Event.current;
            bool inside=available && r.Contains(e.mousePosition);
            if(inside && (e.type==EventType.MouseMove || e.type==EventType.MouseDown))
            {
                focus=id;
                keyboard=false;
            }
            if(inside && e.button==0 && e.type==EventType.MouseDown)
            {
                pressed=id;
                GUI.FocusControl(null);
                e.Use();
            }
            bool clicked=available && ((accept && focus==id) ||
                (pressed==id && inside && e.type==EventType.MouseUp && e.button==0));
            if(clicked) { pressed=-1;if(!accept) e.Use();accept=false; }
            bool active=available && (keyboard?focus==id:inside);
            if(animate) glow[id]=Mathf.MoveTowards(glow[id],active?1:0,Time.unscaledDeltaTime*8);
            light=glow[id];
            if(pressed==id && inside) light=1;
            return clicked;
        }

        internal bool Button(Rect r,string title,Glyph icon=Glyph.None,bool primary=false,bool available=true)
        {
            bool clicked=Hit(r,out float light,available);
            var color=!available?new Color(.6f,.64f,.7f,.6f):primary?Ink:Paper;
            var surface=primary?Color.Lerp(new Color32(220,225,232,255),Color.white,light):
                Color.Lerp(new Color(1,1,1,.055f),new Color(1,1,1,.18f),light);
            r.y-=light*2;
            Box(r,surface,13);
            Box(r,new Color(1,1,1,.12f+.55f*light),13,1.25f);
            if(icon==Glyph.None) Center(r,title,22,color);
            else
            {
                Icon(icon,r.x+35,r.center.y,28,color);
                Text(new Rect(r.x+64,r.y,r.width-74,r.height),title,22,color,Face.Bold);
            }
            return clicked;
        }
    }
}
