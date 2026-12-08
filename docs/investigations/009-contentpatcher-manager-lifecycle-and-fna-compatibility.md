# Investigação 009 — Ciclo de vida dos ContentManagers e compatibilidade futura com FNA

Data: 2026-12-08. Investigação **exclusivamente estática**. Nenhum código, DLL, configuração ou
arquivo do jogo foi alterado. Jogo não executado. Vault não acessado. Sem commit.

## 1. Resumo executivo

- O problema de “wrapper por leitura” é **real, mas limitado**: o jogo acessa
  `Game.get_Content` em **19 pontos estáticos**, todos dentro de `Dust.Game1` (ctor, `LoadContent`,
  `LoadInitContent`). Não há acesso por frame no código do jogo. (CONFIRMED)
- Cada acesso cria um `PatchedContentManager` novo e não o reutiliza; o cache interno do XNA é
  **por instância**, então esses wrappers nunca compartilham cache com `Game.Content` original.
  (CONFIRMED por código e pelo XNA decompilado)
- Os 13 ContentManagers de campo são wrappers **persistentes**, guardados nos campos estáticos; a
  identidade deles é estável e o jogo chama `Unload()` neles nos pontos de troca de cena.
  (CONFIRMED)
- `Game.get_Content` original continua sendo o `ContentManager` da base; `Game.Dispose` do XNA **não**
  descarta `Content`; o do FNA **descarta**. (CONFIRMED nas duas fontes)
- Texturas substitutas criadas por `Texture2D.FromStream` **não entram na lista de descartáveis** do
  manager; `Unload()`/`Dispose()` não as liberam. (CONFIRMED por código; impacto em GPU depende de
  finalização/GC, UNKNOWN)
- XNA e FNA são compatíveis nas APIs usadas, **exceto** dois pontos: (a) `ServiceProvider` é campo
  privado no XNA e propriedade pública no FNA — a reflexão atual quebra no FNA; (b) `Game.Dispose`
  descarta `Content` no FNA. `rootDirectory` é privado nos dois, mas `RootDirectory` é público nos
  dois. (CONFIRMED por decompilação do XNA e código-fonte do FNA)
- O build Linux (`Asher.Linux/build-managed.sh`, linha 96) compila o ContentPatcher **sem** referência
  a FNA/XNA, embora o projeto use tipos do framework; isso precisa ser resolvido antes de FNA.
  (CONFIRMED no script do repositório)
- Recomendação: **GO WITH CHANGES** — pequenas correções de ciclo de vida (usar APIs públicas,
  substituir o getter por atribuição única de `Game.Content`, rastrear descartáveis de replacement)
  e adiar a separação core/adapter até o trabalho real de FNA.

## 2. Escopo e limitações

Analisado: código atual do ContentPatcher no worktree, assemblies XNA 4.0 do GAC (decompilação),
assembly Dust (`DustAET.real.exe`, SHA-256 `2a06ecbc…7e23`, MVID `1349f755…`) e código-fonte público
do FNA (`https://github.com/FNA-XNA/FNA`, branch `master`, consultado em 2026-12-08).

Limitações:
- A versão exata do FNA empacotada no Dust Linux **não está disponível localmente**; as conclusões FNA
  vêm do `master` público e podem divergir da build do jogo. (UNKNOWN)
- Nenhuma medição de runtime (contagem de chamadas, memória, GC) foi feita.
- Contagens estáticas não equivalem a chamadas em runtime; estão marcadas como tal.
- A exceção de áudio da Investigação 008 permanece fora de escopo.

Artefatos XNA analisados (GAC_32):

| Assembly | SHA-256 | Versão |
|---|---|---|
| `Microsoft.Xna.Framework.dll` | `38e7093f52d7474bbc6256906519781a1210d7da50a1c667b52716fcf49ca130` | 4.0.30901.0 |
| `Microsoft.Xna.Framework.Game.dll` | `b5dffdd8125abef2a4507ba4e1d2f11062143f0a63d48fe4f298b95ad746a1f0` | 4.0.30901.0 |
| `Microsoft.Xna.Framework.Graphics.dll` | `560080fc39021c611ca9d076dcebed312faf6d7d1413c2dc523683ea635e9f55` | 4.0.30901.0 |

## 3. Inventário dos pontos de acesso a `Game.get_Content`

Fonte: REA `inspect_managed_members` em `Dust.Game1` (evidência
`ev_9f6155bdb9670ba75a8656e8b1e3f23a0d70e554e620ae957055b7f1180bf78d`) e decompilação ILSpy do
assembly do jogo. (CONFIRMED)

| Chamador | Sites |
|---|---|
| `Dust.Game1..ctor` | 1 (IL 75 — `Content.RootDirectory = "Content"`) |
| `Dust.Game1.LoadContent` | 2 (IL 23, 44) |
| `Dust.Game1.LoadInitContent` | 16 (IL 1…933) |
| **Total** | **19** |

- Todos os acessos estão em `Dust.Game1`. Não há `Game1.Content`, `base.Content` nem atribuição a
  `Content` em nenhum outro tipo do assembly. (CONFIRMED por busca no código decompilado)
- `Dust.NavClasses.NavManager.LoadContent(ContentManager)` recebe o resultado de `Content` como
  argumento (`Game1.cs:1034`), carrega `gfx/ui/nav_elements` e **não guarda** o manager.
  (CONFIRMED)
- O getter é acessado **durante construção, inicialização e carregamento**; não há evidência de
  acesso em `Update`, `Draw` ou encerramento. (CONFIRMED para o código Dust; UNKNOWN para chamadas
  internas de terceiros)

Não confundir com os getters dos 13 campos (`GetTitleContent()` etc.), que são estáticos e
frequentemente usados em gameplay; esses retornam os wrappers persistentes, não o `Game.Content`.

## 4. Ciclo de vida dos ContentManagers

### 4.1 Origem

- O XNA cria `Game.content = new ContentManager(gameServices)` no construtor do `Game`
  (`Microsoft.Xna.Framework.Game.dll`, IL do ctor), com `RootDirectory` vazio; o Dust define
  `Content.RootDirectory = "Content"` no `Game1..ctor`. (CONFIRMED)
- O Dust cria os 13 managers em `Dust.Game1..ctor` via `new ContentManager(Services)` e define
  `RootDirectory = "Content"` em cada um. (CONFIRMED — Investigação 001)
- O postfix do ContentPatcher substitui os 13 campos por wrappers e mantém os wrappers ali.

### 4.2 Quem referencia o quê

| Objeto | Referência após o wrap | Vive até |
|---|---|---|
| `Game.content` (original) | campo privado do `Game` | fim do processo; FNA descarta no `Game.Dispose`, XNA não |
| 13 managers originais | nenhuma referência gerenciada conhecida | GC (após o wrap) |
| 13 wrappers | campos estáticos `Dust.Game1.*Content` | processo (estáticos) |
| wrappers de `Game.Content` | variável temporária do chamador | GC após a expressão |

`Game.Dispose` do XNA descarta componentes e `GraphicsDeviceManager`, **não** `Content`
(CONFIRMED). O do FNA descarta `Content` (linha 318 do `Game.cs` público). Dust não tem `Dispose`
de `Game1`; só chama `Unload()` nos managers de campo em trocas de cena (46 ocorrências
decompiladas, ex.: `Menu.UnloadMenuTextures`, `Map` e `HUD`). (CONFIRMED)

## 5. Ciclo de vida dos wrappers

Implementação atual (`ContentPatcherPatch.cs`, linhas 76–95 e 126–135):

- Hook Harmony em `Microsoft.Xna.Framework.Game.get_Content` (método declarado).
- Postfix recebe `ref object __result` (o manager original), chama
  `PatchedContentManager.CreateFrom(__result)` e substitui o resultado.
- Não há cache, dicionário nem `ConditionalWeakTable`.
- A única guarda é `__result is PatchedContentManager` (nunca verdadeiro na prática, porque o getter
  devolve sempre o original).
- Consequência: **cada leitura de `Game.Content` devolve uma instância nova de wrapper**.
  (CONFIRMED por código)

`PatchedContentManager` (linhas 15–41, 86–110):

- Herda `ContentManager`; construtor privado `(IServiceProvider, string)`.
- Copia `serviceProvider` e `rootDirectory` do original por reflexão em campos privados.
- `Load<T>` consulta o registry; se houver replacement e a construção der certo, devolve o objeto;
  senão `base.Load<T>`.
- Não sobrescreve `Unload()` nem `Dispose()`.

Portanto o wrapper é uma **segunda instância com estado próprio** (cache e lista de descartáveis),
não um simples encaminhador. Para os 13 campos, ele substitui o original de forma permanente. Para
`Game.Content`, é uma camada temporária por chamada. (CONFIRMED)

## 6. Análise de cache e identidade

`ContentManager.Load<T>` do XNA (decompilado):

- `loadedAssets` é `Dictionary<string, object>` **por instância**, comparador
  `OrdinalIgnoreCase`; `Load` normaliza o caminho e devolve do cache se existir.
- `ReadAsset` abre o `.xnb` e adiciona o resultado ao cache daquela instância.
- `Unload()` descarta os `disposableAssets` e limpa o cache.

Consequências:

1. **Cache pertence ao wrapper**, não ao original. Nos 13 campos, o wrapper é o único manager desde
   o construtor, então o cache é efetivo. (CONFIRMED)
2. Em `Game.Content`, cada acesso cria wrapper com cache vazio. Uma segunda carga do mesmo asset por
   outro acesso **releria o `.xnb` e criaria outra instância**. (LIKELY — decorre do código; não
   observado em runtime)
3. Os 19 acessos estáticos carregam nomes distintos; não há duplicata estática de asset conhecida.
   Repetição real depende de quantas vezes `LoadInitContent`/`LoadContent` rodam por sessão.
   (UNKNOWN)
4. Objetos retornados pelos wrappers temporários são guardados em campos do jogo (ex.: `loadTex`,
   `font`, `filterEffect`), então permanecem vivos; o wrapper em si é coletável. (CONFIRMED)
5. `Game.Content` original nunca recebe os assets carregados por wrappers; um eventual
   `Content.Unload()`/`Content.Dispose()` não os descarta. (CONFIRMED)
6. Assets substitutos (`Texture2D` criada por `FromStream`) **não são registrados** na lista de
   descartáveis do wrapper; nem `Unload()` nem `Dispose()` do XNA os liberam. (CONFIRMED)
7. Risco de duplicação de recursos gráficos: só se ocorrer a mesma carga por wrappers diferentes
   (item 2). Não há evidência de falha em 007/008. (LIKELY/UNKNOWN)
8. Referências a objetos descartados: não há caminho conhecido; `Texture2D` substituta pode ser
   descartada pelo finalizador do `GraphicsResource` (CONFIRMED que existe finalizador no XNA), mas
   o timing é indeterminado. (UNKNOWN para impacto)

Identidade: `ReferenceEquals(Game.Content, Game.Content)` é **falso** com o hook atual. O Dust não
compara nem armazena essa propriedade (CONFIRMED), então não há quebra observada; seria um problema
para qualquer código que espere identidade estável.

## 7. Análise de Dispose() e propriedade dos recursos

| Recurso | Criador | Dono esperado | Descarte hoje |
|---|---|---|---|
| 13 managers originais | `Dust.Game1..ctor` | jogo (campos) | substituídos; sem referência → GC |
| 13 wrappers | ContentPatcher | jogo (campos estáticos) | nunca `Dispose`; `Unload()` herdado nos pontos de cena |
| `Game.Content` original | XNA `Game..ctor` | `Game` (campo) | XNA não descarta; FNA descarta em `Game.Dispose` |
| wrappers temporários de `Game.Content` | ContentPatcher | ninguém | GC sem `Dispose` |
| assets originais carregados | manager | manager | `Unload()` do manager |
| assets substitutos | `Texture2D.FromStream` | chamador | **ninguém**; só finalizador/GC |

Conclusões:

- **Descarte duplo:** não há caminho atual. (CONFIRMED)
- **Descarte prematuro:** não há; o wrapper nunca é descartado. (CONFIRMED)
- **Ausência de descarte:** confirmada para assets substitutos e para wrappers temporários.
- Se um wrapper fosse descartado, seu `Unload()` herdado descartaria assets **originais** carregados
  por ele; como o wrapper é o único dono desses assets nos 13 campos, isso é correto. Para assets
  substitutos, nada acontece.
- `Dispose` do wrapper não deve descartar o manager original (ele não o referencia); não há risco de
  descarte compartilhado. (CONFIRMED)

## 8. Inventário de dependências específicas do XNA

| Dependência | Onde | Categoria | Observação |
|---|---|---|---|
| `ContentManager` (herança/override) | `PatchedContentManager` | API pública | `Load<T>` é virtual |
| `ContentManager.serviceProvider` (campo privado) | `PatchedContentManager.cs:15` | API interna/reflexão | XNA: campo privado; FNA: **não existe** (propriedade pública) |
| `ContentManager.rootDirectory` (campo privado) | `PatchedContentManager.cs:18` | API interna/reflexão | Existe nos dois, mas `RootDirectory` público é equivalente |
| `ContentManager.ServiceProvider` / `RootDirectory` (públicos) | não usados hoje | API pública | Disponíveis em XNA 4.0 e FNA |
| `ContentManager.Load<T>` | override | API pública | Mesma assinatura nos dois |
| `ContentManager.Unload` / `Dispose` | herdados, não sobrescritos | API pública | FNA adiciona finalizador e lista global |
| `Game.get_Content` | Harmony target | API pública | `Content` público get/set nos dois |
| `Game` (tipo por nome) | `ContentPatcherPatch` | API pública | Namespace igual |
| `Dust.Game1` + 13 campos | `ContentPatcherPatch` | Específico do jogo | XNA/FNA iguais enquanto a build for a mesma |
| `Texture2D` | `ContentAssetLoader:16` | API pública | Tipo resolvido por nome/assembly do device |
| `Texture2D.FromStream(GraphicsDevice, Stream)` | `ContentAssetLoader:44` | API pública | Existe em XNA 4.0 e FNA (FNA tem overload com `premultiplyAlpha`) |
| `IGraphicsDeviceService.GraphicsDevice` | `ContentAssetLoader:91–109` | API pública | Interface idêntica em FNA |
| `IServiceProvider.GetService` | `ContentAssetLoader:91` | API pública (BCL) | `GameServiceContainer` é `IServiceProvider` nos dois |
| Harmony (não-XNA) | hooks | Dependência externa | Funciona sobre Mono/FNA, mas não validado |
| `System.Web.Script.Serialization` | `RuntimeContentPatchLoader` | BCL legado | Portabilidade Mono não verificada |

Lógica independente de framework: parsing do `content.json`, `NormalizeTarget`, `BuildReplacementMap`,
`ResolveAssetPath` (proteção de traversal), registry, política de `Enabled`/`Action`, logging via
`Asher.SDK`.

Acoplados diretamente: `ContentPatcherPatch` (harmony target + descoberta de campos),
`PatchedContentManager` (herança/reflexão), `ContentAssetLoader` (device, Texture2D, FromStream).

## 9. Diferenças e riscos para FNA/Linux

Evidência FNA (código público, `master`, 2026-12-08):

| Tema | XNA 4.0 | FNA | Efeito |
|---|---|---|---|
| `ContentManager.ServiceProvider` | propriedade pública | propriedade pública | usar a propriedade resolve os dois |
| `rootDirectory` | campo privado | campo privado | `RootDirectory` público nos dois |
| Ctor `(IServiceProvider, string)` | existe | existe | compatível |
| `Load<T>` com cache por instância | sim | sim (chave normalizada com `/`) | mesma semântica |
| `Unload`/`Dispose` | limpa cache/descartáveis | idem + finalizador + lista estática | FNA pode finalizar |
| `Game.Dispose` descarta `Content` | **não** | **sim** (linha 318) | wrapper persistente seria descartado no FNA, se instalado em `Content` |
| `IGraphicsDeviceService` | interface | interface idêntica | compatível |
| `GameServiceContainer.GetService` | público | público | compatível |
| `Texture2D.FromStream` | existe | existe | compatível |
| `RecordDisposable` interno | `RecordDisposableObject` | `RecordDisposable` | nomes diferentes; não depender |
| Assembly | `Microsoft.Xna.Framework*.dll` | `FNA.dll` | DLL do mod não é binariamente compatível; precisa build separado |
| Plataforma | x86 | AnyCPU/Mono | csproj atual x86; Linux build usa `-platform:anycpu` |

Riscos Linux adicionais:

- **Build atual**: `Asher.Linux/build-managed.sh` linha 96 compila o ContentPatcher sem `-r` de
  FNA/XNA; como o projeto usa `ContentManager`/`Graphics`, o build Linux **não compila** no estado
  atual. (CONFIRMED no script)
- **Case sensitivity**: o mapa é `OrdinalIgnoreCase`, mas o caminho físico vem literal do JSON; em
  filesystem case-sensitive, `FromFile` precisa da caixa exata. (CONFIRMED por código; impacto
  depende do arquivo)
- **Separadores**: `ResolveAssetPath` normaliza `\` e `/`; `Path.GetFullPath` no Unix não trata `\`
  como separador, mas a normalização ocorre antes. (LIKELY)
- **BaseDirectory**: `ContentPatcherPatch` usa `AppDomain.CurrentDomain.BaseDirectory` como pasta do
  jogo; sob Mono com `LD_PRELOAD`, se é a pasta do executável é LIKELY, não verificado. (UNKNOWN)
- **Harmony/MonoMod** sobre FNA/Mono: não validado; o alvo deixa de ser genérico e deve ser
  equivalente, mas nenhuma evidência de runtime existe. (UNKNOWN)
- **JSON**: `System.Web.Script.Serialization` em Mono (System.Web.Extensions) é LIKELY disponível,
  não verificado. (UNKNOWN)

## 10. Proposta de fronteira arquitetural

A fronteira só se justifica quando o FNA for implementado. A forma avaliada:

```text
ContentPatcher.Core (sem referência a XNA/FNA)
  - Content manifest (parse/serialize)
  - NormalizeTarget / ResolveAssetPath
  - Replacement registry e política
  - Logging via Asher.SDK

Adapter (uma implementação por framework)
  - Descobrir/envolver ContentManagers
  - Resolver GraphicsDevice
  - Construir Texture2D
  - Disposal/Unload
```

Responsabilidades independentes: registry, resolução de alvo, leitura/validação do JSON, decisão de
`Enabled`/`Action`, política “só Texture2D”, logging.

Responsabilidades de adapter: herdar de `ContentManager`, reflexão/atribuição de campos, hook de
`Game.Content`, obtenção de `IGraphicsDeviceService`, `Texture2D.FromStream`, descarte.

`PatchedContentManager` **é** específico de XNA/FNA e pertence ao adapter, não ao core. O core pode
receber do adapter um `Func<string, Type, object?>` (ou interface mínima) para carregar asset — sem
tipos do framework.

Cuidado para não criar abstrações prematuras: hoje há exatamente 3 classes acopladas; o core
extraído teria pouco código (manifest + registry + paths). O ganho real é testabilidade em `net8`/Mono
e a possibilidade de compilar o adapter contra FNA sem tocar no core.

## 11. Comparação das alternativas de correção

| Alternativa | Benefícios | Custos/riscos | XNA | FNA | Testes |
|---|---|---|---|---|---|
| **1. Cache de wrappers (CWT original→wrapper)** | identidade estável; cache preservado; poucas linhas | precisa decidir descarte; CWT não chama Dispose; hook de getter continua | preserva | reflexão de campo ainda quebra o wrap | fáceis (unidade com dublês) |
| **2. Associação ao Game (dicionário/CWT Game→manager)** | identidade durante a vida do Game; recriação tratada | referência fraca necessária; estado após Game descartado; mais complexo que 1 | preserva | idem 1 | médios |
| **3. Atribuir `Game.Content` uma vez no postfix do ctor** | um único wrapper persistente; cache e identidade estáveis; remove hook de getter; sem custo por acesso | depende de ninguém reatribuir `Content` (CONFIRMED: ninguém); FNA descarta no `Game.Dispose` (correto); XNA não descarta (igual ao atual) | simples | funciona (setter público nos dois) | fácil; um teste lógico do helper |
| **4. Manter atual** | zero mudança; sem regressão observada em 007 | mantém wrappers temporários, perda de cache e descarte de substitutos; identidade instável | ok | reflexão de `serviceProvider` falha | nenhum |

Evidência que favorece a alternativa 3: o XNA/FNA expõem `Content` com setter público
(CONFIRMED); o Dust só escreve `Content.RootDirectory` e nunca reatribui `Content` (CONFIRMED); os
19 acessos são de inicialização, não de frame (CONFIRMED).

## 12. Recomendação técnica

**GO WITH CHANGES** — antes de ampliar o ContentPatcher:

1. **Trocar reflexão por API pública** em `PatchedContentManager.CreateFrom`:
   `contentManager.ServiceProvider` e `contentManager.RootDirectory`. Elimina dependência de nomes de
   campos privados e já funciona em XNA 4.0 e FNA. (mudança pequena, testável)
2. **Substituir o postfix de `Game.get_Content` por uma atribuição única** de `Game.Content` no
   postfix do construtor (com o wrapper criado a partir do manager original). Elimina os wrappers
   por leitura, preserva cache/identidade e remove um target Harmony de framework.
3. **Rastrear descartáveis de replacement** no wrapper: manter lista própria e sobrescrever
   `Unload()` para descartar as texturas substitutas junto com as originais. Fecha a lacuna de
   propriedade sem usar APIs internas.
4. **Adiar o core/adapter** até o trabalho de FNA. Quando começar: extrair manifest/registry/paths
   para um assembly sem XNA, criar adapter XNA (atual) e adapter FNA, e ajustar
   `Asher.Linux/build-managed.sh` para referenciar o `FNA.dll` do jogo.

Não é **REARCHITECTURE** agora: não há segunda implementação, e o custo de separar sem necessidade
demonstrada é maior que o de três correções localizadas. Não é **GO** puro: o descarte de substitutos
e o acoplamento a campos privados são dívidas reais e baratas de corrigir antes de crescer.

## 13. Riscos ainda não resolvidos

1. Contagem real de execuções de `LoadInitContent`/`LoadContent` por sessão e, portanto, de cargas
   duplicadas. (UNKNOWN)
2. Impacto de memória/GPU dos assets substitutos até finalização. (UNKNOWN)
3. Versão exata do FNA no Dust Linux e eventuais divergências em relação ao `master`. (UNKNOWN)
4. Comportamento do Harmony/MonoMod no processo Mono/FNA. (UNKNOWN)
5. `AppDomain.BaseDirectory` sob `LD_PRELOAD` no Linux. (UNKNOWN)
6. Disponibilidade de `System.Web.Extensions` no Mono do jogo. (UNKNOWN)

## 14. Plano de validação posterior

Estático (agora): revisão deste relatório; nenhuma alteração.

Runtime Windows (após autorização):
1. Instrumentar o wrapper com um contador de instâncias e de cargas por asset; repetir a sessão
   positiva e comparar `Requested`/`Served` com a contagem de wrappers.
2. Verificar `ReferenceEquals(Game.Content, Game.Content)` com e sem a mudança da alternativa 3.
3. Forçar duas cargas do mesmo asset e observar duplicação (contagem de texturas/log).
4. Medir memória gerenciada e tempo de carregamento antes/depois.

FNA/Linux (fase futura):
1. Compilar o adapter contra o `FNA.dll` real do jogo (`build-managed.sh` com `-r`).
2. Verificar `ServiceProvider`/`RootDirectory` públicos e `IGraphicsDeviceService` em runtime.
3. Testar `Texture2D.FromStream` e o disposal no `Game.Dispose` do FNA.
4. Rodar o mesmo teste positivo e negativo no Linux.

## Referências

- Repositório: `Patches/Asher.Patching.ContentPatcher/ContentPatcherPatch.cs` (76–95, 126–135,
  143–196), `PatchedContentManager.cs` (15–41, 86–110), `ContentAssetLoader.cs` (16–60, 81–150),
  `ContentPatchRegistry.cs`, `RuntimeContentPatchLoader.cs`,
  `Asher.Linux/build-managed.sh:96`.
- XNA decompilado: `ContentManager` (`Load<T>`, `Unload`, `Dispose`, campos privados),
  `Game.Content`/`Dispose` (`Microsoft.Xna.Framework.Game.dll`), `GraphicsResource` (finalizador).
- Dust: `Dust.Game1` (REA `ev_9f6155bd…`), `Dust.HUD.Menu`, `Dust.NavClasses.NavManager`,
  `Dust.Game1.cs` decompilado (chamadas de `Content`/`Unload`).
- FNA (master, 2026-12-08): `src/Content/ContentManager.cs`, `src/Game.cs`,
  `src/Graphics/IGraphicsDeviceService.cs`, `src/Graphics/Texture2D.cs`,
  `src/GraphicsDeviceManager.cs`, `src/GameServiceContainer.cs`.
- Investigações 005, 006, 007 e 008.

Nenhuma alteração de código foi feita nesta investigação.
