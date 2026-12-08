# Investigação 002 — Preparação da validação de runtime do ContentPatcher

Data: 2026-12-08. Base: `docs/investigations/001-contentpatcher-premise-validation.md`.
Nenhum arquivo do jogo foi copiado, alterado ou executado. Vault não foi tocado. Sem commit.

## 1. Defeitos encontrados

| # | Defeito | Evidência | Gravidade |
|---|---|---|---|
| D1 | `SetResources` listado para hook, mas é `public static`; a busca usava `BindingFlags.Instance` | Invest. 001: `Dust.Game1.SetResources` token `0x060001bb`, flags 150 (`Public\|Static\|HideBySig`); IL mostra apenas cultures de `ResourceManager` | Baixa (hook nunca instalado; código morto) |
| D2 | Laço que patcheia getters de `ContentManager` usava `BindingFlags.Instance`, mas os 12 getters `Get*Content` são `static` | Invest. 001: flags 150 em todos; `field_accesses` mostra leitura direta dos campos | Baixa (laço nunca casava; campos já envolvidos no ctor) |
| D3 | Comentários/código afirmavam que os managers são atribuídos tarde (`SetResources`/`Initialize`/`LoadContent`) | Invest. 001: 13 `stsfld` dentro de `Dust.Game1..ctor` (IL 101–473), nenhuma outra escrita | Média (premissa errada, induz hooks inúteis) |
| D4 | Sem instrumentação de execução vs instalação; `Load<T>` não registrava nada | Código anterior: `PatchedContentManager.Load<T>` retornava em silêncio; `Apply` logava só "Hooked" | Média (impossível provar interceptação) |
| D5 | Falha de `field.SetValue` abortava o laço inteiro sem identificar o campo | `WrapContentManagers` sem try/catch por campo | Baixa |
| D6 | Aviso de arquivo de replacement ausente repetia a cada `Load` | `ContentPatchRegistry.TryGetReplacement` logava sem dedupe | Baixa (ruído) |

Não encontrados: erros de resolução de asset, de normalização, de path traversal, ou de fallback —
esses caminhos estão cobertos por teste e não mudaram.

## 2. Fluxo atual de identificação e resolução de assets

- `ContentPatchRegistry.Initialize(gameFolder)` carrega `<game>/Asher/patches/content.json`
  (`RuntimeContentPatchLoader`), monta um dicionário case-insensitive apenas com entradas
  `Enabled` e `Action == "Load"`.
- `TryGetReplacement(assetName)` normaliza a chave (`Content/` removido, `.xnb` removido,
  separadores unificados), procura no mapa e resolve o caminho físico sob `Asher/patches`
  (rejeita path traversal).
- `PatchedContentManager.Load<T>` consulta o registry. Se houver entrada e o arquivo existir, tenta
  construir o asset (`ContentAssetLoader`, hoje só `Texture2D` via `Texture2D.FromStream`). Só
  devolve o replacement se ele for atribuível a `T`; caso contrário cai em `base.Load<T>`.
- Erros de parse do JSON, arquivo ausente, tipo não suportado e falha de construção são logados; o
  fallback para o conteúdo original preserva o comportamento anterior.

## 3. Alterações realizadas

### `ContentPatcherPatch.cs`
- Removido `SetResources` da lista de hooks (D1). Ele não toca nos `ContentManager`.
- Removido o laço de getters estáticos (D2). Os campos envolvidos no construtor cobrem os getters;
  manter o laço exigiria `BindingFlags.Static` e adicionaria hooks redundantes por chamada.
- Mantido o hook explícito em `Microsoft.Xna.Framework.Game.get_Content` (caminho que não passa pelos
  13 campos), com comentário corrigido.
- Removidos os hooks em `Initialize`, `LoadInitContent` e `LoadContent` (D3): a Investigação 001
  provou que eles não criam nem reatribuem os 13 campos; eram fallback de uma premissa falsa.
- Postfix do construtor renomeado para `CtorPostfix`, com log distinto de "postfix executado" e
  contadores `found/wrapped/already/failed`.
- `WrapContentManagers` agora tem try/catch por campo, loga o nome do campo em falha e não aborta o
  laço (D5).
- Removido o dump de métodos de `Game1` (diagnóstico superado pelo REA; ruído de log).

### `PatchedContentManager.cs`
- `Load<T>` agora loga, no máximo uma vez por asset+tipo:
  - `Requested 'asset|Type' -> 'caminho'` quando existe entrada no registry;
  - `Served 'asset|Type' from 'caminho'` **somente** após o replacement ser construído e convertido
    para `T` com sucesso;
  - `Replacement not usable for 'asset|Type' (...)` em falha, antes do fallback.
- Deduplicação com `ConcurrentDictionary` (thread-safe; `Load` pode rodar em threads de loading).
- Nenhum log para assets sem substituição (evita ruído por carga normal).

### `ContentPatchRegistry.cs`
- Aviso de arquivo ausente deduplicado por caminho (D6).

### `docs/ContentPatcher-Debugging.md`
- Seção "Correção pós-Investigação 001" registrando: campos `static` sem `initonly`, atribuição no
  construtor, `SetResources` estático e irrelevante, getters estáticos, e a divergência de
  `TargetFrameworkAttribute` (v4.0 Client vs. runtime 4.7.2 documentado).

### `Asher.Services.Tests/ContentPatchStoreTests.cs`
- Novos casos de normalização e resolução de path (seção 5).

## 4. Justificativas técnicas

- **Hook único no construtor é suficiente e correto.** O construtor é chamado por
  `Dust.Program.Main` (IL 87) antes de `Game.Run` (IL 94); os 13 campos são atribuídos ali. Nenhum
  outro método do assembly escreve neles (`field_accesses` completo, Investigação 001).
- **Remover hooks não muda a cobertura funcional.** `Initialize`/`LoadContent`/`LoadInitContent` só
  leem `TitleContent`; os getters são estáticos e devolvem o campo já envolvido.
- **Não foi adicionado cache para `Game.get_Content`.** O postfix cria um `PatchedContentManager` novo
  a cada leitura. É um risco de churn/cache não medido (ver seção 9), não um defeito comprovado;
  alterá-lo sem runtime contrariaria "corrigir somente o comprovado".
- **`served` só após sucesso.** A mensagem é emitida depois de `replacement is T`, nunca só porque o
  registry tem entrada ou porque o Harmony foi instalado.
- **Deduplicação** atende ao requisito de não gerar log excessivo em cargas repetidas, mantendo uma
  linha por resultado distinto.

## 5. Testes executados

Comando: `dotnet test Asher.Services.Tests\Asher.Services.Tests.csproj -c Debug`

Resultado: **73 aprovados, 0 falhas, 0 ignorados** (7 casos novos).

Casos adicionados em `ContentPatchStoreTests`:
- `NormalizeTarget` com `Content\...\x.xnb` (prefixo + separador Windows + extensão juntos).
- `NormalizeTarget` com caixa mista (`content/GFX/.../X.XNB`).
- `NormalizeTarget` com espaços ao redor.
- `NormalizeTarget("   ")` → vazio.
- `BuildAssetFileName` sem extensão de origem → `.png`.
- `ResolveAssetPath` aceita caminho aninhado dentro de `patches/`.
- `ResolveAssetPath` rejeita caminho absoluto (`C:\Windows\win.ini`).

Cobertura não adicionada (integração pendente, ver seção 9): localização dos 13 campos, wrapping real,
`CreateFrom` sobre um `ContentManager` XNA, override de `Load<T>` e fallback no processo do jogo. O
runner de testes é `net8.0`; o mod referencia XNA 4.0 do GAC (net472), que não carrega nesse runner
sem um projeto de teste separado. Não foi criado um projeto novo para isso.

## 6. Resultado do build

Ambiente: SDK `dotnet 11.0.100`; XNA 4.0 presente no GAC
(`%WINDIR%\Microsoft.NET\assembly\GAC_32\Microsoft.Xna.Framework\v4.0_4.0.0.0__842cf8be1de50553`).

Comando:
```
dotnet build Patches\Asher.Patching.ContentPatcher\Asher.Patching.ContentPatcher.csproj -c Debug -p:Platform=x86
```

Configuração: `Debug|x86`, `TargetFrameworkVersion v4.7.2`, `PlatformTarget x86`, `Deterministic=true`,
`LangVersion 10.0`.

Resultado: **êxito, 0 erros, 12 avisos** (`CS8632`, anotações nullable fora de contexto `#nullable` —
padrão já existente no projeto).

## 7. Artefato produzido

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `1622cb0dc42e2b37908d5b6edfbd728181ab5cfc46c846a4f10b1c5a02a960d1` |
| Tamanho | 19.456 bytes |
| PDB | `Asher.Patching.ContentPatcher.pdb` (56.832 bytes) no mesmo diretório |

Dependências para instalação (nenhuma copiada nesta tarefa):
- `<game>/Asher/0Harmony.dll` 2.4.2 — já presente; hash do build idêntico ao instalado
  (`7b9e7563…c55c`).
- `<game>/Asher/Asher.SDK.dll` 1.0.0.0 — já presente (hash de build difere do instalado por
  recompilação, sem mudança de contrato: o SDK não foi alterado).
- Apenas o DLL do mod precisa ir para `<game>/Asher/Mods/`; a pasta `Asher/patches/` com
  `content.json` + `assets/` ainda não existe na instalação.
- **Nada foi copiado para a pasta do jogo.**

## 8. Critérios objetivos da validação de runtime

A validação só passa se **todos** forem observados no mesmo `runtime_*.log` de uma execução iniciada
pelo gerenciador.

| # | Critério | Evidência esperada no log | Falha indica |
|---|---|---|---|
| C1 | Módulo carregado | `[AssemblyLoader] ✓ Assembly carregado: Asher.Patching.ContentPatcher.dll` | DLL ausente/incompatível |
| C2 | Habilitado no PreInit, antes do Apply | `[ContentPatcher] Content Patcher será habilitado` **antes** de `[PatchModuleLoader] Aplicando módulo: Content Patcher` | ordem quebrada ou config não executada |
| C3 | Apply com Enabled | `[ContentPatcher] Apply started (Enabled=True)` | flag não setada |
| C4 | Hooks instalados | `Hook installed: Dust.Game1..ctor (token 0x060001ba)` e `Hook installed: Microsoft.Xna.Framework.Game.get_Content`; nenhum `[ContentPatcher] Failed` | Harmony recusou o alvo |
| C5 | Postfix executado | `[ContentPatcher] Ctor postfix executed: Dust.Game1.ctor` | hook instalado mas nunca chamado |
| C6 | 13 campos encontrados e envolvidos | `Game1 content managers: found=13 wrapped=13 already=0 failed=0` | `wrapped<13` → ver seção 8 |
| C7 | Asset pedido | `[ContentPatcher] Requested '<asset>\|<Tipo>' -> '<caminho em Asher/patches>'` | asset key não bate com o carregado |
| C8 | Asset servido | `[ContentPatcher] Served '<asset>\|<Tipo>' from '<caminho>'` | replacement inválido/tipo não suportado |
| C9 | Sem fallback silencioso para o alvo | ausência de `Replacement not usable for '<asset>...'` para o asset alvo | falha de carregamento do replacement |
| C10 | Efeito visível | textura alterada no jogo para o asset alvo (verificação humana) | key errada, cache anterior, manager não usado |
| C11 | Controle negativo | com o replacement desabilitado: sem linha `Served` para o asset e conteúdo original na tela | falso positivo |
| C12 | Sem ruído | no máximo uma linha `Requested` e uma `Served` por asset+tipo; aviso de arquivo ausente uma vez por caminho | dedupe quebrado |

C5/C6 são evidência de **instalação e wrapping**. Somente C8 (mais C10) é evidência de **execução da
substituição**. C8 não prova que a textura chegou à tela (C10).

## 9. Riscos ainda desconhecidos

1. **Harmony aceitar `CtorPostfix(object __instance)` neste build** — instalação só se prova no jogo;
   C4 cobre.
2. **`PatchedContentManager.CreateFrom`** depende dos campos privados `serviceProvider`/`rootDirectory`
   do `ContentManager` do GAC. Se `serviceProvider` for nulo, `CreateFrom` devolve nulo e C6 mostrará
   `failed>0` com o nome do campo.
3. **`Game.get_Content` cria um wrapper novo por chamada.** Pode descartar o cache interno do manager
   original e recarregar assets. Não foi corrigido por falta de medição; observar C8/C12 e desempenho
   na primeira execução real. Se aparecer recarga, o próximo passo é cachear o wrapper por instância.
4. **Ordem interna do XNA** (`Run` → `Initialize` → `LoadContent`) é contrato do framework, não CIL do
   jogo. C5/C6 provam o timing efetivo.
5. **Tipo de asset:** somente `Texture2D` é suportado; qualquer outro cai no original com aviso (C9).
6. **Formato real da asset key** (`gfx/...` vs. prefixos internos) continua não provado para todos os
   assets; C7 falha de forma visível quando não bate.
7. **Divergência de framework:** atributo do jogo diz v4.0 Client Profile; runtime documentado 4.7.2.
   Irrelevante para o patch (net472), mas não resolvido.

## Arquivos alterados

- `Patches/Asher.Patching.ContentPatcher/ContentPatcherPatch.cs`
- `Patches/Asher.Patching.ContentPatcher/PatchedContentManager.cs`
- `Patches/Asher.Patching.ContentPatcher/ContentPatchRegistry.cs`
- `Asher.Services.Tests/ContentPatchStoreTests.cs`
- `docs/ContentPatcher-Debugging.md`

Não alterados: `Asher.SDK`, `IAsherApplication`, JSONL, serviços do gerenciador, layout de instalação.
