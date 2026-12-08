# Investigação 006 — Correção da resolução de GraphicsDevice

Data: 2026-12-08. Base: `docs/investigations/005-contentpatcher-runtime-positive.md`.
Somente código do repositório Asher. Nada instalado, jogo não executado, Vault não acessado, sem commit.

## 1. Causa raiz da Investigação 005

A execução positiva provou o pipeline (C1–C7) e falhou na construção da textura (C8–C10) com:

```
[ContentPatcher] GraphicsDevice unavailable for texture replacement
[ContentPatcher] Replacement not usable ... falling back to original
```

Havia **duas falhas encadeadas** em `ContentAssetLoader.GetGraphicsDevice`:

1. **Provider não encontrado.** O código fazia
   `contentManager.GetType().GetField("serviceProvider", NonPublic)`. O objeto é um
   `PatchedContentManager`; reflexão em um tipo derivado não devolve campos privados da base. O campo
   `serviceProvider` é privado em `Microsoft.Xna.Framework.Content.ContentManager`, então a busca
   retornava `null` e o método desistia antes de qualquer consulta.
2. **Serviço errado.** Mesmo com o provider, o código pedia `GraphicsDevice` diretamente. O XNA não
   registra `GraphicsDevice` em `Game.Services`; registra `IGraphicsDeviceService`.

## 2. Evidência da interface e da propriedade

Assembly inspecionado (o mesmo do GAC usado pelo jogo):
`C:\Windows\Microsoft.NET\assembly\GAC_32\Microsoft.Xna.Framework.Graphics\v4.0_4.0.0.0__842cf8be1de50553\Microsoft.Xna.Framework.Graphics.dll`

Decompilação ILSpy:

```csharp
namespace Microsoft.Xna.Framework.Graphics;

public interface IGraphicsDeviceService
{
    GraphicsDevice GraphicsDevice { get; }
    event EventHandler<EventArgs> DeviceDisposing;
    event EventHandler<EventArgs> DeviceReset;
    event EventHandler<EventArgs> DeviceResetting;
    event EventHandler<EventArgs> DeviceCreated;
}
```

`GraphicsDeviceManager` (`Microsoft.Xna.Framework.Game.dll`) declara:
`public class GraphicsDeviceManager : IGraphicsDeviceService, IDisposable, IGraphicsDeviceManager` e,
no construtor:

```csharp
game.Services.AddService(typeof(IGraphicsDeviceManager), this);
game.Services.AddService(typeof(IGraphicsDeviceService), this);
```

`Game` também resolve o dispositivo por
`Services.GetService(typeof(IGraphicsDeviceService)) as IGraphicsDeviceService`.

Conclusão: o contrato correto é `IServiceProvider.GetService(typeof(IGraphicsDeviceService))` →
`.GraphicsDevice`. A consulta direta a `GraphicsDevice` nunca poderia funcionar neste XNA.

## 3. Arquivos modificados

| Arquivo | Mudança |
|---|---|
| `Patches/Asher.Patching.ContentPatcher/ContentAssetLoader.cs` | resolução via `IGraphicsDeviceService`, busca do provider na hierarquia, logs distintos |
| `Patches/Asher.Patching.ContentPatcher/Asher.Patching.ContentPatcher.csproj` | referência a `Microsoft.Xna.Framework.Graphics` (GAC_32, `Private=false`) |

Nenhum outro arquivo alterado nesta investigação. As alterações pendentes das investigações 002/004
foram preservadas.

## 4. Descrição da correção

`GetGraphicsDevice` agora:

1. Obtém o `IServiceProvider` com `GetServiceProvider`, que percorre
   `PatchedContentManager → ContentManager → …` até achar o campo privado `serviceProvider`
   (ou `_serviceProvider`).
2. Consulta `GetService(typeof(IGraphicsDeviceService))`.
3. Confirma que o objeto devolvido implementa `IGraphicsDeviceService`.
4. Lê `IGraphicsDeviceService.GraphicsDevice` e valida que não é `null`.
5. Registra uma linha informativa única quando resolve com sucesso.
6. Retorna `null` com aviso específico em cada falha esperada.

A consulta direta a `GraphicsDevice` e a busca de propriedades `GraphicsDevice`/`graphicsDevice` no
manager foram **removidas**: eram caminhos mortos comprovados pelo XNA. Não foi adicionado caminho de
compatibilidade especulativo.

`Texture2D` continua sendo localizado por nome no assembly do dispositivo/`FindLoadedType`, e
`Texture2D.FromStream` continua sendo o construtor do asset.

## 5. Tratamento de falhas e fallback

Mensagens distintas (todas `AsherLog.Warning`, sem captura genérica):

| Situação | Mensagem |
|---|---|
| Provider ausente | `GraphicsDevice unavailable: ContentManager service provider not found` |
| Serviço não registrado | `GraphicsDevice unavailable: IGraphicsDeviceService is not registered` |
| Serviço de tipo inesperado | `GraphicsDevice unavailable: service '<tipo>' does not implement IGraphicsDeviceService` |
| Dispositivo nulo | `GraphicsDevice unavailable: IGraphicsDeviceService.GraphicsDevice is null` |
| Sucesso (uma vez) | `GraphicsDevice resolved via IGraphicsDeviceService: '<tipo>'` |

Exceções inesperadas (ex.: falha do próprio `GetService`) **não** são capturadas; continuam
propagando. O caminho de arquivo/decodificação da Investigação 004 permanece intacto. `null` leva a
`ContentAssetLoader.TryLoadReplacement` → `Load<T>` → `base.Load<T>` (asset original).

`Served` continua sendo emitido somente em `PatchedContentManager.Load<T>` depois de
`replacement is T`; nada nesse fluxo foi alterado.

## 6. Testes e build

Testes:
```
dotnet test Asher.Services.Tests\Asher.Services.Tests.csproj -c Debug
```
→ **75 aprovados, 0 falhas, 0 ignorados**.

Build:
```
dotnet build Patches\Asher.Patching.ContentPatcher\Asher.Patching.ContentPatcher.csproj -c Debug -p:Platform=x86
```
→ **0 erros, 11 avisos** (`CS8632` — anotações nullable fora de `#nullable`; padrão do projeto).

## 7. Artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` |
| Tamanho | 23.040 bytes |
| MVID | `ae0c9be5-98f7-4e6d-a119-e1f911babaee` |
| Target Framework | `.NETFramework,Version=v4.7.2` |
| Platform | PE32 x86, IL-only |
| Arquitetura do processo | x86 |

Dependências diretas (REA): `mscorlib`, `Asher.SDK` 1.0.0.0, `Microsoft.Xna.Framework` 4.0.0.0,
**`Microsoft.Xna.Framework.Graphics` 4.0.0.0**, `System.Core`, `System.Web.Extensions`, `0Harmony`
2.4.2.0 — as duas do XNA com `842cf8be1de50553`.

Evidência REA: `ev_266c39ea3cedb53b3978913a347161bbadd20017ad91f683dcd88ca56d28087e`.

## 8. Limitações dos testes estáticos

- Nada aqui prova que `Game.Services` do processo real devolve o `GraphicsDeviceManager` no momento
  do load; isso é contrato do XNA confirmado na decompilação, não execução.
- `Texture2D.FromStream` não foi exercitado; a correção apenas entrega o dispositivo que faltava.
- A busca na hierarquia depende do nome do campo privado (`serviceProvider`), confirmado na
  Investigação 004 para esta build do XNA; se a identidade do XNA mudar, falha com aviso.
- O runner `net8.0` não carrega o mod net472/XNA; os 75 testes cobrem o serviço, não esta correção.

## 9. Riscos ainda abertos

1. **Não validado em runtime.** O próximo run é a primeira prova de que o serviço e o dispositivo são
   resolvidos no processo do jogo.
2. **Dispositivo pode estar nulo durante o carregamento inicial** em cenários específicos; o aviso
   “GraphicsDevice is null” cobre esse caso, mas não foi observado.
3. `Game.get_Content` continua criando um wrapper por chamada — risco separado, não tocado.
4. O PNG de teste é 512×512 opaco; se o jogo exigir dimensões específicas, a textura pode ficar
   esticada (não é falha do patch).
5. A ordem `PreInit → Apply` já foi provada; nada nesta mudança altera isso.

## 10. Próxima etapa recomendada

1. Revisão deste relatório e do hash.
2. Instalação controlada do novo DLL (substituindo apenas o DLL do ContentPatcher em `Mods/`;
   `content.json` e PNG permanecem).
3. Nova execução positiva, esperando:
   `GraphicsDevice resolved via IGraphicsDeviceService`, `Served 'gfx/ui/main_menu|...'` e o xadrez
   ASHER TEST na tela.
4. Somente depois o controle negativo com `Enabled: false`.

Nada foi instalado, substituído ou executado nesta investigação.
