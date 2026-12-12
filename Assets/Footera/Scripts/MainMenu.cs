using UnityEngine;

namespace Footera
{
    // A lightweight, safe-area-aware front end; no stadium assets are allocated until Play.
    internal sealed class MainMenu
    {
        const string VolumeKey = "Footera.Menu.Volume";
        const string FpsKey = "Footera.Menu.Fps";
        static readonly Color Background = new Color32(12, 22, 23, 255);
        static readonly Color Panel = new Color32(28, 43, 41, 255);
        static readonly Color Accent = new Color32(214, 255, 84, 255);
        static readonly Color Muted = new Color32(165, 186, 178, 255);
        int page, fps;
        int selected, lastFrame = -1;
        float scroll, dragOrigin, dragStartScroll;
        int dragStartIndex;
        bool dragging, dragMoved;
        Texture2D playerArt, stadiumArt;
        GUIStyle hero, subtitle, tileTitle, tileSelected, tileDetail, tileDetailSelected, arrow;
        static readonly string[] Names = {"PARTIDA RÁPIDA","TREINAMENTO","CAMPEONATOS","CONFIGURAÇÕES","CONTROLES","CRÉDITOS"};
        static readonly string[] Headlines = {"PARTIDA\nRÁPIDA","TREINAMENTO","CAMPEONATOS","CONFIGURAÇÕES","CONTROLES","CRÉDITOS"};
        static readonly string[] Descriptions = {
            "Entre em campo e dispute uma partida 11 × 11.",
            "Pratique suas jogadas e aperfeiçoe sua técnica.",
            "Dispute títulos e escreva sua história.",
            "Ajuste o volume e o limite de quadros.",
            "Conheça os comandos para PC e Android.",
            "Conheça o projeto independente Footera."
        };
        static readonly string[] Details = {"11 × 11  /  OFFLINE","EM BREVE","EM BREVE","PREFERÊNCIAS","GUIA DE JOGO","SOBRE O JOGO"};
        const float TileStep = 254f, TileWidth = 242f, ViewWidth = 1160f;
        static readonly Rect CarouselArea = new Rect(60, 550, ViewWidth, 108);
        static float MaxScroll => TileStep * (Names.Length - 1) + TileWidth - ViewWidth;
        float TargetScroll => Mathf.Clamp(selected * TileStep - TileStep, 0f, MaxScroll);
        float volume;
        GUIStyle heading, title, body, small, button, disabled, centered;
        public bool StartRequested { get; private set; }

        public MainMenu()
        {
            volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
            fps = PlayerPrefs.GetInt(FpsKey, 60) == 30 ? 30 : 60;
            if(Application.isMobilePlatform) Input.simulateMouseWithTouches=true;
            playerArt = Resources.Load<Texture2D>("Menu/Player");
            stadiumArt = Resources.Load<Texture2D>("Menu/Stadium");
            Apply();
        }

        void Apply()
        {
            AudioListener.volume = volume;
            Application.targetFrameRate = fps;
        }

        void Save()
        {
            PlayerPrefs.SetFloat(VolumeKey, volume);
            PlayerPrefs.SetInt(FpsKey, fps);
            PlayerPrefs.Save();
            Apply();
        }

        void InitStyles()
        {
            if(heading != null) return;
            heading = MakeLabel(64, Accent, FontStyle.BoldAndItalic);
            title = MakeLabel(34, Color.white, FontStyle.Bold);
            body = MakeLabel(23, Color.white);
            small = MakeLabel(18, Muted);
            centered = MakeLabel(23, Color.white, FontStyle.Bold);
            centered.alignment = TextAnchor.MiddleCenter;
            button = new GUIStyle(GUIStyle.none) { fontSize = 23, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(22, 10, 0, 0) };
            button.normal.textColor = Color.white;
            button.hover.textColor = Accent;
            button.active.textColor = Accent;
            disabled = new GUIStyle(button);
            disabled.normal.textColor = Muted;
            hero = MakeLabel(64, Color.white, FontStyle.BoldAndItalic);
            subtitle = MakeLabel(25, Color.white);
            subtitle.wordWrap = true;
            tileTitle = MakeLabel(21, Color.white, FontStyle.BoldAndItalic);
            tileSelected = MakeLabel(21, Background, FontStyle.BoldAndItalic);
            tileDetail = MakeLabel(15, Muted);
            tileDetailSelected = MakeLabel(15, new Color32(47,65,52,255));
            arrow = MakeLabel(40, Color.white, FontStyle.Bold);
            arrow.alignment = TextAnchor.MiddleCenter;
        }

        static GUIStyle MakeLabel(int size, Color color, FontStyle style = FontStyle.Normal)
        {
            var result = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = style, alignment = TextAnchor.MiddleLeft };
            result.normal.textColor = color;
            return result;
        }

        static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        bool Card(Rect rect, string caption, bool primary = false, bool available = true)
        {
            Fill(rect, primary ? Accent : Panel);
            if(!available)
            {
                GUI.Label(rect, caption, disabled);
                return false;
            }
            var old = GUI.contentColor;
            if(primary) GUI.contentColor = new Color32(17, 28, 18, 255);
            bool clicked = GUI.Button(rect, caption, button);
            GUI.contentColor = old;
            return clicked;
        }

        // Scale the full landscape layout uniformly into the device safe area.
        static Matrix4x4 Layout()
        {
            var safe = Screen.safeArea;
            float scale = Mathf.Min(safe.width / 1280f, safe.height / 720f);
            float x = safe.x + (safe.width - 1280f * scale) * .5f;
            float y = Screen.height - safe.yMax + (safe.height - 720f * scale) * .5f;
            return Matrix4x4.TRS(new Vector3(x,y,0), Quaternion.identity, new Vector3(scale,scale,1));
        }

        public void Draw()
        {
            InitStyles();
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            Fill(new Rect(0,0,Screen.width,Screen.height), Background);
            GUI.matrix = Layout();
            int displayedPage=page;
            if(displayedPage == 0)
            {
                NavigateHome();
                Home();
            }
            else
            {
                GUI.Label(new Rect(54,28,650,84), "FOOTERA", heading);
                GUI.Label(new Rect(60,105,650,30), "THE BEAUTIFUL GAME", small);
                Fill(new Rect(60,148,1160,2), Accent);
                var e = Event.current;
                if(e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    page=0;
                    e.Use();
                }
                switch(displayedPage)
                {
                    case 1: QuickMatch(); break;
                    case 2: Settings(); break;
                    case 3: Controls(); break;
                    default: Credits(); break;
                }
                GUI.Label(new Rect(60,658,750,35), "OFFLINE  /  " + Application.version, small);
            }
            GUI.matrix = old;
        }

        void Select(int index)
        {
            selected = Mathf.Clamp(index, 0, Names.Length-1);
        }

        void OpenSelected()
        {
            switch(selected)
            {
                case 0: page=1; break;
                case 3: page=2; break;
                case 4: page=3; break;
                case 5: page=4; break;
            }
        }

        // IMGUI receives mouse events, including Unity's primary-touch mouse emulation.
        // Own the whole gesture: a swipe never activates the tile underneath the finger.
        void NavigateHome()
        {
            var e=Event.current;
            if(e.type==EventType.KeyDown)
            {
                if(e.keyCode==KeyCode.LeftArrow || e.keyCode==KeyCode.A) Select(selected-1);
                else if(e.keyCode==KeyCode.RightArrow || e.keyCode==KeyCode.D) Select(selected+1);
                else if(e.keyCode==KeyCode.Return || e.keyCode==KeyCode.KeypadEnter || e.keyCode==KeyCode.Space) OpenSelected();
                else return;
                e.Use();
                return;
            }
            var p=e.mousePosition;
            if(e.type==EventType.ScrollWheel && CarouselArea.Contains(p))
            {
                float delta=Mathf.Abs(e.delta.x)>Mathf.Abs(e.delta.y)?e.delta.x:e.delta.y;
                if(Mathf.Abs(delta)>.01f) Select(selected+(delta>0?1:-1));
                e.Use();
            }
            else if(e.type==EventType.MouseDown && e.button==0 && CarouselArea.Contains(p))
            {
                dragging=true;
                dragMoved=false;
                dragOrigin=p.x;
                dragStartIndex=selected;
                dragStartScroll=scroll;
                e.Use();
            }
            else if(e.type==EventType.MouseDrag && dragging)
            {
                float dx=p.x-dragOrigin;
                dragMoved |= Mathf.Abs(dx)>=42;
                scroll=Mathf.Clamp(dragStartScroll-dx,0f,MaxScroll);
                int steps=Mathf.Abs(dx)<42?0:Mathf.Max(1,Mathf.RoundToInt(Mathf.Abs(dx)/TileStep));
                Select(dragStartIndex+(dx<0?steps:-steps));
                e.Use();
            }
            else if(e.type==EventType.MouseUp && e.button==0 && dragging)
            {
                dragging=false;
                float dx=p.x-dragOrigin;
                if(Mathf.Abs(dx)>=42)
                {
                    int steps=Mathf.Max(1,Mathf.RoundToInt(Mathf.Abs(dx)/TileStep));
                    Select(dragStartIndex+(dx<0?steps:-steps));
                }
                else if(!dragMoved && CarouselArea.Contains(p))
                {
                    float x=p.x-CarouselArea.x+dragStartScroll;
                    int index=Mathf.FloorToInt(x/TileStep);
                    if(index>=0 && index<Names.Length && x-index*TileStep<TileWidth)
                    {
                        if(index==dragStartIndex) OpenSelected();
                        else Select(index);
                    }
                }
                e.Use();
            }
            if(!dragging && lastFrame!=Time.frameCount)
            {
                lastFrame=Time.frameCount;
                scroll=Mathf.Lerp(scroll,TargetScroll,1f-Mathf.Exp(-14f*Time.unscaledDeltaTime));
                if(Mathf.Abs(scroll-TargetScroll)<.5f) scroll=TargetScroll;
            }
        }

        void DrawBackdrop()
        {
            Fill(new Rect(0,0,1280,720),new Color32(13,23,33,255));
            if(playerArt!=null) GUI.DrawTexture(new Rect(796,0,484,550),playerArt,ScaleMode.ScaleAndCrop);
            else
            {
                Fill(new Rect(805,0,475,540),new Color32(23,37,48,255));
                Fill(new Rect(1080,0,6,540),Accent);
            }
            // Darken the lower edge for strong contrast with navigation.
            for(int i=0;i<12;i++)
                Fill(new Rect(796,430+i*10,484,10),new Color(0.045f,0.075f,0.11f,(i+1)/12f*.9f));
            Fill(new Rect(0,525,1280,195),new Color32(12,22,31,255));
            Fill(new Rect(46,29,8,57),Accent);
            GUI.Label(new Rect(68,17,700,81),"FOOTERA",heading);
            GUI.Label(new Rect(74,91,640,27),"T H E   B E A U T I F U L   G A M E",small);
            GUI.Label(new Rect(1050,19,180,35),"OFFLINE  /  "+Application.version,small);
        }

        void Home()
        {
            DrawBackdrop();
            Rect heroPanel=new Rect(60,139,770,369);
            Fill(heroPanel,new Color32(30,44,56,255));
            if(stadiumArt!=null)
                GUI.DrawTexture(new Rect(395,141,433,365),stadiumArt,ScaleMode.ScaleAndCrop);
            else
                Fill(new Rect(395,141,433,365),new Color32(38,80,58,255));
            // Fade the stadium art under the live mode headline; never bake UI into artwork.
            for(int i=0;i<24;i++)
                Fill(new Rect(395+i*18,141,19,365),new Color(.055f,.09f,.13f,1f-i/24f));
            Fill(new Rect(62,141,333,365),new Color32(14,23,33,255));
            Fill(new Rect(60,139,770,2),new Color32(123,142,154,255));
            Fill(new Rect(60,506,770,2),new Color32(123,142,154,255));
            Fill(new Rect(60,139,3,369),Accent);
            GUI.Label(new Rect(87,158,665,36),Details[selected],small);
            GUI.Label(new Rect(86,192,710,154),Headlines[selected],hero);
            GUI.Label(new Rect(90,350,495,60),Descriptions[selected],subtitle);
            if(selected==1 || selected==2)
                Card(new Rect(90,426,310,59),"EM BREVE",false,false);
            else if(Card(new Rect(90,426,310,59),selected==0?"JOGAR  >":"ABRIR  >",true))
                OpenSelected();

            if(GUI.Button(new Rect(9,553,47,100),"<",arrow)) Select(selected-1);
            if(GUI.Button(new Rect(1224,553,47,100),">",arrow)) Select(selected+1);

            GUI.BeginGroup(CarouselArea);
            for(int i=0;i<Names.Length;i++)
            {
                bool active=i==selected;
                float x=i*TileStep-scroll;
                if(x+TileWidth<0 || x>ViewWidth) continue;
                float y=active?0:7, height=active?108:94;
                var rect=new Rect(x,y,TileWidth,height);
                Fill(rect,active?new Color32(239,242,235,255):new Color32(34,46,59,255));
                Fill(new Rect(x,y,active?7:2,height),active?Accent:new Color32(83,99,113,255));
                Fill(new Rect(x,y,TileWidth,2),active?Accent:new Color32(83,99,113,255));
                GUI.Label(new Rect(x+15,y+15,TileWidth-25,36),Names[i],active?tileSelected:tileTitle);
                GUI.Label(new Rect(x+15,y+53,TileWidth-25,30),Details[i],active?tileDetailSelected:tileDetail);
            }
            GUI.EndGroup();
            GUI.Label(new Rect(60,674,700,30),Application.isMobilePlatform?"Deslize para navegar  /  toque para abrir":"← →  Navegar   /   Enter  Abrir   /   Arraste com o mouse",small);
            for(int i=0;i<Names.Length;i++)
                Fill(new Rect(1060+i*25,685,17,5),i==selected?Accent:Panel);
        }

        void QuickMatch()
        {
            GUI.Label(new Rect(60,183,1160,50), "PARTIDA RÁPIDA", title);
            Fill(new Rect(60,263,500,190), new Color32(30,80,160,255));
            Fill(new Rect(720,263,500,190), new Color32(163,65,47,255));
            GUI.Label(new Rect(60,263,500,190), "AZUL  •  Você", centered);
            GUI.Label(new Rect(720,263,500,190), "CORAL  •  CPU", centered);
            GUI.Label(new Rect(560,263,160,190), "VS", centered);
            GUI.Label(new Rect(60,467,1160,45), "11 × 11  /  4 minutos de bola em jogo", small);
            if(Card(new Rect(720,540,500,80), "ENTRAR EM CAMPO  >", true)) StartRequested = true;
            Back();
        }

        void Settings()
        {
            GUI.Label(new Rect(60,185,1160,55), "CONFIGURAÇÕES", title);
            GUI.Label(new Rect(60,264,360,55), "Volume geral", body);
            float next = GUI.HorizontalSlider(new Rect(440,280,560,40),volume,0,1);
            if(Mathf.Abs(next-volume)>.0001f) { volume=next; Save(); }
            GUI.Label(new Rect(1030,264,170,55), Mathf.RoundToInt(volume*100)+"%", body);
            GUI.Label(new Rect(60,369,360,55), "Limite de FPS", body);
            if(Card(new Rect(440,365,260,64), "30 FPS",fps==30)) { fps=30; Save(); }
            if(Card(new Rect(720,365,280,64), "60 FPS",fps==60)) { fps=60; Save(); }
            GUI.Label(new Rect(60,460,1160,55), "As preferências são salvas automaticamente.", small);
            Back();
        }

        void Controls()
        {
            GUI.Label(new Rect(60,185,1160,55), "CONTROLES", title);
            GUI.Label(new Rect(60,250,550,52), "PC", body);
            GUI.Label(new Rect(660,250,550,52), "ANDROID", body);
            string[] pc={"WASD / setas · Movimento","Espaço / E · Passe / Enfiada","J / R · Chute / Cruzamento","Shift / K · Correr / Desarmar","Tab · Trocar jogador"};
            string[] phone={"Analógico · Movimento e mira","Passe / Enfiada · Toque ou arraste","Chute · Segure, mire e arraste","Correr / Desarme · Defesa","Trocar · Selecionar jogador"};
            for(int i=0;i<pc.Length;i++)
            {
                GUI.Label(new Rect(60,305+i*41,585,37),pc[i],small);
                GUI.Label(new Rect(660,305+i*41,560,37),phone[i],small);
            }
            Back();
        }

        void Credits()
        {
            GUI.Label(new Rect(60,185,1160,55), "CRÉDITOS", title);
            GUI.Label(new Rect(60,270,1160,55), "Footera  /  Projeto independente", body);
            GUI.Label(new Rect(60,335,1160,55), "Desenvolvido em Unity", small);
            Back();
        }

        void Back()
        {
            if(Card(new Rect(60,540,280,80), "<  Voltar")) page=0;
        }

        public bool DrawReturnButton()
        {
            InitStyles();
            var old=GUI.matrix;
            GUI.matrix=Layout();
            bool clicked=Card(new Rect(925,35,285,58), "Menu principal");
            GUI.matrix=old;
            return clicked;
        }
    }
}
