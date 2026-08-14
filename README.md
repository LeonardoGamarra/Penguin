# Game Launcher

Launcher pessoal que centraliza jogos de várias plataformas (Steam, Epic,
GOG, EA), mede tempo de gameplay, gera um calendário de rotina gamer e
tira screenshots (manuais e automáticos) da sua jornada pelos jogos.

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
- ✅ UI mínima em WPF: lista de jogos, botão "Jogar", tempo total por jogo.
- ✅ Jogos avulsos: adicionar manualmente qualquer `.exe` (jogos fora de
  qualquer plataforma, ex.: instalados via disco), e remover jogos da
  biblioteca (não desinstala nada, só tira do nosso controle).
- ✅ Calendário de rotina gamer: janela separada com navegação por dia,
  jogos ordenados do mais jogado pro menos jogado naquele dia. Ainda sem
  polimento visual (funcional primeiro, bonito depois).
- ✅ Screenshots: manual via atalho global (`Ctrl+Alt+F9`, funciona mesmo
  com o jogo em foco) e automático em intervalo configurável (5/10/15/30/60
  min) enquanto algum jogo estiver rodando. Guardados em pasta por jogo
  (`%LOCALAPPDATA%\GameLauncher\Screenshots\<nome do jogo>`), acessível
  pelo botão "Screenshots" na lista. Ver nota de limitação de cor abaixo.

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

Na primeira execução, clique em **"Atualizar biblioteca"** para escanear
seus jogos instalados. Depois é só clicar em **"Jogar"** — o tempo de jogo
é contabilizado automaticamente em segundo plano enquanto o app estiver
aberto.

## Como rodar os testes

```bash
dotnet test
```

## Próximos passos sugeridos

1. Galeria de screenshots dentro do próprio app (hoje só abre a pasta no
   Explorer) — faz mais sentido junto com a passada de design.
2. Capa/ícone dos jogos na lista (hoje `CoverImagePath` já existe no
   modelo, só falta popular e exibir).
3. Passada de design/UX agora que as features principais estão prontas —
   hoje a UI é só funcional.
4. (Opcional, baixa prioridade) Puxar `playtime_forever` da Steam Web API
   pra conferir/corrigir o tempo total exibido daquela plataforma — exige
   API key + SteamID64, e mesmo assim não substitui o tracking local
   (a API não expõe histórico por dia, só o total acumulado).
5. **Migrar captura de screenshot para Windows.Graphics.Capture.** Não é
   só um nice-to-have: o objetivo dos screenshots é registrar memórias
   fiéis da jornada nos jogos, e a técnica atual (GDI) perde saturação de
   cor (ver nota acima). Fica pendente porque exige integração WinRT
   (mais complexa que o resto do projeto), mas está planejado, não só
   cogitado.
