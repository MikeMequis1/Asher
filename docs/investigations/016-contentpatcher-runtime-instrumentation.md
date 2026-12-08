# Investigação 016 — Instrumentação temporária do runtime

Data: 2026-12-08. Implementação no repositório. Nenhum jogo executado, nenhuma DLL instalada,
Vault não acessado, sem commit.

## 1. Resumo executivo

- Criei `ReplacementSession`, que concentra cache, ownership, deduplicação de logs e ciclo de vida
  por `PatchedContentManager`. O manager passou a delegar `Load`/`Unload` a ele.
- Logs de `Unload` agora mostram manager, ciclo, contagens de cache/ownership, cada etapa e falhas.
- Eventos pós-`Unload` voltaram a ser observáveis: dedupe passou de estático global para conjuntos
  por sessão, limpos no `Unload`, com `lifecycle=#N` no contexto.
- `Served` inclui `ref=0x…` via `RuntimeHelpers.GetHashCode`, tipo, asset key, manager e ciclo.
- Probe automatizado exercita o mesmo `ReplacementSession` usado pelo manager: cache hit com a mesma
  referência (`ReferenceEquals`), `Unload`, reconstrução com referência diferente e descarte.
- Testes: **101 aprovados, 0 falhas** (Fase 12: 94). Build: 0 erros, 14 avisos.
- Artefato: `6bb860b1…f505`, 28.160 bytes, MVID `06579fb7…44a0`, net472/x86.

## 2. Estado inicial do repositório

- Branch `content-patcher-electron`; HEAD `d5b77d7`.
- Working tree com alterações não commitadas das Fases 10–12 e relatórios não rastreados; nada foi
  descartado.
- Jogo/gerenciador fechados; nenhum processo `DustAET`/`Asher`.

## 3. Baseline de testes

Antes das alterações: **94 aprovados, 0 falhas, 0 ignorados** (relatório 014).

## 4. Arquivos modificados

| Arquivo | Mudança |
|---|---|
| `Patches/.../ReplacementSession.cs` (novo) | cache+ownership+dedupe+lifecycle; usado pelo manager |
| `Patches/.../PatchedContentManager.cs` | delega `Load`/`Unload`; logs de Unload/base; manager ID |
| `Patches/.../Asher.Patching.ContentPatcher.csproj` | inclui `ReplacementSession.cs` |
| `Asher.Services.Tests/Asher.Services.Tests.csproj` | link do novo arquivo |
| `Asher.Services.Tests/ReplacementSessionTests.cs` (novo) | 7 testes, incluindo o probe |

Não alterados: registry, `ContentAssetLoader`, `ReplacementCache`, `ReplacementOwnership`, manifesto,
13 wrappers, `Game.Content`, `ContentPatcherPatch`.

## 5. Instrumentação de `Unload`

Ordem real em `PatchedContentManager.Unload()`:

1. `lock (_lifecycleSync)`.
2. `context` capturado.
3. `ReplacementSession.Unload(info, error)`:
   - log `Unload start manager=#N lifecycle=#L cache=X owned=Y`;
   - `cache.Clear()` → log `cache cleared`;
   - `ownership.DisposeAll` → log `ownership disposed` (falhas individuais viram `error`);
   - falhas de `Clear`/`DisposeAll` são logadas e **re-lançadas**;
   - `finally` limpa dedupe e incrementa `lifecycle`.
4. `finally` do manager: `base.Unload()` → log `base.Unload completed [context]`; falha é logada e
   re-lançada.
5. Exceções não são engolidas; sem `catch` genérico.

## 6. Versionamento dos logs

- `LoggedRequests`, `LoggedServes`, `LoggedCacheHits`, `LoggedFailures` agora são `HashSet` **por
  sessão** (manager), protegidos pelo lock do manager; não há mais dicionários estáticos globais.
- `Unload` limpa os quatro conjuntos e incrementa `_lifecycleId`.
- Todo log relevante inclui `manager=#N lifecycle=#L`, então eventos antes/depois do `Unload` são
  distinguíveis (`lifecycle=#1` → `#2`).
- Crescimento limitado ao número de assets por manager/ciclo; recriado a cada `Unload`. Managers
  nunca descarregados (`Game.Content` no XNA) mantêm apenas o conjunto do ciclo atual.

## 7. Identificação das referências

`Served` (novo e cache hit) inclui:

- `ref=0x{RuntimeHelpers.GetHashCode(instance):X8}`;
- `type=…`, asset key, `manager=#N`, `lifecycle=#L`;
- `(cached)` no hit.

O hash é apenas um identificador de diagnóstico de sessão: não é único globalmente, não substitui
`ReferenceEquals` e não deve ser usado como igualdade semântica.

## 8. Probe controlado

`ReplacementSessionTests.Probe_FirstServeThenCacheHitThenUnloadThenRebuild`:

1. cria `ReplacementSession` (mesma classe usada pelo manager);
2. factory determinística;
3. primeira solicitação → `ServedNew`, `ReferenceEquals` verdadeiro, cache/ownership = 1;
4. segunda solicitação sem `Unload` → `ServedCached`, mesma referência, factory não chamada de novo;
5. `Unload` → cache/ownership = 0, objeto descartado uma vez;
6. nova solicitação → `ServedNew`, referência **diferente** (`NotSame`), ownership = 1;
7. novo `Unload` descarta a nova referência.

Limitação explícita: o probe exercita a lógica de produção (`ReplacementSession`), **não** o
`ContentManager` XNA nem `Texture2D.FromStream`. A integração XNA continua dependente de runtime.

## 9. Testes novos e existentes

Novos (7): probe completo; eventos em ciclos distintos; isolamento entre sessões; conflito de tipo
sem reconstrução; resultado “not usable” sem cache/ownership; falha de descarte reportada sem abortar;
concorrência sob lock equivalente ao do manager.

Resultado final: **101 aprovados, 0 falhas, 0 ignorados** (94 anteriores + 7 novos).

## 10. Build

- `net472`, x86; **0 erros, 14 avisos** (`CS8632`, anotações nullable; 12 anteriores + 2 do novo
  arquivo). Nenhuma dependência nova.

## 11. Artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `6bb860b19aa9f343d0ef810631a6c0a82feb5c8fda4b2a5f31e9e01ba843f505` |
| Tamanho | 28.160 |
| MVID | `06579fb7-1959-4341-b508-5afec67144a0` |
| Target | `.NETFramework,Version=v4.7.2` |
| Arquitetura | PE32 x86 |

Deps: `mscorlib`, `Asher.SDK`, `Microsoft.Xna.Framework`/`.Graphics`/`.Game` 4.0.0.0, `System.Core`,
`System.Web.Extensions`, `0Harmony` 2.4.2. Evidência REA:
`ev_594111893e457c542bd9bad052f95419a9cccdeb1af5f74e56e8dd4f872f00f0`.

## 12. Dependências verificadas

Nenhuma DLL foi copiada para o jogo; GAC/Asher SDK/Harmony permanecem os já instalados. A DLL
instalada no jogo continua `94578267…baa19`; manifesto e PNG com hashes da preparação.

## 13. Limitações remanescentes

- Integração XNA (`Load<T>`, `Texture2D.FromStream`, `Unload` real) não exercitada.
- Instrumentação é verbosa: até 4 linhas por `Unload` de cada manager (46 chamadas de unload no Dust).
- `ref=0x…` é diagnóstico, não identidade global.
- `Game.Content` continua sem `Unload`/`Dispose` no XNA.
- Conflito de tipo (F8) só se confirma em runtime.
- Instrumentação é temporária; deve ser removida/condicionada após a validação.

## 14. Confirmação de não execução

Dust e launcher **não** foram executados; nenhuma DLL foi instalada ou substituída.

## 15. Vault

O Vault Obsidian **não** foi acessado nem modificado.

## 16. Git

Nenhum commit, branch, tag, push ou PR foi criado ou executado.

## Conclusão

**READY FOR REVIEW** — instrumentação e probe implementados, suíte e build aprovados. Aguarda a
revisão da Fase 15.
