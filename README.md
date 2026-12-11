# Footera

Projeto de futebol 3D offline, com gráficos simples, partidas 11 contra 11 e modo carreira planejado.

## Ambiente
- Unity 6.0 LTS: 6000.0.83f1
- C# / URP 17.0.4
- Android ARM64 e Windows x64; objetivo inicial de 60 FPS (a validar).

## Abrir localmente
Clone o repositório. No Unity Hub, use Add > Add project from disk e selecione sua raiz.
Instale a versão indicada e os módulos Android (SDK/NDK/OpenJDK) e Windows conforme necessário.
Após a importação, use **Footera > Initialize project** para criar a configuração URP,
materiais e a cena inicial de treino. Abra Assets/Footera/Scenes/Training.unity.
Faça commit dos assets gerados e seus arquivos .meta, além das alterações em ProjectSettings e Packages/packages-lock.json.
A cena inicial é estática: campo, câmera, luz, bola e 22 marcadores de jogadores, sem gameplay.
Não apague os assets existentes ao inicializar novamente.

## Build remoto
Em Settings > Secrets and variables > Actions, configure UNITY_LICENSE, UNITY_EMAIL e UNITY_PASSWORD.
Siga https://game.ci/docs/github/activation/ para licenciamento; nunca faça commit de credenciais.
Em Actions > Build Footera > Run workflow, selecione Android ou StandaloneWindows64.
O workflow inicializa o projeto e gera um APK de teste ou uma build para Windows.
O APK usa a assinatura de desenvolvimento; uma assinatura permanente será necessária antes de publicar.
A execução é manual para preservar recursos. Baixe os artifacts na página do run.

## Escopo inicial
1. Movimentação, bola, passes e chutes.
2. IA de posicionamento, 11 contra 11 e regras.
3. Clubes, competições, temporadas e modo carreira.
4. Testes de desempenho no aparelho antes de ampliar gráficos ou sistemas.

Esta base ainda precisa ser importada e compilada pela Unity para validar sua configuração.
