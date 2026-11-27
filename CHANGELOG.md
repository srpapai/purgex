# Histórico de versões

Todas as mudanças antigas ficam aqui. A versão atual está no topo.

## Novidades da v0.75.0

- Recorte arredondado real (`RoundedClip`) em cartões, botões, chips, menu e listas; `ClipToBounds` sozinho não arredonda no WPF.
- `FocusVisualStyle` desativado também em `CheckBox`, `TextBox`, `PasswordBox`, `ComboBox`, `ListBox`, `ListBoxItem`, `ListNavItem`, `PlainItem` e `ListNavItem`.
- Nenhum controle, ID, gate ou ação removido. Build com 0 avisos/0 erros e 130 testes.

## Novidades da v0.74.0

- Correção visual: `NavItem`, `Chip`, `PrimaryButton`, `OutlineButton`, `RailQuick`, `CaptionButton`, `IndicatorButton`, `SectionExpander`, `CardBorder` e `NavGroup` deixam de desenhar retângulo de foco quadrado dentro de cantos arredondados.
- Cantos internos ajustados para acompanhar o arredondamento externo; `ClipToBounds` impede fundo/filhos de cobrirem cantos.
- Nada muda em controles, IDs, tranca ou ações. Build com 0 avisos/0 erros e 130 testes de lógica.

## Novidades da v0.73.0

- Modo claro removido: o app agora tem apenas o tema escuro e não oferece mais botão para alternar tema. A logo permanece a escura em toda a sessão.
- A configuração antiga `LightTheme` deixou de ser lida; `settings.json` existente continua válido e nenhum valor novo é gravado.
- Tranca preservada: 48 gates, `TrialDays = 0`, titular `Srpapai` e 33 verificações UIAutomation. Build com 0 avisos/0 erros e 130 testes de lógica.
- Pacote assinado localmente com `CN=Srpapai`, `sem-update.txt` e `SHA256.txt` conferido.

## Novidades da v0.72.0

- Correção visual: o item ativo do menu e a barra lateral de atalhos deixaram de usar branco sólido e passaram a usar vidro translúcido gerenciado pelo tema, nos modos escuro e claro. Nenhum controle, ID ou ação mudou.
- Validação: build com 0 avisos/0 erros, 130 testes de lógica, 33 verificações UIAutomation nas 22 páginas incluindo o menu expandido, e varredura de pixels sem região branca grande em nenhuma tela.
- Tranca preservada: mesmos 48 gates, `TrialDays = 0`, titular `Srpapai` e 33 verificações UIA; nenhum gate, registry, `settings.json` ou telemetria novo. Pacote assinado localmente com `CN=Srpapai`, `sem-update.txt` e `SHA256.txt`.

## Novidades da v0.71.0

- Tema **glassmorphism** nos dois modos: fundo com gradiente e luz vermelha difusa, superfícies translúcidas com borda clara e cantos arredondados, acento vermelho unificado (`red-500`/`red-600`) no escuro e no claro.
- Menu lateral em vidro fosco, com item ativo em branco sólido e texto/ícone vermelho, e barra estreita branca na borda direita com atalhos para recolher o menu, alternar tema e copiar o relatório de suporte sanitizado.
- Gráfico da Visão geral passa a usar o vermelho do tema na área e na linha de CPU, mantendo a leitura em cinza para GPU.
- Controle reutilizável `GlassySidebar` (com modelos e conversores) adicionado ao fonte; não é instanciado na janela principal e não cria gates, IDs removidos, registry, `settings.json` ou telemetria.
- Validação: build com 0 avisos/0 erros, 130 testes de lógica, 33 verificações UIAutomation no build Release e no executável publicado (21 páginas, filtros, menu, modo avançado), e pacote assinado localmente com `CN=Srpapai`, `sem-update.txt` e `SHA256.txt` conferido.
- Loja: ciclo Pix em sandbox repetido após a rotação do `PAGBANK_TOKEN` — webhook assinado aceito, chave emitida e pedido `EMAIL_SENT`; detalhes da limitação de e-mail do sandbox em `docs\ARQUITETURA-LICENCIAS.md`.
- Painel web: inscrição TOTP concluída e `MFA_REQUIRED=true` ativado em produção; sessão conferida em `aal2` com fator verificado e `painel-dados` respondendo `200`.

## Novidades da v0.70.0

- Painel web: o filtro **TODO** do gráfico passou a funcionar (o valor `0` era trocado por 30), erros de 2FA e de saída aparecem em área visível, recargas simultâneas foram evitadas, e “Quem comprou” ganhou filtros rápidos por situação e ordenação por coluna. “Expiram em 7 dias” agora lista as primeiras licenças, e os rótulos do gráfico e das ativações dizem exatamente o dado mostrado. Nenhuma rota, chamada à API ou segredo mudou.
- Loja: falha ao carregar o Turnstile ou os planos agora mostra mensagem com nova tentativa; a consulta de status avisa após falhas de conexão e o erro ao guardar o `requestId` é informado. O comportamento com tudo funcionando continua o mesmo.
- Documentação: README e `docs\ARQUITETURA-LICENCIAS.md` passam a refletir 130 testes, publicação 100% local, 6 Edge Functions, MFA opt-in, Turnstile ligado e rate limit no Durable Object; `supabase\README.md` ganha rotação de token PagBank e rotina de `EMAIL_FAILED`. Exemplo de `wrangler.toml` alinhado ao `new_sqlite_classes`.
- Endurecimento do servidor: limites de tamanho nos campos de `/v1/validate`, allowlist de `action` em `/v1/loja`, timeout de 5 s no `siteverify` do Turnstile e validação de UUID no `reference` de `status`. Nenhuma resposta de sucesso mudou.
- Modernização visual segura: paleta com mais profundidade (`Bg`, `Panel`, `Card`, linhas e textos), cantos levemente mais fechados em cartões, botões e chips e contraste ajustado no texto discreto.
- Dashboard: profundidade dos cartões pela paleta e pelas bordas (sem `DropShadowEffect`, que custaria renderização no gráfico e deixaria halo no tema claro); subtítulos curtos com elipse e textos dinâmicos quebrando linha. Nenhum controle, `x:Name`, `Tag` ou `AutomationId` novo.
- Segunda passada: eventos do dashboard passam a mostrar `dd/MM` após a meia-noite, a recomendação é calculada uma vez por ciclo e leituras indisponíveis de saúde aparecem como “não foi possível consultar” em vez de sumir.
- Ativação com Enter no campo da chave e nome acessível no botão de detalhes do dashboard. Helpers locais gravam tokens de Supabase/Cloudflare mesmo sem o arquivo da loja; `implantar-loja.ps1` termina com falha se algum endpoint não responder.
- Webhook PagBank: respostas 204 sem corpo do PostgREST não viram mais 500 depois da emissão da chave, o que podia provocar reenvio e emissão duplicada.
- Mantém tudo o que chegou na v0.69.0: loja `/loja/`, Pix via PagBank, emissão por e-mail e o polimento do lote A.
- **Sem mudança na tranca:** mesmos 48 gates, `TrialDays = 0`, 33 verificações UIAutomation e privacidade/telemetria em Otimização.
- Visual do app alinhado ao painel web: paleta com mais profundidade (`#08090B` / `#14171C`), títulos em branco com selo `PURGEX` em vermelho, botão principal em tom escuro de contraste alto, cantos de 16 px e cores semânticas compartilhadas (azul/âmbar/verde) nos tiles dos indicadores e nos alertas.
- Página Sistema reorganizada: categorias em cartão com seleção discreta, cabeçalho com descrição de cada categoria e detalhes agrupados em cartões em vez de linhas soltas. IDs e eventos preservados.
- Catálogo “Instalar apps” ganha 10 programas gratuitos verificados no winget (Firefox, Thunderbird, LibreOffice, SumatraPDF, GIMP, Audacity, KeePassXC, Bitwarden, VS Code e Notepad++). Os mais pesados começam sem seleção.
- Janela de alerta/confirmação agora usa ícone em tile com cores semânticas: vermelho para risco, âmbar para aviso, azul para informação e verde para sucesso — sem trocar a identidade preto + `#FF5544`.
- Visão geral do painel ampliada com taxa de ativação, atividade em barras (7/30 dias ou 12 meses), máquinas sem uso há 7 dias, expirações próximas e atalhos para emitir/ver ativos. Tudo calculado no navegador, sem nova API.
- Acessibilidade do painel ajustada: fundo do botão principal levemente escurecido para contraste 4,5:1 e marcação de `main` única entre login e painel (Lighthouse 1,0 em acessibilidade).
- Diagnóstico ganha tile informativo, cabeçalho de colunas alinhado às linhas e o mesmo espaçamento dos cartões do painel; Discos passa a usar tile na identificação do disco e selo verde/âmbar no estado (antes era branco/preto).
- Terceira passada visual: “Instalar apps” com tile por app e selo verde de INSTALADO; “Inicialização” com tile no cabeçalho e estado ATIVADO/ARQUIVO AUSENTE em verde/âmbar; botões de contorno agora têm hover suave em vez de preenchimento vermelho. Nenhum `x:Name`, `Tag`, `AutomationId`, gate ou gravador de estado foi tocado.
- Quarta passada visual: Otimização e Overlay com tile de cabeçalho; Reparo com tile de cabeçalho, categoria em chip e título do detalhe em branco com traço vermelho. Privacidade/telemetria, registry e `TweakBackup` permanecem exatamente como antes.
- Worker: o limite de 64 KB do corpo JSON passa a ser medido em bytes com `TextEncoder`, não em caracteres — acentos e emoji não escapam por contagem errada. Rotas, segredos e respostas continuam iguais.
- Todos os alertas e confirmações do app saem do `MessageBox` do Windows e passam a usar uma janela única com o tema do PURGEX (mesmo texto, mesmos botões e mesmo retorno). Nenhuma confirmação foi removida.
- Painel web e loja `/loja/` redesenhados: barra superior, hierarquia visual mais clara, cartões com profundidade, planos em destaque, resumo lateral e dúvidas frequentes. Rotas, IDs, chamadas à API e segredos continuam exatamente os mesmos.
- Worker: limite de requisições agora usa um Durable Object por chave (`RATE_LIMITER`/`RateLimiter`), com contagem atômica da janela; KV distribuído e `Map` por isolado continuam como fallback. Migration `v1` declarada no `wrangler.toml`.
- Painel web: inscrição TOTP **opt-in** com QR Code, desafio de 6 dígitos no login e botão **2FA** no topo. `emitir-chave`, `painel-dados` e `administrar` só exigem `aal2` quando `MFA_REQUIRED=true`, deixado desligado por padrão para não trancar o vendedor.
- Login do painel: bloco de marca com o logo oficial, selo `PURGEXZERO` e legenda “Área do vendedor”, com brilho vermelho discreto e marca d'água do logo no painel lateral.
- Loja: Turnstile **opt-in** — chave pública em `loja/config.js`, segredo `TURNSTILE_SECRET` somente no Worker; com os dois presentes, `action === 'criar'` é validada no `siteverify` e falha fechada com `challenge_failed`. Corrigido o botão **GERAR COBRANÇA PIX**, que nascia desabilitado e nunca era habilitado após carregar os planos.
- SEO: `robots.txt` passa a desindexar `/v1/` e passa a referenciar `sitemap.xml`, que aponta somente para `/loja/`.
- Loja: `/loja/?ref=<uuid>` reabre o acompanhamento do pedido em outro dispositivo ou depois de fechar a aba; o botão **COPIAR LINK DE ACOMPANHAMENTO** guarda esse endereço. `action === 'status'` agora também devolve `qrText`/`qrPngUrl`, e o status é consultado imediatamente ao abrir o link. Referência inválida retorna `not_found` em vez de prender a página.
- Painel: botões **EXPORTAR CSV** em “Quem comprou”, “Quem está ativo” e “Últimas aberturas”. Saem exatamente as linhas filtradas, com BOM UTF-8, `;` como separador e proteção contra fórmula no Excel. Nenhuma API nova: tudo é feito no navegador.
- App: tooltips explicativos em ações com risco (limpar selecionados, esvaziar lixeira, reiniciar Explorer, remover pontos de restauração, restaurar/limpar histórico e desfazer última ação). Sem controle, `x:Name`, `Tag`, `AutomationId`, gate ou gravador de estado novo.
- App: passada de acessibilidade com `AutomationProperties.Name` nos 9 controles focáveis que ainda não tinham nome — buscas de jogo/sensor, chave de API, argumentos extras e os cinco sliders de iluminação/energia. Leitor de tela agora anuncia a função e a unidade; nenhum ID, gate ou evento mudou.
- App: guia de primeiros passos em três avisos curtos (licença já verificada, atualização opcional e limpeza segura). Só aparece na abertura normal de uma instalação nova; `--page=`, `--screenshot=` e `--profile` são ignorados. Não grava `settings.json`, registry, `TweakBackup` nem arquivo próprio — o estado vive só na memória do processo.
- App: botão na barra de título **Copiar relatório de suporte sanitizado**. Junta versão, Windows, página atual e último resultado em memória e copia para a área de transferência; nada é enviado nem arquivo é gravado. O formatador remove nome da máquina, caminhos de perfil, IDs `PX-...`, UUIDs, URLs e quadros de stack trace, e limita o texto a 160 caracteres.
- Webhook PagBank: corrigido o parse do payload — o corpo já era lido como texto para conferir a assinatura e `req.json()` falhava por corpo consumido, devolvendo 400 e impedindo a emissão. Agora usa `JSON.parse(raw)`; a função foi republicada.
- Validação Pix em sandbox: planos `990 / 1990 / 3990`, cobrança criada com QR Code, webhook assinado `PAID` aceito e chave emitida com hash salvo. O pedido ficou `EMAIL_FAILED` porque a chave da API do Resend no arquivo local está inválida (`validation_error`); a publicação segue suspensa até a entrega por e-mail funcionar.
- App: “Limpar selecionados”, “Esvaziar lixeira” e “Remover pontos de restauração” agora mostram o espaço livre real do disco antes e depois da ação. A medição usa `DriveInfo` e o formatador `DriveCard.Fmt`; quando outro processo consome espaço no intervalo, a diferença aparece como “a mais em uso” em vez de virar zero. Nenhum arquivo, registry, `settings.json`, `TweakBackup` ou controle novo.
- App: a linha do tempo da Visão geral passou a incluir os avisos de hardware já persistidos no `settings.json`, com deduplicação entre o aviso ao vivo e o registro salvo. Continua no mesmo `DashEvents`, sem XAML, `x:Name`, `Tag`, `AutomationId`, gate ou gravação nova.
- Nenhuma mudança mexeu na tranca: 48 gates, `TrialDays = 0`, IDs, registry e privacidade permanecem intactos; tooltips, nomes acessíveis, guia e relatório são apenas texto na tela/área de transferência.
- **Validação até aqui:** build 0 avisos/0 erros, 130 testes de lógica (4 novos de sanitização), 33 verificações UIAutomation oficiais e sonda própria do botão de suporte. A auditoria final com assinatura entra na publicação.

## Novidades da v0.69.0

- Loja pública em `/loja/` com planos de **30/90/365 dias**, cobrança Pix via PagBank (sandbox primeiro) e entrega automática da chave por e-mail.
- Novas Edge Functions `loja-api` e `webhook-pagbank` + tabela `store_orders` com RLS. O webhook confere `x-authenticity-token` e o valor pago antes de emitir.
- O Worker passa a ter `/v1/loja` com limite próprio, separado das aberturas do app. Nenhuma credencial entra no Worker, no painel ou no repositório.
- Link discreto **Pague com Pix** na tela de ativação: sem novo `x:Name`, `Tag`, `AutomationId` ou gate; a tranca continua a mesma.
- Polimento do dashboard e da loja: resumo de benchmark tolera registros antigos, contraste do texto discreto no tema escuro, resumo de sensores ignora `NaN`/`Infinity`, rótulos do gráfico sempre em minutos e variação só com duas amostras.
- Loja: erro ao carregar planos aparece no cartão certo e desabilita o pagamento; campos obrigatórios validados no navegador; `requestId` só é reaproveitado para a mesma máquina.
- Stress test: dica “0 = sem limite” visível e anti-aliasing “Desligado” em português.
- **Validação até aqui:** build sem avisos, 126 testes de lógica, 33 verificações UIAutomation e sondas próprias. A auditoria final com assinatura entra na publicação.

## Novidades da v0.68.0

- Correção de segurança na validação online: resposta `429`/`5xx`, JSON inválido ou recusa do servidor passam a bloquear o app. Antes, qualquer falha não-2xx era tratada como offline e podia liberar a graça.
- Ativação também falha fechada quando o servidor está configurado e não responde ou responde com erro; a chave local deixa de ser salva nesses casos.
- O ticket offline agora respeita também a validade da chave (`e`), além da graça (`g`) e do relógio monotônico.
- Regras puras novas e testadas: `TicketExpired` e `ServerFailureReason`; mensagens para `server_unavailable` e `offline_unreachable`.
- **Validação:** build sem avisos, testes de lógica, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.67.0

- `emitir-chaves.ps1` + `emitir-chaves.bat`: painel local do vendedor para emissão de chaves, com auto-teste que confere a assinatura contra a chave pública do app.
- `LicenseService.cs`: validação online opcional via `license-service.txt`; ticket offline assinado e limite de graça de 7 dias.
- `LicenseRules`: gerência da maior hora entre relógio local, arquivo monotonic e servidor, motivos de recusa e regra de contagem de uso a cada 15 minutos.
- `supabase\` e `cloudflare-worker\`: infraestrutura pronta para implantar (tabelas/RLS, Edge Functions e painel web de login no visual do PURGEX). Nada é implantado automaticamente.
- `docs\ARQUITETURA-LICENCIAS.md`: desenho da arquitetura e decisões adotadas.
- **Validação**: build sem avisos, 123 testes, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.66.0

- Relógio monotônico da licença em `license-clock.txt`: a data efetiva é sempre a maior entre a hora real e a última vista.
- Aviso de dias restantes na lateral e na mensagem de ativação; chaves perpétuas continuam sem prazo.
- Regras puras em `LicenseRules.cs`, com 7 testes novos.
- **Validação**: build sem avisos, 117 testes, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.65.0

- Cabeçalho padronizado nas páginas: selo `PURGEX` (`BrandTag`) acima do título em título-case.
- Títulos em caixa alta convertidos: Limpeza, Corrigir erros, Inicialização, Instalar apps, Portas COM, Drivers seriais e Overlay.
- Fundo das prévias 3D do Bench e seleção de texto passam a usar `DynamicResource`; overlay permanece sempre escuro.
- IDs, gates, automação e preferências preservados.
- **Validação**: build sem avisos, 110 testes, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.64.0

- **Navegação reorganizada**: Sistema, Jogos, Desempenho, Manutenção, Limpeza e Hardware, com Gargalo em Jogos e Drivers em Hardware.
- Fim da categoria genérica “Ferramentas”; rótulos, IDs, gates e verificações oficiais preservados.
- Subcategorias visuais em Sistema, Manutenção e Hardware usando `NavSubHeader`, sem novos botões nem outro nível de clique.
- Rótulo `Memory` do LibreHardwareMonitor traduzido para *Memória* na grade de sensores.
- Botão duplicado `VERIFICAR ATUALIZAÇÃO` removido do rodapé; verificação permanece na página Atualizações.
- **Validação**: build sem avisos, 110 testes, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.63.0

- **Enquadramento da janela de ativação**: conteúdo rolável e botões SAIR/ATIVAR fixos na linha inferior, dentro do cartão.
- Mesmo padrão de layout revisado nas demais janelas secundárias; nenhuma mudança de gating, registry ou preferências.
- **Validação**: build sem avisos, 110 testes, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.62.0

- **Startup mais rápido**: WMI e GPU em paralelo; LHM dividido entre grupo inicial (CPU/GPU/placa-mãe) e grupo tardio (memória/discos/rede/controladores), sem bloquear a janela. Hardware pronto caiu de ~3,6 s para ~1,8 s.
- **Confirmação do modo avançado com o tema do app**, com botões Sim/Cancelar nomeados e os mesmos 48 gates.
- **Setas de menu corrigidas** nos guias de OC e na dica do OpenRGB; varredura de 22 páginas sem controles sem nome, sem estouro horizontal e sem textos de interface em inglês.
- **Validação**: build sem avisos, 110 testes, 33 verificações UIAutomation, 22 páginas de layout/texto e 7 checagens do diálogo, com assinatura válida no pacote e no instalado.

## Novidades da v0.61.0

- **Gráfico com resumo**: mínimo, média e máximo do período, ao lado da quantidade de amostras, calculados das amostras já em memória.
- **Indicadores com tom de estado**: alerta em vermelho (RAM/disco/atualização), normal em branco e sem leitura em cinza; mesmos limites do próximo passo.
- **Selo “otimizado”** no cartão iniciante depois do preset, mantidos “primeira vez”, “1 clique” e “acesso liberado”.
- Regras puras em `CoreLogic` com testes; nenhuma escrita em registry, `settings.json` ou `TweakBackup`.
- **Validação**: build sem avisos, 110 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440 e auditoria com assinatura válida.

## Novidades da v0.60.0

- **Próximo passo contextual**: a recomendação do cartão iniciante prioriza RAM livre, espaço em C:, hardware e benchmark, em vez de considerar só hardware e benchmark.
- Regra pura em `CoreLogic.BeginnerNextStep`, com teste de prioridades e limites; nenhuma escrita em registry, `settings.json` ou `TweakBackup`.
- **Validação**: build sem avisos, 107 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440 e auditoria com assinatura válida.

## Novidades da v0.59.0

- **Acessibilidade em todo o app**: varredura UIA das 19 páginas; 61 controles interativos sem nome receberam `AutomationProperties.Name` e a varredura agora fecha em zero (exceto partes do template do Slider, sem nome de propósito).
- Inclui itens de listas, botões de cores, campos de busca, combos e campos numéricos — sem tocar em IDs, Tags, gates, registry ou configuração. Partes internas do template do Slider ficam de fora.
- **Validação**: build sem avisos, 106 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, varredura UIA zerada, sonda com 27 checagens e auditoria com assinatura válida.

## Novidades da v0.58.2

- **Busca de Otimização nomeada na UIA** para leitores de tela, sem alterar IDs, Tags, chips ou gates.
- **Plural do contador de filtro** corrigido (“1 resultado” / “N resultados” / “0 resultados · limpe a busca”), com testes atualizados.
- **Validação**: build sem avisos, 106 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, sonda com 27 checagens e auditoria com assinatura válida.

## Novidades da v0.58.1

- **Plural do aviso de hardware** corrigido no cartão iniciante, com regra pura e teste unitário.
- **Nomes UIA nos três indicadores clicáveis** para leitores de tela, sem alterar IDs, Tags ou gates.
- **Validação**: build sem avisos, 106 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, sonda com 25 checagens e auditoria com assinatura válida.

## Novidades da v0.58.0

- **Atraso ao recolher o menu**: 500 ms de tolerância no hover, com cancelamento se o mouse retornar; a preferência salva continua mudando só pelo botão ▤.
- **Dashboard por modo**: o cartão do iniciante fica sozinho; gráfico, benchmark, componentes, anéis, eventos e saúde só aparecem no modo avançado.
- **Indicadores clicáveis**: memória → Limpeza, discos → Discos, versão → Atualizações, com realce vermelho no hover e sem gravação de configuração.
- **Validação**: build sem avisos, 105 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, sonda com 22 checagens e auditoria com assinatura válida.

## Novidades da v0.57.0

- **Modo iniciante e cartão inicial**: primeira instalação abre no modo iniciante com ajustes seguros em um clique, indicadores de memória/discos/atualização e próxima recomendação; o modo avançado preserva as preferências e os 48 gates.
- **`Alt+←`/`Alt+→`**, **atualização por pacote local**, **exportação de ajustes em HTML/JSON**, **prévia da reversão com `R`**, **guia/histórico separados**, **backup do certificado** e **abertura sem gravação de `settings.json`**.
- **Validação**: build sem avisos, 105 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, auditoria 78/78 com assinatura válida.

## Novidades da v0.56.0

- **Checkboxes nomeados**: os ajustes das três listas agora expõem `AutomationProperties.Name` com o título e `AutomationId` com o ID do ajuste. Leitores de tela e ferramentas de automação identificam cada controle sem depender da raw view.
- **`Ctrl+F` global**: funciona em qualquer página; abre **Otimização** se necessário e já deixa o campo de busca focado e selecionado. Continua sendo só visual — nenhum ajuste, registry ou `TweakBackup` é tocado.
- **Estado “0 resultados”**: quando filtro/chips não encontram nada, o contador fica vermelho e marca `Tag=Empty` para a automação. O texto do contador passou para `CoreLogic.TweakFilterStatusText`, puro e testado.
- **Rotação do log confirmada**: `erros.log` já era limitado a 1 MB com 3 backups (`Retention`/`ErrorLog`); agora isso também é verificado na auditoria, para não regredir.
- **Validação**: build sem avisos, 95 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.55.0

- **Executável assinado**: `publicar-para-mim.bat` agora chama `assinar-para-mim.ps1` e assina o `PurgeX.exe` com certificado local **CN=Srpapai** (RSA-2048/SHA-256). O certificado é criado uma vez no `Cert:\CurrentUser\My` e confiado só neste PC (`Root` + `TrustedPublisher`).
- **Ainda 100% local**: não há internet, upload ou timestamp — a assinatura vale até o vencimento do certificado (5 anos). O `SHA256.txt` é gerado **depois** da assinatura, então o hash sempre confere com o arquivo instalado.
- **Sem mudança funcional**: ajustes, filtro, gates, IDs, privacidade, licença e testes continuam iguais aos da v0.54.0.
- **Validação**: build sem avisos, 94 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.54.0

- **Busca realmente sem acento**: `TweakMatchesSearch` agora normaliza as duas pontas (NFD, sem marcas diacríticas e sem caixa). Procurar `Alternancia` encontra *Sem aviso de Teclas de Alternância*; procurar `GRAVACAO` encontra `gravação`. Vale para nome, descrição, efeito, status e ID — e continua sem ler registry ou `TweakBackup`.
- **Regra pura e testada**: a dobra está em `CoreLogic`, com testes nos dois sentidos (com e sem acento) e contra falso positivo. Nenhum `x:Name`, `Tag`, `AutomationId`, gate ou ajuste de privacidade foi alterado.
- **Validação**: build sem avisos, 94 testes de lógica, 33 verificações UIAutomation no build e no instalado (uma delas busca `sem relatorio` sem acento), 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.53.0

- **Testes oficiais ampliados**: `testar-uia.ps1` passa de 28 para **33 verificações** e agora cobre o filtro rápido (campo/chips, busca por ID de *ToggleKeys* e do relatório de erro, botão **LIMPAR**) na própria suíte UIAutomation.
- **Sem efeito colateral**: as novas verificações apenas filtram a lista e contam os controles na raw view; não aplicam ajustes, não escrevem registry e não alteram `TweakBackup`. A checagem do modo avançado também ficou mais estável.
- **Validação**: build sem avisos, 93 testes de lógica, 33 verificações UIAutomation no build e no instalado, 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.52.0

- **Dois ajustes novos em *Ajustes de sistema e segurança***: *Sem aviso de Teclas de Alternância* (desliga o aviso sonoro ao apertar Num Lock várias vezes, HKCU) e *Sem relatório de erro do Windows* (desliga o Windows Error Reporting pelas chaves de produto e de política em HKLM). Como sempre, cada um lê o estado atual, guarda o valor original e volta ao clicar de novo.
- **Mesmo padrão seguro**: catálogo puro em `CoreLogic`, barreira contra Defender/UAC/Device Guard/BitLocker/boot/Windows Update e chaves de backup únicas. Nada é escrito em `Papai.bat` (somente leitura) e os cinco ajustes de privacidade seguem intactos.
- **Validação**: build sem avisos, 93 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.51.0

- **Filtro rápido em Otimização**: campo de busca por nome, descrição, efeito, status ou ID + chips **TODOS / JOGOS / SISTEMA / PRIVACIDADE / PROGRAMAS**. A lista filtrada já abre no primeiro resultado (Enter também leva até ele), então você não precisa rolar para achar um ajuste.
- **Só visual**: o filtro esconde linhas e cartões vazios; não lê registry, não mexe em `TweakBackup`, não altera valores e mantém todos os `x:Name`, `Tag` e `AutomationId` das listas e dos 5 ajustes de privacidade.
- **Validação**: build sem avisos, 91 testes de lógica (incluindo a regra pura do filtro), 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.50.0

- **Dois ajustes de entrada em *Ajustes de sistema e segurança***: *Mouse sem aceleração* (movimento 1:1, sem "Aumentar precisão do ponteiro") e *Sem aviso de Teclas de Aderência* (evita o popup do Shift várias vezes sobre o jogo). Ambos em HKCU, com leitura do estado atual, backup e reversão.
- **Menu que abre ao passar o mouse**: com a sidebar recolhida, basta parar o cursor sobre ela para a lista com os nomes aparecer; ao tirar o mouse, ela volta ao estado salvo. A expansão por hover nunca grava `settings.json` — só o botão ▤ fixa a preferência.
- **Voltar/avanzar entre páginas**: os botões laterais do mouse (XButton1/XButton2) e as setas ‹ › na barra de título navegam pelo histórico. Depois de voltar, é possível avançar para a página seguinte; abrir uma página nova descarta apenas o futuro daquele ponto.
- **Validação**: build sem avisos, 89 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440, além de sonda real de mouse para hover e histórico.

## Novidades da v0.49.0

- **Três ajustes novos em *Ajustes de sistema e segurança***: desativa o Game DVR (gravação em segundo plano), impede o overlay do Game Bar no Win+G e prioriza jogos no agendador multimídia do Windows (CPU/GPU/disco). Como sempre, cada um lê o estado atual, guarda o valor original e volta ao clicar de novo.
- **Conceitos adaptados, não copiados**: as ideias vêm do `Papai.bat` (somente leitura), mas o catálogo continua puro em `CoreLogic`, com a barreira contra Defender/UAC/Device Guard/BitLocker/boot/Windows Update e barreira extra contra alvos de registry repetidos.
- **Validação**: build sem avisos, 88 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.48.0

- **Menos rolagem em Otimização**: as listas de ajustes (Jogos, Sistema e os 5 de Privacidade) agora usam colunas automáticas — 1 em janela estreita, 2 no notebook, 3 em ultrawide. O botão **COMPACTO** esconde descrição/efeito/status e sobe para até 4 colunas; a preferência fica em `settings.json`.
- **Conteúdo enquadrado**: o botão **▣** na barra de título centraliza as páginas numa largura confortável em telas largas ou maximizadas (padrão: ligado). É só apresentação: nenhum ajuste, gate, ID ou backup é alterado.
- **Validação**: build sem avisos, 86 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e em 3440×1440.

## Novidades da v0.47.0

- **Mais ajustes em Otimização, sem mudar o layout**: 17 opções novas entraram em *Ajustes de sistema e segurança* (teclado rápido, transparência, animações, Copilot/Widgets/Chat, busca só neste PC, desligamento, prioridade da janela ativa, limite de rede para mídia e tela cheia exclusiva). Cada uma lê o estado atual, guarda o valor original na primeira alteração e volta ao clicar de novo. Os cinco ajustes de privacidade, os presets e os controles da página continuam nos mesmos lugares.
- **Catálogo testável e com barreira**: as definições ficam em `CoreLogic` e são validadas por testes (IDs únicos, tipos de valor, chaves de backup e alvos permitidos). Nenhum ajuste novo escreve em Defender, UAC, Device Guard, BitLocker, boot ou Windows Update.
- **Atalho em Drivers**: *CORRIGIR DISPOSITIVOS* abre *Corrigir erros* já filtrado em Dispositivos. As 15 ferramentas, a confirmação por Enter e a reversão com `R` continuam na aba própria; nada é executado direto de Drivers.
- **Validação**: build sem avisos, 84 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI também em 3440×1440.

## Novidades da v0.46.0

- **Log de sfc/DISM sem perder a leitura**: teste controlado mostrou que, ao rolar para o meio do log, a truncagem antiga deslocava o texto à vista (100 linhas novas mudavam o trecho exibido em 300 linhas). Agora linhas antigas só são descartadas quando o leitor está no fim; a saída é finita, então não há crescimento ilimitado.
- **Validação do comportamento**: harness temporário com quatro casos (fim, topo, meio e streaming com comando inofensivo) passou; a regra foi para `CoreLogic` com 4 testes novos, sem tocar em IDs, gates ou privilégios.
- **Validação**: build sem avisos, 75 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI também em 3440×1440.

## Novidades da v0.45.0

- **Otimização abre mais rápido**: as quatro consultas DISM dos recursos opcionais passam a rodar em paralelo e com cache de 15 s; a leitura individual continua como fallback e a escrita invalida o cache. A página pronta caiu de ~4,7 s para ~2,4 s no mesmo equipamento.
- **Auditoria de carga**: confirmado que `LoadPageData` carrega só a aba ativa, que ETW/NVML/bitmap são adiados e que os timers de 10 s têm gates. Nada disso foi alterado.
- **Validação**: build sem avisos, 71 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI também em 3440×1440.

## Novidades da v0.44.0

- **Ultrawide provado em 3440×1440**: o conteúdo renderiza centralizado na área útil e respeita o teto de 1600 px, com sidebar recolhida (76 px) ou aberta (256 px). Na janela padrão de 1320 px nada mudou.
- **Teste de layout reproduzível**: `--window=3440x1440` (somente com `--screenshot=`) e `-Window 3440x1440` em `testar-ui.ps1`; as 19 páginas agora são renderizadas e conferidas no tamanho pedido.
- **Validação**: build sem avisos, 66 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI também em ultrawide.

## Novidades da v0.43.0

- **Leitura em ultrawide**: o conteúdo passa a ter teto de 1600 px e fica centralizado. Em monitor largo as linhas não se estendem sem fim; na janela padrão de 1320 px nada muda.
- **Log da manutenção sem interrupção**: `sfc`/`DISM` acompanham o fim do log automaticamente, mas param de rolar se você subir para ler linhas anteriores.
- **Testes**: build sem avisos, 62 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.42.0

- **Layout que cabe na tela**: a janela inicial de 1320×840 passa a ser limitada à área útil do monitor e centralizada nela. Em notebooks 1366×768 a barra de título e a base da página não ficam mais cortadas; em telas grandes o tamanho original é mantido.
- **Testes**: build sem avisos, 62 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.41.0

- **Publicação 100% local**: removido o workflow de GitHub Actions que criava e atualizava releases automaticamente a cada push. O repositório agora não faz upload, não publica release e não dispara build na nuvem; a única forma de gerar o executável é `publicar-para-mim.bat`, na sua máquina.
- **Testes**: build sem avisos, 59 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.40.0

- **Configuração recuperável**: `settings.json` corrompido é separado em `settings.json.invalid.*` (3 mais recentes), avisado na interface e registrado no relatório. Antes o app voltava ao padrão em silêncio, sem aviso e sem guardar o arquivo problemático.
- **Testes**: build sem avisos, 59 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.39.0

- **Launcher sem churn**: alterar o perfil — inclusive digitar argumentos — passa a gravar `settings.json` uma única vez, 400 ms após a última mudança. Fechar o app ainda grava o que ficou pendente.
- **Instaladores de driver sob controle**: a pasta `PurgeX\drivers` mantém o instalador mais recente de cada fabricante e remove os com mais de 30 dias. Um instalador em execução nunca é apagado; a limpeza roda ao abrir PURGEX DRIVER e antes de baixar.
- **Testes**: build sem avisos, 58 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.38.0

- **Histórico com teto**: benchmarks — inclusive a verificação de estabilidade do OC — mantêm 10 registros por teste; o log do Stress fica em 200 linhas e a quarentena de snapshots em 3 arquivos.
- **Cache de FPS enxuto**: entradas vencidas (7 dias) e acima de 2.000 saem ao carregar e ao fim da varredura. Uma varredura inteira agora grava `fps-cache.json` uma única vez, em vez de reescrever o arquivo a cada jogo.
- **Logs limitados**: `erros.log` rotaciona em 1 MB com 3 backups. O relatório continua lendo as entradas recentes no mesmo formato, incluindo os backups.
- **Sessões longas**: `FrameMonitor` poda PIDs sem frames há 5 minutos; os timers de benchmark GPU/RT param mesmo se a medição falhar e também no fechamento do app.
- **Testes**: build sem avisos, 56 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.37.0

- **Corrigir erros mais seguro**: o registro usado pelo `R` é lido com validação; JSON corrompido é separado em `repair-undo.invalid.*` e nunca usado como origem de reversão. Entradas com nome de serviço, identificador de adaptador ou caminho de backup fora do padrão são descartadas e avisadas.
- **Falha parcial sem perda**: uma reversão que não termina remove do registro só o que já voltou, salva o restante e permite nova tentativa sem repetir trabalho. Se o disco não aceitar a gravação, o app avisa e mantém o estado em memória apenas para a sessão atual.
- **Leitura de serviço estrita**: saída inesperada do `sc.exe` não é mais convertida em "manual" por palpite; estados ilegíveis abortam a leitura em vez de gerar uma snapshot errada.
- **Testes**: build sem avisos, 51 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.36.1

- **Pacote sem compressão**: os assemblies deixaram de ser descomprimidos na abertura. O exe local cresce de ~87 MB para ~188 MB em disco, mas o consumo cai de ~333 MB para ~232 MB de memória e a janela abre em ~1,06 s (antes ~1,34 s) no mesmo PC. Nada é enviado para a internet.

## Novidades da v0.36.0

- **Abertura mais rápida**: o bitmap do Benchmark, a sessão ETW do gargalo e a leitura de NVML do OC agora são criados só quando essas páginas abrem; o histórico de alterações saiu do construtor. O construtor caiu de ~717 ms para ~680 ms.
- **Segundo plano mais leve**: o *health check* do dashboard (Event Log, registry e SetupDi) roda só com a aba na tela; os ticks de faixa lateral e gargalo também são condicionados. As definições de tweaks passaram a ser lidas uma vez, não três.
- **Menos escrita em disco**: restaurar a limpeza automática no arranque e checar alertas sem novidade não regravam mais `settings.json` a cada 10 s.
- **Perfil melhor**: `--profile` agora inclui licença/EULA e marca cada coleta de hardware (WMI, LHM, GPU).
- **Testes**: build sem avisos, 42 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.35.0

- **Corrigir erros em mestre/detalhe**: filtros por categoria, busca, contador e painel com descrição, impacto, alvo e estado atual lido antes da confirmação. O log virou Expander e a lista ocupa a altura livre.
- **Overlay melhorado**: prévia dentro da página, posição/escala/opacidade/taxa de atualização aplicadas na hora, presets *Só FPS/Padrão/Tudo* e layout em duas colunas. O timer para quando o OSD é desligado.
- **Layout mais consistente**: cabeçalhos com dica curta, Limpeza em duas colunas, privacidade destacada em Otimização, tooltips/indexador ativos na sidebar e estado vazio quando um filtro não encontra ferramentas.
- **Testes**: build sem avisos, 42 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.34.0

- **Corrigir erros**: nova página com 15 ferramentas de conectividade, dispositivos e reparos do Windows. Cada ação pede
  confirmação (Enter confirma a seleção) e mostra a saída do comando; R desfaz serviços, adaptadores e pastas da última correção.
- **Privacidade e telemetria em Otimização**: os cinco ajustes saíram da Limpeza e agora ficam no card
  *PRIVACIDADE E TELEMETRIA* de **Otimização**, mantendo IDs, backup e restauração.
- **Testes**: `testar-ui.ps1` renderiza 18 páginas; `testar-uia.ps1` faz 27 verificações, incluindo a presença da nova página
  e a ausência do card de privacidade na Limpeza.

## Novidades da v0.33.0

- **Interface modular**: todas as 24 páginas viraram UserControls em `Views/`; `MainWindow.xaml` ficou com moldura, sidebar e navegação.
- **Estado compartilhado**: `PerfRuntime` concentra sensores, benchmarks e travas de "um teste por vez".

## Novidades da v0.32.0

- **Página Diagnóstico**: um painel único responde o que este PC oferece e por quê — administrador, LibreHardwareMonitor,
  PawnIO, temperatura da CPU, NVML, ray tracing (DXR), erros WHEA, Ryzen Master, SDK Corsair, OpenRGB, winget e drivers
  seriais embutidos. Cada item traz o valor lido e o motivo quando algo falta; nada é instalado automaticamente.
- **Coleta fora da interface**: NVML, D3D12, Event Log e a sonda do OpenRGB rodam em segundo plano; o botão
  *VERIFICAR DE NOVO* força uma leitura nova.
- **Navegação**: a nova página entra na sidebar e na barra recolhida pelo mesmo mecanismo das demais, sem lista duplicada.
- **Testes**: `testar-ui.ps1` renderiza 16 páginas; `testar-uia.ps1` faz 25 verificações e espera o diagnóstico carregar
  antes de auditar a geometria das linhas.

## Novidades da v0.31.0

- **Cadeado completa a cobertura**: "Restaurar tudo", desfazer/limpar histórico, presets de desempenho, alterações de
  inicialização e restauração de drivers também passaram a exigir o modo avançado (48 controles no total).
- **Explicação nos botões travados**: um controle bloqueado mostra no tooltip que precisa do cadeado; o tooltip original
  volta quando o modo é ativado.
- **Troca de página mais leve**: a lista de controles travados é descoberta uma vez e reaproveitada; trocar de página não
  percorre mais a árvore visual inteira.
- **UIA**: nova checagem confirma que "Restaurar tudo" começa travado e explica o motivo.

## Novidades da v0.30.0

- **Modo avançado**: um cadeado na barra de título libera, após confirmação, ações com efeito permanente ou alto impacto —
  limpezas irreversíveis, pontos de restauração, drivers, reservas de COM, aplicação de OC, reinício na BIOS, instalações
  e benchmarks. A preferência fica em `settings.json`; um botão que já estava inválido por hardware continua inválido.
- **Diagnóstico de fontes** em Sensores: mostra o estado do LibreHardwareMonitor, PawnIO, NVML, acesso de administrador
  e a leitura atual da CPU, com o motivo quando algo não responde.
- **Teste de interface ampliado**: verifica o painel de fontes, confirma que aplicar OC exige o modo avançado e que o
  cadeado libera a ação. A checagem do título agora reobtém a janela pelo PID e espera a interface responder, eliminando
  falsas falhas durante a coleta pesada da abertura.

## Novidades da v0.29.0

- **Menu lateral recolhível**: o botão no canto superior esquerdo expande/recolhe a navegação. Ao escolher qualquer
  aba da esquerda, o menu recolhe sozinho para uma barra de ícones e a página continua identificada na barra de título.
- **Barra de ícones sem lista duplicada**: os atalhos são gerados a partir dos botões reais da navegação, com tooltips,
  separadores por categoria e o mesmo acento vermelho do item selecionado. O estado fica em `settings.json`.
- **Navegação sem recarregar**: clicar no atalho recolhido apenas espelha o botão original; título, cache de página e
  carregamento de dados continuam no mesmo caminho de antes.
- **Teste de interface ampliado**: `testar-uia.ps1` agora expande o menu, escolhe uma aba, confirma o recolhimento
  automático e navega pela barra recolhida (21 verificações no total).

## Novidades da v0.28.0

- **Histórico persistido**: ajustes, inicialização, ComDB, USB, limpezas, drivers, apps e OC passam a ficar em
  `%AppData%\PurgeX\settings.json`. A página *Atualizações* mostra o que mudou, quando e como voltar.
- **Restaurar tudo**: um único botão devolve ajustes do Windows, programas de inicialização, reservas de COM e drivers
  seriais ao estado anterior. Limpezas, apps instalados e BIOS continuam sendo permanentes — o app diz isso na confirmação.
- **Relatório mais completo**: o HTML/JSON agora inclui histórico de alterações, alertas, análise de overclock e erros
  recentes do aplicativo (além de hardware, sensores e benchmarks). Nenhum número de série entra no arquivo.
- **Alertas locais**: avisos de erros WHEA/reinício do driver e de CPU acima de um limite configurável (padrão 90 °C),
  com no máximo um aviso a cada 10 minutos por tipo. Tudo fica neste PC; sem telemetria.
- **Termos de uso**: na primeira abertura aparece a tela de aceite. O registro fica apenas em `eula.json` e pode ser
  revisado em `Eula.cs` antes da distribuição.
- **Estabilidade**: exceções não tratadas em handlers `async void` agora caem num log local (`erros.log`) em vez de
  desaparecer; `Restaurar originais` não apaga mais backups de itens que falharam.
- **Testes reais de interface**: `testar-uia.ps1` abre o app como administrador, aceita os termos, localiza controles por
  `AutomationId`, clica em *Analisar meu PC*, confere título e geometria das 22 páginas. `testar-ui.ps1` continua como
  smoke test de renderização.

## Novidades da v0.27.0

- **Abertura mais rápida**: a varredura do Event Log, do registro USB/COM e do WHEA não roda mais antes da janela aparecer.
  Esses dados são carregados logo depois, junto com a detecção de hardware.
- **Troca de aba sem recálculo**: consultas caras (disco, energia, startup, apps, USB, drivers e OC) ficam em cache por
  15 s. Alternar entre abas não refaz WMI/SetupDi; os botões *Atualizar* continuam forçando leitura nova.
- **Leitura de sensores mais leve**: o diagnóstico de sensores da CPU passou de 1 vez por segundo para 1 a cada 10 s, e
  as 8 consultas NVML da GPU agora são compartilhadas por tick (dashboard, stress, gargalo e aba GPU usam a mesma leitura).
- **Pacote 56% menor**: o executável único passou de ~188 MB para ~83 MB com compressão, sem custo perceptível na abertura
  (~1,3 s aquecido). ReadyToRun foi testado e descartado por deixar a abertura mais lenta.
- **Identidade única**: o feed padrão aponta para `srpapai/purgex` em vez do repositório antigo. O build local continua
  sem verificação de atualização (`sem-update.txt`).

## Novidades da v0.26.0

- **Analisador de overclock**: o botão *Analisar meu PC*, em PURGEX OC, lê CPU, memória, GPU e erros recentes e mostra
  sugestões com **valor inicial, caminho exato e risco**. Exemplo: ativar EXPO/XMP, começar o Curve Optimizer em -10,
  ajustar GPU NVIDIA no painel ou usar o Adrenalin em placas AMD.
- **Nada é aplicado pelo analisador**: CPU/RAM continua sendo ajustada na BIOS (botão *Reiniciar na BIOS* leva direto
  à UEFI) e a GPU NVIDIA segue usando os controles oficiais do driver. O botão *Copiar passos* exporta o plano.
- **Ryzen Master**: quando instalado, o analisador aponta o caminho no modo avançado dele para PBO/Curve Optimizer,
  explicando que a aplicação é em tempo real e o perfil é reaplicado no login — EXPO/XMP continua na BIOS.
- **Regras de segurança no analisador**: erros WHEA/resets, sensores sem leitura e temperatura alta bloqueiam sugestões
  de aumento até a estabilidade voltar.

## Novidades da v0.25.0

- **Titular definido**: as licenças agora são emitidas em nome de **Srpapai** (`gerar-licenca.ps1`), o aviso de
  copyright e os metadados do app foram atualizados. A chave deste PC foi reemitida com o novo titular.
- **Documentação alinhada ao repositório privado**: `SECURITY.md` e a identidade do integrador de iluminação não
  citam mais o domínio antigo; `assinar.bat` agora também cobre os pacotes locais de `PurgeX-para-mim`.
- **Ajustes de layout**: espaçamento entre os cards de Limpeza normalizado e comentário obsoleto removido.
  Auditoria por UIAutomation: nenhum controle invisível ou estouro horizontal nas páginas reorganizadas.

## Novidades da v0.24.0

- **Limpeza e Otimização separadas por natureza**:
  - A **limpeza automática de memória** saiu de Otimização e passou para o topo de **Limpeza** (o timer agora inicia
    no arranque, e não só quando a página é aberta).
  - **Desempenho visual, serviços em segundo plano, SMB1/Telnet e IE11** saíram de "Ajustes de limpeza" e agora
    aparecem em **Otimização**, nos cards *AJUSTES DE SISTEMA E SEGURANÇA* e *PRIVACIDADE E TELEMETRIA*.
    **Limpeza** ficou só com arquivos, memória, limpezas rápidas e manutenção SFC/DISM.
  - Os presets **não mudaram de comportamento**: *Máximo desempenho* continua sem desativar serviços e
    *Economia de bateria* continua usando `visualfx`.

## Novidades da v0.23.1

- **Caixas de seleção legíveis**: os `ComboBox` da página de Limpeza (intervalo e limiar da limpeza automática)
  e da página de Atualizações agora usam o tema do app — antes o texto ficava invisível numa caixa aparentemente vazia.

## Novidades da v0.23

- **Logo nova** com fundo transparente em `Assets\logo.png`, `logo-dark.png`, `logo-badge.png` e `app.ico`
  (7 tamanhos). Para trocar a imagem depois, rode `aplicar-logo.ps1 -Source "caminho\da\imagem.png"`.
- **PURGEX ZERO**: o `ZERO` da barra de título agora aparece em vermelho.
- **Acento nos controles ativos**: botão primário, contorno dos secundários, seleção da sidebar (barra vermelha),
  abas, chips, toggles, foco dos campos, slider e progresso passaram a usar o vermelho.

## Novidades da v0.22

- **Identidade PURGEX ZERO**: o título da janela passa a mostrar `PURGEX ZERO`; o nome anterior foi removido.
- **Letras em vermelho**: títulos de página, números em destaque e a versão na lateral usam o acento vermelho
  (`#FF5544` no tema escuro, `#C52121` no tema claro). O texto corrido continua branco/cinza.

## Novidades da v0.21

- **Tranca de licença**: o app só abre com uma chave válida. Na primeira execução aparece a tela de ativação com o **ID da máquina**
  (placa-mãe + CPU + disco) e o campo para colar a chave. Sem chave, o programa encerra.
- **Chaves assinadas, sem servidor**: a chave é um payload assinado com RSA-2048/SHA-256. O app tem só a chave **pública**;
  a chave **privada** fica com você. Editar `license.json` ou trocar o ID não funciona.
- **Gerador offline**: `gerar-licenca.ps1 -MachineId PX-... -Name "Nome"` cria a chave; `-Install` instala direto neste PC.
  `-Days 30` gera chave com expiração; sem ele, é perpétua. O ID pode ser lido de `%AppData%\PurgeX\machine-id.txt`.
- **Teste**: `Licensing.TrialDays` em `Licensing.cs` (padrão `0` = travado desde a primeira abertura). Mude para `7` se quiser
  período de avaliação.

> **Segredo:** `licenca-privada.xml` está no `.gitignore` e **nunca** vai no pacote do aplicativo. Se perder essa chave,
> as chaves já entregues deixam de poder ser renovadas; `gerar-chaves.ps1` gera outras, mas invalida todas as anteriores.

## Novidades da v0.20

- **Página ATUALIZAÇÕES**: item fixo no topo da sidebar. Mostra versão instalada, versão publicada, última verificação e
  o resultado em texto claro, com botões *VERIFICAR AGORA* e *ABRIR SITE*.
- **Avisos automáticos**: verificar ao abrir o app, frequência de 6 h / 12 h / 24 h / 7 dias e notificação no canto da tela
  quando sair versão nova (tudo configurável na página). Um ponto "●" aparece na sidebar enquanto houver versão nova.
- **Canal de atualização próprio**: o campo da página (ou `update-feed.txt` ao lado do `.exe`) aponta a consulta para o
  **seu** repositório de releases — útil quem distribui ou vende o app. A escolha feita pelo usuário vence o padrão do build.
  `sem-update.txt` continua desativando a verificação em builds privados.
- Nada é baixado ou executado automaticamente: o app só consulta a API pública e abre o site no navegador quando o usuário pede.

## Novidades da v0.19

- **Teste de regressão de UI**: `testar-ui.bat` abre as páginas principais (`--page=`), deixa o próprio WPF gerar um PNG
  (`--screenshot=`) e falha se alguma tela não renderizar. Não depende da captura de tela do Windows.
- **Instalador e desinstalador**: `instalar.bat` / `desinstalar.bat` copiam o `.exe` para `Program Files`, criam atalhos
  e o registro de desinstalação. Configuração e histórico em `%AppData%\PurgeX` são preservados. A release agora traz
  `PurgeX-instalador.zip`.
- **Verificação de atualização**: botão *VERIFICAR ATUALIZAÇÃO* na lateral consulta a última release do GitHub e avisa
  quando há versão nova; o download continua manual e só no site oficial. A versão exibida na lateral deixou de ser fixa.
- **Assinatura reforçada**: `assinar.bat` agora cobre todos os `.exe` publicados (64/32 bits), aceita certificado na loja
  ou PFX, verifica cada assinatura e `verificar-assinatura.bat` confere qualquer arquivo baixado.

## Novidades da v0.18

**Otimização e limpeza separadas de vez**
- **Otimização em seções colapsáveis**: *MEMÓRIA RAM*, *PROGRAMAS E AJUSTES DO WINDOWS* e *PRESETS*. Cada seção abre/fecha com um clique,
  sem virar uma parede de botões (`SectionExpander` em `Theme.xaml`).
- **PURGEX LIMPEZA** ganhou o grupo próprio na lateral e concentra **todas** as limpezas: arquivos do Windows, limpezas rápidas
  (DNS, área de transferência, Explorer, lixeira, pontos de restauração), manutenção do sistema (SFC/DISM) e ajustes de telemetria/serviços.
- **SFC/DISM com progresso real**: saída linha a linha em tempo real, barra de progresso e tempo decorrido. O log é rolante
  (últimas 300 linhas) e os dois botões ficam travados enquanto um comando roda. Agora há também **CANCELAR**
  (mata o `cmd.exe` e os filhos) e aviso quando o código de saída não é zero.
- **Limpeza automática de memória mais esperta**: só atua quando o uso de RAM passa do limite escolhido (60/70/80/90%, padrão 70%)
  e **nunca** durante jogos em tela cheia, benchmarks, PURGEX BENCH ou testes de estresse. A detecção de tela cheia agora
  varre **todas** as janelas visíveis (não só a que está em primeiro plano) e compara com o monitor de cada uma;
  a limpeza roda em segundo plano para não engasgar a interface.
- **Presets separados**: *Otimizar para jogos* aplica só os ajustes de jogo (sem hibernação nem CompactOS);
  *Máximo desempenho* inclui hibernação e CompactOS; *Economia de bateria* agora inclui animações (`visualfx`) de fato.
- **Confirmação de impacto**: antes de aplicar qualquer preset aparece a lista exata de ajustes, com aviso de reinício e lembrete
  de que tudo pode ser revertido em *Restaurar originais*.
- **Falhas não ficam mais escondidas**: presets, *Restaurar originais*, limpeza automática e limpezas rápidas mostram
  quais ajustes/arquivos falharam (com a mensagem de erro) em vez de sempre dizer "aplicado".
- **`settings.json` salvo de forma atômica**: grava num `.tmp` e troca o arquivo de uma vez, sem risco de perder os backups
  dos ajustes se o app fechar no meio da escrita.
- **Histórico/undo por ação**: presets e ajustes individuais aparecem em *HISTÓRICO DE AÇÕES*; **Desfazer última ação**
  volta só ao estado anterior daquela ação (com o backup original preservado). *Restaurar originais* continua global.
- **Build sem avisos**: os avisos de nulabilidade (`CS8600`, `CS8625`, `CS8621`) e o campo morto de `DiskHealth` foram removidos.
- **Testes automatizados**: `PurgeX.Tests` (26 testes, sem dependências externas) cobre parsing de progresso, regra da RAM,
  detecção de tela cheia, escrita atômica, separação de presets e textos de confirmação/undo.
  Rode com `dotnet run --project PurgeX.Tests\PurgeX.Tests.csproj`.
- **Assinatura do aplicativo**: `assinar.bat`, `criar-certificado-testes.ps1` e etapa opcional no GitHub Actions
  (segredos `SIGN_CERT_PFX` e `SIGN_CERT_PASSWORD`). Veja "Assinatura do aplicativo" abaixo.

## Novidades da v0.17
- **Inicialização** (PURGEX FERRAMENTAS): veja, desative ou remova os programas que abrem junto com o Windows, com opção de desfazer.
- **Instalar apps** (PURGEX FERRAMENTAS): Steam, Chrome, Discord, Lightshot, 7-Zip, WinRAR e VLC de uma vez depois de formatar, pelo winget.
- **PURGEX MAKER** (nova categoria): Portas COM (fantasmas e números COM presos, que saiu de Otimização) e Drivers seriais
  (CH340, CP2102, FTDI, Prolific e Arduino: diagnóstico, reinstalar, trocar ou remover versão do driver, Arduino IDE).
- **Abertura mais rápida**: a janela aparece em ~0,5 s (antes ~4,6 s); o hardware é lido em paralelo, em segundo plano.
- **Overlay corrigido**: fica por cima de jogos em janela sem borda como GTA V e Cyberpunk 2077 e segue o monitor do jogo.

Detalhes em [NOVIDADES.md](NOVIDADES.md) (o mesmo texto vai nas notas da release).

App WPF (.NET 8) com:
- **Informações do sistema** (categorias + detalhes): SO, placa-mãe/BIOS, CPU, RAM (por módulo), GPU, discos — via WMI.
  Em Armazenamento, cartões por unidade (C:, pendrive, HD externo, rede) com anel de cheio/vazio, tipo e disco físico (`DriveMap.cs`).
- **Avisos de dispositivo** (`ToastWindow.xaml`): ao conectar/remover pendrive, HD externo ou qualquer dispositivo USB (ex.: Arduino),
  aparece um aviso no canto da tela e a lista de unidades se atualiza (via `WM_DEVICECHANGE`, sem ficar consultando).
- **Sensores em tempo real**: temperatura, clock, carga, voltagem, ventoinhas, consumo etc. — via LibreHardwareMonitorLib. Atualiza a cada 1 s, com filtro por tipo.
- **Placa de vídeo** (estilo GPU-Z): chip, arquitetura, processo, die, transistores, shaders/SMs/Tensor/RT, ROPs/TMUs, fillrates, TFLOPS,
  memória (tamanho, tipo, barramento, clock, banda, Resizable BAR), clocks, PCIe (máximo e em uso), limites de energia,
  VBIOS, driver, assinatura WHQL, CUDA, DirectX (feature level), APIs e recursos da arquitetura.
  Sensores ao vivo da GPU + P-state, PerfCap, NVENC/NVDEC. Fontes: NVML (NVIDIA), DXGI/Direct3D 12, WMI/PnP, registro e banco de specs em `GpuSpecDb.cs`.
- **Stress test**: carga de CPU em todos os threads (FPU + inteiros) e/ou RAM (grava e verifica padrões em 40–80% da memória livre).
  Para sozinho quando a temperatura da CPU atinge o limite configurado, quando o tempo acaba ou se aparecer erro de memória.
  Mostra temperatura atual/máxima, carga, consumo, gráfico dos últimos 5 min e um log dos eventos.
- **Stress de GPU** (inspirado no FurMark, `GpuBurn.cs`): torus com pelos renderizado por *shells* em Direct3D 11 (Vortice),
  com overdraw massivo, cadeia de FMAs no pixel shader e alpha blending, sem limite de FPS, numa janela própria.
  Opções: resolução (720p/1080p/1440p/tela cheia), MSAA (off/4x/8x), intensidade (Normal/Alta/Extrema) e limite de temperatura da GPU.
  Mostra FPS, temperatura, consumo e PerfCap; ao final registra frames e FPS médio. ESC ou fechar a janela encerra o teste.
  Medido numa RTX 5070 (1080p, 4x MSAA, Alta): ~99% de uso e 220–232 W de 250 W.
- **Jogos**: FPS esperado em 32 jogos populares para a sua GPU + CPU, por resolução (1080p/1440p/4K), gráficos e upscaling (DLSS/FSR).
  Com chave da [HowManyFPS API](https://howmanyfps.com/developer-api) (pedida em info@howmanyfps.com) mostra FPS médio e 1% low medidos em sessões reais;
  sem chave, usa uma estimativa local aproximada (`GameCatalog.cs`). A chave fica cifrada com DPAPI em `%AppData%\PurgeX` e as respostas em cache por 7 dias.
- **Detector de gargalo**: equilíbrio teórico GPU × CPU; leitura ao vivo (carga da GPU, CPU total, núcleo mais ocupado, VRAM, RAM,
  temperaturas, limitador térmico) com veredito; e análise de sessão (1/3/5 min) com % do tempo limitado por GPU, CPU, VRAM, RAM,
  temperatura ou trava de FPS, mais recomendações (`BottleneckAnalyzer.cs`).
- **Overlay de jogos** (estilo RTSS/Afterburner, `OverlayWindow.xaml`): FPS, frametime, 1% low, gráfico de frametime, GPU/CPU/RAM/VRAM.
  Janela transparente, sempre no topo e que ignora cliques; atalho global **Ctrl+Shift+O**. **Itens escolhidos pelo usuário** (`OverlayMetrics.cs`,
  `MainWindow.Overlay.cs`): FPS/frametime/1% low/gráfico, GPU (uso, temperatura, hotspot, clocks do núcleo e da memória, consumo, tensão,
  ventoinha, PerfCap), VRAM, CPU (uso, núcleo mais ocupado, temperatura, clock médio e máximo, consumo), RAM, nome do jogo e hora. Volta para o topo a cada troca de janela ativa
  (jogos em janela sem borda também se marcam como "sempre no topo") e fica no monitor do jogo. Não aparece em tela cheia exclusiva. O FPS de qualquer jogo é medido via ETW
  (eventos Present de DXGI/D3D9, como o PresentMon, `FrameMonitor.cs`), sem injetar nada no jogo.
- **PURGEX BENCH** (`BenchRenderer.cs`): benchmark de CPU no princípio do Cinebench, com renderizador próprio. Path tracer monocromático
  (iluminação global, sombras suaves, metal e vidro com refração), 960×540 a 1024 amostras/pixel, imagem em blocos de 32 px
  distribuídos entre threads do centro para fora. Multi-core (todas as threads) e single-core (1 thread, imagem inteira, ~1min40s num 7700X),
  1 passada ou mínimo de 10 min. Nota = amostras/s ÷ 10.000, determinística (sementes fixas por pixel). Histórico dos últimos 10 resultados.
  Referência: Ryzen 7 7700X ≈ 4.500 multi / 530 single.
- **PURGEX BENCH · benchmarks de jogo**:
  - *Cena de jogo (GPU)* (`GpuGameBench.cs`): vale em Direct3D 11 com terreno fractal, 40 mil árvores por instancing, sombras 4096² com PCF,
    água, neblina e pós HDR; câmera em trajeto fixo por tempo, 1080p/1440p/4K, 30/60 s. Nota = FPS médio × 10. RTX 5070 em 1080p ≈ 680 FPS.
    Os sensores ficam pausados durante o teste (consultas ao driver geravam engasgos no 1% low).
  - *Ray tracing (GPU)* (`GpuRtBench.cs`, `MainWindow.Rt.cs`): Direct3D 12 com **DXR 1.1** (raios inline num compute shader), usa os núcleos
    de RT (RTX 20+, Radeon RX 6000+, Intel Arc). 4 mil objetos (fosco, metal, espelho, luzes), path tracing com sombra suave, oclusão de
    ambiente, reflexos e iluminação indireta; TLAS refeita a cada frame. Presets Normal/Alta/Extrema (2/4/8 amostras, 2/3/4 rebatidas).
    **Confiabilidade**: aquecimento sem medir + 3 passadas; nota pela mediana (FPS × 10), variação entre passadas (confiável abaixo de 3%),
    tempo de frame pelos timestamps da GPU. Referência: RX 9070, Alta 1440p, modo Padrão = 878 pts (87,8 FPS), variação 0,5%.
  - *Simulação de jogo (CPU)* (`GameSimBench.cs`): 30 mil unidades em frente de batalha; thread principal (grade, lógica, preparo do desenho)
    + workers (física, colisão, IA). Nota = FPS da simulação. Ryzen 7 7700X ≈ 290 FPS.
  - *Memória e carregamento* (`MemoryBench.cs`): latência e banda da RAM; carregamento de mapa (pacote de 512 MB + mil arquivos de 64 KB)
    lido sem cache do Windows, com passada prévia para o antivírus e 8 threads. Arquivos temporários apagados no final.
  - *Disco* (`DiskBench.cs`): leitura e escrita sequencial (1 MB) e aleatória 4K (QD1 e QD32), sem cache do Windows
    (`FILE_FLAG_NO_BUFFERING`), em arquivo temporário de 512 MB / 1 GB / 4 GB na unidade escolhida; apagado no final. Histórico dos últimos resultados.
- **PURGEX OC** (`MainWindow.Oc.cs`, `OcCheck.cs`): ajuste de limite de energia e travamento de clock da GPU NVIDIA (via NVML) com botão de restaurar,
  e **verificação de estabilidade** de overclock (CPU, GPU ou ambos; 5/15/30 min) com limites de segurança de temperatura, leitura de erros
  de hardware (WHEA, PURGEX de driver de vídeo), veredito, histórico e guia de BIOS conforme a placa-mãe e a CPU.
- **PURGEX OTIMIZA** (`Optimizer.cs`, `WindowsTweaks.cs`): um botão que limpa a memória em espera (como o ISLC) e enxuga a RAM dos
  processos, e fecha os programas marcados (pré-marca só os seguros: OneDrive, Teams, Widgets, Adobe...; programas com janela são
  fechados sem forçar). Ajustes do Windows com interruptor e "Restaurar originais": plano Alto desempenho, Modo de Jogo, desativar
  Game DVR, HAGS, otimizações para jogos em janela, aceleração do mouse. Nada que reduza a segurança (Defender, VBS, UAC, Update).
- **PURGEX MAKER** (Arduino, ESP32 e conversores USB-serial):
  - *Portas COM* (`UsbCleaner.cs`): lista e remove registros de dispositivos USB/seriais ausentes ("fantasmas" de Arduino,
    ESP32, CH340, FTDI, CP210x...) e libera os números COM presos no ComDB, com backup para desfazer. Resolve a IDE do Arduino
    não achar a placa ou a porta ir para COM20+.
  - *Drivers seriais* (`MakerDrivers.cs`, `MainWindow.Maker.cs`): diagnóstico das placas conectadas com **CH340/CH341, CP2102/CP210x,
    FTDI, Prolific PL2303 e Arduino** pelo código do Gerenciador de Dispositivos (sem driver, código 10, 43, FTDI falsificado com PID 0000),
    com orientação para cada caso; **REINSTALAR** (remove e detecta de novo); lista das versões de driver guardadas no Windows com
    **REMOVER** (backup antes, para voltar a uma versão anterior ou desinstalar de vez) e "Restaurar removidos"; **drivers oficiais incluídos no app** (CH340 4.0, CP210x 11.6,
    FTDI 2.12.36.20 e Arduino, em `Drivers`, veja `Drivers/LEIA-ME.md`) que instalam sem internet; e link para a página oficial de cada fabricante. **Arduino IDE**: instalar/atualizar pelo winget (traz os drivers das placas oficiais),
    fechar programas que prendem a porta (monitor serial, PuTTY, Cura...) e limpar o cache de índices quando a IDE trava em "Downloading index".
- **Inicialização** (`StartupManager.cs`, `MainWindow.Startup.cs`): lista os programas que abrem com o Windows (chaves Run do usuário e
  de todos os usuários, 32 e 64 bits, e pastas Inicializar) com descrição e fabricante. Interruptor para ativar/desativar igual ao
  Gerenciador de Tarefas (chaves StartupApproved) e botão REMOVER, com cópia em `%AppData%\PurgeX` para "Restaurar removidos".
- **Instalar apps** (`AppInstaller.cs`, `MainWindow.Apps.cs`): instala os essenciais pós-formatação (Steam, Google Chrome, Discord,
  Lightshot, 7-Zip, WinRAR, VLC) pelo **winget**, em silêncio e um de cada vez, mostrando o resultado de cada um. Detecta o que já está
  instalado (Aplicativos instalados do Windows). Para incluir outro app, acrescente uma linha em `AppInstaller.Catalog()` com o ID do winget.
- **Saúde dos discos (S.M.A.R.T.)** (`DiskHealth.cs`, `MainWindow.Disks.cs`): página própria com um cartão por disco físico —
  veredito (Bom/Atenção/Ruim) com os motivos, temperatura, horas ligado, ciclos, desgaste do SSD, setores realocados, erros de leitura/escrita
  e previsão de falha. Fontes: Windows Storage (MSFT_PhysicalDisk, MSFT_StorageReliabilityCounter) e MSStorageDriver_FailurePredictStatus.
- **Relatório exportável** (`ReportBuilder.cs`): botão **EXPORTAR RELATÓRIO** em Sistema. Gera um arquivo HTML (com a marca PURGEX) ou JSON
  com as informações do sistema, RAM por módulo, discos e saúde dos discos.
- **RAM detalhada**: resumo (capacidade, canais, tipo DDR4/DDR5/LPDDR5, velocidade) e, por módulo, fabricante, part number, formato,
  voltagem, clock configurado e localização do slot.
- **Energia** (`BatteryInfo.cs`, `MainWindow.Net.cs`): bateria de notebook com desgaste (capacidade atual × de projeto), ciclos de carga, estado,
  autonomia, tensão e potência, com veredito; fonte de energia (tomada/bateria), plano de energia do Windows e consumo dos sensores de CPU e GPU.
  Em PC de mesa mostra só o cartão de energia.
- **Rede** (`NetworkTest.cs`): diagnóstico de lag em ~30 s — latência, jitter e perda de pacotes até o roteador e até a internet (1.1.1.1 e 8.8.8.8),
  tempo de DNS, velocidade de download/upload (servidor público speed.cloudflare.com) e latência sob carga (bufferbloat). O veredito aponta se o
  problema está na rede local (Wi-Fi/cabo/roteador), no provedor ou se a conexão está estável.
- **PURGEX INTEGRAÇÃO** (`LightBackends.cs`, `CorsairSdk.cs`, `CorsairSdkInstaller.cs`, `MainWindow.Integ.cs`): controle de iluminação e efeitos
  de todo o PC numa tela só (em teste). Pontes: **Corsair iCUE / iCUE LINK** (iCUE SDK v4; a DLL é baixada pelo programa, com confirmação e
  verificação de assinatura), **OpenRGB** (servidor SDK local; é o caminho para **MSI Mystic Light, Gigabyte RGB Fusion, ASUS Aura**, RAM, Razer,
  Logitech e outras, já que essas marcas não têm SDK público) e **Razer Chroma** (API REST do Synapse). Efeitos: cor fixa, respiração, arco-íris em onda,
  e cores que seguem a **temperatura da CPU/GPU** ou a **carga da CPU**, com brilho e velocidade. Ao devolver ou fechar, cada fabricante reassume as luzes.
  Para MSI/Gigabyte/ASUS: abra o OpenRGB com o servidor ligado e feche MSI Center, Armoury Crate e RGB Fusion.
- **PURGEX JOGOS** (`GameLibrary.cs`, `GameLauncher.cs`, `Vdf.cs`, `MainWindow.Launcher.cs`): inicializador que **detecta os jogos instalados** (Steam, Epic Games, GOG,
  Ubisoft Connect e `.exe` adicionados à mão) e guarda um **perfil por jogo**: prioridade do processo, plano de energia Alto desempenho só durante o jogo,
  GPU dedicada e sem otimizações de tela cheia (por `.exe`, no registro do usuário), **menu de gráficos** (modo de janela, resolução, taxa de atualização e extras
  convertidos em argumentos de inicialização no estilo Source/CS2, Unity ou Unreal) e **programas auxiliares** (ferramentas de terceiros que abrem antes do jogo
  e fecham junto). Em jogos da Steam, um botão grava os argumentos nas **opções de inicialização** (`localconfig.vdf`, com backup, fechando a Steam antes).
  O botão JOGAR aplica o perfil, inicia e desfaz o que for temporário quando o jogo fecha.

## Interface
- Visual preto e branco minimalista em **blocos** (cartões arredondados, inspirado em painéis de dashboard). Um único menu lateral
  com *Visão geral* no topo e categorias **PURGEX** recolhíveis (começam fechadas; clique para ver as sub-abas):
  - *Visão geral* (`MainWindow.Dash.cs`): gráfico de área CPU × GPU (temperatura, carga ou consumo; 1/5/15 min),
    desempenho do PURGEX BENCH, tabela de componentes, anéis de RAM/VRAM/disco, eventos recentes e saúde do PC.
  - **PURGEX** · Sistema, Sensores, Placa de vídeo, Discos, Energia, Rede.
  - **PURGEX JOGOS** · Biblioteca, FPS estimado, Gargalo, Overlay.
  - **PURGEX DESEMPENHO** · Benchmark, Stress test, Overclock.
  - **PURGEX FERRAMENTAS** · Otimização (RAM, programas, ajustes de jogos, sistema e privacidade/telemetria, presets), Corrigir erros, Inicialização, Instalar apps, Drivers, Integração.
  - **PURGEX LIMPEZA** · Limpeza (arquivos, memória, limpezas rápidas, manutenção SFC/DISM).
  - **PURGEX MAKER** · Portas COM, Drivers seriais.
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
São 42 verificações rápidas, sem NuGet extra: extração de percentual do SFC/DISM, cálculo de RAM, detecção de tela cheia,
escrita atômica do `settings.json`, regras dos presets, textos de confirmação/undo, mapeamento página→sidebar, conversão
da URL de releases, escolha do canal, intervalo de verificação e comparação de versões. O GitHub Actions executa os testes
antes de publicar.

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
`publicar.bat`, `dist\` e `dist32\`, assina com carimbo de data/hora SHA-256 e verifica cada um.

Para conferir um arquivo recebido: `verificar-assinatura.bat C:\caminho\PurgeX.exe` mostra o resultado da verificação
e o SHA-256. Sem o Windows SDK instalado ele não consegue verificar a assinatura, mas ainda mostra o hash.

No GitHub Actions, configure os segredos `SIGN_CERT_PFX` (PFX em Base64) e `SIGN_CERT_PASSWORD`:
os `.exe` das releases são assinados e têm o hash SHA-256 publicado em `SHA256SUMS.txt`. Sem esses segredos o build
segue em frente, mas os executáveis ficam sem assinatura (há um aviso explícito no log).

### Publicar só para você (sem internet)
- Rode `publicar-para-mim.bat` (ou `publicar-para-mim.bat x86`). Ele gera `..\PurgeX-para-mim\PurgeX-v<versão>\` com o `.exe`
  independente (com o .NET embutido), os scripts de instalação e um `SHA256.txt`.
- **Nada é enviado para lugar nenhum**: o script não usa git, não chama o GitHub e não cria release. Quem publica na internet
  é somente `.github\workflows\publicar.yml`, e ele só dispara quando você faz `git push` (esta pasta não é um repositório Git).
- Por padrão o build privado leva `sem-update.txt` e não consulta releases. Para distribuir com avisos de atualização,
  rode `publicar-para-mim.bat x86 https://github.com/SEU-USUARIO/SEU-REPO/releases/latest`: o script grava `update-feed.txt`
  com o seu canal. Também dá para configurar depois na página *Atualizações* do app — a escolha salva sempre vence o padrão.

### Baixar a versão mais recente
A cada push na `main`, o GitHub Actions (`.github/workflows/publicar.yml`) gera o `PurgeX.exe` e atualiza a release
**latest** (aba *Releases* do repositório), com o `.exe` e um `.zip`. É só baixar de lá, sem compilar.
Ao criar uma tag (`git tag v0.12` e `git push --tags`), também sai uma release fixa dessa versão.

### Instalar, desinstalar e atualizar
- Baixe `PurgeX-instalador.zip`, extraia e rode `instalar.bat` (aceita o pedido de administrador). Ele instala em
  `C:\Program Files\PurgeX`, cria atalhos no menu Iniciar/área de trabalho e registra o programa em *Adicionar ou remover programas*.
- Para remover, use o atalho *Desinstalar PURGEX* ou `desinstalar.bat`. Por padrão **mantém** `%AppData%\PurgeX`
  (configurações, backups e histórico); use `desinstalar.bat -RemoveData` para apagar tudo.
- Quem preferir o `.exe` portátil pode continuar usando `PurgeX.zip` — nada é instalado.
- A página **Atualizações** (item no topo da sidebar) reúne tudo: verificação manual, avisos automáticos com notificação,
  canal de releases e histórico da última consulta. O botão da lateral abre essa página e já dispara a verificação.
  Nada é baixado ou executado: a atualização é sempre manual, abrindo o site no navegador.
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
