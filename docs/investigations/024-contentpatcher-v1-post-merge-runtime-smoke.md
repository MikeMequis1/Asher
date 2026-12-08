# Investigação 024 — Smoke runtime pós-merge do ContentPatcher v1

Data: 2026-12-08. Execução autorizada do binário do HEAD `b1dfc2b`. DLL original restaurada e
verificada. Nenhum código/documentação alterado, sem commit, Vault não acessado.

## 1. Autorização e escopo

Autorização do usuário para backup, instalação temporária, execução pelo launcher Asher, screenshots,
restauração e verificação de hashes. Executado apenas o smoke S1–S4; sem controle negativo, sem
outros assets, sem FNA.

## 2. Estado inicial do repositório

- Branch `content-patcher-electron`, HEAD `b1dfc2bee8409bcda426e3407fa21e3d802d1157`.
- Worktree limpa, exceto `.opencode/skills/asher-reverse-engineering/` (não rastreado, fora do
  escopo).
- Jogo/launcher fechados; Steam aberto e login confirmado pelo usuário.

## 3. Identidade do binário pós-merge

`Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll`
SHA-256 `2f507d3a0890c3b604139e150b4a9f6e544f969bd23453b9ec7f49f1226fe2f1`, 27.136 bytes,
MVID `b02d6c41-5769-413a-bcdb-0295f158dd07`, net472/x86 — **confere com o esperado**.

## 4. Preflight

- DLL instalada antes: `94578267…baa19` (23.040 bytes).
- Manifesto: `679eef86…c87e`; PNG: `5db30aac…66bdf`.
- Nenhum processo `DustAET`/`Asher` antes da instalação.

## 5. Backup

`%TEMP%\asher-contentpatcher-runtime-024\Asher.Patching.ContentPatcher.dll.original-backup`
SHA-256 `94578267…baa19`, 23.040 bytes — verificado antes e depois.

## 6. Substituição temporária

Cópia apenas da DLL pós-merge; hash instalado `2f507d3a…e2f1`, 27.136 bytes, às 15:36:34. Nenhuma
dependência/manifesto/PNG alterado.

## 7. Resultados S1–S4

| Etapa | Resultado | Evidência |
|---|---|---|
| **S1** Inicialização | **PASS** | `runtime_20261208_153658.log`: DLL carregada, habilitado, `Apply`, `Hook installed: Dust.Game1..ctor`, `Ctor postfix executed`, `found=13 wrapped=13 already=0 failed=0`, `Game.Content wrapped (root='Content')`, `Requested`+`Served`, `GraphicsDevice resolved via IGraphicsDeviceService`; screenshot `menu-initial.png` (sessão 160234) |
| **S2** New Game/Unload | **PASS** | `Unload: cache=1 owned=1` (manager do `main_menu`) e demais `cache=0 owned=0`; transição normal, sem erros |
| **S3** Quit/reconstrução | **PASS** | novo `Requested`/`Served` em `runtime_20261208_160234.log` após `Unload`; screenshot `menu-after-quit.png` com xadrez |
| **S4** Encerramento | **PASS** | processos encerrados; `Unload: cache=0 owned=0` final; nenhum `ERROR`/`WARN`/`ContentLoadException`/`Replacement not usable`/`GraphicsDevice unavailable` do mod |

Duas sessões válidas do mesmo binário foram usadas: `153658` (sequência funcional completa, sem
screenshot) e `160234` (execução curta para evidência visual e reconstrução; PID 10508). Um log
`153655` parou em `Starting game` (launcher sem sessão) — identificado e descartado como tentativa
inválida.

## 8. Logs e screenshots

Logs:
- `runtime_20261208_153658.log` — S1–S4 operacionais.
- `runtime_20261208_160234.log` — S1, `Unload`, recarga S3, saída S4.

Screenshots (`%TEMP%\asher-contentpatcher-runtime-024\`):
- `menu-initial.png` — “Start Game” com xadrez/“AS…”.
- `menu-after-quit.png` — menu após Quit, xadrez novamente.

## 9. Falhas e exceções

Nenhuma falha do ContentPatcher. Nenhum crash (inclusive áudio da Investigação 008). A tentativa
`153655` é externa (launcher/Steam race), não uma sessão do jogo.

## 10. Restauração e hashes finais

| Arquivo | SHA-256 | Tamanho |
|---|---|---|
| DLL instalada restaurada | `94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` | 23.040 |
| `content.json` | `679eef8637284d22c9f143fbdb8fcf3c2365e29dd6d7e5b98521694c01f6c87e` | — |
| PNG | `5db30aacc94caf6ed3875d9b9e6e39796184eb040c3fc3913232ef4736e66bdf` | — |
| Backup preservado | `94578267…baa19` | 23.040 |

Backup, logs e screenshots preservados no diretório temporário.

## 11. Decisão

**GO** — o binário exato do HEAD `b1dfc2b` (SHA `2f507d3a…`) manteve o comportamento runtime
demonstrado antes do merge: S1–S4 PASS, substituição visual, Unload (`cache=1 owned=1`), reconstrução
após Quit, encerramento limpo e DLL original restaurada.

## 12. Conclusão sobre o HEAD consolidado

O ContentPatcher v1 está **runtime-validado também no HEAD consolidado** para o caminho exercitado
(`Texture2D` / `gfx/ui/main_menu`). Limitações inalteradas: cache hit natural, replacement via
`Game.Content`, memória/timing, FNA/Linux e outros tipos de asset. Nenhuma documentação foi
atualizada nesta fase e nenhum commit foi criado.
