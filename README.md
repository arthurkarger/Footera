# Footera

Futebol 3D offline em Unity 6 (6000.0.83f1), C# e URP 17.0.4. Você controla o Azul contra o Coral em uma partida 11 × 11 de quatro minutos de bola em jogo. O relógio do placar representa 90 minutos. O aro amarelo identifica o jogador sob seu controle.

## Jogar no Editor

Abra a raiz do projeto pelo Unity Hub, aguarde a importação e abra **Assets/Footera/Scenes/Match.unity**. Pressione **Play**. A configuração inicial do URP é criada na primeira importação. Para reaplicá-la, use **Footera > Initialize project**.

| Ação | PC | Android em paisagem |
| --- | --- | --- |
| Mover ou indicar a direção do passe | WASD ou setas | Analógico esquerdo |
| Caminhar | Alt + movimento | Incline parcialmente o analógico |
| Passar | Espaço | Passe |
| Enfiada / lançamento | E / R | Enfiada / segure Correr e toque em Enfiada |
| Chute forte | Segure e solte J | Segure e solte Chute |
| Rasteira | Segure e solte I | Deslize para baixo ao soltar Chute |
| Colocada | Segure L ao soltar J | Solte Chute acima do botão |
| Cobertura | Segure Ctrl ao soltar J | Arraste Chute bem para cima (além de um botão) |
| Sprint / proteger | Shift / L | Correr / Proteger |
| Desarmar perto da bola | K | Desarme |
| Trocar de marcador | Tab | Trocar |
| Jogar novamente após o apito final | Enter | Jogar novamente |

Aponte antes de passar para escolher um companheiro naquela direção. O controle troca para o destinatário. Durante a recepção, aponte e toque em passe ou chute para jogar de primeira. Para tabelar, aponte de volta para quem fez o passe. A direção lateral no chute ajusta a mira dentro da baliza. A bola livre pode ser dominada ou interceptada pelos dois times. Laterais, escanteios e tiros de meta usam reposição simplificada com a bola no pé.

## Build

Instale os módulos de Windows ou Android (SDK, NDK e OpenJDK) no Unity Hub. O projeto inclui a cena Match na lista de build. O alvo Android usa ARM64, IL2CPP e orientação horizontal.

O workflow manual **Actions > Build Footera > Run workflow** aceita Android ou StandaloneWindows64. Configure UNITY_LICENSE, UNITY_EMAIL e UNITY_PASSWORD nos secrets conforme o licenciamento GameCI. O artifact contém o APK de desenvolvimento ou a pasta do executável Windows.

## Desempenho

O jogo solicita 60 FPS e simula a partida a 60 passos por segundo. A IA recalcula o posicionamento aproximadamente oito vezes por segundo. O campo usa uma malha estática e os atletas compartilham malhas e material. A taxa de quadros efetiva depende de medição no dispositivo.

## IA coletiva
A IA avalia opções de apoio, espera, amplitude, infiltração, marcação e cobertura; mantém decisões por intervalos curtos e reorganiza papéis em mudanças de posse. A equipe adversária compara condução, passe, enfiada, lançamento e chute conforme espaço, pressão e trajetória. A simulação usa os sistemas de bola existentes. Os checks do editor incluem atribuição de pressão e transições; o balanceamento deve ser confirmado em partidas reais.

## Áudio do estádio
Torcida ambiente em loop com intensidade contextual, reações a gols e oportunidades, passes, chutes, domínios, passos, quique, trave, rede e apitos. Os efeitos são sintetizados localmente uma vez no início da partida, sem downloads ou dependências adicionais. São provisórios e podem ser trocados por gravações originais/licenciadas. O áudio observa eventos da simulação sem alterar a jogabilidade.
