# 026 - Portabilidade de patches do DustAetPatchingPlatform

## 1. Resumo executivo

Auditoria completa dos 15 componentes do `DustAetPatchingPlatform` contra a implementação atual do
Asher. Cinco patches já estavam portados; cinco pendentes foram implementados e validados em jogo
(`PrevStateFix`, `DisableAirSeek`, `DisableDropDespawn`, `SwitchLang`, `FullscreenSwitch`). Um sexto
(`Disable1HPSave`) foi implementado e depois **removido**: a premissa não existe neste build. Quatro
componentes foram classificados como obsoletos (bootstrap e núcleo da plataforma antiga) e um como
obsoleto por incompatibilidade de UI (`Troubleshooter`).

Tudo compila (Debug/Release x86), 105 testes passam e o payload de instalação foi verificado. Os
patches mantidos têm evidência de runtime; a remoção do `Disable1HPSave` está registrada na seção 4.

## 2. Repositórios analisados

| Repositório | Caminho | Branch / HEAD | Working tree |
|---|---|---|---|
| Origem | `C:\VSProjects\DustAET\DustAetPatchingPlatform` | `master` @ `36f3b45` | `M DustAetPatchingPlatform/Platform.cs` (remove `using System.Linq`), pré-existente, não tocada |
| Destino | `C:\VSProjects\DustAET\Asher` | `content-patcher-electron` @ `babaa6b` | `.opencode/skills/asher-reverse-engineering/` untracked, pré-existente |

Artefato analisado: `D:\SteamLibrary\steamapps\common\Dust An Elysian Tail\DustAET.real.exe`,
SHA-256 `2a06ecbc08078eeb3fc6593b6ede39f76e1275988aca0bcd2b8314e8c9027e23`, MVID
`1349f755-b660-4de1-a1ac-6de51e79b6b3`, assembly `DustAET 1.0.0.0`,
`.NETFramework,Version=v4.0,Profile=Client`, PE x86.

> Existe uma instalação GOG (`D:\Games\GOGGames\Dust - An Elysian Tail`) com bytes diferentes. Tokens
> e hashes são locais ao build, então as observações abaixo valem para o build Steam verificado.

## 3. Inventário de origem

11 patches + núcleo + 2 stubs de bootstrap:

`DebugEnabler`, `SkipIntro`, `MuteVoiceActing`, `OverheatDisabler`, `Deprofiler`, `Disable1HPSave`,
`DisableAirSeek`, `DisableDropDespawn`, `PrevStateFix`, `SwitchLang`, `ExtFullscreenSwitch`,
`Troubleshooter`, `PartsWrapped`, `SteamWrapped`, e o núcleo `DustAetPatchingPlatform`
(`ILoader`, `ModuleLoader`, `Platform`, `ExceptionCatcher`, `ClrInjection/MethodUtil`).

Mecanismo único: injeção CLR (`MethodUtil.ReplaceMethod`) com referência compilada a `DustAET.exe`.
Não há Harmony no repositório de origem.

## 4. Matriz comparativa

| Patch | Origem | Destino Asher | Status | Diferenças | Prioridade | Validação |
|---|---|---|---|---|---|---|
| Debug Enabler | `DebugEnabler/DebugEnabler.cs` | `Asher.Patching.DebugEnabler` | PORTADO | Origem seta `Game1.canDebug=true` no load; Asher usa postfix em `Initialize` + fallback `Tick` | — | Já existente |
| Intro Skipper | `SkipIntro/IntroSkip.cs` | `Asher.Patching.IntroSkipper` | PORTADO | Origem só troca `gameMode`; Asher também bloqueia draw de startup/vídeo | — | Já existente |
| Voice Acting Muter | `MuteVoiceActing/MuteVoiceActing.cs` | `Asher.Patching.MuteVoiceActing` | PORTADO | Substituição de método → postfix em `Sound.SetSFXVolume` | — | Já existente |
| Overheat Disabler | `OverheatDisabler/DisableOverheat.cs` | `Asher.Patching.OverheatDisabler` | PORTADO | Prefix em `Character.SpinBlade`; trata campo vs propriedade `isSpinning` | — | Já existente |
| Deprofiler | `Deprofiler/DeProfiler.cs` | `Asher.Patching.GraphicsDeprofiler` | PORTADO (gate difere) | Origem: prompt WinForms + flag `deprofile.flg`, 2 overloads; Asher: config heurística, todos os overloads. Sem UI in-game, o gate por arquivo não se aplica | — | Runtime validado antes |
| Disable 1 HP Save | `Disable1HPSave/Disable1HPSave.cs` | removido | **INCOMPATÍVEL** | A premissa ("o jogo deixa o jogador em 1 HP") não existe neste build: golpe letal deixa HP negativo (`-1`, `-4`, `-5`, `-97`) em difficulty 0 (Easy) e nas demais testadas. O único `HP == 1` veio de dano normal; reaplicar `UpdateStats` 100× no mesmo frame não reduziu o HP (chamada reentrante ignorada). A implementação original, sem limite, travaria o jogo nesse caso | Alta | Removido; evidência em `runtime_20261208_201638.log` |
| Disable Aerial Dust Storm Seeking | `DisableAirSeek/Mod.cs` | `Asher.Patching.DisableAirSeek` | PORTADO nesta execução | Prefix força `Character.SeekBounds` a `false` | Média | Build; runtime pendente |
| Disable Drop Despawn | `DisableDropDespawn/DisableDespawn.cs` | `Asher.Patching.DisableDropDespawn` | PORTADO nesta execução | Prefix em `Particle.Reset()` com `frame < 0` por tipo (12/20/20) | Média | Build; runtime pendente |
| prev*State Fixer | `PrevStateFix/StateFixer.cs` | `Asher.Patching.PrevStateFix` | PORTADO nesta execução | Prefix one-shot em `Game.Tick` (o `pcManager` só existe depois do `LoadInitContent` assíncrono); 8 campos de `PCManager` zerados | Alta | Runtime: `8/8 estados resetados (Tick)` |
| Language Switcher | `SwitchLang/SwitchLang.cs` | `Asher.Patching.SwitchLang` | PORTADO nesta execução | PreInit; lê a config da interface (`Asher/Mods/config/gameplay.json`); `Game1.SetResources` no-op; `Culture` de `Dust.Strings.*` | Média | Runtime: `Cultura 'es' aplicada (53 classes)` |
| Fullscreen Switch | `ExtFullscreenSwitch/FullscreenSwitch.cs` | `Asher.Patching.FullscreenSwitch` | PORTADO nesta execução | Atalho de teclado configurável (padrão `Alt+Enter`) em vez de argumentos; prefix `Game.Tick` alterna `graphics.IsFullScreen` + `settings.FullScreen` + `ApplyChanges` | Média | Runtime: `Alternado para fullscreen` |
| Troubleshooter | `Troubleshooter/Troubleshooter.cs` | — | OBSOLETO | UI WinForms de exceção não tratada; o Asher já registra em `AsherLog` e mostra diálogo fatal no launcher. Textos apontam para a plataforma antiga | — | — |
| SteamWrapped | `SteamWrapped/SteamWraps.cs` | — | OBSOLETO | Stub chamado pelo próprio jogo (`SteamWraps.chk()`); `SteamWrapped.dll` permanece no diretório do jogo e não deve ser removido | — | — |
| PartsWrapped | `PartsWrapped/PartsWraps.cs` | — | OBSOLETO | Variante GOG do mesmo stub (`PartsWrapped.dll`) | — | — |
| Núcleo (`ILoader`, `ModuleLoader`, `Platform`, `ExceptionCatcher`, `MethodUtil`) | `DustAetPatchingPlatform/` | `Asher.Runtime` + `Asher.SDK` + Harmony | OBSOLETO | Loader por prioridade, load-after-init e injeção CLR substituídos pela arquitetura Asher | — | — |

## 5. Patches já portados antes desta execução

`DebugEnabler`, `IntroSkipper`, `MuteVoiceActing`, `OverheatDisabler`, `GraphicsDeprofiler`
(com gate diferente do original).

## 6. Patches implementados nesta execução

| Mod | Arquivo principal | Estratégia Harmony |
|---|---|---|
| `Asher.Patching.PrevStateFix` | `PrevStateFixPatch.cs` | prefix one-shot `Game.Tick`; reflection nos 8 campos |
| `Asher.Patching.DisableAirSeek` | `DisableAirSeekPatch.cs` | prefix `__result=false`, skip original |
| `Asher.Patching.DisableDropDespawn` | `DisableDropDespawnPatch.cs` | prefix `Particle.Reset()` com dispatch por tipo de runtime e cache de `FieldInfo` |
| `Asher.Patching.SwitchLang` | `SwitchLangPatch.cs` | PreInit: config da interface; prefix `Game1.SetResources` + `Culture` das classes `Dust.Strings` |
| `Asher.Patching.FullscreenSwitch` | `FullscreenSwitchPatch.cs` | prefix `Game.Tick`; polling do teclado por nome de tecla; alterna `graphics.IsFullScreen` + `settings.FullScreen` + `ApplyChanges` |

`Asher.Patching.Disable1HPSave` também foi implementado (postfix com `__args`, reentrância e limite de
100) e removido depois da validação em jogo; ver seção 4 e seção 7.

Distribuição: `PrevStateFix`, `SwitchLang` e `FullscreenSwitch` entram habilitados. Os dois mods que
alteram gameplay (`DisableAirSeek`, `DisableDropDespawn`) são instalados em `Asher/Mods/disabled/` e
ligados pelo gerenciador.

## 7. Patches não portados e justificativas

- **Disable 1 HP Save** ([`Disable1HPSave/Disable1HPSave.cs`]) - implementado e removido após
  validação em jogo. O mod pressupõe que o jogo deixa o jogador em 1 HP depois de um golpe letal.
  Neste build isso não acontece:
  - IL de `HitManager.UpdateStats`: HP recebe `HP - (int)finalHitValue` (il 1077) e vai para o bloco de
    morte quando `HP < 1`; a única outra escrita é `HP = 0` (il 1505). Não existe `HP = 1`.
  - Runtime, difficulty 0 (Easy): `hpAfter=-1`, `-4` em mortes; `-5` e `-97` em outra dificuldade.
  - O único `hpAfter=1` veio de dano normal (hit 10). O mod reaplicou o golpe 100× no mesmo frame sem
    alterar o HP; a chamada reentrante é ignorada (estado de hurt/invulnerabilidade).
  - A implementação original usa `while` sem limite: nesse cenário ela travaria o jogo.
  - A instrumentação também revelou que a mensagem "Piso de 1 HP removido" era enganosa quando o loop
    esgotava o limite; o mod foi removido em vez de corrigir o texto.
- **Troubleshooter** - depende de `System.Windows.Forms.MessageBox` e de um handler de exceção não
  tratada global; o Asher já cobre diagnóstico (log do runtime + diálogo fatal do launcher) e os
  textos do troubleshooter citam "patches folder" e a plataforma antiga. Portar exigiria uma UI
  in-game que o projeto não tem.
- **SteamWrapped / PartsWrapped** - não são patches: são as DLLs que o jogo chama
  (`SteamWraps.chk()`/`PartsWraps.chk()`) para inicializar a plataforma antiga. O launcher do Asher
  já faz esse papel; as DLLs originais continuam no diretório do jogo e foram preservadas.
- **Núcleo CLR injection** - substituído por Harmony 2.4.2 e pelos contratos do `Asher.SDK`. Não há
  intenção de reintroduzir `MethodUtil.ReplaceMethod`.

## 8. Decisões arquiteturais

1. **Harmony em vez de injeção CLR**, sem referência compilada a `DustAET` em nenhum mod novo
   (reflection + descoberta por nome), seguindo os cinco mods existentes.
2. **`Particle.Reset()` não é virtual** (confirmado no metadata), então um prefix no método base cobre
   as chamadas de `Coin`, `Equipment` e `Material`. Patch por subclasse seria redundante.
3. **`Disable1HPSave` sem reverse patch** (na implementação, antes da remoção): um stub de reverse
   patch exigiria os tipos de `DustAET` em tempo de compilação, quebrando o padrão reflection. A
   repetição usava `MethodInfo.Invoke` com guard de reentrância e limite de 100. A validação em jogo
   mostrou que a premissa do mod não existe neste build, então ele foi removido (seção 7).
4. **`SwitchLang` em PreInit**, porque `Game1.SetResources()` roda dentro de `Game1.Initialize()`. O
   idioma vem da interface, espelhado em `Asher/Mods/config/gameplay.json` pelo Host antes do launch.
5. **`FullscreenSwitch` sem `Application.OpenForms`/thread e sem argumentos de linha de comando**: o
   atalho é configurado na interface e aplicado por polling do teclado no prefix de `Game.Tick`. A
   comparação usa o **nome** da tecla (`Keys.ToString()`), não igualdade de enum, porque valores de
   enums resolvidos por reflection não casaram com os do estado do teclado.
6. **Mods de gameplay desabilitados por padrão**: novo caminho `DefaultDisabledModFiles` em
   `RuntimeDeploymentBase` copia para `Mods/disabled`; não recopia se o usuário já habilitou o arquivo.
7. **Fallback `Tick` só onde o timing importa** (`PrevStateFix`), pelo mesmo motivo documentado no
   `DebugEnabler` (attach tardio no Linux).
8. **`LoadInitContent` em vez de `Initialize`/`LoadContent`**: a cadeia real é `Initialize` →
   `LoadContent` → (assíncrono) `LoadInitContent`, e é em `LoadInitContent` que `navManager`,
   `storage`, `settings` e `pcManager` são criados (ILSpy + logs `ContentLoaded`/`GameInitialized`).
   O postfix nesse método **não é executado pelo Harmony deste build** (o prefix é), então o
   `PrevStateFix` usa o primeiro `Tick`, que roda depois do load e antes do `Update` tratar input.
9. **Config de mods pela interface**: `AsherSettings` → `GameplayConfigWriter` → 
   `Asher/Mods/config/gameplay.json` (escrito em `saveSettings` e antes do launch); os mods leem o
   arquivo no próprio processo do jogo. Sem UI in-game e sem arquivo de texto editado à mão.

## 9. Arquivos criados e modificados

Criados:

- `Patches/Asher.Patching.PrevStateFix/` (csproj, `PrevStateFixPatch.cs`, `PrevStateFixConfig.cs`, `ModInfo.cs`, `Properties/AssemblyInfo.cs`)
- `Patches/Asher.Patching.DisableAirSeek/` (mesma estrutura)
- `Patches/Asher.Patching.DisableDropDespawn/` (mesma estrutura)
- `Patches/Asher.Patching.SwitchLang/` (csproj, `SwitchLangPatch.cs`, `ModInfo.cs`, AssemblyInfo)
- `Patches/Asher.Patching.FullscreenSwitch/` (csproj, `FullscreenSwitchPatch.cs`, config, `ModInfo.cs`, AssemblyInfo)
- `Asher.Services/Implementations/GameplayConfigWriter.cs`
- `Asher.Services.Tests/RuntimeDeploymentDisabledModsTests.cs`
- `Asher.Services.Tests/GameplayConfigWriterTests.cs`
- `docs/investigations/026-patching-platform-portability-audit.md`

Removido:

- `Patches/Asher.Patching.Disable1HPSave/` (criado, implementado, validado em jogo e removido; ver seção 7)

Modificados:

- `Asher.sln` (5 projetos de patch novos, mapeados para `Debug|x86` / `Release|x86`, aninhados em `Patches`)
- `Asher.Host/InstallPayload.targets` (staging dos 5 DLLs)
- `Asher.Host/build-with-payload.cmd`
- `Asher.Electron/scripts/build-host.mjs`
- `Asher.Electron/scripts/payload-smoke-test.mjs`
- `Asher.Electron/scripts/write-leia-me.mjs`
- `Asher.Core/AsherSettings.cs` (idioma e atalho)
- `Asher.Services/Application/Contracts/ApplicationSettingsDto.cs` + `ApplicationContractMapper.cs`
- `Asher.Services/Implementations/SettingsService.cs` e `GameLaunchService.cs` (escrita da config)
- `Asher.Electron/src/renderer/index.html`, `app.js`, `settings-controller.js`, `localization.js` (card Game mods + captura de atalho)
- `Asher.Services/Platform/RuntimeDeploymentBase.cs` (deploy de mods desabilitados)
- `Asher.Services/Platform/WindowsRuntimeDeployment.cs`
- `Asher.Services/Platform/LinuxRuntimeDeployment.cs`
- `README.md`, `README.pt-BR.md`

## 10. Dependências

Nenhuma dependência nova. Os mods usam `0Harmony 2.4.2 (net472)`, `Asher.SDK` e BCL. Não foi
adicionada referência a `0Harmony` no `Asher.Runtime`, nem a `Microsoft.Xna.Framework` nos mods novos.

## 11. Testes executados e resultados

| Verificação | Resultado |
|---|---|
| `dotnet build` dos 5 projetos novos, Debug e Release, `-p:Platform=x86` | 0 erros, 0 avisos |
| `dotnet build Asher.Services` | Êxito; 2 avisos pré-existentes (`SYSLIB0018`, `CS8602` em `ValidateHarmonyAssembly`) |
| `dotnet build Asher.Host -p:Platform=x86` | Êxito; `install-payload/DefaultMods` com as 11 DLLs |
| `dotnet test Asher.Services.Tests` | 105 aprovados, 0 falhas (101 anteriores + 4 novos) |
| `node scripts/payload-smoke-test.mjs` | Todos os arquivos obrigatórios presentes |
| `npm run smoke`, `smoke:setup`, `smoke:install` | Todas as checagens passaram |
| Jogo Windows Steam, 1ª execução (`runtime_20261208_191234.log`) | 7 patches aplicados; 6 assemblies novos carregados; `PrevStateFix` 8/8 campos; `FullscreenSwitch` e `SwitchLang` inativos como esperado (sem argumentos / sem `lang.txt`) |
| Jogo com os 12 mods habilitados (`runtime_20261208_191538.log`) | 4 alvos patchados (`UpdateStats`, `SeekBounds`, `Particle.Reset`, `Game1.LoadContent`); nenhum erro ou exceção no log |
| Jogo após mover os hooks para `LoadInitContent` (`runtime_20261208_191839.log`) | `Patched Dust.Game1.LoadInitContent`; `8/8 estados resetados (LoadInitContent)` |
| Interface → config → jogo (`runtime_20261208_195228.log`) | `saveSettings` gerou `gameplay.json`; idioma `es` escolhido na UI aplicado (53 classes); `Alt+Enter` alternou fullscreen↔windowed 5 vezes |
| Investigação do piso de 1 HP (`runtime_20261208_200923.log`, `201638.log`) | Easy (difficulty 0): mortes com `hpAfter=-1`, `-4`; outro teste com `-5`, `-97`. Um hit deixou `HP=1` (dano normal) e 100 reaplicações não alteraram o HP |

### Execução real (1ª rodada)

O jogo foi aberto pelo launcher com os 6 DLLs copiados manualmente para `Asher/Mods` e
`Asher/Mods/disabled` (o `install` do Host recusa enquanto já existe instalação; a cópia manual
reproduz o estado pós-instalação). Log `runtime_20261208_191234.log`:

- `PatchModuleLoader` aplicou 7 módulos, incluindo `Prev State Fix`, `Command Line Fullscreen Switch`.
- `[PrevStateFix] Patched Dust.Game1.Initialize` e, 4,7 s depois,
  `[PrevStateFix] 8/8 estados resetados (Tick)`.
- `[SwitchLang] ...lang.txt nao encontrado; cultura do sistema preservada`.
- `[FullscreenSwitch] Sem /WINDOW ou /FULLSCREEN na linha de comando; nada a fazer`.
- Sem erros dos mods novos no log.

O `(Tick)` revelou que `pcManager` não existia ao fim de `Game1.Initialize` nem de `Game1.LoadContent`:
os objetos são criados em `Game1.LoadInitContent`, alcançado de forma assíncrona depois de
`LoadContent` (log: `ContentLoaded` antes de `GameInitialized`; ILSpy: `LoadContent` na linha 960,
`LoadInitContent` na 972, `pcManager` na 1050 dentro de `LoadInitContent`). O fallback salvou as duas
primeiras rodadas; o hook foi movido para `LoadInitContent` e a 3ª rodada confirmou
`8/8 estados resetados (LoadInitContent)`.

## 12. Evidências de funcionamento

- Metadata do build Steam (CONFIRMED via REA):
  `Dust.HitManager.UpdateStats` `0x060005c0`, private static, 7 parâmetros;
  `Dust.CharClasses.Character.SeekBounds` `0x060004e6`, private instance, `(Character[], int) -> bool`;
  `Dust.Particles.Particle.Reset` `0x0600014d`, public instance **não virtual**, `() -> void`;
  `Coin/Equipment/Material.frame` `0x0400018c` / `0x040002f8` / `0x0400045a`, private instance `float`;
  `PCManager.prev*` `0x04000015`–`0x04000023`, private instance;
  `Character.HP` `0x04000420`, public `int`.
- Inferido por ILSpy 11.2.0.10050: `Game1.SetResources` (`public static`), `Dust.Strings.*.Culture`
  (`internal static`), `Settings.FullScreen` / `ResetSettings`.
- CONFIRMED pelos logs de runtime: `pcManager`, `settings` e `storage` só existem após
  `Game1.LoadInitContent` (chamado depois de `LoadContent`, de forma assíncrona); os patches novos
  carregam e aplicam sem erro nesse build.
- CONFIRMED pelos logs de runtime (mods configurados pela interface):
  `[SwitchLang] Cultura 'es' aplicada (53 classes de strings)` e
  `[FullscreenSwitch] Alternado para fullscreen/windowed` em 5 toggles com `Alt+Enter`.
- CONFIRMED na sessão instrumentada `runtime_20261208_192619.log`:
  `[DisableAirSeek] SeekBounds retornando false` até 1250 chamadas e
  `[DisableDropDespawn] Preservando Coin/Material` (10 drops mantidos no chão). A instrumentação
  temporária foi removida e os DLLs finais recompilados/deployados.
- CONFIRMED: `saveSettings` no Host grava `Asher/Mods/config/gameplay.json` com os valores atuais.
- CONFIRMED sobre a premissa do `Disable1HPSave` (`runtime_20261208_200923.log` e `201638.log`):
  `Dust.Stats.gameDifficulty` (`0x040009df`, `byte`) é lido no início de `UpdateStats` e usado num
  `switch 4` que multiplica o dano; `HP` só é escrito como `HP - dano` (il 1077) e `HP = 0` (il 1505).
  Em difficulty 0 (Easy) e na outra testada, golpes letais deixaram `hpAfter` em `-1`, `-4`, `-5` e
  `-97`. O único `hpAfter=1` foi dano normal; 100 reaplicações não mudaram o HP (chamada reentrante
  ignorada). O mod foi removido em vez de manter um no-op.

## 13. Limitações e riscos conhecidos

- **`Disable1HPSave` não foi portado** (INCOMPATÍVEL): a premissa do patch original não existe neste
  build e a reaplicação de `UpdateStats` no mesmo frame é ignorada. A implementação original, sem
  limite de repetições, travaria o jogo quando um golpe deixasse o jogador em 1 HP. Detalhes na seção 7.
- **`SwitchLang`** só funciona se o runtime carregar antes de `Game1.LoadInitContent`; trocar o idioma
  exige reiniciar o jogo.
- **`FullscreenSwitch`** depende de o jogo estar em foco para receber o chord (comportamento normal de
  qualquer atalho) e alterna via `GraphicsDeviceManager.ApplyChanges`. Em FNA/Linux a API existe, mas
  não foi testada.
- **Build GOG** não foi inspecionado; os patches usam nomes, mas os tipos podem divergir.
- `Troubleshooter` deixa de existir como diagnóstico de crash; o Asher depende de log + diálogo do
  launcher.

## 14. Pendências para a próxima etapa

1. Repetir em Linux/FNA e ajustar resolução de membros.
2. Validar visualmente as opções novas de Settings (idioma e captura de atalho) em pt-BR/es.
3. Decidir se o `Troubleshooter` volta como recurso nativo do Asher (diagnóstico de arquivos
   corrompidos) em vez de patch.
