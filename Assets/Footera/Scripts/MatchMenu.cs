using UnityEngine;
using static Footera.GlassUI;

namespace Footera
{
    internal sealed partial class MainMenu
    {
        static readonly string[] Labels={"Posse de bola","Finalizações","Chutes ao gol","Passes","Desarmes","Faltas","Escanteios"};
        readonly string[,] values=new string[2,7];
        readonly float[] ratios=new float[7];
        string score,time,scoreResult;
        internal static int Elapsed(MatchModel m) =>
            Mathf.Clamp(Mathf.FloorToInt((MatchModel.Duration-m.Remaining)*5400f/MatchModel.Duration),0,5400);
        internal static string Clock(int elapsed) => (elapsed/60).ToString("00")+":"+(elapsed%60).ToString("00");

        void Row(int row,int a,int b)
        {
            values[0,row]=a.ToString();
            values[1,row]=b.ToString();
            ratios[row]=a+b==0?-1:a/(float)(a+b);
        }

        void ReadReport(MatchModel m)
        {
            time=Clock(Elapsed(m));
            scoreResult=m.Goals[0]>m.Goals[1]?"VITÓRIA":m.Goals[0]==m.Goals[1]?"EMPATE":"DERROTA";
            Edit(m.Selected>=0 && m.Selected<11?m.Selected:0);
            score=m.Goals[0]+"  –  "+m.Goals[1];
            var a=m.Totals(0);
            var b=m.Totals(1);
            float total=a.PossessionSeconds+b.PossessionSeconds;
            int share=total>0?Mathf.RoundToInt(a.PossessionSeconds*100/total):0;
            Row(0,share,total>0?100-share:0);
            values[0,0]+="%";
            values[1,0]+="%";
            Row(1,a.Shots,b.Shots);
            Row(2,a.OnTarget,b.OnTarget);
            Row(3,a.Passes,b.Passes);
            Row(4,a.Tackles,b.Tackles);
            Row(5,a.Fouls,b.Fouls);
            Row(6,a.Corners,b.Corners);
        }

        void Report()
        {
            float center=W*.5f;
            ui.Center(new Rect(0,12,W,38),Finished?"FIM DE JOGO":"PARTIDA PAUSADA",17,Silver);
            ui.Center(new Rect(center-146,43,292,85),score,65,Paper,Face.Display);
            ui.Center(new Rect(center-100,126,200,38),time,24,Paper);
            for(int i=0;i<2;i++)
            {
                float x=center+(i==0?-265:265);
                ui.Icon(Crest(i),x+(i==0?-148:148),91,79,Paper);
                ui.Center(new Rect(x-99,52,198,70),Team(i),38,Paper);
                ui.Center(new Rect(x-100,119,200,32),i==0?"VOCÊ":"COMPUTADOR",15,Silver);
            }
            var left=new Rect(52,192,448,484);
            Panel(left);
            if(Finished)
            {
                ui.Icon(Glyph.Mark,113,255,54,Paper);
                ui.Text(new Rect(86,298,390,86),scoreResult,61,Paper,Face.Display);
                if(ui.Button(new Rect(78,459,396,79),"Jogar novamente",Glyph.Restart,true)) command=Action.Restart;
                if(ui.Button(new Rect(78,554,396,79),"Menu principal",Glyph.Home)) command=Action.Leave;
            }
            else
            {
                if(ui.Button(new Rect(74,214,404,68),"Continuar partida",Glyph.Play,true)) command=Action.Resume;
                if(ui.Button(new Rect(74,289,404,66),"Gerenciar equipe",Glyph.Shirt)) next=Page.Squad;
                if(ui.Button(new Rect(74,362,404,66),"Configurações",Glyph.Sliders)) next=Page.Preferences;
                if(ui.Button(new Rect(74,435,404,66),"Controles",Glyph.Pad)) next=Page.Guide;
                if(ui.Button(new Rect(74,508,404,66),"Reiniciar partida",Glyph.Restart)) next=Page.Restart;
                if(ui.Button(new Rect(74,581,404,66),"Menu principal",Glyph.Home)) next=Page.Leave;
            }

            float start=526,width=W-start-52;
            Panel(new Rect(start,192,width,484));
            ui.Icon(Glyph.Chart,start+46,237,26,Paper);
            ui.Text(new Rect(start+76,206,415,60),"Estatísticas",27,Paper,Face.Bold);
            Box(new Rect(start+32,270,width-64,1),Line);
            for(int i=0;i<7;i++)
            {
                float y=277+i*55;
                ui.Center(new Rect(start+22,y,78,40),values[0,i],22,Paper);
                ui.Center(new Rect(start+100,y,width-200,40),Labels[i],20,Silver,Face.Book);
                ui.Center(new Rect(start+width-100,y,78,40),values[1,i],22,Paper);
                float w=width-92,x=start+46;
                Box(new Rect(x,y+43,w,4),Line,2);
                if(ratios[i]<0) continue;
                float cut=w*ratios[i];
                Box(new Rect(x,y+43,cut-1,4),Paper,2);
                Box(new Rect(x+cut+2,y+43,w-cut-2,4),new Color(.52f,.57f,.64f),2);
            }
        }

        void Confirm()
        {
            bool restart=page==Page.Restart;
            float x=(W-730)*.5f;
            Panel(new Rect(x,180,730,360));
            ui.Icon(restart?Glyph.Restart:Glyph.Home,x+64,245,42,Silver);
            ui.Text(new Rect(x+41,278,655,74),restart?"Reiniciar partida?":"Voltar ao menu?",48,Paper,Face.Display);
            ui.Text(new Rect(x+43,351,654,48),restart?"O placar e as estatísticas voltarão a zero.":
                Finished?"O relatório desta partida será fechado.":"A partida atual será encerrada sem salvar.",22,Silver);
            if(ui.Button(new Rect(x+42,431,310,72),"Cancelar",Glyph.None,true)) Back();
            if(ui.Button(new Rect(x+372,431,316,72),restart?"Reiniciar":"Voltar ao menu"))
                command=restart?Action.Restart:Action.Leave;
        }

        // Personalisation belongs to the shirt, never to a simulation attribute.
        static readonly string[] roles={"Goleiro","Lateral","Zagueiro","Zagueiro","Lateral","Meia","Meia","Meia","Meia","Atacante","Atacante"};
        readonly string[] names=new string[11], tags=new string[11];
        readonly int[] numbers=new int[11];
        int slot,captain,draftNumber;
        string draftName;
        GUIStyle field;
        string SquadKey => "Footera.Kit."+Kit+".";
        internal string SelectedName(int id) => id>=0 && id<11?tags[id]:"";

        void LoadSquad()
        {
            captain=Mathf.Clamp(PlayerPrefs.GetInt(SquadKey+"Captain",2),0,10);
            for(int i=0;i<11;i++)
            {
                numbers[i]=PlayerPrefs.GetInt(SquadKey+"Number"+i,i+1);
                names[i]=PlayerPrefs.GetString(SquadKey+"Player"+i,"");
            }
            RefreshTags();
            Edit(0);
        }

        void RefreshTags()
        {
            for(int i=0;i<11;i++) tags[i]=numbers[i].ToString("00")+"   "+
                (names[i].Length==0?roles[i]:names[i])+(captain==i?"  (C)":"");
        }

        void Edit(int index)
        {
            slot=index;
            draftName=names[index];
            draftNumber=numbers[index];
        }

        void Number(int delta)
        {
            do draftNumber=(draftNumber+delta+98)%99+1;
            while(draftNumber!=numbers[slot] && System.Array.IndexOf(numbers,draftNumber)>=0);
        }

        void Squad(MatchModel m)
        {
            Header("GERENCIAR EQUIPE");
            Panel(new Rect(54,148,608,520));
            ui.Icon(Crest(0),97,193,38,Paper);
            ui.Text(new Rect(133,166,448,54),Team(0)+"     /     4 – 4 – 2",24,Paper,Face.Bold);
            for(int i=0;i<11;i++)
            {
                var r=new Rect(75+i/6*284,235+i%6*69,276,61);
                if(ui.Hit(r,out float h)) Edit(i);
                Box(r,i==slot?Paper:new Color(1,1,1,.05f+.11f*h),11);
                ui.Text(new Rect(r.x+14,r.y,r.width-24,r.height),tags[i],18,i==slot?Ink:Paper,Face.Bold);
            }
            float x=687,w=W-x-54;
            Panel(new Rect(x,148,w,520));
            var p=m.Players[slot];
            ui.Text(new Rect(x+30,173,w-60,63),roles[slot],32,Paper,Face.Bold);
            ui.Text(new Rect(x+31,234,w-62,37),p.SentOff?"Expulso":p.Cautions>0?"Cartão amarelo":"Em campo",19,Silver);
            ui.Text(new Rect(x+31,285,w-62,37),"Nome no placar",19,Silver);
            var editor=new Rect(x+29,330,w-58,64);
            Box(editor,new Color(0,0,0,.35f),11);
            Box(editor,Line,11,1);
            if(field==null)
            {
                field=new GUIStyle(GUI.skin.textField){font=ui.Style(23,Paper,Face.Bold,TextAnchor.MiddleLeft).font,
                    fontSize=23,alignment=TextAnchor.MiddleLeft,richText=false,padding=new RectOffset(17,12,0,0)};
                field.normal.background=field.hover.background=field.focused.background=field.active.background=null;
                field.normal.textColor=field.hover.textColor=field.focused.textColor=field.active.textColor=Paper;
            }
            GUI.SetNextControlName("Username");
            draftName=GUI.TextField(editor,draftName,10,field);
            if(draftName.Length==0 && GUI.GetNameOfFocusedControl()!="Username")
                ui.Text(new Rect(x+46,330,w-90,64),roles[slot],22,Silver);
            ui.Text(new Rect(x+31,418,w-291,65),"Camisa",22,Paper,Face.Bold);
            if(ui.Button(new Rect(x+w-245,418,66,65),"−")) Number(-1);
            ui.Center(new Rect(x+w-179,418,83,65),draftNumber.ToString("00"),26,Paper);
            if(ui.Button(new Rect(x+w-96,418,66,65),"+")) Number(1);
            if(ui.Button(new Rect(x+29,501,w-58,61),slot==captain?"Capitão da equipe":"Definir como capitão",Glyph.Shirt,false,!p.SentOff && slot!=captain))
            {
                captain=slot;
                PlayerPrefs.SetInt(SquadKey+"Captain",slot);
                PlayerPrefs.Save();
                RefreshTags();
            }
            if(ui.Button(new Rect(x+29,578,w-58,65),"Salvar alterações",Glyph.Check,true))
            {
                names[slot]=draftName.Trim();
                numbers[slot]=draftNumber;
                PlayerPrefs.SetString(SquadKey+"Player"+slot,names[slot]);
                PlayerPrefs.SetInt(SquadKey+"Number"+slot,draftNumber);
                PlayerPrefs.Save();
                RefreshTags();
                Back();
            }
        }
    }
}
