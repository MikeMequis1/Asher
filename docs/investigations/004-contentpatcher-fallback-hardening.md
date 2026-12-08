# Investigação 004 — Hardening dos caminhos de fallback do ContentPatcher

Data: 2026-12-08. Base: `docs/investigations/003-contentpatcher-pre-runtime-review.md`.
Nenhum jogo executado; nada copiado para a instalação; Vault não acessado; sem commit.

## 1. Correções realizadas

### R1 — Resolução de caminho (`ContentPatchRegistry.TryGetReplacement`)

- `ResolveAssetPath` agora é chamado dentro de `try/catch` filtrado para falhas de dado:
  `InvalidOperationException` (escape), `ArgumentException`, `NotSupportedException`, `IOException`.
- Em falha: `assetPath = string.Empty`, aviso único por asset key
  (`Cannot resolve replacement path for '<asset>' (FromFile='<...>'): <causa>`) e `return false`.
- `PatchedContentManager.Load<T>` segue para `base.Load<T>` porque `TryGetReplacement` devolveu
  `false`; nenhuma exceção atravessa a carga.
- A rejeição de path traversal continua em `ResolveAssetPath` (nenhuma mudança de regra), agora
  convertida em fallback em vez de exceção.
- Erros de programação fora desse conjunto (ex.: `NullReferenceException`) continuam propagando.

### R2 — `rootDirectory` e `serviceProvider` (`PatchedContentManager.CreateFrom`)

Inspeção do XNA real usado pelo jogo (ver seção 2) confirma os campos. O código agora:

- Falha com `AsherLog.Error` e retorna `null` se `serviceProvider` não existir no tipo.
- Falha com `AsherLog.Error` e retorna `null` se `rootDirectory` não existir no tipo.
- Falha com `AsherLog.Warning` e retorna `null` se `serviceProvider` for `null`.
- Falha com `AsherLog.Warning` e retorna `null` se `rootDirectory` não for `string` (inclui `null`).
- **Não usa mais `?? string.Empty`.** Uma string vazia vinda do campo é aceita como valor real, não
  como substituto fabricado.
- `ContentPatcherPatch` passou a logar apenas `(reason logged by CreateFrom)` no campo, evitando a
  mensagem antiga e incorreta “missing service provider”.

### R3 — Carregamento da textura (`ContentAssetLoader.LoadTexture`)

- `File.OpenRead` e `Texture2D.FromStream` agora estão dentro de `try/catch`.
- `TargetInvocationException` (falha dentro de `FromStream`, ex.: PNG inválido) → aviso
  `Failed to decode replacement texture '<path>': <inner>` e `null`.
- `IOException`, `UnauthorizedAccessException`, `NotSupportedException`, `ArgumentException`
  (arquivo/path) → aviso `Failed to open replacement texture '<path>': <causa>` e `null`.
- `null` retorna ao chamador, que cai em `base.Load<T>`; comportamento original preservado.
- Exceções de programação (método não encontrado, acesso, argumentos do `Invoke`) permanecem fora do
  filtro e não são escondidas.

## 2. Evidência da inspeção do XNA

Assembly inspecionado: `C:\Windows\Microsoft.NET\assembly\GAC_32\Microsoft.Xna.Framework\v4.0_4.0.0.0__842cf8be1de50553\Microsoft.Xna.Framework.dll`

| Fato | Valor |
|---|---|
| SHA-256 | `38e7093f52d7474bbc6256906519781a1210d7da50a1c667b52716fcf49ca130` |
| Tamanho | 679.424 bytes |
| Identidade | `Microsoft.Xna.Framework` 4.0.0.0, PKT `842cf8be1de50553` |
| Arquitetura | PE32 x86 (GAC_32) |
| MVID | `b5670410-a7b6-4100-af8b-64f5878f5c83` |

Campos de `Microsoft.Xna.Framework.Content.ContentManager` (REA `inspect_managed_members`,
`ev_952cd36eb0fe453baf1e66820ada515f7512cea35d373cc1a346b34dd2cf7a70`):

| Campo | flags | Decodificação | Tipo |
|---|---|---|---|
| `serviceProvider` | 1 (0x01) | `Private`, instância | `System.IServiceProvider` |
| `rootDirectory` | 1 (0x01) | `Private`, instância | `string` |
| `fullRootDirectory` | 3 (0x03) | `Assembly`, instância | `string` |
| `isRootDirectoryAbsolute` | 1 | `Private` | `bool` |
| `loadedAssets` | 1 | `Private` | `Dictionary<string, object>` |
| `disposableAssets` | 1 | `Private` | `List<IDisposable>` |

Construtores: `0x060002e3 (IServiceProvider)` e `0x060002e4 (IServiceProvider, string)` — ambos
`Public|HideBySig|SpecialName|RTSpecialName` (flags 6278). O ctor de dois argumentos usado por
`PatchedContentManager` existe e é público.

Conclusão: os nomes, a visibilidade privada e os tipos usados por `CreateFrom` estão corretos para a
versão XNA do jogo. `fullRootDirectory` é derivado internamente pelo XNA; não precisa ser copiado.
Evidência do artefato XNA: `ev_849250dcc4843776aab910b29c8ae443d3a46297851d016093c4db8d51e276ca`.

## 3. Testes executados e limitações

Comando: `dotnet test Asher.Services.Tests\Asher.Services.Tests.csproj -c Debug`

Resultado: **75 aprovados, 0 falhas, 0 ignorados** (2 novos casos).

Novos casos em `ContentPatchStoreTests` (lógica espelhada de resolução de path):
- `ResolveAssetPath` rejeita `assets/../../escape.png` (travessia com `..`).
- `ResolveAssetPath` rejeita caminho vazio (resolveria para a própria pasta `patches`, fora da raiz
  com separador).

Limitações:
- O runner é `net8.0`; o mod é `net472` e referencia XNA do GAC. **Nenhum teste adicionado exercita o
  código do mod em si** (R1, R2, R3). Não foi criado projeto de teste net472, conforme restrição.
- R1/R2/R3 só serão comprovados no processo do jogo. O que os testes cobrem é o contrato de
  normalização/resolução que o runtime espelha.
- `Texture2D.FromStream` não foi exercitado; `TargetInvocationException` é tratado por contrato da
  API, não por observação neste runner.

## 4. Resultado do build

Comando:
```
dotnet build Patches\Asher.Patching.ContentPatcher\Asher.Patching.ContentPatcher.csproj -c Debug -p:Platform=x86
```

Configuração: `Debug|x86`, `net472`, `PlatformTarget x86`, `Deterministic=true`.

Resultado: **0 erros, 10 avisos** (`CS8632`, anotações nullable fora de `#nullable`; padrão existente).

## 5. Artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `7251972e8cdc47d01cf26fb0f0d30a9e394c5bd81247f2d6dda2505e2af44a2e` |
| Tamanho | 21.504 bytes |
| MVID | `021ae080-37ad-4438-a46f-3a89e04d1398` |
| Arquitetura | x86, PE32, IL-only |
| Target framework | `.NETFramework,Version=v4.7.2` |

Evidência REA: `ev_0efd030741b0039d372a37e61e3939b08abc5bfdf4e52d3a9030e0b38719052a`.

Dependências não mudaram: `0Harmony` 2.4.2 (hash idêntico ao instalado), `Asher.SDK` 1.0.0.0,
XNA 4.0 (`842cf8be1de50553`), `System.Web.Extensions`, BCL.

## 6. Riscos ainda existentes

1. **Execução não comprovada.** Nenhuma das correções R1–R3 foi exercitada no processo real; o
   hardening é lógica de tratamento, não teste de runtime.
2. **`Game.get_Content` continua criando um wrapper por chamada** (16 cargas via `Content` no
   startup). Cache descartado e managers não descartados permanecem como risco não medido. Alteração
   proibida nesta etapa.
3. **Formato do PNG / alpha.** XNA 4.0 `Texture2D.FromStream` não pré-multiplica alpha; o teste
   planejado usa imagem opaca para evitar esse efeito. Não é um defeito do patch.
4. **Duplicação de lógica** entre `Asher.Services.ContentPatcher.ContentPatchStore` (net8) e
   `RuntimeContentPatchLoader` (net472): os testes cobrem o lado do serviço; divergência futura entre
   os dois não é detectada automaticamente.
5. **Dedupe por nome bruto do asset**; variantes de escrita do mesmo asset podem gerar duas linhas.
6. **Path traversal** segue rejeitado, mas agora silenciosamente (fallback com aviso). Um `FromFile`
   inválido não quebra a carga, porém o replacement simplesmente não acontece — o log é a única pista.
7. **`CreateFrom` depende da identidade XNA correta** em runtime. Se o jogo carregar outra build do
   XNA, os campos podem diferir; nesse caso o wrapper falha com motivo logado, sem quebrar a carga.

## Arquivos alterados nesta etapa

- `Patches/Asher.Patching.ContentPatcher/ContentPatchRegistry.cs` (R1)
- `Patches/Asher.Patching.ContentPatcher/PatchedContentManager.cs` (R2)
- `Patches/Asher.Patching.ContentPatcher/ContentAssetLoader.cs` (R3)
- `Patches/Asher.Patching.ContentPatcher/ContentPatcherPatch.cs` (mensagem do chamador)
- `Asher.Services.Tests/ContentPatchStoreTests.cs` (2 testes)

Não alterados: `Game.get_Content`, SDK, JSONL, serviços do gerenciador, arquitetura do ContentPatcher.
