# Investigação 003 — Revisão pré-runtime do ContentPatcher

Data: 2026-12-08. Revisão somente leitura: nenhum código alterado nesta etapa, nada copiado para o
jogo, nada executado. Vault não acessado. Sem commit.

Base: `docs/investigations/002-contentpatcher-runtime-preparation.md`.

## 1. Resultado da revisão do diff

Arquivos revisados: `ContentPatcherPatch.cs`, `PatchedContentManager.cs`, `ContentPatchRegistry.cs`,
`ContentPatchStoreTests.cs`, `docs/ContentPatcher-Debugging.md`.

| Verificação | Resultado |
|---|---|
| Postfix do construtor recebe `__instance` | **OK por contrato do Harmony** (`CtorPostfix(object __instance)`). Instalação já foi aceita em build anterior com a mesma assinatura (`Hooked Dust.Game1 [.ctor, ...]`, log 2026-10-03). Execução ainda não observada. |
| 13 campos localizados e envolvidos individualmente | **OK.** `GetFields(Instance\\|Static\\|Public\\|NonPublic)` em `Dust.Game1`, filtro por nome completo do tipo (caminha a herança), `SetValue` por campo, contadores `found/wrapped/already/failed`, try/catch por campo. |
| `CreateFrom` preserva `serviceProvider` e `rootDirectory` | **Parcial.** Lê `serviceProvider` e `rootDirectory` por reflexão em `typeof(ContentManager)` e passa ao construtor base. Se o campo `rootDirectory` não existir na versão do XNA em runtime, cai silenciosamente para `string.Empty` (ver risco R2). |
| Recursão em `Load<T>` | **Sem recursão.** O fallback usa `base.Load<T>(assetName)`, chamada não virtual à implementação do XNA; não reentra no override. |
| `Served` só após sucesso | **OK.** Emitido somente depois de `replacement is T` e antes do `return`; `Requested` é emitido antes da tentativa; falha vira `Replacement not usable` + fallback. |
| Deduplicação thread-safe e chave asset+tipo | **OK.** `ConcurrentDictionary<string, byte>`; chave `assetName + "\\|" + typeof(T).FullName`. Ressalva: usa o nome bruto, não o normalizado (formas diferentes do mesmo asset logariam duas vezes). |
| Fallback preservado em todos os caminhos de falha | **Não integralmente.** Ver R1 e R3: exceções de `ResolveAssetPath` e do carregamento da imagem propagam em vez de cair no original. |
| `Game.get_Content` gera wrappers repetidos | **Sim**, um novo `PatchedContentManager` por leitura. Consumidores: 16 chamadas `Content.Load` em `Dust.Game1.LoadContent` (decompilado), mais usos pontuais. Consequências: cache por instância descartado, carga repetida se o mesmo asset for pedido de novo, managers nunca `Dispose` (assets carregados por eles não são liberados). Efeito limitado ao startup no fluxo observado; não medido. |

### Observações adicionais da revisão

- Remover os hooks de `Initialize`/`LoadInitContent`/`LoadContent` é coerente com a Investigação 001
  (nenhuma escrita nos 13 campos nesses métodos). Continua sendo mudança de comportamento, coberta
  pelo critério de runtime C6.
- `LogPostfixOnce` é `HashSet` com lock; chamado apenas por um postfix, sem risco prático.
- Nenhuma referência residual a `_wrappedCount`, `LoadContentPrefix` ou `Game1CtorPostfix`.
- O aviso de arquivo ausente agora é deduplicado dentro do lock de `ContentPatchRegistry`.
- Testes adicionados cobrem normalização e resolução de path no lado do serviço; o lado runtime tem
  lógica espelhada, não testada (decisão registrada na 002).

## 2. Verificação do artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `1622cb0dc42e2b37908d5b6edfbd728181ab5cfc46c846a4f10b1c5a02a960d1` |
| Tamanho | 19.456 bytes |
| MVID | `efd35f38-f418-4dcc-8a53-9d1c325b6958` |
| Arquitetura | PE32, x86, `il-only`, `32-bit-required` (CONFIRMED via REA) |
| Target framework | `.NETFramework,Version=v4.7.2` (CONFIRMED via REA) |
| Versão | `Asher.Patching.ContentPatcher` 1.0.0.0, sem chave pública |
| Metadata | 12 TypeDef, 47 MethodDef, 6 AssemblyRef; cobertura `complete` |

Dependências diretas (AssemblyRef, CONFIRMED):
`mscorlib` 4.0.0.0, `Asher.SDK` 1.0.0.0, `System.Core` 4.0.0.0,
`Microsoft.Xna.Framework` 4.0.0.0 (`842cf8be1de50553`), `System.Web.Extensions` 4.0.0.0,
`0Harmony` 2.4.2.0.

Compatibilidade com a instalação:
- `0Harmony.dll` instalado = 2.4.2, SHA-256 `7b9e7563…c55c`, **idêntico** ao usado no build.
- `Asher.SDK.dll` instalado = 1.0.0.0; hash de build difere (recompilação), mas os contratos usados
  existem: `Asher.SDK.Patching.Core.BaseAsherPatchModule`, `Asher.SDK.Logging.AsherLog`,
  `IAsherPatchModule` (verificado por ILSpy na DLL instalada).
- XNA 4.0.0.0 do GAC é a mesma identidade referenciada pelo jogo (`842cf8be1de50553`).

Reprodutibilidade: rebuild com o mesmo comando e configuração reproduziu **exatamente** o mesmo
SHA-256, confirmando que o artefato corresponde ao código atual do worktree.

## 3. Riscos encontrados

| # | Risco | Severidade | Situação |
|---|---|---|---|
| R1 | `ContentPatchRegistry.TryGetReplacement` chama `ResolveAssetPath`, que lança `InvalidOperationException` para `FromFile` que escapa de `patches/`. Sem try/catch, a exceção sobe por `Load<T>` e quebra a carga em vez de cair no conteúdo original. | Média | **Não corrigido** (etapa somente leitura). Correção sugerida: capturar e devolver `false` com `AsherLog.Warning`. |
| R2 | `CreateFrom` usa `rootDirectory` com fallback silencioso para `string.Empty` se o campo privado não existir. Um manager com root vazio carregaria caminhos errados no fallback. | Média | Não corrigido. Correção sugerida: devolver `null` e logar quando o campo não existir. |
| R3 | `ContentAssetLoader` não captura exceções de `File.OpenRead`/`Texture2D.FromStream`; um PNG corrompido propaga `TargetInvocationException` em vez de cair no original. | Média | Não corrigido. Correção sugerida: try/catch em `LoadTexture` com aviso e `null`. |
| R4 | `Game.get_Content` cria um wrapper por chamada; cache descartado, assets carregados por wrappers nunca liberados. | Baixa/Média (não medido) | Mantido por não haver medição. Observável no teste: memória/IO e tempo de carregamento. |
| R5 | `__instance` no postfix de construtor e `ref object __result` no getter só se provam em execução. | Média | Coberto pelos critérios C5/C6/C7 da 002. |
| R6 | Dedupe usa nome bruto do asset; variantes (`Content/x` vs `x`) geram duas linhas. | Baixa | Cosmético. |
| R7 | `ContentAssetLoader` avisa tipo não suportado a cada chamada (não deduplicado). | Baixa | Só afeta assets não-`Texture2D`. |
| R8 | Remoção dos hooks de `Initialize`/`LoadContent` depende da evidência estática de que ninguém reatribui os campos. | Baixa | C6 (`wrapped=13`) confirma no runtime. |

## 4. Proposta de asset de teste

### Asset escolhido: `gfx/ui/main_menu`

Evidência (CONFIRMED por REA, build `2a06ecbc…7e23` / MVID `1349f755…`):
- `Dust.HUD.Menu.LoadMenuTextures` (`0x0600129a`) corpo IL:
  - IL 0 `call Dust.Game1.GetTitleContent` (`0x060001b6`)
  - IL 5 `ldstr 0x7000f089` = `"gfx/ui/main_menu"`
  - IL 10 `callvirt` `MethodSpec 0x2b000001` = `ContentManager.Load<T>`
  - IL 15 `stsfld 0x04000b13`
- O literal `gfx/ui/main_menu` existe na tabela `#US` (token `0x7000f089`).
- Arquivo físico existe: `D:\...\Dust An Elysian Tail\Content\gfx\ui\main_menu.xnb`
  (1.268.460 bytes).
- Reconstrução ILSpy (INFERRED, coerente): `menuTex = Game1.GetTitleContent().Load<Texture2D>("gfx/ui/main_menu");`
  → tipo `Texture2D`; manager de origem = campo estático `TitleContent` (já envolvido no construtor).

Evidências REA: `ev_b6056f96a6145f10c70e4ec6e90742bac6b79a5db14316acff1cb80e7e359bfe`
(membros de `Dust.HUD.Menu`); identidade do jogo em
`docs/investigations/001-contentpatcher-premise-validation.md`. Artefato do mod:
`ev_ddfebdc489664bb9630aaacd1b29ceb737be0201c010b32f21fea8fb9a1315ab`.

Por que este asset:
- passa pelo caminho principal do patch (campo estático, não pelo getter `Game.Content`);
- um único ponto de carga, sem variantes dinâmicas;
- alto impacto visual, fácil de confirmar e de negar;
- arquivo original existe e é grande (textura de fundo de menu).

### Estrutura necessária (a criar apenas com aprovação)

```
<game>/Asher/
  Mods/
    Asher.Patching.ContentPatcher.dll
  patches/
    content.json
    assets/
      gfx_ui_main_menu.png
```

### `content.json` proposto

```json
{
  "Format": "1.0.0",
  "Changes": [
    {
      "Action": "Load",
      "Target": "gfx/ui/main_menu",
      "FromFile": "assets/gfx_ui_main_menu.png",
      "Enabled": true
    }
  ]
}
```

### Replacement proposto

- PNG fully opaque, 256×256 ou 512×512, xadrez magenta/preto com texto "ASHER TEST".
- Alpha opaco evita a exigência de alpha pré-multiplicado do `Texture2D.FromStream` (XNA 4.0).
- A imagem não precisa ter as dimensões do original: `Texture2D.FromStream` cria a textura no tamanho
  do arquivo; o jogo escala. Para reduzir distorção, 1024×1024 também serve.
- Tipo esperado: `Microsoft.Xna.Framework.Graphics.Texture2D`.

### Reconhecimento visual

O fundo do menu principal (tela de título) passa a exibir o xadrez magenta com o texto, em vez da arte
original. Sem o replacement, a arte original permanece.

## 5. Plano positivo e negativo

### Execução positiva (aprovada a instalação)

1. Fechar o jogo e o gerenciador.
2. Registrar o estado: `Get-ChildItem <game>\Asher\Mods`, hashes dos 5 DLLs, `Test-Path
   <game>\Asher\patches` (esperado: `False`).
3. Copiar apenas `Asher.Patching.ContentPatcher.dll` para `Asher\Mods\`.
4. Criar `Asher\patches\assets\` e colocar o PNG; criar `content.json` com `Enabled: true`.
5. Iniciar o jogo **pelo gerenciador Asher** (ou Steam, que executa o launcher `DustAET.exe`).
6. Abrir o menu principal e observar a textura.
7. Analisar o `runtime_*.log` mais recente com os critérios C1–C10 da Investigação 002.

Sequência mínima esperada no log (nomes exatos):
```
[AssemblyLoader] ✓ Assembly carregado: Asher.Patching.ContentPatcher.dll
[ContentPatcher] Content Patcher será habilitado
[PatchModuleLoader] Aplicando módulo: Content Patcher
[ContentPatcher] Apply started (Enabled=True)
[ContentPatcher] Loaded 1 replacement(s) from '<game>\Asher\patches'
[ContentPatcher] Hook installed: Dust.Game1..ctor (token 0x060001ba)
[ContentPatcher] Hook installed: Microsoft.Xna.Framework.Game.get_Content
[ContentPatcher] Hooks installed for 1 replacement(s)
[ContentPatcher] Ctor postfix executed: Dust.Game1.ctor
[ContentPatcher] Game1 content managers: found=13 wrapped=13 already=0 failed=0
...
[ContentPatcher] Requested 'gfx/ui/main_menu|Microsoft.Xna.Framework.Graphics.Texture2D' -> '<...>\gfx_ui_main_menu.png'
[ContentPatcher] Served 'gfx/ui/main_menu|Microsoft.Xna.Framework.Graphics.Texture2D' from '<...>\gfx_ui_main_menu.png'
```
Passa somente com `wrapped=13`, `Served` presente e efeito visual. `Hooked`/`wrapped=13` isolados não
provam interceptação.

### Controle negativo (segunda execução independente)

1. Fechar o jogo.
2. No mesmo `content.json`, trocar `"Enabled": true` → `false` (mantendo arquivo e DLL).
3. Iniciar o jogo novamente pelo gerenciador.
4. Esperado no log novo: `Loaded 0 replacement(s)`, **sem** `Requested`/`Served` para
   `gfx/ui/main_menu`; menu original visível.
5. Restaurar `Enabled: true` apenas se uma nova execução positiva for desejada.

Uma execução por estado; não alternar sem reiniciar o processo, porque registry e wrappers são
estáticos por processo.

## 6. Backup e reversão

Estado atual (verificado): `<game>\Asher\` contém `Asher.Backup`, `AsherLogs`, `Mods` (5 DLLs),
`0Harmony.dll`, `Asher.Runtime.dll`, `Asher.SDK.dll`, `LEIA-ME.txt`; **não existe** `patches/` nem o
DLL do ContentPatcher.

Arquivos que passariam a existir (todos novos, nenhum existente é sobrescrito):
| Arquivo | Origem |
|---|---|
| `<game>\Asher\Mods\Asher.Patching.ContentPatcher.dll` | build local (SHA-256 `1622cb0d…60d1`) |
| `<game>\Asher\patches\content.json` | criado para o teste |
| `<game>\Asher\patches\assets\gfx_ui_main_menu.png` | criado para o teste |
| `<game>\Asher\AsherLogs\runtime_*.log` | gerado pelo jogo |

Backup antes da instalação (somente leitura do estado atual):
1. `Get-ChildItem <game>\Asher\Mods | Get-FileHash` e salvar a lista.
2. Confirmar `Test-Path <game>\Asher\patches` = `False` (não há o que preservar).
3. Opcional: copiar a pasta `Asher\` para um diretório de backup fora do jogo, excluindo
   `AsherLogs`.

Reversão completa:
1. Fechar o jogo.
2. Apagar `<game>\Asher\Mods\Asher.Patching.ContentPatcher.dll`.
3. Apagar (ou renomear para fora do jogo) `<game>\Asher\patches\` — criada pelo teste.
4. Confirmar que `Mods` voltou a 5 DLLs e que `patches` não existe.
5. Logs podem permanecer; não afetam o comportamento.
6. Nunca tocar em `DustAET.exe`, `DustAET.real.exe`, `Asher.Backup\` ou arquivos `.xnb`.

## 7. Itens que ainda dependem de execução real

- `__instance` chegar não nulo ao postfix do construtor.
- `CreateFrom` encontrar `serviceProvider` e `rootDirectory` no XNA em runtime e o wrap resultar em
  managers funcionais.
- `wrapped=13` efetivo (nenhum campo nulo, nenhuma exceção de `SetValue`).
- `Game.get_Content` aceitar o postfix `ref object` em produção e o efeito de wrappers repetidos.
- `Texture2D.FromStream` sobre o PNG proposto com o `GraphicsDevice` ativo.
- Se `gfx/ui/main_menu` é de fato a textura visível do menu nesta build (o call site prova a carga,
  não a composição final da tela).
- Ordem efetiva PreInit → Apply neste build (log de 2026-10-03 é de outro build).
- Desempenho/memória com o wrapper por chamada em `Game.Content`.

Nenhuma cópia, execução, alteração de código ou commit foi feita nesta revisão.
