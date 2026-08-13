# Game Launcher

Launcher pessoal que centraliza jogos de várias plataformas (Steam, Epic,
GOG, EA), mede tempo de gameplay, e (em fases futuras) gera um calendário
de rotina gamer e screenshots automáticos.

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
- ⏳ Calendário visual: os dados de sessão já são gravados; falta a tela.
- ⏳ Screenshots (manual e automático): próxima fase.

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

1. Tela de calendário/heatmap consumindo `ISessionRepository.GetBetween`.
2. Captura de screenshot manual via hotkey global (`Windows.Graphics.Capture`).
3. Captura automática por intervalo configurável.
4. Capa/ícone dos jogos na lista (hoje `CoverImagePath` já existe no
   modelo, só falta popular e exibir).
5. Suporte a jogos "avulsos" (fora de qualquer plataforma) — permitir o
   usuário apontar manualmente o `.exe` de um jogo pra ser rastreado junto
   com o resto da biblioteca (ex.: jogos comprados via disco/instalador
   próprio, como os NFS antigos que apareceram no scan da EA).
