# Investigação 005 — Runtime positivo do ContentPatcher

Data: 2026-12-08. Execução autorizada. Jogo iniciado pelo gerenciador Asher (clique humano em
“Iniciar Jogo”). Nenhuma configuração alterada durante a execução. Vault não acessado. Sem commit.

## 1. Estado inicial e pré-verificações

| Verificação | Resultado |
|---|---|
| `GameFolderPath` (`%APPDATA%\Asher\settings.json`) | `D:\SteamLibrary\steamapps\common\Dust An Elysian Tail` |
| Caminho existe | sim |
| `Asher/patches/` antes do teste | **não existia** |
| `Asher.Patching.ContentPatcher.dll` em `Mods/` | **não existia** |
| DLLs em `Mods/` antes | 5 (DebugEnabler, GraphicsDeprofiler, IntroSkipper, MuteVoiceActing, OverheatDisabler) |
| Hash do artefato autorizado | `7251972E8CDC47D01CF26FB0F0D30A9E394C5BD81247F2D6DDA2505E2AF44A2E` — **confere** |
| Jogo/gerenciador fechados | sim (nenhum processo Dust/Asher antes) |

## 2. Arquivos instalados

| Arquivo | SHA-256 | Observação |
|---|---|---|
| `Asher\Mods\Asher.Patching.ContentPatcher.dll` | `7251972e8cdc47d01cf26fb0f0d30a9e394c5bd81247f2d6dda2505e2af44a2e` | cópia do artefato autorizado |
| `Asher\patches\content.json` | `679eef8637284d22c9f143fbdb8fcf3c2365e29dd6d7e5b98521694c01f6c87e` | `Enabled: true`, target `gfx/ui/main_menu` |
| `Asher\patches\assets\gfx_ui_main_menu.png` | `5db30aacc94caf6ed3875d9b9e6e39796184eb040c3fc3913232ef4736e66bdf` | 512×512, `Format24bppRgb`, opaco, xadrez magenta/preto + “ASHER TEST” |

Arquivos originais do jogo, XNA, runtime, SDK e outros mods não foram tocados.

### Tentativa inicial (registro)

O primeiro clique em “Iniciar Jogo” **não executou o jogo**: o Steam não estava aberto/logado.
`Dust.Program.Main` chama `CheckSteam(true)`; `SteamAPI_Init` falhou, o `Main` retornou e o launcher
encerrou. Evidência: `runtime_20261208_104151.log` termina em `Starting game` (linha 110), sem
`Ctor postfix`, sem processo `DustAET`; o Steam abriu na tela de login.
Após login no Steam, nova execução (autorizada e com a mesma configuração) gerou o log válido abaixo.

## 3. Execução positiva

- Processo: `DustAET` (PID 8184), janela `Dust - An Elysian Tail (Asher)`.
- Log: `D:\SteamLibrary\steamapps\common\Dust An Elysian Tail\Asher\AsherLogs\runtime_20261208_104320.log`
  (125 linhas; 13.942 bytes na última escrita).
- Jogo fechado pelo menu/WM_CLOSE após a captura; nenhuma exceção ou crash.

Sequência relevante (nomes exatos do log):

```
7    [AssemblyLoader] Tentando carregar: Asher.Patching.ContentPatcher.dll
8    [AssemblyLoader] ✓ Assembly carregado: Asher.Patching.ContentPatcher.dll (Version=1.0.0.0)
34   [PreInit] Módulo encontrado: Asher.Patching.ContentPatcher.ContentPatcherConfig
36   [ContentPatcher] Content Patcher será habilitado
81   [PreInit] Resumo: 7 módulos encontrados, 7 executados com sucesso.
85   [PatchModuleLoader] Aplicando módulo: Content Patcher
86   [ContentPatcher] Apply started (Enabled=True)
87   [ContentPatcher] Loaded 1 replacement(s) from '...\Asher\patches'
88   [ContentPatcher] Hook installed: Dust.Game1..ctor (token 0x060001BA)
89   [ContentPatcher] Hook installed: Microsoft.Xna.Framework.Game.get_Content
90   [ContentPatcher] Hooks installed for 1 replacement(s)
110  Starting game
111  [ContentPatcher] Ctor postfix executed: Dust.Game1.ctor
112  [ContentPatcher] Game1 content managers: found=13 wrapped=13 already=0 failed=0
123  [ContentPatcher] Requested 'gfx/ui/main_menu|Microsoft.Xna.Framework.Graphics.Texture2D'
       -> '...\Asher\patches\assets\gfx_ui_main_menu.png'
124  [WARN] [ContentPatcher] GraphicsDevice unavailable for texture replacement
125  [WARN] [ContentPatcher] Replacement not usable for
       'gfx/ui/main_menu|Microsoft.Xna.Framework.Graphics.Texture2D' (expected Texture2D);
       falling back to original
```

Contagens verificadas: `Requested` = 1; `Served` = **0**; `not usable` = 1.

## 4. Critérios C1–C10 (Investigação 002)

| # | Critério | Resultado |
|---|---|---|
| C1 | Módulo carregado | **PASS** (linha 8) |
| C2 | Habilitado no PreInit antes do Apply | **PASS** (36 antes de 85) |
| C3 | `Apply started (Enabled=True)` | **PASS** (86) |
| C4 | Hooks instalados, sem falha | **PASS** (88–90) |
| C5 | Postfix executado | **PASS** (111) |
| C6 | 13 campos encontrados e envolvidos | **PASS** (`found=13 wrapped=13 already=0 failed=0`) |
| C7 | Asset pedido | **PASS** (123) |
| C8 | Asset servido | **FAIL** — nenhum `Served`; textura não foi construída |
| C9 | Sem fallback para o alvo | **FAIL** — `Replacement not usable` presente |
| C10 | Efeito visível | **FAIL** — menu principal com a arte original |

C1–C7 provam carregamento, habilitação, hooks, wrapping e **interceptação** (`Requested` só é emitido
pelo `PatchedContentManager.Load<T>`). C8–C10 provam que a **substituição** não ocorreu.

## 5. Resultado visual

Captura da janela do jogo (`PrintWindow`) durante o menu principal: fundo original do Dust, com o
painel “Start Game / Help & Options / Achievements / Exit Game”. **Nenhum** xadrez magenta ou texto
“ASHER TEST”. Confirma o fallback registrado no log.

## 6. Falha observada: `GraphicsDevice unavailable`

Causa (CONFIRMED na implementação do XNA do GAC):

- `ContentAssetLoader.GetGraphicsDevice` pergunta ao `IServiceProvider` do `ContentManager` por
  `Microsoft.Xna.Framework.Graphics.GraphicsDevice`.
- O XNA não registra `GraphicsDevice` em `Game.Services`. `GraphicsDeviceManager` registra **a si
  mesmo** como `IGraphicsDeviceManager` e `IGraphicsDeviceService`
  (`game.Services.AddService(typeof(IGraphicsDeviceService), this)`).
- `Game` também resolve o dispositivo via
  `Services.GetService(typeof(IGraphicsDeviceService))`, não via `GraphicsDevice`.

Evidência: decompilação ILSpy de `Microsoft.Xna.Framework.Game.dll`
(`C:\Windows\Microsoft.NET\assembly\GAC_32\Microsoft.Xna.Framework.Game\v4.0_4.0.0.0__842cf8be1de50553\...`)
e de `Microsoft.Xna.Framework.GraphicsDeviceManager` no mesmo assembly.

Consequência: `GetGraphicsDevice` retorna `null` em todos os casos, portanto nenhum replacement de
textura pode ser construído. O fallback funcionou como projetado (sem crash, jogo normal).

Correção recomendada (não aplicada nesta etapa): obter `IGraphicsDeviceService` via
`IServiceProvider.GetService` e usar `.GraphicsDevice`; manter o caminho atual como fallback.

## 7. Falhas e riscos observados

1. **Substituição impossível no estado atual** por lookup incorreto do `GraphicsDevice` (seção 6).
2. **Pré-requisito Steam**: sem Steam logado, o jogo não inicia e o launcher encerra em silêncio
   (log termina em `Starting game`, sem erro). Isso pode mascarar falhas em testes futuros.
3. Nenhum crash, exceção não tratada ou comportamento anormal de memória/desempenho foi observado.
4. O wrapper de `Game.get_Content` não foi exercitado pelo asset de teste (a carga veio de
   `TitleContent`), então o risco de churn continua não medido.
5. O log não registra a tentativa de resolução do serviço; a causa foi determinada por leitura do XNA,
   não por linha de log. Um log do tipo de serviço procurado ajudaria no futuro.

## 8. Veredito

**FAIL** — o pipeline de carregamento, habilitação, hooks, wrapping e interceptação funciona
(C1–C7), mas o asset não foi servido (C8–C9) e a tela não mudou (C10). O bug é único e localizado
(resolução do `GraphicsDevice`), não um problema de arquitetura do ContentPatcher.

Estado atual: **instalação mantida** (DLL, `content.json`, PNG) para a próxima etapa. Controle
negativo **não executado**. Aguardando revisão da Lyra antes de qualquer correção de código ou nova
execução.
