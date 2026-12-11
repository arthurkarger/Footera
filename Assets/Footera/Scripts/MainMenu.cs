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
        float volume;
        GUIStyle heading, title, body, small, button, disabled, centered;
        public bool StartRequested { get; private set; }

        public MainMenu()
        {
            volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
            fps = PlayerPrefs.GetInt(FpsKey, 60) == 30 ? 30 : 60;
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
            GUI.Label(new Rect(54,28,650,84), "FOOTERA", heading);
            GUI.Label(new Rect(60,105,650,30), "THE BEAUTIFUL GAME", small);
            Fill(new Rect(60,148,1160,2), Accent);

            if(page == 0) Home();
            else if(page == 1) QuickMatch();
            else if(page == 2) Settings();
            else if(page == 3) Controls();
            else Credits();

            GUI.Label(new Rect(60,658,750,35), "OFFLINE  /  " + Application.version, small);
            GUI.matrix = old;
        }

        void Home()
        {
            if(Card(new Rect(60,185,550,105), "PARTIDA RÁPIDA  >", true)) page = 1;
            Card(new Rect(60,308,265,88), "Treinamento · futuro", false, false);
            Card(new Rect(345,308,265,88), "Copas · futuro", false, false);
            if(Card(new Rect(60,414,265,85), "Configurações")) page = 2;
            if(Card(new Rect(345,414,265,85), "Controles")) page = 3;
            if(Card(new Rect(60,517,550,70), "Créditos")) page = 4;

            Fill(new Rect(644,185,576,402), Panel);
            GUI.Label(new Rect(674,197,510,48), "MATCHDAY", title);
            var field = new Rect(690,262,484,252);
            Fill(field, new Color32(39,80,58,255));
            for(int i=0;i<8;i+=2) Fill(new Rect(field.x+i*field.width/8,field.y,field.width/8,field.height), new Color32(47,90,64,255));
            var line = new Color32(183,215,183,180);
            Fill(new Rect(field.x+10,field.y+10,field.width-20,2),line);
            Fill(new Rect(field.x+10,field.yMax-12,field.width-20,2),line);
            Fill(new Rect(field.x+10,field.y+10,2,field.height-20),line);
            Fill(new Rect(field.xMax-12,field.y+10,2,field.height-20),line);
            Fill(new Rect(field.center.x-1,field.y+10,2,field.height-20),line);
            GUI.Label(new Rect(674,529,510,38), "11 × 11   /   Futebol offline", small);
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
