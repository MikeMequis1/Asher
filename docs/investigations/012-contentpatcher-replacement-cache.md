# Investigação 012 — Cache de replacements por ContentManager

Data: 2026-12-08. Implementação no repositório Asher. Nada executado/instalado; sem commit.

## 1. Implementação

### Novo componente puro

`Patches/Asher.Patching.ContentPatcher/ReplacementCache.cs`:

- `Dictionary<string, object>` **por instância**, `StringComparer.OrdinalIgnoreCase`.
- Chave = nome do asset (sem tipo), com normalização de separador `\` → `/` (equivalente ao
  `TitleContainer.GetCleanPath` do XNA para nomes de asset normais).
- `TryGet<T>` valida o tipo na recuperação; em incompatibilidade devolve `false` e o objeto
  conflitante, sem sobrescrever a entrada.
- `Set` só é chamado após construção bem-sucedida; `Clear` esvazia no `Unload()`.
- Sem dependência de XNA → testável no runner `net8`.

Diferenças documentadas em relação ao cache do XNA:

| Aspecto | XNA `ContentManager` | Cache de replacements |
|---|---|---|
| Escopo | por instância | por instância (`PatchedContentManager`) |
| Comparação | `OrdinalIgnoreCase` | `OrdinalIgnoreCase` |
| Chave | nome limpo (`GetCleanPath`) | nome com `\` → `/` |
| Tipo na chave | não | não |
| `Content/`/`.xnb` | não removidos | não removidos (registry trata isso) |
| Inserção | após `ReadAsset` bem-sucedido | após construção/validação bem-sucedida |

### `PatchedContentManager`

Fluxo em `Load<T>` (sob `_lifecycleSync`):

1. Registry encontra replacement.
2. `Requested` (uma vez por asset+tipo).
3. **Consulta o cache antes de construir**; hit devolve a mesma referência e loga
   `Served ... (cached)` uma vez.
4. Se a entrada existe com tipo incompatível: `AsherLog.Error` e `ContentLoadException`
   (mesma semântica do XNA ao carregar tipo divergente), sem criar um segundo objeto.
5. Miss: constrói via `ContentAssetLoader`, valida `is T`, registra no ownership **uma vez**,
   insere no cache e retorna.

`Unload()`: sob o mesmo lock, `Clear()` do cache → `DisposeAll` do ownership (snapshot, dedupe por
referência, falhas logadas e contidas) → `base.Unload()` em `finally`. Recarga posterior encontra
cache vazio e ownership vazio.

Não foi adicionado hook em `Game.Dispose`; a lacuna da Investigação 011 (wrapper de `Game.Content`
nunca recebe `Unload`) permanece, agora com crescimento limitado a uma entrada por asset.

## 2. Testes adicionados

`Asher.Services.Tests/ReplacementCacheTests.cs` (9 casos):

1. `Set`/`TryGet` devolve a mesma referência.
2. Busca é case-insensitive.
3. Separador `\` é normalizado.
4. Assets diferentes não compartilham entrada.
5. Tipo incompatível → `false` + objeto conflitante, sem sobrescrever.
6. `Clear` remove tudo.
7. Recarga após `Clear` cria nova instância.
8. Asset ausente → `false`.
9. Hits repetidos não duplicam ownership (`Track` uma vez, descarte uma vez).

Resultado: `dotnet test` → **91 aprovados, 0 falhas, 0 ignorados** (antes 82).

Limitação: o runner `net8` cobre apenas cache/ownership puros; `Load<T>`, `ContentLoadException`,
`Unload` real e XNA não são exercitados.

## 3. Build e artefato

```
dotnet build Patches\Asher.Patching.ContentPatcher\Asher.Patching.ContentPatcher.csproj -c Debug -p:Platform=x86
```

- **0 erros, 12 avisos** (`CS8632`, padrão existente).
- `net472`, x86, PE32 IL-only.

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `fbbd51b68bcdcb948fee1aa3206f633c4ac12cf472da8462e0495cea06d0966c` |
| Tamanho | 25.600 bytes |
| MVID | `92071a76-1f4a-4e36-a0b4-e7b90b36b265` |
| Target | `.NETFramework,Version=v4.7.2` |

Dependências inalteradas: `mscorlib`, `Asher.SDK`, `Microsoft.Xna.Framework` / `.Graphics` / `.Game`
(4.0.0.0, `842cf8be…`), `System.Core`, `System.Web.Extensions`, `0Harmony` 2.4.2.

Evidência REA: `ev_e45b6382ef1ac18b3ad3bd1ae3cba409f9d2af6b7493a63d328d2747376815da`.

## 4. Escopo preservado

- 13 wrappers de campo: nenhuma mudança no `WrapContentManagers`.
- Nenhum `get_Content` no mod; atribuição única de `Game.Content` intacta.
- Manifesto, registry, normalização/path guard, fallback `base.Load<T>` inalterados.
- Sem hook em `Game.Dispose`, sem FNA, sem build Linux.

## 5. Diferenças em relação ao plano

1. Log adicional `Served ... (cached)` (uma vez por asset) para tornar o hit observável em runtime.
2. Incompatibilidade de tipo **lança** `ContentLoadException` (paridade com XNA) após log; o plano
   pedia comportamento explícito, sem definir throw/fallback.
3. Chave normaliza `\` → `/`; o plano não detalhava normalização além de OrdinalIgnoreCase.

## 6. Riscos e pendências

1. **Runtime não comprovado**: referência única, limpeza e recarga reais dependem de sessão
   autorizada.
2. **`Game.Content` nunca é `Unload`ado no XNA** (Investigação 011): o cache agora limita a uma
   entrada por asset, mas o descarte no encerramento continua por conta do processo/SO.
3. **Throw em tipo incompatível** pode encerrar a carga se o jogo pedir o mesmo nome como tipos
   diferentes; o XNA faria o mesmo, mas não foi observado no Dust.
4. **Assets substitutos não entram no cache base**; o cache é só de replacements; assets sem
   substituição seguem o caminho original.
5. FNA e Harmony/Mono continuam não validados.
6. Crash de áudio da 008 permanece fora de escopo.

Aguardo revisão. Nenhuma DLL foi instalada e nenhum runtime foi executado.
