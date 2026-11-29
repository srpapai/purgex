<p align="center">
  <img src="Assets/logo.png" alt="PURGEX" width="132" />
</p>

<h1 align="center">PURGEX</h1>
<p align="center"><strong>Painel completo para Windows: otimização, limpeza, diagnóstico, monitoramento, jogos e hardware.</strong></p>

<p align="center">
  <img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0C0C0C?style=for-the-badge" />
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-0C0C0C?style=for-the-badge" />
  <img alt="WPF" src="https://img.shields.io/badge/WPF-Desktop_App-0C0C0C?style=for-the-badge" />
  <img alt="License MIT" src="https://img.shields.io/badge/License-MIT-0C0C0C?style=for-the-badge" />
</p>

<p align="center">
  O PURGEX reúne em um só app o que normalmente fica espalhado em vários programas: <br/>
  <strong>cuidar do PC, melhorar desempenho, entender o hardware e acompanhar jogos</strong> — com interface clara e controle do usuário.
</p>

---

## O que é o PURGEX?

**PURGEX** é um aplicativo desktop para Windows, feito em C#/.NET 8 + WPF, focado em manutenção, desempenho e diagnóstico. Ele foi pensado para ser útil tanto para quem quer resolver problemas comuns quanto para quem gosta de acompanhar sensores, FPS, benchmarks e detalhes do sistema.

A ideia central é: **mostrar o que está acontecendo, explicar com clareza e só aplicar mudanças com confirmação**.

## Principais diferenciais

- **Tudo em um lugar**: limpeza, otimização, reparos, sensores, overlay, benchmarks e drivers.
- **Linguagem clara**: a interface busca explicar o que cada ação faz, sem exigir conhecimento técnico.
- **Controle do usuário**: o PurgeX não baixa nem instala atualizações sozinho.
- **Ações mais seguras**: confirmações antes de mudanças, prévias quando possível e opções de desfazer/restaurar em áreas importantes.
- **Foco local**: funciona principalmente offline; leituras e ações são feitas no próprio PC.

---

## Tudo o que o app oferece

### 🏠 Visão geral
A página inicial do PurgeX reúne o estado geral do PC e atalhos rápidos.

- Resumo do sistema e indicadores importantes.
- Ações rápidas personalizáveis (atalhos para tarefas comuns).
- Cartões de saúde/status do PC.
- Acesso rápido a áreas como limpeza, otimização, sensores e atualizações.
- Sugestões opcionais (opt-in), como perfil de jogo e snapshot antes de aplicar perfil.

### 🔎 Diagnóstico
Mostra o que o PurgeX consegue ler no seu computador e o que pode estar faltando.

- Verificação das fontes usadas pelo app (sensores, drivers, integrações, ferramentas).
- Explica o motivo quando alguma leitura não está disponível.
- Ajuda a entender por que temperatura, OC, iluminação ou outras funções podem não aparecer.
- Botão para verificar novamente.

### 🔄 Atualizações
Controle simples de versão, sem instalação automática.

- Mostra versão instalada, última versão disponível e última verificação.
- Verificação manual e avisos automáticos opcionais.
- Botão para abrir a página de download quando houver nova versão.
- Notas de “O que mudou”.
- Opções avançadas recolhidas: canal de atualização e instalação por arquivo local.

### 🖥️ Sistema
Inventário completo do hardware e software detectados.

- Informações de CPU, placa-mãe, RAM, GPU, armazenamento, Windows e mais.
- Visão organizada por categorias.
- Útil para conferir configuração do PC, suporte técnico ou diagnóstico rápido.

### 🎮 Placa de vídeo
Detalhes focados na GPU.

- Especificações da placa de vídeo.
- Leituras e sensores em tempo real (quando disponíveis).
- Informações úteis para jogos, desempenho e estabilidade.

### 💽 Discos
Saúde e estado dos dispositivos de armazenamento.

- Saúde, temperatura e uso dos discos.
- Avisos quando algum disco precisa de atenção.
- Leitura baseada em dados do Windows/S.M.A.R.T./sensores quando disponíveis.
- Mensagem clara de backup quando houver alerta.

### 🌡️ Sensores
Leituras em tempo real do hardware.

- Temperatura, carga, clock, ventilação e outros sensores suportados.
- Busca e filtros para encontrar leituras específicas.
- Depende do suporte do hardware/drivers (ex.: PawnIO para leituras completas de CPU em alguns casos).

### ⚡ Energia
Informações de bateria, fonte e consumo.

- Estado da bateria e da alimentação.
- Dados úteis para notebooks e desktops com monitoramento suportado.
- Ajuda a identificar limitações por modo de energia.

### 🌐 Rede
Ferramentas para entender se o problema vem do PC, do Wi-Fi ou do provedor.

- Testes e informações de rede.
- Latência, diagnóstico e sinais de qualidade de conexão.
- Útil para investigar lag, instabilidade ou queda.

---

## Jogos e desempenho

### 🕹️ Biblioteca de jogos (Launcher)
- Detecta jogos instalados.
- Permite organizar e abrir jogos pelo PurgeX.
- Base para perfis e opções relacionadas a jogos.

### 📊 FPS estimado
- Estimativa de desempenho/FPS com base no hardware.
- Ajuda a ter expectativa realista de desempenho.

### ⚖️ Detector de gargalo
- Indica o que pode estar limitando o FPS: GPU, CPU, memória ou temperatura.
- Útil para entender onde investir em upgrade ou qual ajuste faz mais sentido.

### 🎯 Overlay em jogo
Mostra informações na tela durante o jogo.

- Exibe FPS, frametime e outras métricas escolhidas pelo usuário.
- Prévia visual dentro do app.
- Presets rápidos: Só FPS, Padrão, Competitivo, Streaming, Diagnóstico, Tudo.
- Opções de posição, layout, escala, opacidade e frequência de atualização.
- Perfis por jogo (opcional), com auto-aplicar.
- **Seguro com anti-cheat**: não injeta nada dentro do jogo.

### 🏁 Benchmarks (PURGEX BENCH)
- Benchmark de CPU por renderização 3D (path tracing), no mesmo princípio do Cinebench.
- Benchmarks de GPU/simulação/memória/disco conforme módulos disponíveis.
- Testes de ray tracing/DXR quando suportado pelo hardware.
- Resultados salvos para comparação local.

### 🔥 Stress test
- Carga máxima controlada para CPU, RAM e GPU.
- Corte automático por temperatura para segurança.
- Útil para verificar estabilidade, temperaturas e comportamento sob carga.

### 🧪 OC / Estabilidade
- Ajustes relacionados à GPU (quando suportado).
- Verificador de estabilidade.
- Guia/apoio para overclock na BIOS, com foco em cuidado e segurança.

---

## Manutenção e otimização

### ⚙️ Otimiza (PURGEX OTIMIZA)
- Libera memória e ajusta o Windows para desempenho/jogos.
- Perfis e opções com explicação.
- Ajustes reversíveis quando possível.
- Confirmação antes de aplicar mudanças.

### 🩺 Corrigir erros
Ferramentas para corrigir problemas comuns de Windows, rede e dispositivos.

- Catálogo de correções organizadas por categoria.
- Mostra detalhes, impacto e o que será mexido antes de confirmar.
- Correções reversíveis indicadas como “Pode desfazer”.
- Registro do que foi feito.

### 🚀 Inicialização
- Lista programas que abrem junto com o Windows.
- Permite ativar, desativar ou remover o que não precisa.
- Ajuda a deixar a inicialização mais leve.

### 📦 Instalar apps
- Seleção de apps essenciais pós-formatação.
- Instalação silenciosa usando fontes oficiais (winget, quando disponível).
- Facilita configurar um PC novo rapidamente.

### 🧹 Limpeza
- Limpeza de arquivos temporários, caches e itens seguros.
- Prévia e confirmações para ações sensíveis.
- Separação entre ações seguras e ações mais fortes.
- Manutenção do Windows (SFC/DISM) com linguagem mais clara.
- Recomendações para evitar apagar o que importa.

---

## Hardware e extras

### 💡 Integração (iluminação)
- Integração com ecossistemas de iluminação, como Corsair iCUE, OpenRGB e Razer Chroma (conforme suporte/disponibilidade).
- Área voltada a controlar efeitos e iluminação compatível.

### 🔧 Drivers
- Inventário de drivers instalados.
- Verificação/apoio para atualização de drivers.
- Fluxos específicos para NVIDIA/AMD/fabricantes conforme suporte.
- Foco em usar fontes oficiais.

### 🔌 Portas COM (PURGEX MAKER)
- Lista portas COM e dispositivos seriais.
- Ajuda a remover dispositivos fantasmas e liberar números COM presos.
- Útil para Arduino, ESP32 e conversores seriais.

### 🧰 Drivers seriais (PURGEX MAKER)
- Diagnóstico e reinstalação de drivers seriais comuns (CH340, CP210x, FTDI, Prolific, Arduino, etc.).
- Facilita resolver problemas de reconhecimento de placa.

---

## Comportamento do app

- **Minimizar/fechar para bandeja**: ao fechar na janela principal, o PurgeX pode ficar na bandeja do sistema, com opções **Abrir** e **Sair**.
- **Execução como administrador**: necessária para leituras e ações de baixo nível no Windows.
- **Atualizações manuais**: verifica disponibilidade e abre a página de download; não instala sozinho.
- **Histórico/relatórios**: o app mantém registros locais úteis para suporte e auditoria do que foi alterado.

## Privacidade e segurança

- O PurgeX foi projetado para uso local no PC.
- Não deve coletar telemetria escondida.
- Ações sensíveis pedem confirmação.
- Quando possível, mudanças oferecem reversão/restauração.
- Use apenas pacotes confiáveis e assinados pelo mantenedor.

> **Importante:** recursos de otimização, reparo, drivers e overclock podem afetar o sistema. Leia os avisos na tela e crie ponto de restauração/backup quando recomendado.

## Instalação (distribuição local/privada)

Este repositório contém o código-fonte. A distribuição de binários é feita de forma controlada pelo mantenedor.

Gerar pacote local:

```bat
publicar-para-mim.bat
```

Instalar pacote gerado:

```bat
instalar.bat
```

### Dois caminhos de instalação

1. **Pacote + scripts (`.bat`/`.ps1`)**: rode `publicar-para-mim.bat`, depois `instalar.bat` (ou `instalar.ps1`, que aceita `-InstallDir`, `-Exe`, `-Force` e `-Quiet`). Configurações e histórico em `%AppData%\PurgeX` são **preservados**. Se a versão instalada for mais nova que a do pacote, a instalação é bloqueada — use `-Force` explicitamente para fazer downgrade. Para desinstalar, `desinstalar.bat`/`desinstalar.ps1` mantém os dados por padrão; `-RemoveData` apaga também `%AppData%\PurgeX`.
2. **Setup Inno Setup (`gerar-instalador.bat` + `instalador.iss`)**: com o pacote pronto e o Inno Setup 6 instalado, gera `PURGEX-Setup-<versão>.exe` em `..\PurgeX-para-mim\`, assinado localmente (`CN=Srpapai`, sem timestamp). A remoção é feita pelo desinstalador do Windows; os dados em `%AppData%\PurgeX` também permanecem.

## Desenvolvimento

### Requisitos

- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- Opcional/recomendado para sensores de CPU: `winget install namazso.PawnIO`

### Rodar

```bat
dotnet run
```

### Testes

```bat
dotnet run --project PurgeX.Tests\PurgeX.Tests.csproj -c Release
```

UI Automation (ambiente interativo/admin):

```bat
testar-uia.bat
```

## Tecnologias usadas

- **C# / .NET 8 / WPF** — app desktop Windows.
- **LibreHardwareMonitorLib** — sensores de hardware.
- **WMI e APIs Windows** — inventário, sistema, discos, energia e rede.
- **TraceEvent (ETW)** — medição de FPS sem injeção no jogo.
- **Vortice.Windows / Direct3D / DXC** — stress/benchmarks gráficos.

## Contribuição

Pull requests não são aceitos no fluxo principal deste repositório. Você pode fazer fork e adaptar para seu uso, mantendo os avisos da licença MIT.

## Licença

[MIT](LICENSE). Bibliotecas de terceiros possuem suas próprias licenças.