# Game Launcher

Launcher pessoal que centraliza jogos de várias plataformas (Steam, Epic,
GOG, EA), mede tempo de gameplay, e (em fases futuras) gera um calendário
de rotina gamer e screenshots automáticos.

## Status atual (Sprint 1 — MVP)

- ✅ Descoberta de jogos instalados da **Steam** (registro do Windows +
  `libraryfolders.vdf` + `appmanifest_*.acf`).
- ✅ Lançar jogos via protocolo `steam://run/{appid}`.
- ✅ Tracking automático de tempo de jogo (polling de processo em background).
- ✅ Persistência em SQLite local (`%LOCALAPPDATA%\GameLauncher\gamelauncher.db`).
- ✅ UI mínima em WPF: lista de jogos, botão "Jogar", tempo total por jogo.
- ⏳ Epic / GOG / EA: ainda não implementados (a arquitetura já está pronta
  para isso — ver `IPlatformScanner`).
- ⏳ Calendário visual: os dados de sessão já são gravados; falta a tela.
- ⏳ Screenshots (manual e automático): próxima fase.

## Estrutura do projeto

```
GameLauncher.sln
src/
  GameLauncher.Core/            domínio: entidades e interfaces, sem dependências externas
  GameLauncher.Infrastructure/  Steam scanner/launcher, process watcher, SQLite
  GameLauncher.App/             UI em WPF (MVVM simples, sem framework externo)
tests/
  GameLauncher.Tests/           testes unitários (xUnit) — hoje cobrindo o parser VDF
```

A regra de dependência é sempre "de fora para dentro": `App` e
`Infrastructure` dependem de `Core`, mas `Core` não conhece nenhum dos
dois. Isso é o que permite trocar/adicionar peças (ex.: um novo
`EpicScanner : IPlatformScanner`) sem mexer no resto do sistema.

## Pré-requisitos

Você já tem os **runtimes** do .NET 10 instalados, mas para compilar
precisa do **SDK** (o runtime sozinho não compila projetos):

1. Baixe e instale o **.NET 10 SDK**: https://dotnet.microsoft.com/download/dotnet/10.0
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

Na primeira execução, clique em **"Atualizar biblioteca (Steam)"** para
escanear seus jogos instalados. Depois é só clicar em **"Jogar"** — o
tempo de jogo é contabilizado automaticamente em segundo plano enquanto
o app estiver aberto.

## Como rodar os testes

```bash
dotnet test
```

## Próximos passos sugeridos

1. Scanners de Epic Games, GOG e EA (implementar `IPlatformScanner` para
   cada um, seguindo o padrão de `SteamScanner`).
2. Tela de calendário/heatmap consumindo `ISessionRepository.GetBetween`.
3. Captura de screenshot manual via hotkey global (`Windows.Graphics.Capture`).
4. Captura automática por intervalo configurável.
5. Capa/ícone dos jogos na lista (hoje `CoverImagePath` já existe no
   modelo, só falta popular e exibir).
