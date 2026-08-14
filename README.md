# Penguin

Launcher pessoal (nome do projeto: **Penguin**) que centraliza jogos de
várias plataformas (Steam, Epic, GOG, EA), mede tempo de gameplay, gera
um calendário de rotina gamer e tira screenshots (manuais e automáticos)
da sua jornada pelos jogos.

> O nome "Penguin" é só a marca visível pro usuário (título da janela,
> ícone, textos da UI, nome do produto no `.exe`). Por baixo o código
> continua com o nome antigo (`GameLauncher.*` como namespace/projeto,
> `%LOCALAPPDATA%\GameLauncher` como pasta de dados) — renomear isso
> também seria uma mudança mecânica grande em quase todo arquivo do
> repositório, sem ganho real pro usuário, e arriscaria a migração dos
> dados já salvos. Ver "Próximos passos" se algum dia isso mudar.

## Status atual

- ✅ Descoberta de jogos instalados: **Steam** (`libraryfolders.vdf` +
  `appmanifest_*.acf`), **Epic Games** (manifests `.item` em JSON), **GOG**
  (registro do Windows) e **EA** (registro de "Programas Instalados", ver
  nota abaixo).
- ✅ Lançar jogos: Steam/Epic via protocolo próprio (`steam://run`,
  `com.epicgames.launcher://...`); GOG/EA via execução direta do `.exe`
  (jogos DRM-free ou sem client obrigatório).
- ✅ Tracking automático de tempo de jogo (polling de processo em
  background, confirmando pelo caminho completo do executável — não só
  pelo nome — para não confundir jogos diferentes).
- ✅ Persistência em SQLite local (`%LOCALAPPDATA%\GameLauncher\gamelauncher.db`).
- ✅ Jogos avulsos: adicionar manualmente qualquer `.exe` (card "Adicionar
  Jogo" no final da grade), renomear (clique direito, jogos manuais) e
  remover jogos da biblioteca (não desinstala nada, só tira do nosso
  controle).
- ✅ Screenshots: manual via atalho global (`Ctrl+Alt+F9`, funciona mesmo
  com o jogo em foco) e automático em intervalo configurável (5/10/15/30/60
  min) enquanto algum jogo estiver rodando. Guardados em pasta por jogo
  (`%LOCALAPPDATA%\GameLauncher\Screenshots\<nome do jogo>`). Ver nota de
  limitação de cor abaixo.
- ✅ **Interface redesenhada**: janela única com barra lateral
  (Biblioteca/Calendário/Configurações), tema escuro completo (dropdowns,
  scrollbar, barra de título via `DwmSetWindowAttribute`), grade de capas
  com hover (zoom + nome sobre gradiente), página de detalhes por jogo
  (clique esquerdo — capa, descrição vinda da Steam, screenshots
  capturadas, jogar/remover), clique do meio lança o jogo direto sem abrir
  a página. Configurações reúne atualizar biblioteca, screenshot
  automático e a API key da SteamGridDB.
- ✅ Capas de jogo: Steam via CDN pública (grátis, sem key); com uma API
  key da SteamGridDB configurada (Configurações), ela passa a decidir a
  capa de **todos** os jogos, Steam incluída (mais confiável — download
  verificado, não só uma URL que pode falhar em silêncio). Busca automática
  ao abrir o app, cacheada localmente (`%LOCALAPPDATA%\GameLauncher\Covers`).
- ✅ **Calendário redesenhado**: visão Mês (grade de dias, jogos do dia,
  seleção múltipla por clique/Ctrl/Shift) e visão Ano (blocos de mês,
  mesma técnica de seleção, resumo do ano sempre visível — tempo total e
  ranking dos jogos mais jogados). Painel de estatísticas do período
  selecionado (tempo total, média, jogo mais jogado, gráfico de barras e
  ranking com medalhas ouro/prata/bronze) se adapta entre dia e mês
  conforme a visão ativa.
- ✅ **Tracking de campanha por jogo**: na página do jogo, um botão que vai
  de "Começo de Campanha" → "Concluir Campanha" (com confirmação) →
  "Campanha Concluída! - Resetar?" (resetar também confirma, e apaga o
  registro anterior de vez — não fica duplicado). Guarda data de início,
  data de fim e o tempo jogado *durante* a campanha (tempo total no fim
  menos tempo total no início, não o total do jogo). O calendário marca o
  dia de início (🚩) e o de conclusão (🏆) de cada campanha, e as
  estatísticas de período (dia/mês na visão Mês, mês(es) na visão Ano) e
  o resumo do ano ganham uma lista de "jogos zerados" (finished) com data
  de conclusão.
- ✅ **Ocultar jogo**: clique direito num jogo → "Ocultar da biblioteca" —
  ele some da grade (checkbox "Mostrar ocultos" na barra de busca revela
  de novo) e para de ter tempo de jogo contado, mas continua instalado e
  cadastrado. Sobrevive a um novo escaneamento das plataformas (não volta
  sozinho a aparecer só porque o jogo continua instalado).
- ✅ **Descrição e capa com cache local de verdade**: a descrição da Steam
  só é buscada da internet na primeira vez que a página do jogo abre (e de
  novo automaticamente depois de 1 dia, ou na hora via botão "Atualizar");
  capas faltantes seguem a mesma regra na busca automática silenciosa
  (jogo sem capa só é tentado de novo depois de 1 dia, "Buscar capas
  faltando" força na hora). De quebra, corrigido um bug real onde
  "Atualizar biblioteca" apagava a capa já cacheada de todos os jogos a
  cada execução (o `Upsert` sobrescrevia com `NULL`), e o idioma da
  descrição trocado de `l=portuguese` (Portugal) pra `l=brazilian`
  (Brasil) — são códigos de idioma separados na API da Steam, e vários
  jogos (Euro Truck Simulator 2, GTA V Enhanced) só têm ficha traduzida
  no segundo.
- ✅ **Idioma português e inglês (i18n)**: seletor de idioma nas
  Configurações (Português/English), com troca instantânea — não precisa
  reiniciar o app. Todo texto fixo da UI (menus, botões, diálogos,
  mensagens de status, Calendário) vem de um dicionário próprio
  (`GameLauncher.App.Localization.Loc`, ver comentário na classe pra por
  que não é `.resx`: trocar de idioma em tempo real com `.resx` exige
  mexer na culture da thread e não atualiza bindings já na tela sozinho).
  A descrição da Steam agora também respeita esse idioma: muda o idioma
  do app e a próxima vez que a página de um jogo abrir ela é rebuscada no
  idioma novo (mesmo com o cache de 1 dia ainda "fresco" — ver
  `Game.DescriptionLanguage`), ao contrário de antes, que sempre buscava
  em `brazilian` fixo.

### Nota sobre captura de screenshot (cor)

A captura usa GDI (`Graphics.CopyFromScreen`), simples e testada com
sucesso até em fullscreen exclusivo (varia por jogo/engine, sem garantia
universal). Limitação conhecida: a imagem capturada pode sair um pouco
menos saturada que a tela real (observado mesmo sem HDR ativo — suspeita
de perfil de cor/ICC do monitor não sendo respeitado pelo BitBlt). Não
compromete o objetivo (guardar a lembrança), mas como o propósito
justamente é registrar essas memórias da forma mais fiel possível, migrar
para Windows.Graphics.Capture é um passo planejado, não só uma opção —
ver item nos próximos passos.

### Nota sobre a EA e lançamento automático

Diferente da Steam e da Epic, o `EaLauncher` **não tenta abrir a EA App
sozinho**. Testamos várias abordagens (espera fixa, espera por janela
visível, `WorkingDirectory` correto) e o jogo sempre falhava com um erro
genérico da própria EA quando o client era aberto pelo nosso processo —
só funciona quando o usuário abre a EA App manualmente. A causa raiz não
foi identificada (suspeita de algo específico de como a EA inicializa
componentes internos dependendo de quem a inicia). Por isso o launcher só
verifica se a EA já está pronta (janela visível) e, se não estiver, pede
pro usuário abrir manualmente antes de tentar jogar de novo.

### Nota sobre o scanner da EA

Diferente do que a documentação da comunidade sugere, a chave de registro
`HKLM\SOFTWARE\WOW6432Node\Origin Games` só lista jogos que o usuário
*possui* (entitlements), não os que estão *instalados* — e o EA App atual
não deixa mais manifests `.mfst` como o Origin antigo. A fonte confiável
acabou sendo o registro padrão de "Programas Instalados" do Windows
(`Uninstall`), filtrando por `Publisher = "Electronic Arts"`. Validado
contra uma instalação real (Need for Speed Rivals).

## Estrutura do projeto

```
GameLauncher.sln
src/
  GameLauncher.Core/            domínio: entidades e interfaces, sem dependências externas
  GameLauncher.Infrastructure/  scanners/launchers de cada plataforma, process watcher, SQLite
  GameLauncher.App/             UI em WPF (MVVM simples, sem framework externo)
tests/
  GameLauncher.Tests/           testes unitários (xUnit)
```

A regra de dependência é sempre "de fora para dentro": `App` e
`Infrastructure` dependem de `Core`, mas `Core` não conhece nenhum dos
dois. Isso é o que permite trocar/adicionar peças (ex.: um novo
`EpicScanner : IPlatformScanner`) sem mexer no resto do sistema.

## Pré-requisitos

1. **.NET 10 SDK**: https://dotnet.microsoft.com/download/dotnet/10.0
   (escolha o instalador "SDK", não "Runtime").
2. Confirme a instalação:

```bash
dotnet --version
```

## Como rodar

```bash
dotnet build
dotnet run --project src/GameLauncher.App
```

A biblioteca escaneia sozinha ao abrir o app. Clique num jogo pra ver a
página de detalhes (ou clique do meio pra jogar direto) — o tempo de jogo
é contabilizado automaticamente em segundo plano enquanto o app estiver
aberto.

## Como rodar os testes

```bash
dotnet test
```

## Próximos passos sugeridos

1. **Rodar em segundo plano + iniciar com o Windows**: hoje o tracking de
   tempo só funciona com o app aberto na tela — diferente da Steam/Epic/
   GOG/EA, que rodam um client em segundo plano o tempo todo. A ideia é:
   - Opção nas Configurações pra iniciar o app junto com o Windows (ex.:
     entrada em `HKCU\...\Run`, ou um atalho na pasta Startup — evitar
     mexer em Serviço do Windows, que exige privilégio de admin e
     complica demais pra esse caso de uso).
   - Ao iniciar (seja pelo boot ou manualmente com uma flag), abrir
     **minimizado pro System Tray** em vez de mostrar a janela principal
     — só um ícone na área de notificação (ícones ocultos), sem GUI
     aparecendo sozinha assustando o usuário no login.
   - Esse ícone precisa de um menu (clique direito): abrir a janela
     principal, e sair do app de verdade (encerrando o `ProcessWatcher`
     também) — hoje fechar a janela provavelmente mata o processo
     inteiro, isso muda.
   - O tracking de tempo (`ProcessWatcher`) e o screenshot automático
     precisam continuar funcionando normalmente com a janela escondida —
     ou seja, esses serviços não podem depender da `MainWindow` estar
     visível/aberta.
   - Implicação técnica: usar `NotifyIcon` (via `System.Windows.Forms`,
     compatível com WPF) pro ícone de bandeja, e mudar `App.xaml`
     (`ShutdownMode`) pra não fechar o app quando a janela principal for
     só escondida em vez de fechada.
2. Galeria de screenshots dentro do próprio app fora da página de
   detalhes (ex.: uma aba dedicada só de memórias, sem precisar entrar
   jogo por jogo).
3. (Opcional, baixa prioridade) Puxar `playtime_forever` da Steam Web API
   pra conferir/corrigir o tempo total exibido daquela plataforma — exige
   API key + SteamID64, e mesmo assim não substitui o tracking local
   (a API não expõe histórico por dia, só o total acumulado).
4. **Migrar captura de screenshot para Windows.Graphics.Capture.** Não é
   só um nice-to-have: o objetivo dos screenshots é registrar memórias
   fiéis da jornada nos jogos, e a técnica atual (GDI) perde saturação de
   cor (ver nota acima). Fica pendente porque exige integração WinRT
   (mais complexa que o resto do projeto), mas está planejado, não só
   cogitado.
