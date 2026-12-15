[English](README.md) | **Português (Brasil)**

# 🧱 Plataforma de Modding Asher

**Asher** é uma plataforma de modding baseada em launcher para [*Dust: An Elysian Tail*](https://store.steampowered.com/app/236090/Dust_An_Elysian_Tail/). Aplica **patches de código em tempo de execução** (Harmony) e foi projetada para substituir conteúdo sem editar os arquivos do jogo — de forma segura, modular e reversível.

Inspirado em mod loaders como o **SMAPI**, o Asher prioriza uma ordem de inicialização explícita, controle do ciclo de vida em runtime e depuração limpa, em vez de injeção precoce frágil.

O Asher é um projeto comunitário não oficial. Não é afiliado, patrocinado ou endossado pelos criadores ou publicadores de *Dust: An Elysian Tail*.

## O que inclui

- **Launcher para Windows** — substitui o `DustAET.exe` e controla a ordem de inicialização (o original é mantido como `DustAET.real.exe`)
- **Bootstrap para Linux** — o `DustAET` nativo se conecta via `libasher_bootstrap.so` (`LD_PRELOAD`); sem troca de launcher
- **Carregador de mods em runtime** — patching com Harmony nos estágios PreInit → Patch → Lifecycle
- **Gerenciador Electron** (`Asher.Electron` + `Asher.Host`) — instalação, Patch Manager, configurações e lançamento do jogo
- **SDK de mods** — interfaces para criar mods externos carregados de `Asher/Mods/`

## Início prático

1. Em `Asher.Electron/`, compile o host e inicie o gerenciador:
   ```bash
   npm install
   npm run build:host:debug   # Windows
   # ou: npm run build:host:linux   # Linux (publica build/linux-host)
   npm start
   ```
   No Linux, o Electron também precisa das bibliotecas de sistema (NSS/NSPR/ALSA, GTK e FUSE para o AppImage) — veja [dependências Linux](docs/Cross-Platform-Architecture.md#linux-dependencies).
2. Use **Setup** para detectar e salvar a pasta do jogo e depois **Install**.
3. Inicie o jogo pela **Steam** ou pelo botão **Launch Game** do gerenciador (no Linux, inicie pelo gerenciador - o **Play** da Steam abre o jogo sem patches; lançamento externo via Steam/atalho ainda não foi implementado).

### Distribuição e instalação no Windows

- Artefatos: execute `Asher-Setup-<version>.exe` (instalador NSIS), extraia o
  `Asher-<version>-win-x64.zip` portátil ou use `Distribution/`.
- Requisitos: Windows 10 x64 ou superior, uma cópia legítima de *Dust: An Elysian Tail* (Steam, GOG
  ou Humble Bundle) e o runtime **Microsoft XNA Framework 4.0** do jogo (normalmente instalado junto
  com o Dust; os links oficiais do redistributable estão no adendo abaixo).
- O gerenciador é **Windows x64** (Electron 45.7.0); `Asher.Host`, launcher, runtime e módulos de
  patch são componentes **x86** self-contained mantidos para compatibilidade com o Dust 32 bits.
- Nenhum executável, asset ou dado do Dust é empacotado. O Asher detecta e usa a instalação
  fornecida pelo usuário.
- O instalador/zip é acompanhado por `Asher-<version>-ffmpeg-source.zip`, o código-fonte
  correspondente do FFmpeg não proprietário do Electron; veja
  `licenses/third-party/ffmpeg/SOURCE-OFFER.txt`.

### Adendo - XNA Framework (dependência de build)

`Asher.Runtime` e os projetos de patching referenciam os assemblies do **Microsoft XNA Framework 4.0** no GAC (o mesmo runtime que o Dust usa) no Windows. Sem eles, `npm run build:host` / builds de patching falham ou avisam sobre `Microsoft.Xna.Framework*` ausente.

1. Instale o **[Redistributable do XNA Framework 4.0](https://www.microsoft.com/en-us/download/details.aspx?id=20914)** (ou o [4.0 Refresh](https://www.microsoft.com/en-us/download/details.aspx?id=27598)).
2. Prefira o redistributable **x86** — o Asher usa `Platform=x86`.
3. Recompile: `cd Asher.Electron && npm run build:host:debug`.

Instalações Steam do Dust costumam já trazer esses assemblies. No Linux usa-se **Mono/FNA**; o requisito de GAC é só do Windows.

## Patches Incluídos

Oito patches são criados habilitados. Cada um é um mod externo carregado em tempo de execução de `Asher/Mods/`:

- **Debug Menu Enabler** — `Tab` no menu de pausa abre o menu de depuração
- **Intro Skipper** — pula a classificação ESRB, telas de abertura e vídeos iniciais
- **Graphics Deprofiler** — contorna restrições de perfil de GPU HiDef
- **Mute Voice Acting** — silencia a dublagem mantendo outros SFX
- **Dust Storm Overheat Disabler** — impede o Dust Storm de superaquecer
- **Prev State Fix** — zera os estados de input anteriores por trás do crash conhecido em `InputKey.IsPressed`
- **Language Switcher** — força o idioma escolhido nas Configurações do Asher
- **Fullscreen Switch** — alterna tela cheia/janela com o atalho configurado nas Configurações (padrão `Alt+Enter`; clique duas vezes no campo para gravar uma nova combinação; combinações reservadas do Windows são recusadas)

Dois mods opcionais de gameplay são instalados **desabilitados** em `Asher/Mods/disabled/` e podem ser ligados na lista de mods do gerenciador:

- **Disable Aerial Dust Storm Seeking** - impede o Dust Storm de perseguir alvos no ar
- **Disable Drop Despawn** — mantém moedas, equipamentos e materiais dropados no chão

## Build & Distribuição

Apenas um resumo; a página **Build & Distribution** do site é a referência completa.

```bash
cd Asher.Electron
npm run build:host         # backend Release (Host + runtime + patches)
npm run build:host:debug   # backend Debug para trabalhar na UI localmente
npm start                  # executa o gerenciador em desenvolvimento
npm run dist               # instalador NSIS x64 + zip portátil + bundle-fonte FFmpeg + latest.yml + sincroniza Distribution/
npm run publish            # publica um GitHub Release (requer private/GH_TOKEN)
```

`npm run dist` executa `prepare:ffmpeg`, que fixa a biblioteca FFmpeg x64 não proprietária oficial
do Electron e o archive exato do código-fonte correspondente. O usuário roda o instalador NSIS
(`Asher-Setup-<version>.exe`) ou extrai o zip portátil (ou usa `Distribution/`) e instala na pasta
do jogo. O gerenciador permanece em `Distribution`; a pasta do jogo recebe o runtime e o
`Uninstall-Asher.cmd` ao lado do `DustAET.exe` para restauração de emergência.

O Linux é empacotado em um host Linux: `npm run dist:linux` / `npm run publish:linux` geram `Asher-<version>-linux-x86_64.AppImage`, `Asher-<version>-linux-x64.tar.gz` e `latest-linux.yml`. Atualizações no Linux são downloads manuais do GitHub Releases.

> **Linux — problemas conhecidos e limitações atuais**
>
> - **Inicie apenas pelo gerenciador.** O runtime do Asher é carregado via `LD_PRELOAD` quando o gerenciador inicia o `DustAET`. Apertar **Play** na Steam inicia o jogo sem patches (sem mods). O lançamento externo via Steam/atalho ainda não foi implementado.
> - **Sandbox / `./Asher` puro.** Em distros modernas (Ubuntu 24.04+) os user namespaces são restritos pelo AppArmor e o `chrome-sandbox` não é setuid; o launcher empacotado faz fallback automático para `--no-sandbox`, então `./Asher` funciona. Arquivos construídos no Windows também perdem as permissões — prefira compilar no Linux.
> - **Na primeira execução faltam bibliotecas do sistema** (NSS/NSPR/ALSA/X11/Xrandr/GL). O gerenciador detecta as ausentes e oferece instalá-las (apt), ou pede instalação manual.
> - **Outras lacunas:** sem updater Linux no app, sem `.deb`, sem atalho/lançamento externo. O timing do `mono_thread_attach` é mitigado por um atraso de settle.
>
> Detalhes e assinaturas de erro: [Linux VM troubleshooting](docs/Linux-VM-Troubleshooting.md).

## Independência do projeto e respeito aos direitos autorais

Asher é um projeto independente, desenvolvido e distribuído sem afiliação, patrocínio ou endosso oficial dos criadores de Dust: An Elysian Tail, de seus titulares de direitos ou das lojas responsáveis por sua distribuição.

O projeto tem como objetivo fornecer uma ferramenta independente de gerenciamento, integração e extensão de funcionalidades. Não pretende substituir, reproduzir ou redistribuir o jogo original, seus executáveis, assets, músicas, mapas ou outros conteúdos proprietários.

O Asher respeita os direitos de propriedade intelectual de terceiros. Caso Dean Dodrill, identificado como criador de Dust: An Elysian Tail, ou outro representante devidamente autorizado dos titulares de direitos solicite a remoção do projeto, de funcionalidades específicas ou de materiais relacionados, a solicitação será analisada com a devida atenção e prioridade.

Confirmada a legitimidade e o escopo da solicitação, o responsável pelo Asher adotará as medidas apropriadas, que poderão incluir a remoção ou suspensão dos materiais, funcionalidades, binários ou repositórios envolvidos, conforme necessário para atender à solicitação.

O objetivo é manter uma relação respeitosa com os criadores e titulares de direitos, sem reivindicar propriedade, autorização ou afiliação que não tenha sido concedida.

## Licenciamento

O código autoral e os binários do Asher são licenciados sob a [Licença MIT](LICENSE). Os componentes
de terceiros continuam sujeitos às suas próprias licenças; a licença MIT do Asher não substitui nem
absorve essas licenças. Consulte [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) para o índice de
componentes, `licenses/third-party/` para os textos integrais e [docs/Licensing.md](docs/Licensing.md)
para a política de distribuição e conformidade. Releases Windows incluem
`Asher-<version>-ffmpeg-source.zip` para o build FFmpeg não proprietário. A licença MIT não concede
direitos sobre *Dust: An Elysian Tail*, seus assets, músicas, texturas, executável ou marcas.

## Desenvolvimento assistido por IA

O Asher é desenvolvido com forte apoio de IA, principalmente via OpenCode. A IA ajuda na implementação, investigação, refatoração, testes, depuração e documentação. Arquitetura, direção técnica, escopo, validação e a decisão final sobre o que entra continuam sendo humanas. Consulte [❓ FAQ](https://mikesstash.com.br/asher/faq/) para uma resposta mais completa.

## Documentação

- **Site** — https://mikesstash.com.br/asher/ (guia do usuário, arquitetura, status, FAQ)
- [Arquitetura multiplataforma](docs/Cross-Platform-Architecture.md) - contratos de plataforma, layout/build/pacotes Linux
- [Bootstrap Linux](Asher.Linux/README.md) - entrada nativa via `LD_PRELOAD` + orquestração de patches
- [Licenciamento](docs/Licensing.md) - licença MIT, obrigações de terceiros, SBOM e avisos nos pacotes
- [Licença](LICENSE) e [avisos de terceiros](THIRD-PARTY-NOTICES.md)
