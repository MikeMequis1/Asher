# Investigação 022 — Smoke test final do ContentPatcher v1

Data: 2026-12-08. Sessão runtime autorizada do binário final (sem instrumentação). DLL original
restaurada e verificada. Nenhum código alterado, Vault não acessado, sem commit.

## 1. Resumo executivo

- S1–S4 **PASS**: DLL final carregou, hooks/13 wrappers/`Game.Content` ok, `GraphicsDevice`
  resolvido, `gfx/ui/main_menu` solicitado/servido, xadrez visível, `Unload` com
  `cache=1 owned=1`, reconstrução após Quit com novo `Requested`/`Served` e xadrez visível,
  encerramento normal sem erro do ContentPatcher.
- Nenhuma instrumentação usada/necessária; logs operacionais bastaram.
- DLL original restaurada: `94578267…baa19` (23.040 bytes); manifesto/PNG intactos.
- Decisão: **GO** — ContentPatcher v1 validado em runtime no binário final. P3 e `Game.Content`
  permanecem limitações documentadas.

## 2. Autorização e escopo

Autorização explícita do usuário em 2026-12-08 para backup, substituição temporária, execução pelo
launcher Asher, smoke funcional, screenshots, restauração e verificação de hashes. Sem alterações em
outros arquivos, sem commit/push/Vault.

## 3. Estado inicial da instalação

- `GameFolderPath`: `D:\SteamLibrary\steamapps\common\Dust An Elysian Tail`.
- Jogo/launcher fechados; Steam aberto; login confirmado pelo usuário.
- DLL instalada: `94578267…baa19` (23.040 bytes).
- Manifesto `679eef86…c87e`; PNG `5db30aac…66bdf`.

## 4. Identidade da DLL final

`Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll`
SHA-256 `f2ac3aa46e4416efc8fc97fa133597a6e59bc9c09a70d7287c4adc4b9e78de33`, 27.136 bytes,
MVID `8ba70898-145d-4b4f-b012-418758449a48`, net472/x86.

## 5. Backup

`%TEMP%\asher-contentpatcher-runtime-019b\Asher.Patching.ContentPatcher.dll.original-backup`
SHA-256 `94578267…baa19`, 23.040 bytes — conferido antes e depois.

## 6. Substituição

Somente a DLL do ContentPatcher foi copiada; hash instalado confirmado `f2ac3aa4…de33`,
27.136 bytes, às 15:22:08. Nenhuma dependência copiada.

## 7. Resultado S1–S4

| Etapa | Resultado | Evidência |
|---|---|---|
| **S1** Inicialização | **PASS** | `AssemblyLoader` carrega DLL; `Content Patcher será habilitado`; `Apply started (Enabled=True)`; `Hook installed: Dust.Game1..ctor`; `Ctor postfix executed`; `found=13 wrapped=13 already=0 failed=0`; `Game.Content wrapped (root='Content')`; `Requested`/`Served` de `gfx/ui/main_menu`; `GraphicsDevice resolved via IGraphicsDeviceService`; screenshot menu |
| **S2** New Game/Unload | **PASS** | transição normal; `Unload: cache=1 owned=1` (manager do main_menu) e demais `cache=0 owned=0`; sem erro/fallback |
| **S3** Quit/reconstrução | **PASS** | novo `Requested` e `Served` após o `Unload`; xadrez reaparece no menu |
| **S4** Encerramento | **PASS** | processo encerrado; `Unload: cache=0 owned=0` final; nenhum `ERROR`/`FATAL` do ContentPatcher |

## 8. Logs relevantes

Sessão válida: `runtime_20261208_152235.log`. (Há `runtime_20261208_152231.log`, que parou em
`Starting game` — tentativa de launcher sem sessão; não é a sessão do smoke.)

```
8    [AssemblyLoader] ✓ Assembly carregado: Asher.Patching.ContentPatcher.dll
36   [ContentPatcher] Content Patcher será habilitado
86   [ContentPatcher] Apply started (Enabled=True)
87   [ContentPatcher] Loaded 1 replacement(s) ...
88   [ContentPatcher] Hook installed: Dust.Game1..ctor (token 0x060001BA)
110  [ContentPatcher] Ctor postfix executed: Dust.Game1.ctor
111  [ContentPatcher] Game1 content managers: found=13 wrapped=13 already=0 failed=0
112  [ContentPatcher] Game.Content wrapped (root='Content')
123  [ContentPatcher] Requested 'gfx/ui/main_menu|…Texture2D'
124  [ContentPatcher] GraphicsDevice resolved via IGraphicsDeviceService: …
125  [ContentPatcher] Served 'gfx/ui/main_menu|…Texture2D'
126  [ContentPatcher] Unload: cache=1 owned=1
127–138 [ContentPatcher] Unload: cache=0 owned=0
139–142 novo Requested/Served após Quit
última [ContentPatcher] Unload: cache=0 owned=0 (15:24:04)
```

`Unload` total = 16; nenhum `WARN`/`ERROR`/`ContentLoadException`/`Replacement not usable`/
`GraphicsDevice unavailable`.

## 9. Screenshots

- `%TEMP%\asher-contentpatcher-runtime-019b\menu-initial.png` — “Press Any Key to Begin” com xadrez.
- `%TEMP%\asher-contentpatcher-runtime-019b\menu-after-quit.png` — menu após Quit, xadrez visível.

## 10. Falhas e exceções

Nenhuma falha do ContentPatcher; nenhum crash (incluindo áudio da Investigação 008). A única
tentativa sem sessão (`152231`) é externa e conhecida (launcher/Steam race).

## 11. Distinção mod × externo

Todas as linhas do mod são `INFO` esperadas. Nenhuma exceção atribuível ao ContentPatcher.

## 12. Restauração e hashes finais

| Arquivo | SHA-256 | Tamanho |
|---|---|---|
| DLL instalada restaurada | `94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` | 23.040 |
| `content.json` | `679eef8637284d22c9f143fbdb8fcf3c2365e29dd6d7e5b98521694c01f6c87e` | — |
| PNG | `5db30aacc94caf6ed3875d9b9e6e39796184eb040c3fc3913232ef4736e66bdf` | — |
| Backup preservado | `94578267…baa19` | 23.040 |

Backup e screenshots mantidos em `%TEMP%\asher-contentpatcher-runtime-019b\`.

## 13. Estado do manifesto e PNG

Inalterados, hashes conforme a seção 12.

## 14. Estado Git

Branch `content-patcher-electron`, HEAD `d5b77d7`; nenhuma alteração nesta fase; sem commit/branch/
tag/push.

## 15. Limitações ainda existentes

1. P3 (cache hit natural) segue sem prova em runtime; apenas probe automatizado.
2. Replacement via `Game.Content` não exercitado (manifesto usa `TitleContent`).
3. `Game.Content` recebe `Unload` no shutdown (observado), mas sem replacements na sessão.
4. Sem medição de memória/timing.
5. Testes net8 não substituem XNA; o smoke cobre o caminho real no binário final.

## 16. Decisão final

**GO** — ContentPatcher v1 validado em runtime no binário final sem instrumentação (S1–S4 PASS),
DLL original restaurada e hashes verificados. Limitações P3/`Game.Content`/memória permanecem
documentadas. FNA/Linux e Core/Adapter continuam fora do escopo do v1.
