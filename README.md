# Penguin

Launcher pessoal (nome do projeto: **Penguin**) que centraliza jogos de
várias plataformas (Steam, Epic, GOG, EA), mede tempo de gameplay, gera
um calendário de rotina gamer e tira screenshots (manuais e automáticos)
da sua jornada pelos jogos.

> O nome do código (namespace/projeto/solution) foi migrado de
> `GameLauncher.*` para `Penguin.*`, incluindo a pasta de dados
> (`%LOCALAPPDATA%\Penguin`, antes `%LOCALAPPDATA%\GameLauncher`). Dados
> salvos numa instalação anterior (banco SQLite, `settings.json`, capas em
> cache, screenshots) não são migrados automaticamente — precisam ser
> movidos manualmente da pasta antiga para a nova se você já usava uma
> versão de antes dessa migração.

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
- ✅ Persistência em SQLite local (`%LOCALAPPDATA%\Penguin\penguin.db`).
- ✅ Jogos avulsos: adicionar manualmente qualquer `.exe` (card "Adicionar
  Jogo" no final da grade), renomear (clique direito, jogos manuais) e
  remover jogos da biblioteca (não desinstala nada, só tira do nosso
  controle).
- ✅ Screenshots: manual via atalho global (`F9`, funciona mesmo
  com o jogo em foco) e automático em intervalo configurável (5/10/15/30/60
  min) enquanto algum jogo estiver rodando. Guardados em pasta por jogo
  (`%LOCALAPPDATA%\Penguin\Screenshots\<nome do jogo>`). Ver nota de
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
  ao abrir o app, cacheada localmente (`%LOCALAPPDATA%\Penguin\Covers`).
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
  (`Penguin.App.Localization.Loc`, ver comentário na classe pra por
  que não é `.resx`: trocar de idioma em tempo real com `.resx` exige
  mexer na culture da thread e não atualiza bindings já na tela sozinho).
  A descrição da Steam agora também respeita esse idioma: muda o idioma
  do app e a próxima vez que a página de um jogo abrir ela é rebuscada no
  idioma novo (mesmo com o cache de 1 dia ainda "fresco" — ver
  `Game.DescriptionLanguage`), ao contrário de antes, que sempre buscava
  em `brazilian` fixo.
- ✅ **Rodar em segundo plano + iniciar com o Windows**: checkbox nas
  Configurações liga uma entrada em `HKCU\...\CurrentVersion\Run` (sem
  precisar de admin), que abre o app direto minimizado na bandeja do
  sistema no login (flag `--minimized`). O ícone da bandeja (menu de
  clique direito: abrir a janela / sair de verdade) fica presente sempre
  que o app está rodando, não só quando iniciado assim. Fechar a janela
  pelo X agora só esconde pra bandeja — sair de verdade só pelo menu da
  bandeja, que é o único jeito que realmente para o `ProcessWatcher` e o
  screenshot automático (que continuam rodando normalmente com a janela
  escondida, já que nunca dependeram dela estar visível).
- ✅ **Galeria de screenshots (aba Memórias)**: nova aba na barra lateral,
  entre Biblioteca e Calendário — busca por nome do jogo, screenshots
  agrupadas por jogo (mais recente primeiro), sem precisar entrar na
  página de detalhes jogo por jogo. Clique numa miniatura abre um
  visualizador em tela cheia dentro do próprio app (setas pra navegar
  entre as fotos visíveis no momento); clique direito oferece "Abrir por
  fora" no visualizador de imagens padrão do Windows. Recarrega sozinha
  toda vez que a aba é aberta, então screenshots tiradas com o app
  rodando aparecem sem precisar reiniciar.
- ✅ **Detecção automática de captura quebrada, por jogo**: o
  `AutoScreenshotScheduler` acompanha o resultado de cada tentativa
  automática. Se não conseguir achar a janela do jogo em 3 tentativas
  seguidas (ex.: launcher manual cujo processo real roda num filho
  separado), desativa a captura automática sozinho só pra aquele jogo
  (a manual, F9, continua funcionando) e avisa na barra de status. Se as
  últimas 3 capturas automáticas saírem com conteúdo idêntico (sinal de
  frame travado — ver nota de fullscreen exclusivo abaixo), mostra um
  aviso na página do jogo em vez de desativar sozinho (mais fácil dar
  falso positivo numa tela naturalmente parada). Os dois estados ficam
  visíveis e reversíveis na página de detalhes do jogo.
- ✅ **Captura via NVIDIA Overlay (resolve fullscreen exclusivo)**: novo
  modo de captura, escolhido em Configurações > Screenshots > "Modo de
  captura" (Padrão/NVIDIA Overlay) — vale tanto pro atalho manual (F9)
  quanto pra captura automática. Em vez de ler a tela por conta própria,
  simula o atalho de screenshot do NVIDIA Overlay (`Alt+F1`) e reaproveita
  o PNG que a própria NVIDIA salva, direto do driver da GPU — não sofre
  do "frame travado" em fullscreen exclusivo (ver nota abaixo), já que
  não depende do compositor do Windows. A pasta usada pela NVIDIA varia
  por jogo (nem sempre é o nome do executável — ex.: GTA V salva em
  "Grand Theft Auto V Enhanced") e é detectada automaticamente (por onde
  o arquivo novo aparece) e cacheada por jogo; dá pra corrigir na mão
  pelo menu de contexto ("Selecionar pasta de screenshots da NVIDIA...")
  se a detecção errar. Exige GPU NVIDIA com o Overlay habilitado e o
  atalho no padrão (`Alt+F1`). O app detecta sozinho se o PC tem como usar
  (placa NVIDIA pelo registro + NVIDIA app / GeForce Experience instalado):
  sem isso a opção fica apagada nas Configurações com a explicação, e uma
  preferência salva por NVIDIA Overlay captura em Padrão sem ser apagada
  (volta sozinha se a detecção mudar). Se o Overlay está ligado e o atalho é
  o padrão não dá pra saber de fora; a linha de status avisa pra conferir.
- ✅ **Pasta de screenshots configurável**: em Configurações > Screenshots
  > "Pasta das screenshots", dá pra apontar outro disco/pasta pras
  próximas capturas (útil se a biblioteca de screenshots crescer muito —
  ver nota real de uso abaixo). Ao trocar, o app pergunta se você quer
  mover as screenshots já salvas pra lá também (`ScreenshotFolderMigrator`
  move os arquivos — funciona entre discos diferentes — e atualiza o
  caminho de cada uma no banco) ou só usar a nova pasta dali pra frente,
  deixando as antigas onde estão (continuam abrindo normal, já que o
  caminho salvo é absoluto).
- ✅ **Apagar screenshot pelo app, com seleção múltipla**: menu de
  contexto ("Apagar screenshot") e um botão de lixeira dentro do
  visualizador em tela cheia, tanto na página do jogo quanto na galeria
  de Memórias — apaga o arquivo do disco e o registro no banco, sem
  precisar abrir o Explorer pra limpar aquela captura de tela de
  carregamento sem graça. Dá pra marcar várias de uma vez com
  `Ctrl+clique` (destaque azul na miniatura) e apagar todas juntas com
  `Delete`, com confirmação mostrando a quantidade.
- ✅ **Miniaturas rápidas (sem engasgo)**: página do jogo, galeria de
  Memórias e "Lembranças" do Calendário abriam com uma travadinha
  perceptível quando havia muitas screenshots — três causas encontradas
  e corrigidas juntas: (1) cada miniatura era decodificada a partir do
  arquivo original full-res de forma síncrona na UI, mesmo pedindo uma
  largura pequena ao WPF (que ainda processa o arquivo inteiro primeiro)
  — agora existe um cache em disco de miniaturas JPEG pequenas
  (`%LOCALAPPDATA%\Penguin\ThumbnailCache`), carregado em background;
  (2) a checagem de "o arquivo ainda existe?" (limpeza de screenshots
  órfãs) rodava um `File.Exists` síncrono pra cada uma antes mesmo de
  começar a carregar qualquer miniatura — foi pro background também; (3)
  a causa maior: as grades usam `WrapPanel`, que não faz virtualização de
  UI no WPF — populá-las de uma vez força montar/organizar centenas de
  elementos visuais numa única passada síncrona de layout. Resolvido
  populando em lotes pequenos, cedendo o controle pro WPF desenhar entre
  cada um — a grade cresce visivelmente em vez de travar até o fim.
- ✅ **Visualizador sem vazamento de memória, e em resolução nativa**: a
  imagem em tela cheia (`FullImage`) ficava cacheada pra sempre em cada
  screenshot visitada — navegar pelas setas acumulava uma imagem full-res
  por foto, chegando a ~800MB num teste com poucas fotos. Corrigido
  soltando a imagem da foto anterior sempre que a selecionada muda (seta,
  trocar de foto, fechar); decodificar de novo ao reabrir a mesma foto é
  rápido (uma imagem por vez, não centenas). De quebra, o visualizador
  também passou a decodificar em **resolução nativa** (antes limitava a
  1920px de largura, perdendo detalhe de verdade em screenshots mais
  largas — comum em capturas 4K/NVIDIA) e mostra a resolução (`1920×1080`)
  junto com data/legenda no rodapé.
- ✅ **Atalho de screenshot manual configurável**: em Configurações >
  Screenshots, clique no botão que mostra o atalho atual e pressione a
  nova combinação (`Esc` cancela) — antes era sempre fixo em `F9`. Recusa
  combinações sem nenhum modificador (Ctrl/Alt/Shift/Win) que não sejam
  tecla de função, pra não sequestrar uma tecla comum no sistema inteiro
  enquanto o app estiver aberto.
- ✅ **Marcar jogo como desinstalado**: alternativa a "Remover da
  biblioteca" pra quando o jogo não está mais instalado, mas você quer
  manter a história dele — clique direito no jogo (ou o botão na própria
  página de detalhes) → "Marcar como desinstalado". Some da grade por
  padrão (checkbox "Mostrar desinstalados", ao lado de "Mostrar
  ocultos") e não pode mais ser lançado, mas tempo de jogo, screenshots e
  campanhas continuam salvos e visíveis normalmente. Diferente de
  ocultar, um rescan que reencontra o jogo instalado desmarca isso
  sozinho. "Remover da biblioteca" agora só fica acessível pelo menu de
  contexto da grade (mais crítico — apaga tudo permanentemente, com
  confirmação explicando as consequências), não mais pela página de
  detalhes.
- ✅ **Seleção manual de processo**: pra quando o detector automático não
  acha (ou acha errado) o executável dentro da pasta do jogo — ex.: jogo
  lançado por um launcher que abre o processo de verdade em outra pasta.
  Menu de contexto do jogo → "Selecionar processo em execução...": escolhe
  numa lista dos processos com janela aberta no momento (com busca por
  nome/título), ou informa o PID diretamente como alternativa. O caminho
  do executável encontrado é salvo como correção manual (mesmo mecanismo
  de "Alterar executável...") e passa a ser usado pra detectar sessões
  daquele jogo dali em diante.
- ✅ **Base visual nova e barra superior da biblioteca**: paleta, raios e
  estilos centralizados no `App.xaml` (botões e busca em pílula, chips,
  interruptores, ícones); barra lateral com ícones e item ativo em pílula;
  busca com "Buscar..." dentro, botão de filtros (com selo da quantidade de
  filtros ativos) que abre um popup com plataforma, ordenação, jogos por
  linha (a largura do card se adapta à janela) e ocultos/desinstalados, e
  "Atualizar" como ícone cuja setinha gira enquanto a biblioteca é
  reescaneada em segundo plano. Memórias, Calendário e Configurações ainda
  estão no visual antigo por dentro (ver próximos passos).
- ✅ **Tela cheia real no visualizador de prints** (F11): liga o modo imersivo e a janela
  passa a cobrir o monitor inteiro, barra de tarefas incluída; F11 ou Esc voltam ao estado de
  antes (normal ou maximizado), e fechar o visualizador também sai da tela cheia.
- ✅ **Fundo da página do jogo pré-borrado**: o hero e a capa deixaram de usar `BlurEffect` ao
  vivo. Na primeira vez o app desfoca a imagem na CPU (box blur em 3 passadas, numa thread de
  background) e guarda em `%LOCALAPPDATA%\Penguin\BlurCache` (JPEG pequeno: hero em 1280 px,
  capa em 320 px, além da claridade/detalhe já analisados); das próximas vezes só lê o arquivo.
  Medido nesta biblioteca: gerar leva ~70-80 ms por hero e ~20 ms por capa, ler do cache
  ~0,1 ms, e cada arquivo pesa ~14-42 KB (contra ~1,5 MB do hero original).
- ✅ **Tutorial de primeiro uso**: na primeira vez que a janela aparece, um cartão de
  boas-vindas deixa o usuário escolher entre fazer o passeio ou "Agora não". O passeio escurece
  o app e ilumina uma parte por vez, com um balão explicando (biblioteca, busca e filtros,
  Memórias, Calendário, bandeja e Configurações); troca de aba sozinho, setas ← → navegam e Esc
  sai. Dá pra refazer em Configurações → Tutorial. As dicas escritas antigas saíram das telas e
  viraram esses passos. Os alvos são marcados com a propriedade anexada `Tutorial.Target`.
- ✅ **Pílula de status no rodapé** (no lugar do texto em itálico e da barrinha com brilho): resumo da
  biblioteca ("55 jogos · 1.562 screenshots"), mensagens de evento por ~5 s (borda verde = feito, âmbar
  = aviso, vermelha = erro; avisos e erros ficam ~15 s, com fundo âmbar/vermelho), "Abrindo Hades…"
  com um arco azul girando sobre um anel fraco (até 90 s) e, com o jogo rodando, ponto verde + nome +
  "jogando há 12 min". Cada informação nova entra subindo uns pixels e aparecendo (~0,3 s, uma vez; os
  relógios da animação são soltos no fim). Só o arco girando anima continuamente, e só enquanto está
  na pílula e a janela está à vista; o relógio do jogo atualiza em minutos de
  propósito (a janela é transparente e redesenhada por software: atualizar a cada segundo custava ~1% de
  CPU). Medido: ~0-0,3% de CPU parado, com jogo rodando, visível ou na bandeja.
- ✅ **Menos memória**: com ~1500 screenshots e 55 jogos o app usava ~900 MB. As miniaturas
  das galerias (Memórias, Calendário, página do jogo) agora só ficam na RAM enquanto estão
  perto da área visível (uma tela de folga), e saem do cache de disco em ~2 ms quando voltam;
  a capa do card é decodificada em 400 px (a página do jogo carrega a sua em 900 px). Resultado:
  ~450 MB com o app aberto, e ~10-20 MB de memória em uso quando ele está na bandeja (5 s
  depois de a janela sumir ele faz uma coleta e devolve ao Windows as páginas sem uso). Essa
  limpeza se repete sozinha quando o menu da bandeja fecha, quando uma sessão de jogo termina e
  a cada 30 s enquanto a memória em uso passar de ~40 MB com tudo escondido (jogo rodando com
  screenshots, por exemplo), então a memória não fica "presa" no valor alto depois de atividade.
- ✅ **Esconder a janela durante o jogo** (Configurações → Inicialização, ligado por padrão): 1
  minuto depois de um jogo começar, se a janela está aberta e o usuário não está nela, ela vai
  pra bandeja (o app segue contando tempo e tirando prints) e volta quando o último jogo fecha.
  Só volta se foi o app que a escondeu; não esconde com o tutorial aberto.
- ✅ **Botões da janela no visualizador**: nos temas claros eles ficavam quase invisíveis sobre o
  visualizador (sempre escuro); enquanto ele está aberto usam as cores do tema escuro.
- ✅ **Importar horas da Steam** (Configurações → Dados): lê o `localconfig.vdf` que a
  própria Steam mantém em `userdata\<id>\config` (campo `playtime`, em minutos; sem API key
  nem internet, e com várias contas vale o maior valor). Só vem o total acumulado, sem dia
  a dia, então entra como "tempo anterior ao Penguin": soma no total do jogo (e no tempo da
  campanha), mas não aparece no Calendário. O valor é sempre "total da Steam menos o que o
  Penguin mediu", então repetir não conta em dobro. Fica numa tabela própria
  (`imported_playtime`), apagada junto com "Resetar tempos"/remover o jogo. A Web API
  (`playtime_forever`) ficou de fora: exigiria API key e SteamID64 e dá o mesmo dado.
- ✅ **Favoritar screenshots**: estrela no canto superior esquerdo da miniatura
  (aparece com o mouse em cima e fica dourada, sempre visível, quando favorita),
  também pelo menu de contexto e pelo botão de estrela do visualizador. Vale pra
  todas as marcadas com Ctrl+clique. Chip "Favoritas" nas Memórias e nas Lembranças do
  Calendário, combinado com o filtro de tags.
- ✅ **Favoritar jogos**: estrela no canto do card (aparece com o mouse
  sobre o card e fica dourada, sempre visível, quando o jogo é favorito),
  também pelo menu de contexto ("Favoritar"/"Remover dos favoritos"), e
  filtro "Só favoritos" no popup de filtros. Como ocultar, é preferência
  sua: um rescan das plataformas não desfaz.
- ✅ **Ordenação "Jogados recentemente"**: nova opção no popup de filtros,
  usando o fim da sessão mais recente de cada jogo (um jogo aberto agora
  conta como jogado agora e sobe pro topo na hora); jogos nunca jogados
  ficam no fim, em ordem alfabética.
- ✅ **Status do jogo**: jogando, backlog (comprado/instalado mas ainda não
  começou), zerado, abandonado e "com os amigos" (só joga em grupo).
  Marcado à mão (nada é inferido sozinho, nem de campanha concluída): pelo
  menu de contexto do card (submenu "Status") ou pelo botão de status da
  página do jogo (uma pílula com o status atual que abre um popup com as
  opções). Aparece como selo colorido no card e vira filtro no popup de
  filtros. Preferência sua, como favoritar: um rescan não desfaz. O popup
  de filtros rola por dentro quando tem conteúdo demais, com "Limpar
  filtros" fixo embaixo.
- ✅ **Tags nas screenshots**: tags com nome e cor própria. Criam-se pelo
  botão "+ Tag" (popup "Nova tag": nome + paleta fixa, ou o círculo
  tracejado de arco-íris pra uma cor livre, com as 3 últimas cores livres
  guardadas). Apagam-se pelo botão "Apagar tag" (modo: clicar numa tag a
  apaga, Esc/clicar fora cancela) ou com o botão do meio do mouse na tag.
  Ligam-se pelo clique direito (submenu "Tags", que só aparece quando já
  existe alguma tag), pelo botão de etiqueta do visualizador, ou clicando
  na tag com screenshots marcadas (aplica no grupo em vez de filtrar).
  Aparecem como etiquetas coloridas nas miniaturas (texto preto em cores
  claras) e viram chips de filtro nas Memórias ("Todas" + uma por tag).
- ✅ **Memórias rápida e redesenhada**: a galeria atualiza só o que mudou
  (abrir a aba passou de segundos a milissegundos com ~1500 prints, e
  aplicar/remover tag não refaz mais tudo). Busca em pílula, miniaturas
  arredondadas com anel/check na seleção; Ctrl+clique marca, Ctrl+Shift+
  clique marca o intervalo, Esc ou clicar num espaço vazio desfaz.
- ✅ **Página do jogo nova**: o fundo é o "hero" do jogo (SteamGridDB,
  com a CDN da Steam e a capa borrada como alternativas), inteiro e sem
  zoom, e se ajusta sozinho pra manter o texto legível (escurece conforme a
  claridade e desfoca conforme o detalhe, com degradê lateral e painel
  atrás da descrição). Botões em pílula; as opções ficam num botão redondo
  "⋯" no topo (status, favorito, oculto, modo desinstalado e screenshots
  automáticas), com o status como etiqueta sob o título quando existe.
- ✅ **Calendário redesenhado (visual novo)**: mapa de calor discreto nos
  dias (mais horas = fundo mais intenso), hoje em âmbar, Mês/Ano em
  controle segmentado, resumo da seleção em cartões, e na visão Ano um
  selo "🏆 N" por mês com um botão "🏆 N zerados" que abre a lista num
  popup. Ctrl+Shift+clique soma um intervalo à seleção; Esc ou clique fora
  desfaz. Lembranças sempre da mais antiga pra mais recente.
- ✅ **Visualizador de prints novo** (Memórias, Calendário e página do
  jogo): fundo com a própria print desfocada, botões de vidro, contador,
  legenda editável no lugar (clique nela), tags, jogo/data/resolução e
  faixa de miniaturas. Teclado: ← → ou A D navegam, Home/End, Delete apaga,
  F ou duplo clique entra no modo imersivo (a print ocupa a janela; os
  controles aparecem ao mexer o mouse), Esc sai.
- ✅ **Legenda em popup** ancorado na miniatura (Ctrl+Enter salva, Esc
  cancela) e **seleção de processo** em cartão com abas Lista / Por PID,
  selo "provável" no processo parecido com o jogo.
- ✅ **Detalhes de acabamento**: menus de contexto e dicas (tooltips)
  escuros e arredondados em todo o app; a biblioteca lembra a ordenação e
  o "jogos por linha" da última vez.
- ✅ **Popups e diálogos no estilo do app**: Renomear jogo, Adicionar jogo
  (escolhe o `.exe`, depois nome + executável com "Trocar") e Legenda são
  popups escuros e arredondados, com Cancelar à esquerda e a ação à direita.
  O card "Adicionar Jogo" cresce e fica azul ao passar o mouse. As
  confirmações (remover jogo, apagar prints, resetar tempos...) trocaram o
  `MessageBox` do Windows por um diálogo próprio (`ThemedDialog`): negativo
  em vermelho à esquerda, positivo em verde à direita.
- ✅ **Tags também no Calendário**: as lembranças do período ganham a mesma
  barra de tags das Memórias (filtrar, `+ Tag`, apagar tag), Ctrl/Ctrl+Shift
  + clique marcam prints, e clicar numa tag aplica nas marcadas. Clicar fora
  só desfaz uma coisa por vez (modo apagar tag, depois prints marcadas); a
  seleção de dias/meses só sai pelo Esc ou por "Limpar seleção".
- ✅ **Janela sem a barra nativa do Windows**: cantos arredondados e os
  botões de minimizar/maximizar/fechar desenhados no próprio app, na linha
  do topo de cada tela (com uma barrinha separando dos botões do app).
  Arrastar pela área livre do topo, duplo clique para maximizar, Aero Snap,
  redimensionar pelas bordas e respeito à barra de tarefas ao maximizar.
- ✅ **Configurações redesenhadas**: cartões em duas colunas, interruptores,
  atalho manual como uma tecla e "Zona de perigo" separada. O cartão
  **Dados** reúne exportar/importar o histórico e o backup automático
  (próximo item).
- ✅ **Exportar/importar histórico + backup automático**: Configurações >
  Dados. *Exportar* grava um arquivo JSON com o tempo jogado (sessões), as
  campanhas e as marcações do usuário (oculto, favorito, status), sem
  screenshots, tags nem capas. *Importar* junta esse arquivo ao banco da
  outra máquina sem apagar nada: o `Game.Id` é gerado por máquina, então o
  arquivo identifica o jogo por plataforma + id da plataforma (jogos
  manuais, por nome), e importar o mesmo arquivo de novo não duplica
  sessões nem campanhas (dedup por jogo + início + fim). Marcações só
  ligam (oculto/favorito) ou só entram se o jogo ainda não tem status;
  "desinstalado" não viaja (é um fato de cada máquina). Jogos do arquivo que
  não estão na biblioteca de destino ficam de fora e são listados no
  resumo (instalar/escanear e importar de novo). O **backup automático**
  copia o banco (API de backup do SQLite, segura com o app aberto) para
  `%LOCALAPPDATA%\Penguin\Backups` na abertura do app, no máximo uma vez a
  cada ~20 h, mantendo as últimas 5 cópias; dá pra desligar, abrir a pasta
  e **restaurar** uma cópia pelas Configurações ("Restaurar backup...": confere
  que é um banco do Penguin, reinicia o app e troca o banco na abertura
  seguinte, guardando o estado de antes como `antes-da-restauracao-*.db` na
  pasta de backups).
- ✅ **Menu da bandeja próprio**: clique direito no ícone abre um menu
  escuro com o jogo rodando agora (e há quanto tempo), os 3 últimos jogos
  com botão de jogar, o interruptor das screenshots automáticas, Abrir e
  Sair; clique esquerdo abre o app.
- ✅ **Temas escuro, claro e creme + seguir o Windows**: Configurações > Tema, com troca instantânea (sem reiniciar). Cada tema é um dicionário de cores em `Themes/*.xaml` com as mesmas chaves (`Brush.*`, `Color.*`); as telas usam `DynamicResource`, e o `ThemeManager` troca o dicionário (e a caneta dos ícones vetoriais). "Seguir o Windows" escolhe Claro ou Escuro pelo modo de aplicativos do Windows e acompanha mudanças feitas com o app aberto. O visualizador de prints continua sempre escuro (fica sobre a própria imagem). Sem escolha salva, o app continua no escuro de antes.
- ✅ **Identidade visual nova**: pinguim azul (`Assets/penguin_icon.png` e `app.ico` com 16 a 256 px, usados na janela, na barra lateral, na bandeja e no executável) e o nome "Penguin" em Outfit SemiBold (licença OFL, embutida em `Assets/Fonts`) com "guin" no azul do app e um ponto laranja, a cor do bico (`Brush.Beak`). A fonte vale só para o nome; o resto da interface segue em Segoe UI.
- ✅ **Uso de CPU parado perto de zero**: a verificação de jogos rodando
  lista os processos uma vez por rodada (antes uma vez por jogo), e o brilho
  da barra de status só anima enquanto ela está visível (antes continuava
  rodando escondido depois do primeiro jogo).

### Nota sobre captura de screenshot (fullscreen exclusivo e cor)

A captura usa GDI (`Graphics.CopyFromScreen`/BitBlt). Funciona bem pra
jogos em janela normal ou "tela cheia sem borda", mas **jogos em modo
tela cheia exclusivo de verdade (ex.: Minecraft com F11) capturam sempre
o mesmo frame congelado** (o do último momento em que a janela mudou de
estado — abriu, ganhou foco, etc.), nunca o frame atual. Investigamos a
fundo trocar isso por Windows.Graphics.Capture (a mesma API do Xbox Game
Bar) numa branch separada (`experiment/windows-graphics-capture`,
guardada no GitHub, não mergeada) — e confirmamos que **não é um
problema da técnica de captura, é uma limitação real de como o Windows
compõe apps em fullscreen exclusivo**: tanto captura por janela quanto
por monitor (via Windows.Graphics.Capture) sofrem do mesmo sintoma
nesse modo específico, porque o DWM para de compor ativamente aquela
região da tela enquanto o app está em exclusivo. É o mesmo motivo do
OBS e outras ferramentas de captura recomendarem "tela cheia sem borda"
em vez de tela cheia de verdade. Resolver isso de vez via técnica
própria exigiria algo bem mais invasivo (hook dentro do processo do
próprio jogo, tipo o "Game Capture" do OBS) — descartado por trazer um
risco de detecção por anticheat completamente diferente (injeção de
DLL + hook de API gráfica) do resto do app, que só observa processos
de fora, sem interferir neles.

**Resolvido de outro jeito, sem precisar de hook nenhum**: em vez de
tentar ler a tela por conta própria, o modo de captura "NVIDIA Overlay"
(ver Status atual acima) reaproveita a captura que a própria NVIDIA já
faz direto do driver da GPU — ela não depende do compositor do Windows,
então não sofre dessa limitação. Só funciona com GPU NVIDIA e o Overlay
habilitado; pra quem não tem NVIDIA, a limitação de fullscreen exclusivo
continua valendo pro modo Padrão.

De quebra, a imagem capturada via GDI pode sair um pouco menos saturada
que a tela real (observado mesmo sem HDR ativo — suspeita de perfil de
cor/ICC do monitor não sendo respeitado pelo BitBlt). Não compromete o
objetivo principal (guardar a lembrança).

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
Penguin.sln
src/
  Penguin.Core/            domínio: entidades e interfaces, sem dependências externas
  Penguin.Infrastructure/  scanners/launchers de cada plataforma, process watcher, SQLite
  Penguin.App/             UI em WPF (MVVM simples, sem framework externo)
tests/
  Penguin.Tests/           testes unitários (xUnit)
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
dotnet run --project src/Penguin.App
```

A biblioteca escaneia sozinha ao abrir o app. Clique num jogo pra ver a
página de detalhes (ou clique do meio pra jogar direto) — o tempo de jogo
é contabilizado automaticamente em segundo plano enquanto o app estiver
aberto.

## Como rodar os testes

```bash
dotnet test
```

## Gerar o executável (um único Penguin.exe)

```bash
dotnet publish src/Penguin.App -p:PublishProfile=SingleFile
```

Gera `publish\Penguin.exe` (~175 MB, com o .NET embutido: roda em qualquer Windows 10/11
x64 sem instalar nada; num zip fica com ~70 MB). Sem compressão de propósito: comprimir o
`.exe` reduz o arquivo, mas custa ~130 MB de RAM com o app aberto. As DLLs nativas (WPF, SQLite) vão dentro do `.exe` e são extraídas
para uma pasta temporária na primeira execução, então a primeira abertura é um pouco mais
lenta. Os dados continuam em `%LOCALAPPDATA%\Penguin`, então trocar de executável (ou de
versão) não perde nada. O perfil está em `src/Penguin.App/Properties/PublishProfiles/SingleFile.pubxml`.

## Próximos passos sugeridos

O roadmap original está fechado. Pendente:

1. **Impedir uma segunda cópia aberta.** Hoje não há nenhuma proteção: abrir o Penguin (pelo Iniciar, por
   exemplo) enquanto ele já roda na bandeja sobe uma segunda cópia, com dois ícones na bandeja e duas
   contagens de tempo de jogo. O certo: a segunda abertura só traz a janela da cópia que já roda para
   a frente e se fecha (mutex nomeado + um evento para avisar a primeira cópia).

Ideia que sobrou, se algum dia valer a pena: atualizar as horas da Steam sozinho pela Web API (exige API key e SteamID64).

Avaliados e deixados de fora por ora: aviso de nova versão (o app não é
público), não contar tempo parado (polêmico) e "Executar como
administrador" por jogo (não resolve a detecção de processo de jogos que
já rodam elevados, só serviria pra jogos que exigem admin pra abrir, e
só os lançados direto pelo Penguin).

Todos os itens que vieram de duas semanas de uso real (uma campanha de
+30h em Mafia 3 Definitive Edition, 368 screenshots entre automáticas de
5 em 5 min e manuais — pasta das screenshots, apagar pelo app, engasgo
ao abrir páginas com muitas screenshots, vazamento de memória no
visualizador e atalho configurável) já foram resolvidos, ver Status
atual acima.
