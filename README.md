# PURGEX — v0.73.0

> **Distribuição:** não há download público nem release automática. O pacote é gerado localmente por
> `publicar-para-mim.bat`; o código-fonte fica no repositório privado
> [github.com/srpapai/purgex](https://github.com/srpapai/purgex).
> O app roda como administrador; não use versões obtidas de outros lugares.
>
> **Contribuições:** este projeto não aceita pull requests. Fique à vontade para fazer um *fork* e modificar a sua própria cópia
> (licença [MIT](LICENSE): mantenha o aviso de copyright).

> **Histórico de versões:** veja [CHANGELOG.md](CHANGELOG.md). As notas da versão atual também estão em `NOVIDADES.md`.

## Histórico resumido

- **Identidade PURGEX ZERO**: o título da janela passa a mostrar `PURGEX ZERO`; o texto `EXPLODE` foi removido.

## Interface
- Visual preto e branco minimalista em **blocos** (cartões arredondados, inspirado em painéis de dashboard). Um único menu lateral
  com *Visão geral*, *Diagnóstico* e *Atualizações* no topo e categorias **PURGEX** recolhíveis (começam fechadas; clique para ver as sub-abas):
  - *Visão geral* (`MainWindow.Dash.cs`): no **modo iniciante** aparece só o cartão com ajustes seguros, indicadores e
    próximo passo; ao ativar o **modo avançado** surgem o gráfico de área CPU × GPU (temperatura, carga ou consumo;
    1/5/15 min), o PURGEX BENCH, a tabela de componentes, os anéis de RAM/VRAM/disco, os eventos recentes e a saúde do PC.
    Os indicadores de memória, discos e atualização são atalhos clicáveis para as páginas correspondentes.
  - **PURGEX SISTEMA** · *Inventário*: Sistema, Placa de vídeo, Discos; *Leituras*: Sensores, Energia, Rede.
  - **PURGEX JOGOS** · Biblioteca, FPS estimado, Gargalo, Overlay.
  - **PURGEX DESEMPENHO** · Benchmark, Stress test, Overclock.
  - **PURGEX MANUTENÇÃO** · *Ajustes e reparos*: Otimização (RAM, programas, ajustes de jogos, sistema e privacidade/telemetria, presets), Corrigir erros; *Rotina*: Inicialização, Instalar apps.
  - **PURGEX LIMPEZA** · Limpeza (arquivos, memória, limpezas rápidas, manutenção SFC/DISM).
  - **PURGEX HARDWARE** · *Iluminação*: Integração; *Dispositivos*: Drivers, Portas COM, Drivers seriais.
- O menu lateral aberto pelo mouse agora espera 500 ms antes de recolher; se o mouse voltar nesse intervalo, o recolhimento é cancelado. O botão ▤ continua fixando a preferência.
- Botão de **modo escuro/claro** no canto superior direito (`ThemeManager.cs`); a escolha fica salva. O overlay de jogos e os avisos de dispositivo ficam sempre escuros.
- Leitura ao vivo de temperatura e carga da CPU e da GPU sempre visível no rodapé do menu.
- Sensores com busca e filtros por tipo (chips); tema em `Theme.xaml`.

## Base utilizada
- Interface, stress test e gráficos: código próprio.
- Sensores: [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL 2.0) — mantenha o aviso de licença ao distribuir.
- Informações do sistema: WMI do Windows.
- Medição de FPS: [TraceEvent](https://github.com/microsoft/perfview) (MIT), da Microsoft, para ler eventos ETW.
- Renderização do stress de GPU: [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) (MIT), bindings de Direct3D 11 para .NET. Direct3D 12 e DXC (compilador de shaders da Microsoft) também via Vortice, no teste de ray tracing.

## Requisitos
- Windows 10/11
- .NET 8 SDK (https://dotnet.microsoft.com/download)
- Driver **PawnIO** (temperatura/consumo da CPU): `winget install namazso.PawnIO`
  A LibreHardwareMonitorLib 0.9.6+ usa o PawnIO no lugar do antigo WinRing0, que o Windows Defender bloqueia.

## Como rodar
```
cd PurgeX
dotnet run
```
O app pede privilégio de administrador (necessário para sensores de baixo nível).
Para levar a outro PC: dê dois cliques em `publicar.bat`. Ele gera `..\PurgeX-dist\PurgeX.exe` (arquivo único, com o .NET embutido,
sem caminhos do seu usuário) + `LEIA-ME.txt`. No outro PC só é preciso instalar o PawnIO. Rode de novo após cada alteração no código.

### Testes automatizados
```
dotnet run --project PurgeX.Tests\PurgeX.Tests.csproj
```
São 130 verificações rápidas, sem NuGet extra: extração de percentual do SFC/DISM, cálculo de RAM, detecção de tela cheia,
escrita atômica do `settings.json`, regras dos presets, textos de confirmação/undo, mapeamento página→sidebar, conversão
da URL de releases, escolha do canal, intervalo de verificação e comparação de versões. A suíte official de UIAutomation
é `testar-uia.bat` / `testar-uia.ps1` (33 verificações, precisa de administrador).

Para inspecionar a interface sem depender da captura de tela do Windows, o app aceita
`PurgeX.exe --page=PageOptimize --screenshot=C:\caminho\preview.png`: abre a página indicada, renderiza a janela em PNG e fecha.
O `testar-ui.bat` usa isso para varrer 19 páginas (incluindo Atualizações, Corrigir erros e Overlay) e gerar os PNGs em `ui-tests\` (ele se eleva a administrador).

### Assinatura do aplicativo
O `assinar.bat` assina o executável com um certificado de assinatura de código e confirma com `signtool verify /pa`.
Localmente:

1. (Só para testar) execute `powershell.exe -ExecutionPolicy Bypass -File criar-certificado-testes.ps1` e copie o *thumbprint* mostrado.
2. `set PURGEX_CERT_THUMBPRINT=<thumbprint>` e rode `assinar.bat`.
3. Para distribuição, use um certificado **EV/Code Signing de uma autoridade confiável**; um certificado autoassinado continua aparecendo
   como "editor desconhecido" até ser confiável no PC (o script mostra como).

Também dá para usar um arquivo PFX local: `set PURGEX_CERT_PFX=C:\caminho\cert.pfx` e
`set PURGEX_CERT_PASSWORD=senha`, seguidos de `assinar.bat`. O script pega automaticamente os `.exe` gerados por
`publicar.bat`, `dist\` e `dist32\`, assina com carimbo de data/hora SHA-256 e verifica cada um. Para distribuição pública
com melhor reputação no SmartScreen/Defender, use `assinar-azure.ps1` (Azure Trusted Signing) — veja
`docs/ASSINATURA-AZURE.md`.

Para conferir um arquivo recebido: `verificar-assinatura.bat C:\caminho\PurgeX.exe` mostra o resultado da verificação
e o SHA-256. Sem o Windows SDK instalado ele não consegue verificar a assinatura, mas ainda mostra o hash.

A publicação é **local**: `publicar-para-mim.bat` assina o `.exe` com o certificado local `CN=Srpapai` (RSA-2048/SHA-256,
sem carimbo de tempo), grava `sem-update.txt` e escreve `SHA256.txt` depois da assinatura. Nenhum segredo de assinatura
entra no repositório, no Worker ou no pacote do cliente.

### Publicar só para você (sem internet)
- Rode `publicar-para-mim.bat` (ou `publicar-para-mim.bat x86`). Ele gera `..\PurgeX-para-mim\PurgeX-v<versão>\` com o `.exe`
  independente (com o .NET embutido), os scripts de instalação e um `SHA256.txt`.
- **Nada é enviado para lugar nenhum**: o script não usa git, não chama o GitHub e não cria release. O repositório é apenas
  o histórico do código; o executável é gerado e conferido localmente.
- Por padrão o build privado leva `sem-update.txt` e não consulta releases. Para distribuir com avisos de atualização,
  rode `publicar-para-mim.bat x86 https://github.com/SEU-USUARIO/SEU-REPO/releases/latest`: o script grava `update-feed.txt`
  com o seu canal. Também dá para configurar depois na página *Atualizações* do app — a escolha salva sempre vence o padrão.

### Licenças: emissão local e servidor opcional
- **Emitir chave:** rode `emitir-chaves.bat` na pasta do código. Abre um painel local no visual do PURGEX: nome do cliente, ID da máquina, prazo em dias e botão copiar. A chave privada fica só nessa pasta (`licenca-privada.xml`, ignorada pelo Git) e nunca entra no pacote do cliente. O comando `gerar-licenca.ps1` continua disponível para automação.
- **Painel web do vendedor:** os arquivos em `cloudflare-worker\painel\` têm login com e-mail/senha do Supabase e a mesma cara do aplicativo: visão geral, quem comprou, quem está ativo, últimas aberturas e botão para liberar ativação. O desenho completo está em `docs\ARQUITETURA-LICENCIAS.md`; a implantação exige sua conta Supabase, seu Worker e seus segredos — nada é enviado daqui.
- **Validação online é opt-in:** crie `license-service.txt` ao lado de `PurgeX.exe` contendo apenas a URL do Worker (por exemplo `https://licencas.seudominio.com`). Sem esse arquivo o app não faz nenhuma requisição e se comporta exatamente como a v0.66.0.
- **Contagem de uso:** com o servidor configurado, cada abertura com licença válida incrementa o contador daquela máquina, no máximo uma vez a cada 15 minutos. Somente a **falta de resposta HTTP** autoriza o ticket offline: se o servidor responder `429` ou `5xx`, o app bloqueia e não usa o ticket. O ticket também respeita a validade da chave e o prazo de 7 dias assinados.
- **Privacidade:** quando habilitado, o único contato externo envia código da chave, `PX-ID`, versão do app e a hora da abertura. O servidor registra só o contador de aberturas da licença; não há telemetria de páginas, ações, arquivos nem dados de hardware além do ID já usado pela tranca.
- **Recuperar sem conexão:** reconecte e abra o app para receber um ticket novo. Sem ticket salvo, o app bloqueia.
- **Prazo do ticket:** é o menor entre 7 dias e a validade da chave; configurar `settings.json` não estende esse prazo.

### Obter a versão mais recente
A versão atual está em `PurgeX.csproj` (`0.73.0`). O código e o histórico ficam em `srpapai/purgex`, mas não há release
automática por push: rode `publicar-para-mim.bat` e use o conteúdo de `..\PurgeX-para-mim\PurgeX-v0.73.0\`. Cada pacote
traz `sem-update.txt`, `leia-me.txt`, os scripts de instalação e `SHA256.txt` conferido depois da assinatura.

### Instalar, desinstalar e atualizar
- Baixe `PurgeX-instalador.zip`, extraia e rode `instalar.bat` (aceita o pedido de administrador). Ele instala em
  `C:\Program Files\PurgeX`, cria atalhos no menu Iniciar/área de trabalho e registra o programa em *Adicionar ou remover programas*.
- Para remover, use o atalho *Desinstalar PURGEX* ou `desinstalar.bat`. Por padrão **mantém** `%AppData%\PurgeX`
  (configurações, backups e histórico); use `desinstalar.bat -RemoveData` para apagar tudo.
- Quem preferir o `.exe` portátil pode continuar usando `PurgeX.zip` — nada é instalado.
- A página **Atualizações** (item no topo da sidebar) reúne tudo: verificação manual, avisos automáticos com notificação,
  canal de releases e histórico da última consulta. O botão da lateral abre essa página e já dispara a verificação.
  Nada é baixado ou executado: a atualização é sempre manual, abrindo o site no navegador.
- Sem internet, use o card **PACOTE LOCAL (SEM INTERNET)**: aponte para a pasta que contém `PurgeX-v<versão>\`,
  procure o pacote e instale só quando o `SHA-256.txt` conferir. O feed do GitHub continua opcional e separado.
- Para um build privado, o arquivo `sem-update.txt` desativa a consulta; `update-feed.txt` define o canal padrão.
  Também dá para desativar/editar em `%AppData%\PurgeX\settings.json` (`UpdateFeedUrl`, `AutoCheckUpdates`, `UpdateNotify`,
  `UpdateCheckIntervalHours`) ou direto na página do app.

## Observações
- Se algum sensor não aparecer, depende do suporte da biblioteca à sua placa-mãe.

## Já feito
- ✔ Informações do sistema, sensores, placa de vídeo, jogos, gargalo, overlay
- ✔ Stress test com limite de temperatura (CPU, RAM, GPU)
- ✔ Benchmarks: CPU, GPU, simulação, memória e **disco**
- ✔ Saúde dos discos (S.M.A.R.T.)
- ✔ Relatório exportável (HTML/JSON)
- ✔ PURGEX OC (limite de energia, clock e verificação de estabilidade)
- ✔ Energia (bateria e fonte) e Rede (latência, perda e velocidade)
- ✔ PURGEX INTEGRAÇÃO: iluminação Corsair iCUE, OpenRGB (MSI/Gigabyte/ASUS) e Razer Chroma (primeira versão, em teste)
- ✔ PURGEX DRIVER: inventário de drivers, NVIDIA (verifica a versão, baixa, confere a assinatura e abre o instalador), AMD/ASUS/MSI/Gigabyte pela página oficial, Windows Update e backup (`DriverManager.cs`, primeira versão, em teste)
- ✔ PURGEX JOGOS: inicializador com detecção de jogos, perfil por jogo e opções de inicialização da Steam (primeira versão, em teste)
- ✔ Inicialização do Windows: ativar, desativar e remover programas, com desfazer (v0.16)
- ✔ Abertura rápida: janela na hora, hardware carregado em paralelo (v0.16)
- ✔ Instalar apps essenciais pós-formatação pelo winget (v0.16)
- ✔ PURGEX MAKER: portas COM e drivers seriais CH340/CP210x/FTDI/Prolific/Arduino (v0.16)
- ✔ PURGEX LIMPEZA: limpeza de arquivos temporários/caches; ajustes de telemetria/privacidade e serviços ficaram em Otimização (v0.17, realocado na v0.34)
- ✔ Otimização em seções, progresso real no SFC/DISM, auto-clean com limite de RAM, presets separados, confirmação de impacto, testes e assinatura (v0.18)
- ✔ Instalador/desinstalador, verificação de atualização, teste de regressão de UI e assinatura verificada no build (v0.19)
- ✔ Página dedicada de atualizações, notificações e canal de releases configurável (v0.20)
- ✔ Tranca por chave assinada, ativação offline e gerador de licenças (v0.21)
- ✔ Identidade PURGEX ZERO e acento vermelho em títulos/números (v0.22)
- ✔ Logo nova transparente e acento nos controles ativos (v0.23)
- ✔ Páginas isoladas em UserControls, estado de desempenho compartilhado (v0.33)
- ✔ Corrigir erros com 15 reparos, confirmação por Enter e reversão por R; privacidade/telemetria em Otimização (v0.34)
- ✔ Modo iniciante no dashboard com preset seguro de 1 clique, indicadores rápidos e acesso explícito ao modo avançado (v0.57)
- ✔ Atualização por pacote local com SHA-256, relatório de ajustes HTML/JSON e prévia da reversão dos reparos (v0.57)

## Próximas ideias
- Relatório em CSV e com gráficos
- Comparar resultados de benchmark entre PCs / histórico de relatórios
- Leitura direta de SPD / Super I/O
- PURGEX INTEGRAÇÃO: perfis salvos, efeitos por jogo, SDKs nativos da MSI/ASUS/Gigabyte se forem liberados
- Alertas de temperatura, bateria e saúde de disco em segundo plano
- Preset iniciante configurável (escolher quais ajustes seguros entram no botão único)

## Licença

MIT — veja o arquivo [LICENSE](LICENSE).
