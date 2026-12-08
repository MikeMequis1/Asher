# Investigação 018 — Validação runtime controlada do ContentPatcher

Data: 2026-12-08. Sessão runtime autorizada. Backup e restauração executados. Nenhum código
alterado, nenhum commit, Vault não acessado.

## 1. Resumo executivo

- P1, P2, P4, P5 e P6 passaram; P3 ficou INCONCLUSIVE por ausência de carga repetida natural.
- Substituição visual confirmada (xadrez/ASHER TEST) no menu inicial e novamente após retorno ao
  título.
- `Unload` real confirmado no manager `#3` (TitleContent): `cache=1 owned=1` → limpo/descartado.
- Reconstrução após `Unload` confirmada: `lifecycle=#4`, `ref=0x00838C04` ≠ `ref=0x01285410`.
- Encerramento normal; nenhum erro/warning do ContentPatcher; DLL original restaurada e verificada.
- Achado novo: no XNA, o evento `DeviceDisposing` chama `content.Unload()` — o `Game.Content` **foi
  descarregado no encerramento** (manager `#14`), refinando a Investigação 011 (que falava apenas de
  `Game.Dispose` não descartar `Content`).

## 2. Autorização e escopo executado

Autorização do usuário em 2026-12-08 para backup, substituição temporária, execução pelo launcher
Asher e restauração. Executado apenas o protocolo P1–P6; nenhum manifesto/PNG/configuração alterado.

## 3. Estado inicial da instalação

- `GameFolderPath`: `D:\SteamLibrary\steamapps\common\Dust An Elysian Tail`.
- Jogo/gerenciador fechados; Steam aberto (login confirmado pelo usuário antes do clique).
- DLL instalada: `94578267…baa19` (Fase 7).
- Manifesto `679eef86…c87e`; PNG `5db30aac…66bdf`.
- Artefato de origem `6bb860b1…f505` (28.160 bytes, MVID `06579fb7…44a0`).

## 4. Identidade da DLL original

`Asher\Mods\Asher.Patching.ContentPatcher.dll`, SHA-256
`94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19`, 23.040 bytes.

## 5. Identidade da DLL instrumentada

SHA-256 `6bb860b19aa9f343d0ef810631a6c0a82feb5c8fda4b2a5f31e9e01ba843f505`, 28.160 bytes,
MVID `06579fb7-1959-4341-b508-5afec67144a0`, net472/x86.

## 6. Backup

`%TEMP%\asher-contentpatcher-runtime-016\Asher.Patching.ContentPatcher.dll.phase7-backup`
SHA-256 `94578267…baa19`, 23.040 bytes — verificado antes e depois.

## 7. Resultado da substituição

Cópia apenas da DLL instrumentada; hash final na instalação `6bb860b1…f505`, 28.160 bytes.
Nenhuma dependência copiada.

## 8. Resultados P1–P6

| Etapa | Resultado | Evidência |
|---|---|---|
| P1 Inicialização | **PASS** | log `runtime_20261208_145418.log`: DLL carregada, `Content Patcher será habilitado`, `Apply started (Enabled=True)`, `Hook installed: Dust.Game1..ctor`, `Hooks installed for 1 replacement(s)`, `Ctor postfix executed`, `found=13 wrapped=13 already=0 failed=0`, `Game.Content wrapped (root='Content')` |
| P2 Carga do asset | **PASS** | `Requested`/`Served` para `gfx/ui/main_menu|…Texture2D`, `ref=0x01285410`, `manager=#3 lifecycle=#1`; `GraphicsDevice resolved`; screenshot com xadrez/ASH |
| P3 Cache hit | **INCONCLUSIVE** | nenhum `(cached)`; fluxo do Dust não repete a carga sem `Unload`. Comportamento coberto pelo probe da Fase 14 |
| P4 Unload | **PASS** | `Unload start manager=#3 lifecycle=#1 cache=1 owned=1` → `cache cleared` → `ownership disposed` → `base.Unload completed`; 16 `Unload start` no total, sem falhas |
| P5 Reconstrução | **PASS** | após voltar ao título: `Requested`/`Served` `manager=#3 lifecycle=#4`, `ref=0x00838C04` (≠ 0x01285410); screenshot mostra o xadrez novamente |
| P6 Encerramento | **PASS** | processo saiu; `Unload` do `manager=#14` (Game.Content) `cache=0 owned=0`; nenhum `ERROR`/`WARN` do ContentPatcher |

## 9. Logs relevantes

Sessão válida: `runtime_20261208_145418.log` (14.092 bytes no início; ampliado durante a sessão).
Há um log anterior `runtime_20261208_145414.log` (12.048 bytes) que parou em `Starting game`, sem
processo de jogo — provável tentativa duplicada de launcher; não foi sessão válida.

Trechos:

```
36   [ContentPatcher] Content Patcher será habilitado
86   [ContentPatcher] Apply started (Enabled=True)
88   [ContentPatcher] Hook installed: Dust.Game1..ctor (token 0x060001BA)
110  [ContentPatcher] Ctor postfix executed: Dust.Game1.ctor
111  [ContentPatcher] Game1 content managers: found=13 wrapped=13 already=0 failed=0
112  [ContentPatcher] Game.Content wrapped (root='Content')
123  [ContentPatcher] Requested 'gfx/ui/main_menu|…Texture2D' … [manager=#3 lifecycle=#1]
125  [ContentPatcher] Served … ref=0x01285410 type=Texture2D [manager=#3 lifecycle=#1]
126  [ContentPatcher] Unload start manager=#3 lifecycle=#1 cache=1 owned=1
127  [ContentPatcher] Unload cache cleared [manager=#3 lifecycle=#1]
128  [ContentPatcher] Unload ownership disposed [manager=#3 lifecycle=#1]
129  [ContentPatcher] Unload base.Unload completed [manager=#3 lifecycle=#1]
186  [ContentPatcher] Requested … [manager=#3 lifecycle=#4]
187  [ContentPatcher] Served … ref=0x00838C04 type=Texture2D [manager=#3 lifecycle=#4]
188  [ContentPatcher] Unload start manager=#14 lifecycle=#1 cache=0 owned=0
```

## 10. Screenshots

- P2: `%TEMP%\dust-p2-menu-016.png` — menu inicial com xadrez magenta/preto e “ASH…” parcial.
- P5: `%TEMP%\dust-p5-relogin-menu-016.png` — menu após retorno ao título, xadrez visível.

## 11. Cache e ownership

- Cache por manager: `manager=#3` acumulou `cache=1`/`owned=1` com o replacement servido.
- Nenhum cache hit natural; nenhuma duplicação de ownership observada.
- `Unload` mostrou contagens consistentes antes da limpeza e zero depois.
- `Game.Content` (`manager=#14`) tinha `cache=0 owned=0` porque nenhum replacement do manifesto foi
  carregado por ele.

## 12. Unload e reconstrução

- `manager=#3` descarregado com `cache=1 owned=1` na transição menu → jogo; por volta de 14:55:02
  houve 16 descargas de managers diferentes, todas concluídas.
- Após `Quit` para o título, nova carga em `lifecycle=#4` com referência diferente, confirmando
  limpeza do cache e reconstrução.

## 13. Exceções e falhas observadas

- Nenhum `ERROR`/`WARN` do ContentPatcher, nenhum `Replacement not usable`,
  `GraphicsDevice unavailable` ou `ContentLoadException`.
- Crash de áudio da Investigação 008 não ocorreu.
- Nenhuma falha de descarte.

## 14. ContentPatcher vs falhas externas

Todas as falhas possíveis eram externas; não houve nenhuma. O encerramento e o `Unload` de
`Game.Content` foram limpos (ver seção 15).

## 15. Achado novo sobre `Game.Content` no encerramento

O XNA `Game` trata `DeviceDisposing` chamando `content.Unload()` e depois `UnloadContent()`
(decompilação de `Microsoft.Xna.Framework.Game.dll`, `xna-game.cs:753–754`). Foi exatamente o que o
log mostrou no encerramento: `manager=#14` (wrapper de `Game.Content`) recebeu `Unload`, com
`cache=0 owned=0`.

Isso **refina a Investigação 011**: `Game.Dispose` não descarta `Content`, mas o evento de descarte
do dispositivo chama `Unload()` nele. Portanto, no XNA, o wrapper de `Game.Content` é descarregado
(Unload) no encerramento normal, embora não seja `Dispose`ado. A limitação de descarte determinístico
de replacements via `Game.Content` é menor do que se pensava; continua sem `Dispose`.

## 16. Restauração

Backup copiado de volta; hash final da DLL instalada:
`94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` (23.040 bytes). Manifesto e
PNG conferidos: `679eef86…c87e` e `5db30aac…66bdf`. Nenhum outro arquivo alterado.

## 17. Hashes finais

| Arquivo | SHA-256 |
|---|---|
| DLL instalada | `94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` |
| `content.json` | `679eef8637284d22c9f143fbdb8fcf3c2365e29dd6d7e5b98521694c01f6c87e` |
| PNG | `5db30aacc94caf6ed3875d9b9e6e39796184eb040c3fc3913232ef4736e66bdf` |

## 18. Limitações e não comprovados

1. **Cache hit em runtime** não ocorreu; só foi provado pelo probe automatizado.
2. Replacement via `Game.Content` não foi exercitado (manifesto usa `TitleContent`).
3. Instrumentação permanece no código (remover na Fase 18).
4. `ref=0x…` é hash diagnóstico; colisões possíveis.
5. Sem medição de memória/timing.

## 19. Vault

Não acessado nem modificado.

## 20. Git

Nenhum commit, branch, tag, push ou PR.

## Decisão final

**GO WITH CONDITIONS**:

- Substituição visual, Unload, ownership, reconstrução e encerramento: **funcionando**.
- Cache hit real: **não comprovado em runtime** (apenas teste automatizado).
- Condições: registrar P3 como INCONCLUSIVE; remover/gate da instrumentação na Fase 18; considerar
  a descoberta do `DeviceDisposing` na atualização da Investigação 011.
- Recomendação: avançar para a Fase 17 (análise) e depois Fase 18 (remoção da instrumentação).
