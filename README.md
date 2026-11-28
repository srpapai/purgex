<p align="center">
  <img src="Assets/logo.png" alt="PURGEX" width="120" />
</p>

<h1 align="center">PURGEX</h1>
<p align="center"><strong>O painel completo para cuidar, otimizar e entender seu PC com Windows.</strong></p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/Windows-10%20%7C%2011-111111?style=for-the-badge" />
  <img alt=".NET" src="https://img.shields.io/badge/.NET-8-111111?style=for-the-badge" />
  <img alt="WPF" src="https://img.shields.io/badge/WPF-Desktop-111111?style=for-the-badge" />
  <img alt="License" src="https://img.shields.io/badge/License-MIT-111111?style=for-the-badge" />
</p>

<p align="center">
  Limpeza, otimização, diagnóstico, monitoramento, overlay, benchmarks e ferramentas avançadas — em uma interface escura, rápida e feita para uso real.
</p>

---

## ✨ Por que o PURGEX?

O PURGEX foi criado para reunir em um só lugar o que normalmente fica espalhado em vários programas: **manutenção**, **desempenho**, **informações do sistema**, **jogos** e **ferramentas de hardware**.

A proposta é simples: **mostrar o que está acontecendo, explicar com clareza e só aplicar mudanças com controle**.

## 🚀 Destaques

- **Visão Geral inteligente** — status do PC, ações rápidas, indicadores e atalhos úteis.
- **Otimização segura** — perfis, ajustes reversíveis, explicações claras e confirmação antes de aplicar.
- **Limpeza com cuidado** — recomendações, prévia, avisos de risco e opções de restauração.
- **Diagnóstico e Reparo** — ferramentas para identificar problemas e corrigir erros comuns do Windows.
- **Overlay em jogo** — FPS, frametime e sensores na tela, sem injetar no jogo.
- **Benchmarks e stress tests** — CPU, GPU, RAM, disco, ray tracing e cena de jogo.
- **Monitoramento completo** — sensores, discos, energia, rede, drivers e inventário do sistema.
- **Atualização controlada** — o PurgeX verifica e abre a página de download; nunca instala sozinho.

## 🧩 Módulos

| Área | O que você encontra |
|---|---|
| **Visão geral** | Resumo do PC, ações rápidas, saúde, indicadores e histórico recente. |
| **Diagnóstico** | Verificação do que o PurgeX consegue ler e o que falta no sistema. |
| **Atualizações** | Verificar versão, ver novidades e abrir página de download. |
| **Sistema / Sensores / Discos** | Inventário, leituras em tempo real, saúde de disco, energia e rede. |
| **Jogos** | Biblioteca, gargalo, FPS estimado e overlay configurável. |
| **Desempenho** | Benchmarks, stress test e ferramentas de overclock/estabilidade. |
| **Manutenção** | Otimização, correção de erros, inicialização e instalação de apps. |
| **Limpeza** | Limpeza de arquivos, manutenção do Windows e ações rápidas seguras. |
| **Hardware** | Integração de iluminação, drivers e ferramentas maker (portas COM/seriais). |

## 🔒 Segurança e privacidade

- **Sem telemetria escondida**: o app foi feito para funcionar principalmente offline.
- **Mudanças com controle**: ações sensíveis pedem confirmação e, quando possível, têm reversão.
- **Atualização manual**: o PurgeX não baixa nem executa atualizações sozinho.
- **Distribuição privada**: os pacotes são gerados e assinados localmente pelo mantenedor.
- **Transparência**: histórico de alterações e relatório ajudam a entender o que foi feito no PC.

> ⚠️ O PurgeX solicita privilégios de administrador porque algumas leituras e reparos do Windows precisam disso. Use apenas pacotes de fonte confiável.

## 📦 Instalação

Este repositório contém o **código-fonte** do PURGEX. A distribuição pública de binários não é automática.

Para gerar um pacote local:

```bat
publicar-para-mim.bat
```

O pacote é gerado em `..\PurgeX-para-mim\PurgeX-v<versão>\`, com executável, scripts de instalação e `SHA256.txt`.

Para instalar o pacote gerado:

```bat
instalar.bat
```

## 🛠️ Desenvolvimento

### Requisitos

- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- Driver [PawnIO](https://github.com/namazso/PawnIO) para leituras completas de CPU: `winget install namazso.PawnIO`

### Rodar localmente

```bat
dotnet run
```

### Testes

```bat
dotnet run --project PurgeX.Tests\PurgeX.Tests.csproj -c Release
```

Suíte UIA oficial (ambiente interativo/admin):

```bat
testar-uia.bat
```

## 🧱 Tecnologias

- **C# / .NET 8 / WPF** — interface desktop nativa para Windows.
- **LibreHardwareMonitorLib** — leitura de sensores de hardware.
- **WMI / APIs do Windows** — inventário e informações do sistema.
- **TraceEvent (ETW)** — medição de FPS sem injetar no jogo.
- **Vortice.Windows / Direct3D** — renderização para stress/benchmarks GPU.

## 🤝 Contribuições

Este projeto não aceita pull requests no fluxo principal. Você pode fazer fork e adaptar para seu uso, respeitando a licença [MIT](LICENSE) e mantendo os avisos de copyright.

## 📄 Licença

MIT — veja [LICENSE](LICENSE).
