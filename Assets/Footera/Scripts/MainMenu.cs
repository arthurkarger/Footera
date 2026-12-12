using UnityEngine;
using static Footera.GlassUI;

namespace Footera
{
    internal sealed partial class MainMenu
    {
        internal enum Action { None, Start, Resume, Restart, Leave }
        enum Page { Home, Teams, Preferences, Guide, Credits, Pause, Squad, Restart, Leave, Result }
        const string VolumeKey="Footera.Menu.Volume", FpsKey="Footera.Menu.Fps", KitKey="Footera.Menu.Kit";
        readonly GlassUI ui=new GlassUI();
        readonly Texture2D stadium=Resources.Load<Texture2D>("Menu/Night");
        readonly string version="OFFLINE     /     v"+Application.version;
        RenderTexture frost;
        float volume,opened;
        int fps;
        bool dragging;
        Page page,next;
        Action command;
        float W => ui.Width;
        internal int Kit { get; private set; }
        internal bool InMatch { get; private set; }
        internal bool Finished { get; private set; }
        internal string Team(int side) => (side^Kit)==0?"Azul":"Coral";
        Glyph Crest(int side) => (side^Kit)==0?Glyph.Azul:Glyph.Coral;
        internal MainMenu()
        {
            if(Application.isMobilePlatform) Input.simulateMouseWithTouches=true;
            volume=Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey,1));
            fps=PlayerPrefs.GetInt(FpsKey,60)==30?30:60;
            Kit=PlayerPrefs.GetInt(KitKey,0)==1?1:0;
            AudioListener.volume=volume;
            Application.targetFrameRate=fps;
            LoadSquad();
            Show(Page.Home);
        }

        // A single filtered copy behind secondary screens keeps the stadium
        // lights from competing with the type. Release it before loading a match.
        internal void PrepareBackdrop()
        {
            if(!stadium || frost) return;
            var active=RenderTexture.active;
            frost=RenderTexture.GetTemporary(240,135,0,RenderTextureFormat.ARGB32);
            frost.filterMode=FilterMode.Bilinear;
            frost.wrapMode=TextureWrapMode.Clamp;
            Graphics.Blit(stadium,frost);
            RenderTexture.active=active;
        }

        internal void ReleaseBackdrop()
        {
            if(frost) RenderTexture.ReleaseTemporary(frost);
            frost=null;
        }

        internal Action Consume()
        {
            var result=command;
            command=Action.None;
            return result;
        }

        internal void OpenReport(MatchModel m)
        {
            InMatch=true;
            Finished=m.State==Phase.Finished;
            ReadReport(m);
            Show(Finished?Page.Result:Page.Pause);
        }

        internal void CloseReport()
        {
            InMatch=Finished=false;
            command=Action.None;
        }

        void Show(Page value)
        {
            if(value==Page.Squad) Edit(slot);
            page=next=value;
            dragging=false;
            opened=Time.unscaledTime;
            ui.Reset(page==Page.Teams?3:0);
        }

        internal void Back()
        {
            switch(page)
            {
                case Page.Home: break;
                case Page.Pause: command=Action.Resume;break;
                case Page.Result: next=Page.Leave;break;
                case Page.Leave: case Page.Restart: next=Finished?Page.Result:Page.Pause;break;
                default: next=InMatch?Page.Pause:Page.Home;break;
            }
        }

        internal void PauseButton() => ui.PauseButton();

        internal void Draw(MatchModel match,Texture frozen)
        {
            if(next!=page)
            {
                GUI.FocusControl(null);
                Show(next);
            }
            var full=new Rect(0,0,Screen.width,Screen.height);
            if(Event.current.type==EventType.Repaint)
            {
                if(!InMatch && stadium)
                    GUI.DrawTexture(full,page!=Page.Home && frost?(Texture)frost:stadium,ScaleMode.ScaleAndCrop);
                if(InMatch && frozen) GUI.DrawTexture(full,frozen,ScaleMode.ScaleAndCrop);
                float dim=InMatch?.56f:page==Page.Home?.09f:.56f;
                Box(full,new Color(.012f,.019f,.03f,dim));
            }
            float t=Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.unscaledTime-opened)/.18f));
            ui.Begin(t);
            switch(page)
            {
                case Page.Home: Home();break;
                case Page.Teams: Teams();break;
                case Page.Preferences: Preferences();break;
                case Page.Guide: Guide();break;
                case Page.Credits: Credits();break;
                case Page.Result: case Page.Pause: Report();break;
                case Page.Squad: Squad(match);break;
                case Page.Restart: case Page.Leave: Confirm();break;
            }
            ui.End();
        }

        void Brand(float x,float y)
        {
            ui.Icon(Glyph.Mark,x+22,y+27,46,Paper);
            ui.Text(new Rect(x+50,y-4,220,60),"FOOTERA",42,Paper,Face.Display);
        }

        void Home()
        {
            Brand(58,27);
            var status=new Rect(W-270,34,210,45);
            Box(status,new Color(.028f,.038f,.053f,.74f),12);
            Box(status,Line,12,1);
            ui.Center(status,version,16,Paper);
            Box(new Rect(60,108,W-120,1),Line);
            ui.Text(new Rect(64,151,570,36),"11  ×  11      /      4 MINUTOS",18,Silver,Face.Bold);
            ui.Text(new Rect(52,175,680,143),"PARTIDA",126,Paper,Face.Display);
            ui.Text(new Rect(52,279,680,143),"RÁPIDA",126,Paper,Face.Display);
            var play=new Rect(62,454,339,79);
            if(ui.Hit(play,out float light)) next=Page.Teams;
            play.width+=light*12;
            Box(play,Color.Lerp(new Color32(225,231,238,255),Color.white,light),16);
            ui.Text(new Rect(play.x+29,play.y,235,play.height),"Jogar agora",28,Ink,Face.Bold);
            ui.Icon(Glyph.Next,play.xMax-42,play.center.y,34,Ink);
            var tray=new Rect(60,593,713,86);
            Panel(tray);
            for(int i=0;i<3;i++)
            {
                float left=i==0?68:i==1?332:553;
                var r=new Rect(left,601,i==0?263:i==1?220:212,70);
                if(i>0) Box(new Rect(r.x-2,617,1,38),Line);
                if(ui.Hit(r,out float hover)) next=i==0?Page.Preferences:i==1?Page.Guide:Page.Credits;
                Box(r,new Color(1,1,1,hover*.115f),13);
                ui.Icon(i==0?Glyph.Sliders:i==1?Glyph.Pad:Glyph.Info,r.x+39,636-hover*2,29,Paper);
                ui.Text(new Rect(r.x+68,601,r.width-69,70),i==0?"Configurações":i==1?"Controles":"Créditos",
                    22,Paper,Face.Bold);
            }
        }

        void Header(string name)
        {
            if(ui.Button(new Rect(54,43,174,65),"Voltar",Glyph.Back)) Back();
            ui.Text(new Rect(259,25,W-540,96),name,56,Paper,Face.Display);
            Brand(W-262,46);
        }

        void Teams()
        {
            Header("PARTIDA RÁPIDA");
            ui.Center(new Rect(55,136,W-110,50),"Escolha sua equipe",26,Paper);
            float width=(W-226)*.5f;
            for(int i=0;i<2;i++)
            {
                var r=new Rect(i==0?56:W-56-width,209,width,305);
                bool selected=Kit==i;
                if(ui.Hit(r,out float hover) && !selected)
                {
                    Kit=i;
                    PlayerPrefs.SetInt(KitKey,i);
                    PlayerPrefs.Save();
                    LoadSquad();
                }
                r.y-=hover*4;
                Panel(r);
                if(selected) Box(r,new Color(1,1,1,.10f),20);
                Box(r,new Color(1,1,1,selected?.85f:.2f+hover*.45f),20,selected?2:1);
                ui.Center(new Rect(r.x,r.y+20,width,35),selected?"VOCÊ":"COMPUTADOR",17,Silver);
                ui.Icon(i==0?Glyph.Azul:Glyph.Coral,r.center.x,r.y+127,108+hover*6,Paper);
                ui.Center(new Rect(r.x,r.y+183,width,75),i==0?"AZUL":"CORAL",57,Paper,Face.Display);
                ui.Center(new Rect(r.x,r.y+253,width,34),"4 – 4 – 2",18,Silver);
                if(selected) ui.Icon(Glyph.Check,r.xMax-40,r.y+39,30,Paper);
            }
            ui.Center(new Rect(W*.5f-56,310,112,90),"VS",45,Silver,Face.Display);
            ui.Text(new Rect(60,565,620,80),"11 × 11     /     4 minutos de bola em jogo",22,Silver);
            if(ui.Button(new Rect(W-429,565,373,80),"Entrar em campo",Glyph.Play,true)) command=Action.Start;
        }

        void SaveVolume(float value)
        {
            volume=AudioListener.volume=Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(VolumeKey,volume);
        }

        void Preferences()
        {
            Header("CONFIGURAÇÕES");
            Panel(new Rect(56,165,W-112,408));
            ui.Text(new Rect(98,201,340,76),"Volume geral",28,Paper,Face.Bold);
            ui.Text(new Rect(98,268,310,38),Mathf.RoundToInt(volume*100)+"%",24,Silver);
            float left=447,right=W-170;
            if(ui.Button(new Rect(left,223,70,70),"−")) {SaveVolume(volume-.05f); PlayerPrefs.Save();}
            if(ui.Button(new Rect(right,223,70,70),"+")) {SaveVolume(volume+.05f); PlayerPrefs.Save();}
            var slider=new Rect(left+104,221,right-left-138,74);
            var e=Event.current;
            if(e.type==EventType.MouseDown && slider.Contains(e.mousePosition)) dragging=true;
            if(dragging && (e.type==EventType.MouseDown || e.type==EventType.MouseDrag || e.type==EventType.MouseUp))
            {
                SaveVolume((e.mousePosition.x-slider.x)/slider.width);
                if(e.type==EventType.MouseUp) { dragging=false;PlayerPrefs.Save(); }
                e.Use();
            }
            float fill=slider.width*volume;
            Box(new Rect(slider.x,255,slider.width,6),Line,3);
            Box(new Rect(slider.x,255,fill,6),Paper,3);
            Box(new Rect(slider.x+fill-13,245,26,26),Paper,13);
            Box(new Rect(98,354,W-196,1),Line);
            ui.Text(new Rect(98,394,340,76),"Limite de quadros",28,Paper,Face.Bold);
            ui.Text(new Rect(98,460,340,34),"Quadros por segundo",20,Silver);
            for(int i=0;i<2;i++)
            {
                int rate=i==0?30:60;
                float w=(W-left-120)*.5f;
                if(ui.Button(new Rect(left+(w+20)*i,410,w,78),i==0?"30 FPS":"60 FPS",Glyph.None,rate==fps))
                {
                    Application.targetFrameRate=fps=rate;
                    PlayerPrefs.SetInt(FpsKey,rate);
                    PlayerPrefs.Save();
                }
            }
            ui.Text(new Rect(60,595,820,64),"As preferências são salvas automaticamente.",20,Silver);
        }

        static readonly string[] commands={"Movimento","Passe / Enfiada","Chute / Cruzamento","Correr / Proteger","Desarme / Troca","Chute colocado","Cavadinha","Pausa"};
        static readonly string[] keys={"WASD ou setas","Espaço / E","J / R","Shift / L","K / Tab","L + J","Ctrl + J","Esc"};
        static readonly string[] gestures={"Analógico","Passe / Enfiada","Chute / Arraste Passe à esquerda","Correr / Proteger","Desarme / Trocar","Arraste Chute à esquerda","Arraste Chute para cima","Toque no ícone de pausa"};
        void Guide()
        {
            Header("CONTROLES");
            Panel(new Rect(56,148,W-112,524));
            for(int i=-1;i<commands.Length;i++)
            {
                float y=221+i*55;
                if(i>=0) Box(new Rect(86,y,W-172,1),Line);
                ui.Text(new Rect(92,y,340,54),i<0?"AÇÃO":commands[i],i<0?17:22,i<0?Silver:Paper,Face.Bold);
                ui.Text(new Rect(W*.36f,y,265,54),i<0?"PC":keys[i],i<0?17:21,Silver,i<0?Face.Bold:Face.Book);
                ui.Text(new Rect(W*.58f,y,W*.42f-92,54),i<0?"ANDROID":gestures[i],i<0?17:21,Silver,i<0?Face.Bold:Face.Book);
            }
        }

        void Credits()
        {
            Header("CRÉDITOS");
            Panel(new Rect(56,185,650,368));
            Brand(100,229);
            ui.Text(new Rect(102,305,540,60),"Projeto independente",30,Paper,Face.Bold);
            ui.Text(new Rect(102,375,540,45),"Desenvolvido em Unity     /     v"+Application.version,22,Silver);
            ui.Text(new Rect(102,441,540,50),"Tipografia     Manrope e Barlow Condensed",21,Silver);
        }
    }
}
