# Footera

Futebol 3D offline em Unity 6 (6000.0.83f1), C# e URP 17.0.4. Você escolhe os dois clubes e controla o time da esquerda em uma partida 11 × 11 de quatro minutos de bola em jogo. O relógio do placar representa 90 minutos. O aro amarelo identifica o jogador sob seu controle.

## Menu principal

Em **Jogar agora**, escolha cada lado separadamente. As setas de cima mudam o país e a liga. As de baixo alternam os clubes. O botão central inverte os lados. Toque em Titular ou Reserva para vestir o time de linha. Goleiro mostra uma prévia e mantém a escolha indicada pela marca de seleção.

O menu salva os clubes e uniformes ao entrar em campo, além do volume e do limite de 30 ou 60 FPS. No PC, navegue com setas ou Tab e confirme com Enter. Esc volta ou pausa. Na tela inicial, um jogador de linha sorteado entre os clubes disponíveis executa seis movimentos em ordem variável. A cena é suspensa nas outras telas e liberada ao iniciar a partida. Se os shaders da abertura não forem compatíveis, o menu usa a imagem do estádio.

Veja os [20 clubes, OVRs, planos e créditos](CLUBES.md).

## Jogar no Editor

Abra a raiz do projeto pelo Unity Hub, aguarde a importação e abra **Assets/Footera/Scenes/Match.unity**. Pressione **Play**. A configuração inicial do URP é criada na primeira importação. Para reaplicá-la, use **Footera > Initialize project**.

| Ação | PC | Android em paisagem |
| --- | --- | --- |
| Mover ou indicar a direção do passe | WASD ou setas | Analógico esquerdo |
| Caminhar | Alt + movimento | Incline parcialmente o analógico |
| Passe normal ou forte | Espaço para o normal | Toque em Passe ou arraste para a direita para o forte |
| Passe alto | R fora da ponta | Arraste Passe para cima |
| Enfiada rasteira ou aérea | E para rasteira | Toque em Enfiada ou arraste para cima para lançar na corrida |
| Cruzar | R alto, L + R rasteiro na ponta | Arraste Passe para a esquerda para cruzar alto ou para baixo na ponta para cruzar rasteiro |
| Escanteio | Mire, carregue J e solte. Ctrl + J para mais altura, I rasteiro ou Espaço curto | Carregue Cruzar e solte. Arraste para cima para mais altura ou para baixo para cruzar rasteiro. Toque em Curto para passe curto |
| Cabeceio ou voleio | Solte J antes do contato. Espaço para desviar a um companheiro | Solte Chute antes do contato. Passe para desviar a um companheiro |
| Chute normal ou superchute | J para o normal | Toque em Chute ou arraste para a direita para o superchute |
| Rasteira | Segure e solte I | Deslize para baixo ao soltar Chute |
| Colocada | Segure L ao soltar J | Arraste Chute para a esquerda |
| Cobertura | Segure Ctrl ao soltar J | Arraste Chute para cima |
| Sprint / proteger | Shift / L | Correr / Proteger |
| Conter e acompanhar | Segure L na defesa | Segure Pressão e ajuste a direção |
| Desarmar em pé | K | Desarme |
| Carrinho | Shift + K | Segure Correr e toque em Desarme |
| Falta | WASD, clique ou arraste na bola, carregue J | Mire no analógico, arraste o ponto vermelho e carregue Chute |
| Falta curta ou cruzada | Espaço ou R | Passe ou Cruzar |
| Saltar com a barreira | K | Pular |
| Bater pênalti | WASD e J | Analógico e Chute |
| Defender pênalti | Segure A ou D durante a corrida | Segure o analógico para o lado do mergulho até a batida |
| Trocar de marcador | Tab | Trocar |
| Jogar novamente após o apito final | Enter | Jogar novamente |

No celular, use o analógico para mirar enquanto mantém o botão pressionado para carregar a força. Arraste a partir do ponto em que encostou, confira a ação acima dos botões e solte para executar. Pequenos movimentos contam como toque. Volte ao ponto inicial antes de soltar para retornar à ação normal. Fora da ponta, arrastar Passe para baixo mantém o passe normal. O superchute ganha velocidade e exige mais precisão.

Aponte antes de passar para escolher um companheiro naquela direção. O controle troca para o destinatário. Durante a recepção, aponte e toque em passe ou chute para jogar de primeira. Para tabelar, aponte de volta para quem fez o passe. A direção lateral no chute ajusta a mira dentro da baliza. A bola livre pode ser dominada ou interceptada pelos dois times. Na ponta, cruze antes de chegar à área para adiantar a bola na corrida do atacante. No escanteio, uma carga maior favorece o segundo poste. O salto é automático e depende do alcance e do tempo de chegada. Laterais e tiros de meta usam reposição simplificada com a bola no pé.

Nas faltas, o ponto de contato deslocado para os lados curva a bola. A altura do ponto altera a elevação e a queda do chute. A linha pontilhada mostra o início da trajetória. Na falta indireta, outro jogador precisa tocar na bola para valer gol.

No pênalti, pressione Chute quando o círculo estiver pequeno e solte ao atingir a força desejada. Ao defender, deixe o analógico centralizado para ficar no meio. O árbitro sinaliza vantagem e pode voltar à falta se o lance perder a vantagem nos primeiros segundos.

## Build

Instale os módulos de Windows ou Android (SDK, NDK e OpenJDK) no Unity Hub. O projeto inclui a cena Match na lista de build. O alvo Android usa ARM64, IL2CPP e orientação horizontal.

O workflow manual **Actions > Build Footera > Run workflow** aceita Android ou StandaloneWindows64. Configure UNITY_LICENSE, UNITY_EMAIL e UNITY_PASSWORD nos secrets conforme o licenciamento GameCI. O artifact contém o APK de desenvolvimento ou a pasta do executável Windows.

## Desempenho

O jogo solicita 60 FPS e simula a partida a 60 passos por segundo. A IA reavalia as prioridades coletivas a cada 80 ms e quando muda a posse, a fase da bola ou o controle manual. Os ajustes de formação são escalonados por jogador. O campo usa uma malha estática e os atletas compartilham malhas e material. A taxa de quadros efetiva depende de medição no dispositivo.

## IA coletiva

Os dois times usam o mesmo planejamento. Um jogador pressiona a bola e outro cobre a jogada. Os demais acompanham infiltrações, fecham linhas de passe e recompõem a equipe. O goleiro compara o tempo de chegada à bola com o de atacantes e companheiros. Depois de um mergulho, precisa recuperar o equilíbrio.

Na defesa, o analógico mantém o controle do jogador próximo à jogada. Se você soltar os comandos, ele volta a participar da marcação. Os companheiros podem iniciar um desarme mesmo enquanto você controla outro atleta. No ataque, procure as duas opções de apoio e observe a corrida de quem acabou de passar.

No Editor, **Footera > Run gameplay checks** testa gestos, multitoque, trajetórias e lances isolados, incluindo marcação, transições, tabelas, saídas e rebotes. **Footera > Run full match checks** simula seis partidas com entradas de teste e registra as tentativas de desarme dos companheiros, as interceptações da equipe e os chutes adversários. Esses comandos não medem a taxa de quadros do aparelho.

## Áudio do estádio
Torcida ambiente em loop com intensidade contextual, reações a gols e oportunidades, passes, chutes, domínios, passos, quique, trave, rede e apitos. Os efeitos são sintetizados localmente uma vez no início da partida, sem downloads ou dependências adicionais. São provisórios e podem ser trocados por gravações originais/licenciadas. O áudio observa eventos da simulação sem alterar a jogabilidade.

## APKs atualizáveis no Android
O pacote permanece `com.footera.game`. O workflow oficial no Evergrove-unityport gera um versionCode crescente por minuto UTC, assina o APK com uma chave persistente e verifica o certificado antes de disponibilizá-lo. Configure o secret de repositório `FOOTERA_SIGNING` com quatro linhas: alias, senha do keystore, senha da chave e keystore em Base64 (linha única). Guarde um backup privado e nunca substitua a chave entre releases. Se possuir a chave dos APKs anteriores, use-a; sem a mesma chave, o primeiro APK assinado com uma chave nova pode exigir reinstalação. Builds locais de debug não são destinadas a atualizar APKs de distribuição. O workflow Android direto neste repositório usa a mesma configuração quando o mesmo secret é cadastrado nele.

### Torcida gravada
Coloque `StadiumCrowd.ogg` em `Assets/Footera/Resources/Audio/`. O áudio usa uma mixagem circular com transições sobrepostas. Quando o arquivo está presente, todas as reações de torcida modulam o volume dessa faixa e os sons sintetizados de torcida são desativados. Os efeitos de campo permanecem. Sem o arquivo, o áudio anterior é usado como fallback.

A faixa de torcida usa loop nativo contínuo durante toda a partida (inclusive reposições, gols e reinícios), com prioridade de voz elevada. A duração da gravação não limita a duração da partida; a reprodução não é reiniciada em cada gol.
