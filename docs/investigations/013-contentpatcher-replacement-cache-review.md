# Investigação 013 — Revisão estática do ReplacementCache

Data: 2026-12-08. Revisão somente leitura. Nenhum código/teste/documentação de implementação foi
alterado. Jogo não executado, nada instalado, sem commit.

## 1. Resumo executivo

A Fase 11 está **correta nos caminhos principais**: cache por instância, chave sem tipo,
`OrdinalIgnoreCase`, validação de tipo, inserção somente após sucesso, ownership sem duplicação,
limpeza no `Unload` e serialização `Load`/`Unload` pelo mesmo lock.

Foram encontrados **dois problemas de baixa severidade** e algumas limitações documentais:

1. `_replacementCache.Clear()` está **fora** do `try/finally` em `Unload()`; se a limpeza lançar
   (somente cenário de OOM), o ownership e `base.Unload()` não são tentados. Contraria a garantia
   explícita do requisito, embora `Dictionary.Clear()` não lance em operação normal.
2. O comentário do cache afirma usar “o mesmo nome que o registry normalizou”, mas a chave só troca
   `\` por `/`. `NormalizeTarget` também remove `Content/` e `.xnb`; formas equivalentes do mesmo
   asset podem gerar duas entradas. Não observado nos nomes estáticos do Dust.

Decisão: **GO WITH CONDITIONS** (condições na seção 12).

## 2. Escopo e metodologia

- Estado do repositório antes/depois: inalterado por esta revisão (`git status` idêntico; apenas os
  relatórios de investigação são novos).
- Fonte: código atual do worktree (Fases 10/11), XNA decompilado do GAC (já usado nas investigações
  anteriores), testes existentes.
- Não há commit da Fase 10 para diff exato; a comparação com a Fase 10 foi feita pelo código atual e
  pelos relatórios 010/012 (limitação registrada).
- Nenhum arquivo foi modificado; nenhum teste foi reexecutado nesta revisão.

## 3. Arquivos e métodos examinados

| Arquivo | Trechos |
|---|---|
| `ReplacementCache.cs` | 12–69 (`TryGet`, `Set`, `Clear`, `GetKey`) |
| `PatchedContentManager.cs` | 74–125 (`Load<T>`), 132–148 (`Unload`) |
| `ReplacementOwnership.cs` | 40–71 (`DisposeAll`) |
| `ReplacementCacheTests.cs` | 9 testes |
| `ReplacementOwnershipTests.cs` | 7 testes |
| `ContentPatchRegistry.cs` | `Initialize`/`Reload` (19–41) |

## 4. Auditoria do `ReplacementCache`

| # | Verificação | Resultado |
|---|---|---|
| 1 | Isolado por instância de `PatchedContentManager` | **CONFIRMED** — campo de instância `_replacementCache` (linha 33); cada wrapper tem o seu |
| 2 | `Dictionary<string, object>` com `OrdinalIgnoreCase` | **CONFIRMED** — linhas 15–16 |
| 3 | Chave só com nome, sem tipo | **CONFIRMED** — `GetKey(assetName)`; tipo validado no `TryGet<T>` |
| 4 | Normalização `\`→`/` em `Set`/`TryGet` | **CONFIRMED** — ambos usam `GetKey` (37, 57); `Clear` não usa chave |
| 5 | Caixa/separador equivalentes → mesma referência | **CONFIRMED por teste** (case-insensitive e backslash) |
| 6 | Conflito de tipo preserva entrada | **CONFIRMED** — `TryGet` não escreve; teste confirma leitura posterior |
| 7 | Falha de construção/validação nunca entra no cache | **CONFIRMED** — `Set` só após `replacement is T` (105–109); falha retorna antes |
| 8 | `Clear` remove referências | **CONFIRMED** — `_items.Clear()` |

### Comparação com `TitleContainer.GetCleanPath` do XNA (CONFIRMED por decompilação)

O XNA limpa o nome antes de usá-lo como chave: troca `/` por `\`, remove segmentos `.` e colapsa
`..`. O cache atual só troca `\` por `/` e compara sem caixa. Portanto:

- para nomes “planos” (`gfx/ui/main_menu`), o comportamento efetivo é o mesmo;
- para nomes com `.`/`..` ou formas com `Content/`/`.xnb`, a chave do cache pode divergir da chave
  do registry/XNA. Nenhum nome estático observado no Dust usa essas formas (amostras do decompilado:
  `gfx/ui/main_menu`, `Fonts/Arial`, `shaders/filter`). (PARTIAL para o universo completo)

## 5. Auditoria de `Load<T>`

Ordem real (linhas 74–125):

1. `TryGetReplacement` no registry (76) — **antes** do cache; se a entrada foi desabilitada/removida,
   o cache não é consultado e o fluxo cai em `base.Load<T>` (124).
2. `Requested` (82–83), uma vez por `asset|tipo`.
3. `_replacementCache.TryGet<T>` (85) sob o lock.
4. Hit válido → `Served ... (cached)` uma vez e retorno da **mesma referência** (87–90).
5. Hit com tipo incompatível → `AsherLog.Error` + `ContentLoadException` (93–102); a entrada
   permanece, nenhum objeto novo é criado. (CONFIRMED)
6. Miss → `ContentAssetLoader.TryLoadReplacement` (105).
7. Validação `is T` (106); só então `Track` (108) e `Set` (109).
8. `Served` normal (111–112) e retorno.
9. Falha de construção → log único de fallback (118–121) e `base.Load<T>`.

Consequências verificadas:

- Chamadas repetidas devolvem a mesma instância. (CONFIRMED por código; teste puro cobre o cache)
- Ownership não é duplicado em hit. (CONFIRMED por código; teste combinado cobre)
- `Requested`/`Served` não se duplicam por chamada; há no máximo uma linha “Served” e uma “cached”
  por `asset|tipo`. (CONFIRMED)
- Fallback para assets sem replacement não toca o cache. (CONFIRMED)
- **Registry reload em runtime**: `Reload` é público, mas só é chamado por `Initialize` (registry,
  linhas 19–41); não há watcher nem chamada em `Load`. Logo, uma alteração de `content.json` em
  runtime não invalida o cache — hoje não há caminho que faça isso, mas o cache não é
  auto-invalidante. (CONFIRMED para o fluxo atual; risco se um reload for adicionado no futuro)

## 6. Concorrência e sincronização

| Verificação | Resultado |
|---|---|
| `Load<T>` e `Unload` usam o mesmo lock | **CONFIRMED** — `_lifecycleSync` (80, 134) |
| Inserção no cache depois do descarte | **CONFIRMED ausente dentro do lock** — construção+Track+Set e snapshot+descarte são exclusivos; se `Unload` ganha o lock primeiro, o `Load` seguinte constrói após a limpeza |
| Cache devolvendo objeto já descartado dentro do lock | **CONFIRMED ausente** — limpeza e leitura são serializadas |
| Exceção na construção/tracking deixa entrada parcial | **CONFIRMED ausente** — `Track`/`Set` só ocorrem após validação; exceção antes não registra |
| Callback de logging falhando interrompe limpeza | **CONFIRMED ausente** — `DisposeAll` engole falha do callback e continua |
| Uso concorrente do objeto após retorno + `Unload` | **UNKNOWN / limitação** — o lock não cobre o uso pelo chamador; é o mesmo contrato do `ContentManager` do XNA (não thread-safe). `Load` pode ocorrer em thread de loading (evidência das Investigações 007/008) e `Unload` na thread principal; a serialização de uso é responsabilidade do jogo |
| `base.Load<T>` fora do lock | **CONFIRMED** — mantém o comportamento anterior; não torna o manager thread-safe |
| Deadlock entre locks | **CONFIRMED ausente** — ordem única wrapper→cache/ownership; cache/ownership não chamam o wrapper |

## 7. Unload e ownership

Código (132–148):

```text
lock
  _replacementCache.Clear();          // fora do try
  try { ownership.DisposeAll(log) }   // falha por item logada e contida
  finally { base.Unload(); }          // roda se DisposeAll lançar
```

| Garantia | Resultado |
|---|---|
| Cache limpo no `Unload` | **CONFIRMED** |
| Descarte no máximo uma vez por identidade | **CONFIRMED** — `HashSet` com `ReferenceEquals`/`RuntimeHelpers.GetHashCode` |
| Falha de um descarte não impede os demais | **CONFIRMED** — loop com `try/catch` por item; teste |
| Falha do callback de log não interrompe | **CONFIRMED** — `catch` interno; teste |
| `base.Unload()` roda se o descarte falhar | **CONFIRMED** — `finally` |
| Falha na limpeza do cache não impede ownership/base | **DEFECT (Low)** — `Clear()` está fora do `try`; só falharia em OOM, mas a garantia textual não é cumprida |
| Recarga posterior | **CONFIRMED** por código e teste puro; runtime pendente |

Observação: `DisposeAll` limpa o registro antes de descartar; se um `Dispose` falhar, o objeto não é
retentado (referência descartada). A falha é logada, mas o recurso pode ficar sem descarte
determinístico. É uma limitação de design (não um vazamento gerenciado) — **Informational**.

## 8. Cobertura dos testes

`ReplacementCacheTests` (9) cobre: identidade, case-insensitive, separador, isolamento, conflito de
tipo sem sobrescrita, `Clear`, recarga, ausência, ownership não duplicado.

Lacunas que poderiam ser cobertas sem XNA:
- `Set` com `null`/nome vazio (guardas nas linhas 53–54);
- `Set` sobrescrevendo a mesma chave (semântica de update);
- acesso concorrente ao cache (thread-safety declarada);
- `Count` após conflito/limpeza (parcialmente coberto).

Lacunas que dependem de XNA/runtime: `Load<T>` com hit real, `ContentLoadException` em produção,
`Unload` real, recarga de textura e descarte de GPU.

## 9. Comparação com comportamento XNA

| Aspecto | XNA | Implementação | Situação |
|---|---|---|---|
| Escopo do cache | por instância | por instância | equivalente |
| Comparação | `OrdinalIgnoreCase` | `OrdinalIgnoreCase` | equivalente |
| Chave | nome limpo (`.`/`..`, separadores) | separador `\`→`/` | divergência em nomes patológicos; nomes do Dust são planos |
| Tipo na chave | não | não | equivalente |
| Inserção | após leitura bem-sucedida | após construção/validação | equivalente |
| Tipo incompatível | `ContentLoadException` | `ContentLoadException` | equivalente |
| `Unload` limpa cache | sim | sim | equivalente, com a ressalva do `try` |
| Thread-safety | não | não (só estado interno) | equivalente por contrato |

## 10. Limitações conhecidas

- `Game.Content` continua sem `Unload`/`Dispose` no XNA (Investigação 011); o cache limita o
  crescimento a uma entrada por asset, mas não descarta no encerramento.
- Nenhum hook em `Game.Dispose` (fora de escopo).
- Cache não é invalidado por reload de registry; não há reload em runtime hoje.
- Nomes equivalentes com `Content/`/`.xnb` podem gerar entradas duplicadas.
- Testes puros não provam o mod net472/XNA.

## 11. Achados classificados

| ID | Achado | Classificação | Severidade |
|---|---|---|---|
| F1 | `Clear()` fora do `try/finally` em `Unload` | **DEFECT** | Low |
| F2 | Comentário/chave do cache não corresponde ao nome normalizado do registry | **DEFECT (documental/comportamental)** | Low |
| F3 | Cache não invalidado por `Reload` (não usado em runtime hoje) | Limitação | Informational |
| F4 | Objeto com `Dispose` falho não é retentado | Limitação de design | Informational |
| F5 | Uso concorrente após retorno × `Unload` | Limitação de contrato XNA | Informational |
| F6 | Sem teste de concorrência/sobrescrita/null no cache | Lacuna de teste | Low |
| F7 | Logs `Requested` usam chave bruta (`asset|tipo`), cache usa chave normalizada | Inconsistência de diagnóstico | Informational |
| F8 | `ContentLoadException` é novo em relação à Fase 10 (antes havia fallback silencioso em conflito de tipo) | Risco comportamental, paridade XNA | LOW/MEDIUM (observar em runtime) |

Nenhum achado Critical/High. Nenhum defeito no fluxo primário de cache/ownership.

## 12. Decisão

**GO WITH CONDITIONS** — a implementação pode avançar para preparação de runtime, com:

1. **Condição obrigatória (F1):** na próxima alteração, mover `_replacementCache.Clear()` para dentro
   de um `try/finally` que também garanta `DisposeAll` e `base.Unload()` (ou documentar formalmente a
   exceção apenas-OOM). Não implementado nesta revisão.
2. **Condição de documentação (F2):** corrigir o comentário do cache OU alinhar a chave ao
   `NormalizeTarget` do registry; a decisão deve ser registrada (comportamento XNA vs registry).
3. **Condição de observação (F8):** no próximo runtime, confirmar que nenhum asset é carregado como
   dois tipos pelo mesmo manager; se ocorrer, a exceção é esperada e precisa de tratamento.
4. **Condição de teste:** cobrir `Set` nulo/vazio, sobrescrita e concorrência no cache quando os
   testes forem tocados.

## 13. Próximos passos recomendados

1. Aplicar F1/F2 em uma fase de correção pequena (não nesta auditoria).
2. Preparar o runtime positivo (Fase 12) com o artefato atual, observando:
   `Requested`, `Served` normal, `Served ... (cached)` em recarga, ausência de fallback.
3. Validar o cenário de `Unload` em um manager de campo (troca de cena) para confirmar limpeza e
   recarga reais.
4. Manter `Game.Content` sem `Unload` documentado como lacuna conhecida até decisão sobre shutdown.

## Verificação final

- Nenhum arquivo de implementação alterado nesta revisão.
- Nenhum jogo/launcher executado; nenhuma DLL instalada.
- Sem commit/push.
- Estado do Git antes e depois: inalterado (mesmas modificações não commitadas da Fase 10/11 e
  relatórios de investigação não rastreados).
- Relatório criado: `docs/investigations/013-contentpatcher-replacement-cache-review.md`.
