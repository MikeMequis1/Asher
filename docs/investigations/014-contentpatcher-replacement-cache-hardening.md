# Investigação 014 — Hardening do ReplacementCache

Data: 2026-12-08. Implementação no repositório Asher. Nada executado no jogo, nada instalado,
Vault não acessado, sem commit.

## 1. Resumo executivo

F1 e F2 da Investigação 013 corrigidos; três testes adicionados (entrada nula/vazia, sobrescrita,
concorrência sob o lock do manager). Suíte passou de **91 para 94** testes, build `net472/x86` sem
erros. Nenhum caminho aprovado nas Fases 10/11 foi alterado.

## 2. Escopo e arquivos alterados

| Arquivo | Mudança |
|---|---|
| `Patches/.../PatchedContentManager.cs` | `Unload()` com `try/finally` aninhados |
| `Patches/.../ReplacementCache.cs` | comentários corrigidos (sem equivalência ao registry/XNA) |
| `Asher.Services.Tests/ReplacementCacheTests.cs` | 3 testes novos |
| `docs/investigations/014-...md` | este relatório |

Não alterados: `ContentPatchRegistry`, `ContentAssetLoader`, `ContentPatcherPatch`, ownership,
`Load<T>`, 13 wrappers, `Game.Content`, csproj, manifesto.

## 3. Correção F1 — garantias de `Unload()`

Estrutura atual (`PatchedContentManager.cs`):

```csharp
lock (_lifecycleSync)
{
    try
    {
        _replacementCache.Clear();
    }
    finally
    {
        try
        {
            _replacementOwnership.DisposeAll(
                ex => AsherLog.Error($"[ContentPatcher] Failed to dispose replacement asset: {ex}"));
        }
        finally
        {
            base.Unload();
        }
    }
}
```

Garantias:

- `Clear()` falhando → ownership ainda é tentado e `base.Unload()` executa.
- `DisposeAll` falhando (improvável; ele captura falhas por item) → `base.Unload()` executa.
- Nenhum `catch` genérico novo; exceções de infraestrutura não são silenciadas.
- Ordem normal preservada: cache → ownership → base.
- Semântica de exceção: se `Clear` lançar e as operações internas concluírem, a exceção original
  propaga; se uma operação interna também lançar, a exceção interna propaga no lugar (semântica
  padrão de `finally` em C#). Não há supressão silenciosa.

## 4. Correção F2 — semântica documentada da chave

`ReplacementCache` agora documenta explicitamente:

- normaliza **apenas** separadores (`\` → `/`);
- **não** é `TitleContainer.GetCleanPath`: não colapsa `.`/`..`;
- **não** remove `Content/` nem `.xnb`; essa normalização pertence ao registry;
- formas equivalentes aceitas pelo registry não têm garantia de compartilhar entrada de cache;
- nomes planos observados no Dust (`gfx/ui/main_menu`, `Fonts/Arial`, `shaders/filter`) não
  apresentam o problema.

Nenhuma mudança de comportamento ou de normalização foi feita.

## 5. Testes adicionados

`ReplacementCacheTests`:

1. `Set_NullOrEmptyName_IsIgnored` — `Set(null)` e `Set("")` não armazenam; `Count == 0`.
2. `Set_OverwritesSameKey_AndStaysCaseInsensitive` — sobrescrita por chave com caixa diferente
   devolve a nova referência, `NotSame` da antiga, `Count == 1`; nenhum descarte automático.
3. `ConcurrentAccess_UnderManagerLock_PreservesEveryEntry` — 8 tarefas × 200 escritas e leituras
   sob um lock externo equivalente ao `_lifecycleSync`; `Count` exato, nenhuma leitura perdida,
   escrita/leitura concorrente na mesma chave sem exceção. O teste **não** presume que a classe
   isolada seja thread-safe; reproduz o modelo real de acesso.

## 6. Resultados dos testes

`dotnet test Asher.Services.Tests\Asher.Services.Tests.csproj -c Debug`

- **94 aprovados, 0 falhas, 0 ignorados** (Fase 11: 91).

## 7. Resultado do build

```
dotnet build Patches\Asher.Patching.ContentPatcher\Asher.Patching.ContentPatcher.csproj -c Debug -p:Platform=x86
```

- **0 erros, 12 avisos** (`CS8632`, anotações nullable fora de `#nullable`; padrão existente).
- `net472`, `PlatformTarget x86`.
- Nenhuma alteração inesperada em relação à Fase 11.

## 8. Artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `7c0b0e75c3dc30bf905fedd193b38e03e70f4f519a45d12f3a1a1ac953b00f8c` |
| Tamanho | 25.600 bytes |
| MVID | `6332af6a-a263-44cc-a979-7fd0595ff104` |
| Target | `.NETFramework,Version=v4.7.2` |
| Arquitetura | PE32 x86, IL-only |

Dependências: `mscorlib`, `Asher.SDK` 1.0.0.0, `Microsoft.Xna.Framework` / `.Graphics` / `.Game`
4.0.0.0 (`842cf8be1de50553`), `System.Core`, `System.Web.Extensions`, `0Harmony` 2.4.2.

Evidência REA: `ev_b5bfb4c4961d23d47465ce2b86488d07d2028de825761f0474eab4a9f4b8117b`.

## 9. Comparação com a Fase 11

| Item | Fase 11 | Fase 14 |
|---|---|---|
| Testes | 91 | 94 |
| `Unload` | `Clear` fora do try | `try/finally` aninhados |
| Comentário do cache | alegava equivalência com registry | descreve só separadores |
| `Load<T>`/cache/ownership | — | inalterados |
| Build | 0 erros, 12 avisos | igual |
| Tamanho | 25.600 | 25.600 |

Hash mudou em relação à Fase 11 (esperado: mudança de código).

## 10. Riscos e limitações remanescentes

1. **F8 (Investigação 013)** continua: conflito de tipo lança `ContentLoadException`; precisa ser
   observado em runtime.
2. `Game.Content` sem `Unload`/`Dispose` no XNA (Investigação 011); cache limita crescimento, não
   resolve descarte no encerramento.
3. Chave de cache não equivale a todas as formas aceitas pelo registry (documentado; nomes do Dust
   são planos).
4. `Clear()` só falharia em cenário extremo (OOM); agora as demais operações são garantidas.
5. Concorrência real de uso após retorno × `Unload` continua sob contrato do jogo/XNA; o lock cobre
   apenas estado interno.
6. Testes `net8` não substituem runtime XNA.

## 11. Verificação de escopo

- Jogo/launcher não executados; nenhuma DLL instalada; nenhuma configuração do jogo alterada.
- Vault não acessado; sem commit/push/branch/tag.
- Nenhuma alteração em manifesto, registry, `ContentAssetLoader`, Harmony, 13 wrappers,
  `Game.Content`, FNA/Linux ou crash de áudio.

## 12. Decisão

**GO** — F1 corrigido, F2 documentado sem alegações não comprovadas, testes de entrada inválida,
sobrescrita e concorrência presentes, 94 testes aprovados, build sem erros. A validação de runtime
permanece como fase separada, condicionada à revisão deste relatório.
