# Investigação 001 — Validação das premissas do ContentPatcher

Data: 2026-12-08. Autor: agente OpenCode (REA 7.0.0 + ILSpy 11.2.0.10050).
Escopo: validação estática de duas premissas do `Asher.Patching.ContentPatcher`. Nenhum binário foi
executado, copiado ou modificado.

## 1. Perguntas investigadas

**Q1.** Os 13 campos `ContentManager` usados pelo mecanismo de substituição são graváveis em runtime
ou possuem a flag `initonly`?

**Q2.** A ordem real de inicialização garante que os módulos `PreInit` executam antes da aplicação
dos patches Harmony (`PatchModuleLoader`)?

Critério de sucesso: flags de metadata observadas diretamente para Q1; cadeia de chamadas observada
no assembly + no código do Asher + registro de execução existente para Q2.

## 2. Escopo e exclusões

Analisado:
- `DustAET.real.exe` (assembly gerenciado do jogo, executável real).
- Código do Asher: `Asher.Launcher/Program.cs`, `Asher.Runtime/RuntimeBootstrap.cs`,
  `Asher.Runtime/Bootstrap/{AssemblyLoader,PreInitBootstrap,PatchModuleLoader,GameTitleBootstrap}.cs`,
  `Asher.SDK/Patching/Core/BaseAsherPatchConfig.cs`,
  `Patches/Asher.Patching.ContentPatcher/{ContentPatcherPatch,PatchedContentManager,ContentPatcherConfig}.cs`.
- Ambiente instalado: `settings.json` do Asher, `Mods/`, `AsherLogs/`.

Excluído: assemblies XNA do GAC (apenas referenciados, nunca abertos), conteúdo `.xnb`, código nativo,
`DustAET.exe` (launcher Asher, 10.752 bytes). O `ContentPatcher` **não está instalado** no jogo
(ausente em `Mods/`, sem `Asher/patches/`).

## 3. Identidade dos arquivos

| Arquivo | SHA-256 | Tamanho | Nome/versão | MVID | Arquitetura |
|---|---|---|---|---|---|
| `D:\SteamLibrary\steamapps\common\Dust An Elysian Tail\DustAET.real.exe` | `2a06ecbc08078eeb3fc6593b6ede39f76e1275988aca0bcd2b8314e8c9027e23` | 1.601.024 | `DustAET` 1.0.0.0, sem chave pública | `1349f755-b660-4de1-a1ac-6de51e79b6b3` | PE32, x86, `il-only`, `32-bit-required` |
| `...\Asher\Asher.Runtime.dll` | `b469c8b0fb28d96220944766c3954d072af27c4727e3cba1d6bb3098308dd8f2` | 28.672 | 1.0.0.0 | não inspecionado | .NET Framework |
| `...\Asher\Asher.SDK.dll` | `ed6e674989a7bd0771a28ad66cdc32aba212947c8800f5eef2f843354697980a` | 9.216 | 1.0.0.0 | não inspecionado | .NET Framework |
| `...\Asher\0Harmony.dll` | `7b9e756306fa3d7620e02a857c8927a6ab04973f9bd8a77d3866700a6deac55c` | 2.461.696 | 2.4.2.0 | não inspecionado | .NET Framework |

Identidade adicional do jogo (REA `inspect_managed_artifact`):
- Módulo `DustAET.exe` (nome interno), metadata `v4.0.30319`, CLI runtime `2.5`.
- Entry point declarado: token `0x06000bb0` = `Dust.Program.Main` (CONFIRMED).
- `TargetFrameworkAttribute`: `.NETFramework,Version=v4.0,Profile=Client` (CONFIRMED).
  **Divergência:** `docs/ContentPatcher-Debugging.md` afirma runtime .NET Framework 4.7.2. O atributo do
  assembly diz v4.0 Client; a versão do runtime instalado não foi medida nesta investigação. Não
  resolver a divergência sem evidência de runtime.
- Referências relevantes (CONFIRMED): `mscorlib` 4.0.0.0; `Microsoft.Xna.Framework`,
  `...Framework.Game`, `...Framework.Graphics`, `...Framework.Video`, `...Framework.Xact` — todas
  4.0.0.0, `PublicKeyToken=842cf8be1de50553`. Confirma a identidade XNA documentada.
- Tabelas de metadata: 411 TypeDef, 3.532 Field, 5.386 MethodDef, 735 MemberRef, 112 MethodSpec;
  cobertura `complete`, sem issues.

Evidência REA: `ev_c47a5aa473664203d047bd25b9a477b2c1136421046f0ae0f178a299abbc1d91` (artifact),
`ev_66a9cd3d2a86fe259e5732cb704863da9f736a8fbbbcc6a67ecbb000cddf7f43` (summary),
`ev_9f6155bdb9670ba75a8656e8b1e3f23a0d70e554e620ae957055b7f1180bf78d` (Game1 members),
`ev_9cec318ac50a79712893e7ea05fcd7574c98031e48f5788e59d07aea25f46ed2` (summary),
`ev_0a904d4a589a85c0227d5155b08e4eeaa5d2303aa9b5b87ffab27ea359196c86` (Dust.Program),
`ev_2dac14eefd5e1c869a81be8d9ce589c49555cf3ffe861a749a9bd4fd93aac5f5` (assembly refs).

## 4. Tabela dos 13 campos e suas flags

Todos declarados em `Dust.Game1` (TypeDef `0x0200001d`), tipo
`Microsoft.Xna.Framework.Content.ContentManager`, assinatura resolvida
`2d17cb470dd5114b1f54f3b434d31ce8650317672ff9d779234f2c40933eb909` (CONFIRMED, REA).

Decodificação de `FieldAttributes`: `0x11` = `Private` (0x01) + `Static` (0x10);
`0x16` = `Public` (0x06) + `Static` (0x10). `InitOnly` = 0x20, `Literal` = 0x40 — ausentes em todos.

| # | Campo | Token | flags (hex) | Visibilidade | Static | InitOnly | Literal |
|---|---|---|---|---|---|---|---|
| 1 | `DustContent` | `0x040000de` | 22 (0x16) | public | sim | **não** | não |
| 2 | `InventoryContent` | `0x040000df` | 17 (0x11) | private | sim | **não** | não |
| 3 | `TitleContent` | `0x040000e0` | 17 (0x11) | private | sim | **não** | não |
| 4 | `MapContent0` | `0x040000e1` | 17 (0x11) | private | sim | **não** | não |
| 5 | `MapContent1` | `0x040000e2` | 17 (0x11) | private | sim | **não** | não |
| 6 | `MapContent2` | `0x040000e3` | 17 (0x11) | private | sim | **não** | não |
| 7 | `MapContent3` | `0x040000e4` | 17 (0x11) | private | sim | **não** | não |
| 8 | `MapBackdropContent` | `0x040000e5` | 17 (0x11) | private | sim | **não** | não |
| 9 | `DestructionContent` | `0x040000e6` | 17 (0x11) | private | sim | **não** | não |
| 10 | `LargeContent` | `0x040000e7` | 17 (0x11) | private | sim | **não** | não |
| 11 | `EnemyContent` | `0x040000e8` | 17 (0x11) | private | sim | **não** | não |
| 12 | `PortraitContent0` | `0x040000e9` | 17 (0x11) | private | sim | **não** | não |
| 13 | `PortraitContent1` | `0x040000ea` | 17 (0x11) | private | sim | **não** | não |

Exatamente 13 campos desse tipo em `Dust.Game1` (125 campos no total). Nenhum outro campo
`ContentManager` foi encontrado.

### Leitores e escritores (CONFIRMED, `field_accesses` completo: 1.484 linhas, `exhausted`)

- **Escritas:** 13 ocorrências `stsfld`, todas em `Dust.Game1..ctor` (`0x060001ba`), offsets IL 101,
  132, 163, 194, 225, 256, 287, 318, 349, 380, 411, 442, 473. **Nenhuma outra escrita** em todo o
  assembly.
- **Leituras:** 12 getters estáticos (`GetInventoryContent`, `GetMapContent0..3`,
  `GetMapBackContent`, `GetDestructContent`, `GetEnemyContent`, `GetLargeContent`, `GetTitleContent`,
  `GetPortraitContent0/1`), cada um um `ldsfld`; `Dust.Game1.LoadContent` (IL 74) e
  `Dust.Game1.DrawStartup` (IL 734) leem `TitleContent`.
- `Dust.Game1..ctor` também relê cada campo (`ldsfld`) após gravar — provavelmente para ajustar
  `RootDirectory`.
- Não há escritas em `Initialize`, `LoadContent`, `LoadInitContent`, `SetResources` nem em `.cctor`.

### Inicializador

Existe `Dust.Game1..cctor` (`0x060001e0`, flags 6289 = `Private|Static|HideBySig|SpecialName|RTSpecialName`),
mas ele **não** acessa nenhum dos 13 campos (CONFIRMED por `field_accesses`).

### Reconstrução ILSpy (INFERRED, complementar)

Declarações reconstruídas: `public static ContentManager DustContent;` e
`private static ContentManager <outros>;` — sem `readonly`. No `public Game1()`:
`DustContent = new ContentManager(Services); DustContent.RootDirectory = "Content"; ...` para os 13.
Coerente com o CIL; não é evidência canônica.

## 5. Evidências da ordem de inicialização

### Estrutural (CONFIRMED — código do Asher)

`Asher.Launcher/Program.cs`, `Main` (Windows):

1. `RuntimeEntry.Init(context)` — linha 49.
2. `Assembly.LoadFrom(gameExe)` — linha 52.
3. `AssemblyLoader.LoadAssembliesFrom(modsPath)` — linha 55 (carrega todos os `*.dll` de `Mods/`).
4. `PreInitBootstrap.ExecutePreInitModules()` — linha 58.
5. `GameTitleBootstrap.Apply(gameAssembly)` — linha 61.
6. `PatchModuleLoader.Load()` — linha 62.
7. `Dust.Program.Main` por reflexão — linha 76.

`Asher.Runtime/RuntimeBootstrap.cs` repete a mesma ordem (43 AssemblyLoader → 44 PreInit → 45 Patch).

Cadeia do flag: `ContentPatcherConfig : BaseAsherPatchConfig<ContentPatcherPatch>` implementa
`IAsherPreInitModule`; `Execute()` seta a propriedade estática `Enabled` por reflexão
(`BaseAsherPatchConfig.cs` 52–68). `ContentPatcherPatch.Apply` retorna imediatamente se
`Enabled == false` (`ContentPatcherPatch.cs` 33–34). Logo, a habilitação só pode ocorrer no PreInit.

### Entry point e construção do jogo (CONFIRMED — CIL)

`Dust.Program.Main` (`0x06000bb0`):
- IL 55 `newobj System.Threading.Mutex::.ctor`
- IL 79 `call Dust.Program.CheckSteam`
- **IL 87 `newobj Dust.Game1::.ctor`** (token `0x060001ba`, sem parâmetros)
- **IL 94 `callvirt Microsoft.Xna.Framework.Game::Run`**

Consequência: os 13 `ContentManager` são criados dentro do construtor de `Dust.Game1`, chamado a partir
do `Main` do jogo, e o jogo só entra em `Run` depois.

### Runtime existente (CONFIRMED — log de execução de outro dia/build)

`Asher/AsherLogs/runtime_20261003_012230.log` (execução real, 2026-10-03, ContentPatcher presente):

- linha 8: `[AssemblyLoader] ✓ Assembly carregado: Asher.Patching.ContentPatcher.dll`
- linha 36: `[ContentPatcher] Content Patcher será habilitado` — **durante o PreInit**
- linha 81: `[PreInit] Resumo: 7 módulos encontrados, 7 executados`
- linha 85: `[PatchModuleLoader] Aplicando módulo: Content Patcher`
- linha 89: `[ContentPatcher] Hooked Dust.Game1 [.ctor, Initialize, LoadInitContent, LoadContent, Game.get_Content]`
- linha 109: `Starting game` (fim do log; sem linhas posteriores)

Isso prova que, naquele build, `PreInit` executou (e habilitou o patch) antes de `Apply`. Não há
evidência de runtime para o build atual, que não tem o mod instalado.

`runtime_20261030_194349.log` (instalação atual, 5 mods) confirma a mesma ordem: PreInit resumo na
linha 73 → `[GameTitle]` 75 → `PatchModuleLoader` 76 → `Starting game` 96.

### INFERRED

- `Game.Run` chamar `Initialize` → `LoadContent` → `LoadInitContent` é contrato do XNA Framework, não
  código de `DustAET`. O postfix do construtor roda antes de tudo isso.
- `SetResources` é `public static` (flags 150) e **não** é encontrado pelo código atual, que usa
  `GetMethod(..., BindingFlags.Instance | Public | NonPublic, Type.EmptyTypes)`.

## 6. Relações entre os componentes do Asher

| Componente | Papel na cadeia | Dependência das premissas |
|---|---|---|
| `IAsherPatchModule` | contrato `Apply(Harmony)` | — |
| `PreInitBootstrap` | instancia todo `IAsherPreInitModule` e chama `Execute()` | Q2 |
| `BaseAsherPatchConfig<T>` | seta `TPatch.Enabled` via reflexão | Q2 |
| `PatchModuleLoader` | instancia módulos e chama `Apply(Harmony)` | Q2 |
| `HarmonyTargetResolver` | resolve método declarado (não herdado) | — |
| `ContentPatcherPatch` | hook em `.ctor`, `Initialize`, `LoadInitContent`, `LoadContent`, getters e `Game.get_Content`; envolve campos com `field.SetValue` | Q1 (SetValue), Q2 (Enabled) |
| `PatchedContentManager` | subclasse; `CreateFrom` copia `serviceProvider`/`rootDirectory`; `Load<T>` consulta o registry | Q1 (substituição persiste) |

## 7. Classificação

### CONFIRMED
1. Os 13 campos são `static` e **não** `initonly`/`literal` (flags 17/22).
2. Os 13 são atribuídos somente em `Dust.Game1..ctor`, offsets 101–473.
3. Nenhuma outra escrita nos campos em todo o assembly (cobertura completa de `field_accesses`).
4. `Dust.Game1` tem construtor **sem parâmetros** (`0x060001ba`), chamado por `Dust.Program.Main` em
   IL 87, antes de `Game.Run` em IL 94.
5. `PreInitBootstrap` roda antes de `PatchModuleLoader.Load()` nos dois entry points do Asher.
6. O patch só aplica se `Enabled`, setado por `BaseAsherPatchConfig` no PreInit.
7. Referências XNA 4.0 com `PublicKeyToken=842cf8be1de50553`; assembly x86 IL-only.
8. Log de runtime de 2026-10-03 mostra habilitação no PreInit antes do `Apply` do ContentPatcher.

### DOCUMENTED (não reconfirmado)
- Runtime .NET Framework 4.7.2 (atributo do assembly diz v4.0 Client Profile).
- "Os ContentManagers são atribuídos depois, em `SetResources`/`Initialize`/`LoadContent`" —
  **contradito pelo CIL** neste build.
- Limitação do Harmony com genéricos do GAC (histórico do projeto).

### INFERRED
- `Game.Run` → `Initialize`/`LoadContent` (contrato XNA).
- A reconstrução ILSpy do construtor.

### UNKNOWN
- Contagem real de wrappings no build atual (não há log de runtime atual com o mod).
- Sucesso de instalação do patch Harmony neste build (sem execução).
- Se todo carregamento de conteúdo passa pelos 13 campos/`Game.Content` (fora do escopo).
- Versão efetiva do runtime .NET no processo do jogo.

## 8. Cobertura e não resolvidos

Cobertura REA: metadata `complete` (411 tipos, 3.532 campos, 5.386 métodos); `field_accesses`
completo para `Dust.Game1` (1.484 linhas, `exhausted: true`); `call_edges` e `user_strings` completos
para a seleção; `unresolved_definitions: 0`. Nenhum método/tipo nomeado ficou sem resolução nesta
seleção. Limitações do REA preservadas: tokens são build-local; nada foi carregado ou executado.

Não resolvido: comportamento dinâmico (wrapping, ordem interna do XNA), versão do runtime, e o
mapeamento completo de carregamentos de assets (fora desta investigação).

## 9. Premissas válidas e inválidas

**P1 — "Os campos podem ser substituídos em runtime" → VÁLIDA (CONFIRMED).**
São `static` e sem `initonly`; nada os reescreve após o construtor. `FieldInfo.SetValue` não encontra
bloqueio de metadata. A prova de que o wrap realmente ocorre no processo continua sendo runtime.

**P2 — "PreInit acontece antes da aplicação dos patches" → VÁLIDA (CONFIRMED).**
Ordem no código dos dois entry points e log de execução de 2026-10-03.

**Premissa tácita do código/documentação — "os ContentManagers são atribuídos tarde" → INVÁLIDA.**
O CIL deste build mostra criação e atribuição **dentro do construtor**. O `Wrapped 0` documentado
teve como causa real o uso de `BindingFlags.Instance` sem `Static` (como o próprio doc conclui em
4e), não campos nulos.

## 10. Consequências para a implementação atual

- O postfix de `.ctor` é o ponto correto e suficiente: no momento em que roda, os 13 campos já
  existem e não são `null`. Não é necessário esperar `Initialize`/`LoadContent` para envolver.
- O hook em `SetResources` é inócuo: o método é `static` (flags 150) e a busca usa
  `BindingFlags.Instance`; `GetMethod` retorna `null` e o laço apenas continua.
- O laço de getters também não alcança os getters estáticos (`GetTitleContent`, etc.), porque usa
  `BindingFlags.Instance`. Sem prejuízo prático — os campos já foram envolvidos no construtor — mas o
  código não faz o que o comentário sugere.
- Os comentários de `ContentPatcherPatch.cs` (linhas 80–82) e a premissa do diagnóstico
  `LoadContentPrefix` estão incorretos para este build; o relatório de debug também.
- Q2 não exige mudança de código. `Enabled` é setado no PreInit e o `Apply` só roda depois.
- Risco residual: se qualquer campo for reatribuído por código não coberto (não há, no build
  analisado) ou se o patch Harmony do construtor falhar, o wrap não acontece. O log
  `Hooked ...`/`Wrapped N/13` é a evidência que falta.

## 11. Próximos testes recomendados

1. **Instalação controlada (requer aprovação):** copiar `Asher.Patching.ContentPatcher.dll` para
   `<game>/Asher/Mods/` e criar `Asher/patches/content.json`. Iniciar pelo gerenciador.
2. **Ordem e instalação:** confirmar no `runtime_*.log` a sequência
   `[PreInit] ... Content Patcher será habilitado` → `[PatchModuleLoader] Aplicando módulo: Content Patcher`
   → `Hooked Dust.Game1 [...]`.
3. **Premissa 1 no runtime:** confirmar `Wrapped 13/13 ContentManager field(s)` após o postfix do
   construtor. Se `0/13`, investigar falha de `CreateFrom` (`serviceProvider` nulo) antes de suspeitar
   de `initonly`.
4. **Execução real da interceptação:** adicionar (em implementação futura, aprovada) uma linha
   `[ContentPatcher] served '<asset>' from '<file>'` antes do retorno em `PatchedContentManager.Load<T>`;
   a linha no log é a evidência de execução, separada da evidência de instalação.
5. **Reatribuição tardia:** dump único dos 13 campos após `LoadContent` para confirmar que continuam
   `PatchedContentManager` (fecha o único risco estático restante).
6. Opcional: `compare_managed_members` se outra build do jogo aparecer; tokens atuais não valem para
   outra build.

## Fontes

- REA: evidências listadas na seção 3; `inspect_managed_artifact`, `inspect_managed_members`,
  `inspect_analysis_view`.
- ILSpy 11.2.0.10050: `-t Dust.Game1` sobre o executável original (somente leitura).
- Repositório: `docs/ContentPatcher-Debugging.md`, `AGENTS.md`, código citado na seção 2.
- Vault (consulta somente leitura): `[[Knowledge/Asher-ContentPatcher-Investigation]]`,
  `[[Knowledge/Asher-Validation]]`, `[[Knowledge/Asher-Overview]]`, `[[Knowledge/Asher-Git-State]]`.
- Git no início: branch `content-patcher-electron`, HEAD `d5b77d7`, único item não rastreado
  `.opencode/skills/asher-reverse-engineering/`.
