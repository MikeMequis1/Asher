# Investigação 020 — Remoção da instrumentação temporária do ContentPatcher

Data: 2026-12-08. Implementação/testes/build no repositório. Jogo não executado, nenhuma DLL
instalada, Vault não acessado, sem commit.

## 1. Resumo executivo

- Instrumentação diagnóstica removida de `ReplacementSession` e `PatchedContentManager`
  (`manager=#N`, `lifecycle=#N`, `ref=0x…`, logs por etapa do `Unload`).
- Comportamento funcional intacto: cache por instância, `OrdinalIgnoreCase`, hit retorna a mesma
  referência, inserção só após sucesso, ownership com dedupe por referência, `Unload` com
  `try/finally` e `base.Unload()`.
- Dedupe por sessão mantido; logs operacionais mantidos (`Requested`, `Served`, `(cached)`,
  warnings/erros) e uma linha-resumo `Unload: cache=X owned=Y`.
- Testes: **101 aprovados, 0 falhas** (mesma quantidade da Fase 12–14; dois testes adaptados).
- Build net472/x86: **0 erros, 16 avisos** `CS8632`.
- Artefato: `f2ac3aa4…de33`, 27.136 bytes, MVID `8ba70898…a48`.
- DLL instalada no jogo permanece a original (`94578267…baa19`).

## 2. Estado Git

Inicial: branch `content-patcher-electron`, HEAD `d5b77d7`, working tree com alterações não
commitadas das Fases 10–14 e relatórios não rastreados. Nada foi descartado.
Final: mesmas alterações + este relatório; nenhum commit/branch/tag/push.

## 3. Arquivos alterados

| Arquivo | Mudança |
|---|---|
| `Patches/.../ReplacementSession.cs` | remoção de manager/lifecycle/ref/etapas de log; resumo de Unload |
| `Patches/.../PatchedContentManager.cs` | remoção de manager ID/contexto/log de conclusão do base |
| `Asher.Services.Tests/ReplacementSessionTests.cs` | adaptação de 2 testes; construtor sem ID |
| `docs/investigations/020-...md` | este relatório |

Não alterados: cache, ownership, registry, `ContentAssetLoader`, `ContentPatcherPatch`, manifesto,
PNG, 13 wrappers, `Game.Content`.

## 4. Elementos diagnósticos removidos

- `_nextManagerId`, `_managerId`, `ManagerId`, `ReplacementSession(int)`.
- `_lifecycleId`, `LifecycleId`, `Context`, incremento de lifecycle.
- `RuntimeHelpers.GetHashCode` usado para `ref=0x…` (identidade diagnóstica).
- `manager=#N`/`lifecycle=#N` em qualquer log.
- Logs por etapa: `cache cleared`, `ownership disposed`, `base.Unload completed`.
- Campos `ref=`/`type=` extras nos logs de `Served`.

## 5. Funcionalidades preservadas

- `ReplacementSession` como núcleo (cache/ownership/validação).
- Cache por instância, chave sem tipo, `StringComparer.OrdinalIgnoreCase`.
- Cache hit devolve a mesma referência sem chamar a factory.
- Inserção apenas após `is T` e `Track`.
- `ReplacementOwnership` com `ReferenceEquals`/`RuntimeHelpers.GetHashCode` (comparador interno —
  **preservado** por ser semântica, não diagnóstico).
- `Unload`: resumo → `cache.Clear` (try/catch log+rethrow) → `DisposeAll` em `finally` →
  limpeza do dedupe; `base.Unload` em `finally` no manager.
- Falhas individuais de descarte logadas e contidas; exceções de infraestrutura propagadas.
- Managers isolados (sessão por instância).
- Conflito de tipo → `ContentLoadException`.

## 6. Alterações nos testes

- `EventsAfterUnload_AreObservableInTheNewLifecycle` → `EventsAfterUnload_AreObservableAgain`:
  verifica 2 `Requested`/2 `Served`, resumo `Unload: cache=1 owned=1`, ausência de
  `lifecycle=`/`manager=#`.
- `DifferentSessions_DoNotShareCacheOrLogState`: sem identificadores; verifica cache/ownership
  independentes, Unload de A não afeta B e logs independentes.
- Construtores `new ReplacementSession(1/10/20)` → `new ReplacementSession()`.
- Probe mantido integralmente (mesma referência, factory não repetida, `(cached)`, Unload, descarte
  único, nova instância).

## 7. Resultado dos testes

`dotnet test Asher.Services.Tests\Asher.Services.Tests.csproj -c Debug`

- **101 aprovados, 0 falhas, 0 ignorados** (mesmo total anterior; nenhum teste funcional removido).

## 8. Build

`dotnet build ... -c Debug -p:Platform=x86 -t:Rebuild`

- **0 erros, 16 avisos** `CS8632` (anotações nullable fora de `#nullable`). A Fase 14 tinha 14; a
  diferença é da mesma categoria pré-existente, não de uma nova dependência ou API.

## 9. Identidade do artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `f2ac3aa46e4416efc8fc97fa133597a6e59bc9c09a70d7287c4adc4b9e78de33` |
| Tamanho | 27.136 |
| MVID | `8ba70898-145d-4b4f-b012-418758449a48` |
| Target | `.NETFramework,Version=v4.7.2` |
| Arquitetura | PE32 x86 |

Deps inalteradas: `mscorlib`, `Asher.SDK`, `Microsoft.Xna.Framework`/`.Graphics`/`.Game` 4.0.0.0,
`System.Core`, `System.Web.Extensions`, `0Harmony` 2.4.2.
Evidência REA: `ev_dc00fe885518cad73e4c7399570a98a6b8dd2f8e740f95a7bb7b962c58488679`.

## 10. Busca por instrumentação residual

Busca em `Patches/Asher.Patching.ContentPatcher/*.cs` por
`manager=#`, `lifecycle=#`, `ref=0x`, `ManagerId`, `LifecycleId`, `_nextManagerId`,
`_lifecycleId`, `Context`:

- **nenhuma ocorrência**;
- única ocorrência de `HashCode`: `ReplacementOwnership.ReferenceComparer.GetHashCode` usando
  `RuntimeHelpers.GetHashCode` — legítima (identidade de ownership), mantida.

## 11. Revisão do diff e escopo

- Apenas `ReplacementSession`, `PatchedContentManager` e o teste de sessão foram alterados.
- Nenhuma alteração em `ReplacementCache`, `ReplacementOwnership`, `ContentAssetLoader`,
  `ContentPatchRegistry`, `ContentPatcherPatch`, projeto/csproj, manifesto ou PNG.
- Sem refatorações fora do escopo; sem novas dependências.

## 12. Jogo e instalação

Dust e launcher não executados. Nenhuma DLL instalada/substituída. DLL instalada permanece
`94578267…baa19`; manifesto/PNG intactos.

## 13. Limitações remanescentes

1. P3 (cache hit natural) segue não comprovado em runtime; apenas probe automatizado.
2. Replacement via `Game.Content` não exercitado; descarte de substitutos por esse manager não
   comprovado.
3. `Game.Content` recebe `Unload` via `DeviceDisposing` (Investigação 018/011 adendo), mas não
   `Dispose`.
4. Testes net8 não substituem XNA.
5. Sem medição de memória/timing.

## 14. Decisão final

**GO** — remoção concluída, comportamento funcional preservado, suíte e build aprovados, nenhuma
instrumentação residual. Limitações P3/Game.Content permanecem documentadas; próxima etapa é a
revisão da Fase 18 e a decisão sobre a Fase 19.
