# Investigação 008 — Controle negativo de runtime do ContentPatcher

Data: 2026-12-08. Sessão autorizada pelo gerenciador Asher. Código, DLL e PNG não alterados.
Configuração restaurada ao final. Vault não acessado. Sem commit.

## 1. Estado inicial e hashes

| Item | Hash | Observação |
|---|---|---|
| DLL instalada | `94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` | confere |
| PNG | `5db30aacc94caf6ed3875d9b9e6e39796184eb040c3fc3913232ef4736e66bdf` | confere |
| `content.json` | `679eef8637284d22c9f143fbdb8fcf3c2365e29dd6d7e5b98521694c01f6c87e` | `Enabled: true` |
| Jogo/gerenciador | fechados | Steam aberto e autenticado |

Cópia exata do JSON original salva fora do jogo antes da alteração.

## 2. Alteração temporária

Somente `"Enabled": true` → `"Enabled": false`, preservando o restante do arquivo.

Hash do JSON desabilitado: `316c6264aac316d7359c9232032abb12913420bc3ce03d95818af54506d974b2`.
JSON validado.

## 3. Inspeção prévia do código (mensagens esperadas)

Antes de executar, o código foi lido para saber o que esperar:

- `ContentPatcherConfig : BaseAsherPatchConfig<ContentPatcherPatch>` **não** lê `content.json`.
  `BaseAsherPatchConfig.Execute` seta `Enabled = ShouldEnable()` (padrão `true`).
- `content.json.Enabled` é propriedade **de cada entrada** (`RuntimeContentPatchEntry`); entradas
  desabilitadas são ignoradas por `BuildReplacementMap`.
- Logo, `Enabled=false` no JSON produz `Loaded 0 replacement(s)`, mas **não** impede o `Apply`,
  os hooks, o postfix nem o wrapping.

Isso já antecipava falha em N3/N4; não foi alterado nada para contornar.

## 4. Sessão negativa

- Log: `runtime_20261208_110955.log` (14.651 bytes; última escrita 11:10:00).
- Processo do jogo iniciado às 11:09:55; encerrado às ~11:10:00 por exceção fatal (PID não capturado
  antes do encerramento).
- Nenhuma segunda sessão.

Sequência relevante:

```
7    [AssemblyLoader] Tentando carregar: Asher.Patching.ContentPatcher.dll
8    [AssemblyLoader] ✓ Assembly carregado: Asher.Patching.ContentPatcher.dll (Version=1.0.0.0)
36   [ContentPatcher] Content Patcher será habilitado
86   [ContentPatcher] Apply started (Enabled=True)
87   [ContentPatcher] Loaded 0 replacement(s) from '...\Asher\patches'
88   [ContentPatcher] Hook installed: Dust.Game1..ctor (token 0x060001BA)
89   [ContentPatcher] Hook installed: Microsoft.Xna.Framework.Game.get_Content
90   [ContentPatcher] Hooks installed for 0 replacement(s)
110  Starting game
111  [ContentPatcher] Ctor postfix executed: Dust.Game1.ctor
112  [ContentPatcher] Game1 content managers: found=13 wrapped=13 already=0 failed=0
127  ERRO FATAL no Asher Launcher
128  Tipo: TargetInvocationException
135  Inner Exception: O valor não recai no intervalo esperado.
```

Contagens: `Requested` = 0, `Served` = 0, `Replacement not usable` = 0,
`GraphicsDevice resolved` = 0, `GraphicsDevice unavailable` = 0.

### Crash

`launcher_fatal_20261208_111000.log` mostra a exceção interna:

```
System.ArgumentException: O valor não recai no intervalo esperado.
   em Microsoft.Xna.Framework.Audio.Cue.SetVariable(String name, Single value)
   em Dust.Audio.WeatherAudio.Play(WeatherAudioType weather)
   em Dust.HUD.Menu.UpdateTimers()
   em Dust.HUD.Menu.Update(ParticleManager pMan)
   em Dust.Game1.Update_Patch1(...)
```

Nenhum frame do ContentPatcher. O crash é de áudio do jogo, durante o update do menu, e pode estar
relacionado ao ambiente de áudio ou a outro módulo; não foi investigado (fora do escopo).

## 5. Critérios N1–N9

| # | Critério | Resultado | Evidência |
|---|---|---|---|
| N1 | DLL carregada | **PASS** | linha 8 |
| N2 | `Enabled=false` reconhecida | **PARCIAL** | registry respeitou: `Loaded 0 replacement(s)`; não é um interruptor de módulo |
| N3 | ContentPatcher não instala hooks | **FAIL** | linhas 88–90 |
| N4 | Postfix não executado | **FAIL** | linhas 111–112 |
| N5 | Nenhum `Requested` | **PASS** | contagem 0 |
| N6 | Nenhum `Served` | **PASS** | contagem 0 |
| N7 | Nenhuma tentativa de replacement | **PASS** | sem `GraphicsDevice resolved/unavailable`, sem `not usable` |
| N8 | Menu original exibido | **INCONCLUSIVO** | crash antes da captura; não houve `Served`, então a arte original era esperada |
| N9 | Encerra sem crash | **FAIL** | exceção fatal de áudio (sem frames do ContentPatcher) |

## 6. Resultado visual

Não foi possível capturar: o jogo encerrou por exceção ~2 s depois do segundo `LoadContent`. Não há
evidência visual. O log confirma que nenhum replacement foi pedido ou servido.

## 7. Restauração

`content.json` restaurado a partir da cópia exata:

| Item | Hash final | Confere |
|---|---|---|
| `content.json` | `679eef8637284d22c9f143fbdb8fcf3c2365e29dd6d7e5b98521694c01f6c87e` | sim |
| DLL | `94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` | sim |
| PNG | `5db30aacc94caf6ed3875d9b9e6e39796184eb040c3fc3913232ef4736e66bdf` | sim |

Conteúdo restaurado: `Format 1.0.0`, `Target gfx/ui/main_menu`,
`FromFile assets/gfx_ui_main_menu.png`, `Enabled true`. Nenhuma nova sessão iniciada.

## 8. Veredito

**FAIL** para o controle negativo conforme especificado:

- `content.json.Enabled=false` **não** desabilita o módulo; ele apenas remove a entrada do registry.
  Hooks e postfix continuaram ativos (N3/N4). Essa é uma característica da implementação atual, não
  uma regressão desta investigação.
- A propriedade que o controle pretendia provar — nenhum `Requested`/`Served`/construção — **foi
  observada** (N5–N7).
- N8/N9 não são conclusivos/atendidos por causa do crash de áudio, sem participação do ContentPatcher.

Classificação prática: **FAIL / INCONCLUSIVO**; o controle não comprova o desligamento do módulo e o
run terminou em crash alheio ao patch.

## 9. Riscos e pendências

1. **Não existe interruptor de módulo** em `content.json`. Desligar o ContentPatcher hoje exige
   remover/renomear a DLL em `Mods/` ou usar um mecanismo do gerenciador (se houver), não alterado
   neste teste. Isso deve ser decidido numa investigação própria se um toggle for desejado.
2. **Crash de áudio** (`Cue.SetVariable` → `ArgumentException`) durante o menu; pode ser
   ambiental/reprodutível. Não investigado.
3. O controle negativo real (módulo desligado) continua **não executado**.
4. `Game.get_Content`/cache seguem fora do escopo.

Estado final: jogo fechado, configuração restaurada e verificada, DLL/PNG/logs preservados, sem
código alterado, sem commit. Aguardando revisão da Lyra.
