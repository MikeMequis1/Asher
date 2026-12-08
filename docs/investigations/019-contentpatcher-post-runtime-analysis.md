# Investigação 019 — Análise pós-runtime e preparação da remoção da instrumentação

Data: 2026-12-08. Fase de análise. Nenhum código alterado, jogo não executado, DLL não instalada,
Vault não acessado, sem commit.

## 1. Resumo executivo

- A Fase 16 confirmou em runtime: inicialização, substituição visual, `Unload` real com
  `cache=1 owned=1`, reconstrução após `Unload` com referência diferente e encerramento normal.
- P3 (cache hit natural) permanece INCONCLUSIVE; o cache hit só foi provado pelo probe automatizado.
- A Investigação 011 recebeu um adendo: o XNA chama `content.Unload()` em `DeviceDisposing`; o
  wrapper de `Game.Content` foi descarregado no shutdown (`manager=#14`, `cache=0 owned=0`), mas
  nenhum replacement passou por ele — descarte de replacements via `Game.Content` **não** comprovado.
- A instrumentação temporária está mapeada; a Fase 18 pode removê-la sem tocar em cache, ownership,
  validação de tipo, ordem de `Unload` ou propagação de exceções.

Decisão para a Fase 18: **GO**.

## 2. Consolidação P1–P6

| Etapa | Resultado | Evidência |
|---|---|---|
| P1 Inicialização | PASS | DLL carregada, PreInit, `Apply`, hook ctor, `found=13 wrapped=13`, `Game.Content wrapped` |
| P2 Substituição | PASS | `Served` `manager=#3 lifecycle=#1` `ref=0x01285410` + screenshot |
| P3 Cache hit natural | INCONCLUSIVE | nenhum evento `(cached)`; fluxo do Dust não recarrega sem `Unload` |
| P4 Unload | PASS | `manager=#3 lifecycle=#1 cache=1 owned=1` → cache/ownership/base |
| P5 Reconstrução | PASS | `lifecycle=#4`, `ref=0x00838C04` ≠ anterior; screenshot |
| P6 Encerramento | PASS | saída normal; `manager=#14` `Unload`; sem erro do mod |

Log: `runtime_20261208_145418.log` (sessão válida); `runtime_20261208_145414.log` parou em
`Starting game` (tentativa sem sessão de jogo).

## 3. Avaliação das evidências runtime

- **Confirmado em runtime**: carregamento do módulo, 13 wrappers, atribuição única de `Game.Content`,
  resolução de device, `Served` de `Texture2D`, limpeza de cache/ownership no `Unload`, recarga com
  nova referência, encerramento limpo, restauração da DLL.
- **Confirmado apenas em teste automatizado**: cache hit (mesma referência, sem nova construção),
  conflito de tipo, isolamento entre sessões, continuação após falha de descarte.
- **Não exercitado**: replacement carregado via `Game.Content`; nenhum asset do manifesto passa por
  `manager=#14`.
- **Não medido**: memória, timing, volume real de logs por frame.
- **Nenhuma falha atribuída ao ContentPatcher** na sessão.
- DLL original restaurada: `94578267…baa19` (SHA-256 verificado); manifesto/PNG com hashes originais.

## 4. Limitações que permanecem

1. P3 sem prova em runtime.
2. `Game.Content` recebeu `Unload` vazio (sem replacements); não prova descarte de substitutos por
   esse manager.
3. `Game.Content` continua sem `Dispose` explícito no XNA.
4. Instrumentação presente no binário de teste; precisa ser removida na Fase 18.
5. `ref=0x…` é diagnóstico e sujeito a colisão.
6. Sem medição de memória/timing; nenhuma nova execução será feita só para fechar isso.

## 5. Adendo à Investigação 011 (aplicado)

Foi anexado ao arquivo `docs/investigations/011-game-content-disposal-lifecycle.md` um adendo que
preserva o histórico e registra:

1. `Game.Dispose()` **não** chama `Content.Dispose()` (inalterado).
2. `DeviceDisposing` chama `content.Unload()` antes de `UnloadContent()`
   (`xna-game.cs:753–754`).
3. Runtime observou `manager=#14` recebendo `Unload` no shutdown (`runtime_20261208_145418.log`
   linhas 188–191).
4. `cache=0 owned=0`: nenhum replacement via `Game.Content` naquela sessão; descarte de replacements
   por esse caminho não comprovado.
5. `Unload()` ≠ `Dispose()`.

Conclusão revisada: o wrapper **é** descarregado no shutdown via `DeviceDisposing`; não é
`Dispose`ado; o comportamento para replacements via `Game.Content` segue não comprovado.

## 6. Inventário da instrumentação temporária

| Elemento | Local | Função | Fase 18 |
|---|---|---|---|
| `_nextManagerId`, `manager=#N` | `PatchedContentManager`, `ReplacementSession` | identificar manager | **remover** |
| `_lifecycleId`, `lifecycle=#N`, `LifecycleId`, `Context` | `ReplacementSession` | distinguir ciclos | **remover** |
| `ref=0x{RuntimeHelpers.GetHashCode}` | `Served` novo e cached | identidade diagnóstica | **remover** |
| Logs por etapa de `Unload` (`cache cleared`, `ownership disposed`, `base.Unload completed`) | `Session`/manager | provar ordem/limpeza | **remover**; manter no máximo 1 linha-resumo |
| Contagens `cache=/owned=` | `Unload start` | diagnóstico de limpeza | manter em 1 linha-resumo sem manager/lifecycle |
| Dedupe por sessão (`HashSet` + limpeza no `Unload`) | `ReplacementSession` | evitar spam; permitir eventos pós-Unload | **manter** (operacional) |
| Marcador `(cached)` | `Served` | distinguir hit | **manter** (útil, sem identificador) |
| `Requested` / `Served` / warnings / erro de conflito | `ReplacementSession` | operação normal | **manter**, sem contexto/ref |
| `ReplacementSession` como classe | produção | cache/ownership/validação | **manter** (não é instrumentação; é o núcleo funcional) |
| `ReplacementServeStatus` | produção | fluxo de decisão | **manter** |

Observação: `ReplacementSession` foi introduzida junto da instrumentação, mas passou a ser o núcleo
usado pelo manager; removê-la seria refatoração sem benefício. A Fase 18 deve enxugar **somente** os
elementos diagnósticos.

## 7. Funcionalidades que devem permanecer

- Cache por instância, `OrdinalIgnoreCase`, chave sem tipo.
- Mesma referência em cache hit; factory não chamada.
- Inserção somente após construção + validação `is T`.
- Ownership com dedupe por `ReferenceEquals`/`RuntimeHelpers.GetHashCode` e descarte único.
- `Unload`: limpar cache → descartar ownership → `base.Unload()` em `finally`.
- Exceções de infraestrutura propagadas; falhas individuais de descarte logadas e contidas.
- Isolamento entre managers (estado por sessão).
- Conflito de tipo → `ContentLoadException`, sem segundo objeto.
- `net472/x86`; dependências XNA inalteradas.

## 8. Plano técnico da Fase 18

1. **`ReplacementSession`**:
   - remover `_managerId`, `_lifecycleId`, `ManagerId`, `LifecycleId`, `Context`;
   - remover `RuntimeHelpers.GetHashCode` e os campos `ref=`/`type=` extras;
   - simplificar logs de `Unload` para uma linha-resumo
     (`[ContentPatcher] Unload: cache=X owned=Y`) e remover os logs por etapa;
   - manter dedupe por sessão, limpeza no `Unload` e o marcador `(cached)`;
   - manter assinatura pública interna de `TryServe`/`Unload` sem contexto.
2. **`PatchedContentManager`**:
   - remover `_nextManagerId` e o argumento do construtor de sessão;
   - remover o log `base.Unload completed` e o contexto capturado;
   - manter `try/finally` do `base.Unload`.
3. **Testes**:
   - adaptar `EventsAfterUnload_AreObservableInTheNewLifecycle` para verificar apenas que
     `Requested`/`Served` reaparecem após `Unload` (sem lifecycle);
   - adaptar `DifferentSessions_DoNotShareCacheOrLogState` para não depender de `manager=#N`
     (verificar isolamento por logs/asset e estado);
   - manter o probe e os testes de cache/ownership; se `(cached)` permanecer, manter a asserção.
4. **Validação**: `dotnet test` (esperado ≥ 101), build net472/x86, hash/MVID, grep por `manager=`,
   `lifecycle=`, `ref=0x`, `RuntimeHelpers` no mod.
5. **Sem** runtime, sem instalação, sem alteração de manifesto.

## 9. Testes de regressão obrigatórios

| # | Garantia | Teste |
|---|---|---|
| 1 | Primeira carga constrói/armazena | probe |
| 2 | Cache hit mesma instância, sem factory | probe |
| 3 | Case-insensitive | `ReplacementCacheTests` |
| 4 | `Unload` limpa cache | probe/sessão |
| 5 | Ownership descarta uma vez | ownership/probe |
| 6 | Carga após `Unload` cria nova instância | probe |
| 7 | Managers isolados | sessão |
| 8 | `base.Unload()` mesmo com falha | revisão de código (XNA não testável) |
| 9 | Exceções relevantes não engolidas | conflito/not-usable + revisão |
| 10 | Sem dependência acidental da instrumentação | grep + revisão de diff |

## 10. Riscos e critérios de aceitação

- Riscos: perda de diagnóstico detalhado (mitigado por logs operacionais básicos); regressão
  acidental em cache/ownership ao editar a sessão; testes que dependem de contexto precisam ser
  adaptados.
- Aceitação F18: comportamento funcional idêntico, testes existentes passando, build limpo, nenhum
  símbolo de instrumentação restante no mod, hash registrado, sem runtime.

## 11. Decisão final

**GO** para a Fase 18, com o plano acima. Nada bloqueia a remoção; P3 e o descarte via `Game.Content`
permanecem limitações conhecidas, documentadas, e não exigem nova execução.

## Arquivos examinados

- Código: `ReplacementSession.cs`, `PatchedContentManager.cs`, `ReplacementCache.cs`,
  `ReplacementOwnership.cs`, `ReplacementSessionTests.cs`, `ReplacementCacheTests.cs`,
  `ReplacementOwnershipTests.cs`.
- Relatórios: 011, 016, 017, 018.

## Arquivos modificados nesta fase

- `docs/investigations/011-game-content-disposal-lifecycle.md` (adendo).
- `docs/investigations/019-contentpatcher-post-runtime-analysis.md` (este relatório).

Nenhum arquivo de código/teste foi alterado.

## Estado Git

Inicial e final: branch `content-patcher-electron`; alterações não commitadas das Fases 10–14
(implementação/testes) e relatórios não rastreados; nenhum commit/branch/tag/push nesta fase.

## Vault / execução

Vault não acessado. Jogo não executado; nenhuma DLL instalada ou substituída.
