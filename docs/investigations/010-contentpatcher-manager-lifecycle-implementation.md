# Investigação 010 — Implementação da estabilização do ContentManager

Data: 2026-12-08. Implementação no repositório Asher. Nenhum jogo executado, nada instalado,
Vault não acessado, sem commit.

## 1. Arquivos alterados e justificativas

| Arquivo | Mudança | Motivo |
|---|---|---|
| `Patches/.../ReplacementOwnership.cs` (novo) | rastreio e descarte por identidade | ownership explícito dos substitutos |
| `Patches/.../PatchedContentManager.cs` | APIs públicas, ownership, `Unload()` | remover reflexão; descartar substitutos; serializar ciclo |
| `Patches/.../ContentAssetLoader.cs` | `ServiceProvider` público | remover dependência de campo privado |
| `Patches/.../ContentPatcherPatch.cs` | remove hook `get_Content`; atribui `Game.Content` uma vez | elimina wrapper por leitura |
| `Patches/.../Asher.Patching.ContentPatcher.csproj` | `ReplacementOwnership.cs`; referência `Microsoft.Xna.Framework.Game` | arquivo novo + acesso tipado a `Game` |
| `Asher.Services.Tests/Asher.Services.Tests.csproj` | link do arquivo puro | testar ownership no runner net8 |
| `Asher.Services.Tests/ReplacementOwnershipTests.cs` (novo) | 7 testes | dedupe, falhas, recarga, identidade |

Não alterados: manifesto, loader de JSON, registry, normalização/path guard, fallback de `Load<T>`,
SDK, JSONL, runtime, build Linux, 13 wrappers de campo.

## 2. Mudanças de arquitetura

- `Game.Content`: de **hook de getter com wrapper por leitura** para **atribuição única** no postfix
  do construtor. O wrapper passa a ter identidade e cache estáveis durante toda a sessão.
- `PatchedContentManager`: de instância somente-encaminhadora para **dona explícita** dos assets que
  cria, com descarte no `Unload()`.
- Resolução de provider: de **reflexão sobre campos privados** para **API pública** (`ServiceProvider`,
  `RootDirectory`), compatível com XNA 4.0 e com a superfície pública do FNA.
- Nenhum tipo XNA foi introduzido em registry, manifesto ou resolução de caminhos.

## 3. Ownership e comparador por referência

`ReplacementOwnership` (sem dependências de XNA):

- `HashSet<IDisposable>` com `ReferenceComparer`, que usa `ReferenceEquals` e
  `RuntimeHelpers.GetHashCode` — não depende de `Equals()` sobrescrito pelo objeto.
- `Track()` ignora `null`, é thread-safe e deduplica a mesma referência.
- `DisposeAll(Action<Exception>?)`: tira snapshot, **limpa o registro antes de descartar**, descarta
  cada item uma vez e continua após falha.
- Falha de `Dispose` → callback de erro; exceção do **próprio callback** é engolida para não
  interromper os demais descartes (comportamento exigido).
- Recarga após `Unload`: como o registro foi limpo, novos `Load` voltam a registrar normalmente.

Teste exigido pela revisão: dois objetos distintos que sobrescrevem `Equals` para `true` são
registrados e descartados individualmente (`Track_ObjectsWithEqualOverrides_AreTreatedAsDistinctReferences`).

## 4. Ciclo de vida Load/Unload e concorrência

Código atual de `PatchedContentManager`:

- `Load<T>` só entra no caminho especial se houver entrada no registry; a construção do replacement e
  o `Track` acontecem sob `_lifecycleSync`; o `Served` é logado após o sucesso.
- `Unload()`: sob o mesmo lock, `DisposeAll` (substitutos) em `try`, `base.Unload()` em `finally`.
  Exceções de descarte de substituto são **registradas e contidas**; exceções inesperadas de
  `base.Unload()` **propagam**.
- Fallback para `base.Load<T>` permanece fora do lock, como antes.

Evidência de concorrência:
- LOG 007: `Requested` ocorreu na **Thread 6** enquanto a Thread 1 seguia o loop do jogo — `Load`
  pode rodar fora da thread principal. (CONFIRMED)
- `Unload()` é chamado nos managers de campo a partir do fluxo de update/cena (46 chamadas estáticas
  no Dust); não há prova estática de sobreposição com `Load`.
- O `ContentManager` do XNA não tem sincronização interna (decompilado). (CONFIRMED)

Decisão: o lock serializa **construção/tracking** com o snapshot+descarte, eliminando a janela em
que um asset criado antes do `Unload` ficaria registrado depois dele. A segurança de **uso** do asset
após `Unload` continua sendo contrato do jogo (não usar conteúdo após `Unload`), como no XNA
original; o wrapper não tenta tornar o `ContentManager` inteiro thread-safe. Premissa documentada.

## 5. Alteração de `Game.Content`

Em `CtorPostfix`:

1. `__instance` é convertido para `Microsoft.Xna.Framework.Game` (tipado, sem reflexão).
2. Os 13 campos continuam sendo descobertos/envolvidos exatamente como antes.
3. `WrapGameContent(game)`:
   - lê `game.Content`; se nulo → warning e sai;
   - se já é `PatchedContentManager` → log e sai (idempotente);
   - exige `RootDirectory` não vazio (o `Game1..ctor` já definiu `"Content"`); senão warning e sai;
   - `CreateFrom` com `ServiceProvider`/`RootDirectory` públicos;
   - `game.Content = patched;` e log `Game.Content wrapped (root='Content')`.

O hook Harmony em `Microsoft.Xna.Framework.Game.get_Content` e o método `ContentGetterPostfix` foram
removidos. Não restou nenhuma referência a `get_Content` no diretório do mod.

## 6. Testes adicionados e resultados

`dotnet test Asher.Services.Tests\Asher.Services.Tests.csproj -c Debug`

- **82 aprovados, 0 falhas, 0 ignorados** (7 novos).
- Novos: dedupe por referência; descarte único + limpeza; continuação após falha com relato;
  recarga após `DisposeAll`; `Equals` sobrescrito; não descartar não-rastreados; callback de log
  lançando não interrompe.

Limitação explícita: o runner é `net8.0`; os testes cobrem apenas o algoritmo puro. Wrapper, XNA,
`Unload` real e identidade de `Game.Content` **não** são provados por eles.

## 7. Build

```
dotnet build Patches\Asher.Patching.ContentPatcher\Asher.Patching.ContentPatcher.csproj -c Debug -p:Platform=x86
```

- **0 erros, 11 avisos** (`CS8632`, anotações nullable fora de `#nullable`).
- `net472`, `PlatformTarget x86`.

## 8. Artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `8950dc6e4f8d8f786578166e39dbdde00d903e6443c56b10c3a761a7e2f5d1df` |
| Tamanho | 24.064 bytes |
| MVID | `e97028cc-b45b-426f-95ce-315ecab3134e` |
| Arquitetura | x86, PE32, IL-only |
| Target | `.NETFramework,Version=v4.7.2` |

Dependências: `mscorlib`, `Asher.SDK` 1.0.0.0, `Microsoft.Xna.Framework` / `.Graphics` / `.Game`
4.0.0.0 (`842cf8be1de50553`), `System.Core`, `System.Web.Extensions`, `0Harmony` 2.4.2.

Evidência REA: `ev_feb5508f0d39e9b5cd74854b9fa1dcfbd7bd6f33f42c5da1885add61a06704f4`.

## 9. Diferenças em relação ao plano original

1. **Referência adicional** a `Microsoft.Xna.Framework.Game.dll`: necessária para o acesso tipado a
   `Game` pedido pela revisão; não listada no plano.
2. **Lock de ciclo** em `PatchedContentManager` (além do lock interno do ownership): a revisão exigiu
   análise de concorrência; sem ele, um asset poderia ser registrado após o snapshot do `Unload`.
3. Comparador usa `IDisposable?` para casar a nulabilidade do runner de testes; no mod gera apenas o
   aviso já existente `CS8632`.
4. Nenhuma mudança em registry/manifesto/paths; o plano foi cumprido nesses pontos.

## 10. Riscos e pendências de runtime

1. **Não validado em runtime**: atribuição de `Game.Content`, identidade do wrapper, `Unload`/
   recarga e descarte real de texturas continuam pendentes de sessão autorizada.
2. Substituições **não passam pelo cache** do `ContentManager`; cada `Load` de um asset com
   replacement recria o objeto (comportamento anterior, agora rastreado e descartável).
3. Se o jogo usar um asset substituto após `Unload`, o descarte pode invalidá-lo — mesmo contrato
   dos assets originais; não mitigado pelo wrapper.
4. FNA: APIs agora são públicas, mas ainda faltam build com `FNA.dll`, `Game.Dispose` e validação
   Harmony/Mono; nada disso foi alterado.
5. Crash de áudio da 008 permanece fora de escopo.
6. O postfix depende de `RootDirectory` já configurado; se uma build futura mudar a ordem, o warning
   aparece e o `Game.Content` não é envolvido (os 13 campos continuam).

Critérios de conclusão atendidos estaticamente; validação de comportamento real exige fase de runtime.
