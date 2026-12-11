# Footera

Futebol 3D offline em Unity 6 (6000.0.83f1), C# e URP 17.0.4. Você controla o Azul contra o Coral em uma partida 11 × 11 de quatro minutos de bola em jogo. O relógio do placar representa 90 minutos. O aro amarelo identifica o jogador sob seu controle.

## Jogar no Editor

Abra a raiz do projeto pelo Unity Hub, aguarde a importação e abra **Assets/Footera/Scenes/Match.unity**. Pressione **Play**. A configuração inicial do URP é criada na primeira importação. Para reaplicá-la, use **Footera > Initialize project**.

| Ação | PC | Android em paisagem |
| --- | --- | --- |
| Mover ou indicar a direção do passe | WASD ou setas | Analógico esquerdo |
| Passar | Espaço | Passe |
| Chutar | J | Chute |
| Desarmar perto da bola | K | Desarme |
| Trocar de marcador | Tab | Trocar |
| Jogar novamente após o apito final | Enter | Jogar novamente |

Aponte antes de passar para escolher um companheiro naquela direção. O controle troca para o destinatário. Solte o direcional para ele se aproximar da bola ou mova-o para disputar o passe. A direção lateral no chute ajusta a mira dentro da baliza. A bola livre pode ser dominada ou interceptada pelos dois times. Laterais, escanteios e tiros de meta usam reposição simplificada com a bola no pé.

## Build

Instale os módulos de Windows ou Android (SDK, NDK e OpenJDK) no Unity Hub. O projeto inclui a cena Match na lista de build. O alvo Android usa ARM64, IL2CPP e orientação horizontal.

O workflow manual **Actions > Build Footera > Run workflow** aceita Android ou StandaloneWindows64. Configure UNITY_LICENSE, UNITY_EMAIL e UNITY_PASSWORD nos secrets conforme o licenciamento GameCI. O artifact contém o APK de desenvolvimento ou a pasta do executável Windows.

## Desempenho

O jogo solicita 60 FPS e simula a partida a 60 passos por segundo. A IA recalcula o posicionamento dez vezes por segundo. O campo usa uma malha estática e os atletas compartilham malhas e material. A taxa de quadros efetiva depende de medição no dispositivo.
