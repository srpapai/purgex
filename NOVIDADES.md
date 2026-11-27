## Novidades da v0.75.0

- **Todos redondos de verdade:** recorte arredondado real em cartões, botões, chips, menu e listas; sem quadrado de foco nem canto interno sobressaindo.
- **Sem quebra visual:** `ClipToBounds` retangular foi substituído por recorte com `CornerRadius`. Nada muda em controles, IDs ou ações.

## Novidades da v0.74.0

- **Fim do quadrado dentro do arredondado:** foco, hover e seleção não criam retângulo quadrado sobre botões, chips, menu e cartões arredondados.
- **Cantos internos alinhados:** bordas e recortes seguem o raio externo. Nada muda em IDs, controles ou ações.
- **Validado:** build limpo, 130 testes, 33/33 UIA e varredura de pixels sem região branca grande.

## Novidades da v0.73.0

- **Só tema escuro:** o modo claro e o botão de alternar tema foram removidos. O visual de vidro fosco e vermelho continua o mesmo.
- **Nada muda na sua licença:** 48 gates, `TrialDays = 0`, titular `Srpapai` e 33 verificações UIAutomation intactos. Nenhum dado novo é gravado ou enviado.
- **Validado:** build limpo, 130 testes de lógica, 33/33 UIA nas 22 páginas e varredura de pixels sem região branca grande.

## Novidades da v0.72.0

- **Fim das manchas brancas:** o item ativo do menu e a barra de atalhos agora usam vidro translúcido que acompanha o tema, em vez de branco sólido.
- **Mesma tranca:** 48 gates, `TrialDays = 0`, titular `Srpapai` e 33 verificações UIAutomation intactos. Nada novo em registry, `settings.json` ou telemetria.
- **Validado de novo:** build limpo, 130 testes, 33/33 UIA nas 22 páginas e nenhuma região branca grande na varredura das telas, inclusive com o menu aberto.

## Novidades da v0.71.0

- **Vidro fosco de verdade:** o fundo agora tem gradiente com um brilho vermelho difuso, e painéis e cartões ficaram translúcidos, com borda clara e cantos arredondados. O vermelho é o mesmo no modo escuro e no claro.
- **Menu lateral em vidro:** o item ativo virou branco sólido com texto e ícone vermelhos. Na borda direita do menu aberto apareceu uma barra branca fina com atalhos para recolher, trocar o tema e copiar o relatório de suporte sanitizado.
- **Gráfico combinado com o tema:** a área e a linha de CPU na Visão geral agora usam o vermelho do app; a GPU continua em cinza para não confundir as duas leituras.
- **Continua seguro por dentro:** mesmos 48 gates, 33 verificações oficiais, titular `Srpapai`, `TrialDays = 0`, loja com Pix e privacidade em Otimizacao. Nada novo é gravado ou enviado.
- **Validado antes de sair:** build sem avisos e sem erros, 130 testes de lógica, 33 verificações UIAutomation passaram no build Release e no executável publicado, e o instalador sai assinado como `CN=Srpapai` com `SHA256.txt` conferido.

## Novidades da v0.70.0

- **Visual mais moderno, mesma estrutura:** fundo, painéis e cartões ganharam mais profundidade; linhas e textos discretos ficaram mais legíveis; cantos de cartões, botões e chips ficaram mais fechados.
- **Dashboard:** os cartões ganharam profundidade pela paleta e pelas bordas, e os subtítulos dinâmicos quebram linha em vez de invadir o espaço ao lado. Nada de controle novo: os 33 testes oficiais e as 48 gates continuam iguais.
- **Caras do site no app:** títulos em branco com o selo `PURGEX` em vermelho, botão principal em tom de contraste alto, cores semânticas em azul/âmbar/verde nos indicadores e nos alertas, e tiles de ícone iguais aos do painel web.
- **Sistema organizado:** categorias em um cartão na lateral, com descrição de cada uma no topo e os detalhes agrupados em cartões. O seletor não usa mais o bloco vermelho inteiro no item ativo.
- **Instalar apps:** dez programas gratuitos a mais, todos conferidos no winget. LibreOffice, GIMP, Audacity e Visual Studio Code começam sem seleção para não pesar na instalação padrão; WinRAR continua como opção paga, fora da seleção.
- **Painel e loja web:** navegação por seções, logos oficiais do app, Visão geral com taxa de ativação e atividade em barras. Lighthouse de acessibilidade 1,0 no painel.
- **Diagnóstico e Discos:** mesma linguagem de tiles e cartões do painel, com cabeçalho de colunas em Diagnóstico e estado verde/âmbar em Discos.
- **Apps e Inicialização:** cada app agora tem um tile no cartão e o já instalado ganha selo verde; os programas da inicialização mostram ATIVADO em verde e arquivo ausente em âmbar. Botões secundários ficaram com hover discreto, sem pintar tudo de vermelho.
- **Último acabamento:** Otimização e Overlay ganharam o mesmo tile do painel; em Corrigir erros a categoria virou chip e o detalhe agora tem título branco com traço vermelho. Nada mudou em privacidade, registry ou desfazer.
- **Servidor:** limite de requisição agora conta bytes de verdade, então texto com acento não é medido como se fosse ASCII.
- **Ajustes finos:** eventos de “hoje” viram data depois da meia-noite, Enter ativa a chave e um item de saúde que o Windows não deixa ler aparece como “não foi possível consultar” em vez de sumir.
- **Loja mais confiável:** uma resposta vazia do banco não derruba mais o webhook depois da chave emitida, e a implantação agora termina com falha se algum endpoint não responder.
- **Login com cara de PURGEX:** o cartão de entrada agora traz o logo oficial junto do nome `PURGEXZERO` e da legenda “Área do vendedor”, com um brilho vermelho discreto e o logo aparecendo também de leve no lado direito.
- **Mais segurança no painel:** dá para ativar a verificação em duas etapas pelo botão **2FA** — é só escanear o QR com o celular e confirmar o código. Quem não ativar continua entrando só com e-mail e senha, como hoje.
- **Loja mais protegida:** o desafio anti-robô pode ser ligado quando o vendedor quiser; sem ele configurado, nada muda no checkout. Aproveitamos para corrigir o botão “Gerar cobrança Pix”, que antes podia ficar parado sem responder.
- **Limite mais justo:** o contador de requisições do servidor agora não deixa rajadas simultâneas passarem do limite; continua havendo reserva se um dos serviços ficar indisponível.
- **Pedido fácil de acompanhar:** a loja agora tem um link que reabre a cobrança mesmo depois de fechar a página — dá para copiar e conferir o status em outro aparelho. O QR volta a aparecer quando você reabre pelo link.
- **Planilha do painel:** botões “Exportar CSV” nos cartões de clientes, máquinas ativas e últimas aberturas. Exporta justamente o que está filtrado na tela, prontinho para abrir no Excel.
- **Ajuda antes de clicar:** botões que apagam ou restauram coisas no app agora mostram um aviso ao passar o mouse, explicando o que muda e se dá para desfazer.
- **Mais fácil de navegar:** campos de busca, chave de API e sliders de iluminação e energia agora “falam” o que fazem para leitores de tela, com a unidade certa. Nada de novo na tranca ou na privacidade.
- **Primeiros passos:** na primeira abertura, três avisos curtos explicam licença, atualização e limpeza segura. Não gravam nada e nem aparecem nos testes automáticos.
- **Relatório para suporte:** um botão novo na barra de título copia um resumo curto e sem dados pessoais — versão, Windows, onde você estava e último resultado. Nada é enviado, nada é salvo, e o texto sai sem nome do PC, caminhos, IDs ou links.
- **Loja mais confiável:** o aviso de pagamento aprovado agora processa o pedido de fato; antes, um detalhe técnico fazia a confirmação ser recusada e a chave não era emitida.
- **Antes e depois de verdade:** ao limpar arquivos, esvaziar a lixeira ou remover pontos de restauração, a Limpeza agora mostra quanto espaço o disco tinha livre antes e depois, com o quanto foi liberado — ou quanto outro programa ocupou nesse meio tempo.
- **Uma linha do tempo só:** os avisos de hardware que já ficavam salvos aparecem junto dos eventos recentes na Visão geral, sem repetir o mesmo aviso duas vezes. Nada novo foi gravado.
- **Continua igual por dentro:** loja com Pix, validação de licença, tranca, titular, feed padrão e privacidade em Otimização.

## Novidades da v0.69.0

- **Compra com Pix**: a loja em `/loja/` mostra 30/90/365 dias, gera a cobrança no PagBank (sandbox) e envia a chave por e-mail depois do pagamento.
- **Emissão automática**: o webhook valida a assinatura do PagBank, confere o valor pago, assina a chave com a mesma privada e dispara o e-mail. Nada de token ou chave privada no Worker, no navegador ou no repositório.
- **Sem falha aberta**: cobrança duplicada é evitada por `requestId`; pagamento com valor divergente vai para conferência; e-mail falho fica marcado para o vendedor.
- **Link discreto na ativação**: “Pague com Pix” abre a loja. Nenhum gate, ID de automação, registry ou `settings.json` novo; 33 verificações oficiais intactas.
- **Dashboard mais legível**: texto discreto com mais contraste no tema escuro, gráfico com rótulos consistentes em minutos e sem “+0 °C” quando há uma só amostra.
- **Loja mais segura**: sem plano carregado o botão de pagamento fica desativado; os campos são validados antes de chamar o servidor; trocar o ID da máquina gera nova cobrança em vez de reaproveitar a antiga.
- **Validação até aqui:** build com 0 avisos/0 erros, 126 testes de lógica, 33 verificações UIAutomation e sondas próprias. A auditoria final com assinatura entra na publicação.

## Novidades da v0.68.0

- **Servidor manda, offline só quando não há servidor**: `429`, `503`, `502` e JSON inválido agora bloqueiam com aviso claro. Antes eles eram confundidos com "sem conexão" e podiam liberar a graça de 7 dias.
- **Ativação sem falha aberta**: com `license-service.txt` presente, uma chave só é salva depois que o servidor responde `ok`. Sem resposta ou com erro do servidor, nada é gravado.
- **Ticket mais rigoroso**: além do prazo `g`, o ticket passa a respeitar a validade `e` da chave. Atrásar o relógio continua sem efeito.
- **Sem mudança de tranca**: mesmos 48 gates, 33 verificações UIA, `TrialDays = 0`, privacidade em Otimização e nada de registry/`settings.json` novo.
- **Validação**: build com 0 avisos/0 erros, 125 testes de lógica, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.67.0

- **Painel de emissão local**: `emitir-chaves.bat` abre uma janela no visual do PURGEX para gerar a chave informando nome do cliente, ID da máquina e prazo, com botão de copiar. A chave privada continua apenas na pasta do vendedor.
- **Servidor de licenças preparado, não implantado**: `supabase\` traz tabelas, RLS e Edge Functions para emitir, validar, revogar e consultar o painel; `cloudflare-worker\` traz a validação pública com limite de requisições e o painel web de login com a cara do app. Projeto completo em `docs\ARQUITETURA-LICENCIAS.md`.
- **Uso contado por abertura**: com o servidor configurado, cada inicialização com licença válida incrementa o contador daquela máquina, no máximo uma vez a cada 15 minutos. Sem conexão, um ticket assinado mantém o app aberto por até 7 dias.
- **Online é opt-in**: sem `license-service.txt` ao lado do executável, o app não faz nenhuma requisição. Assinatura RSA, `TrialDays = 0`, 48 gates, UIA e preferências seguem como na v0.66.0.
- **Validação**: build com 0 avisos/0 erros, 123 testes de lógica, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.66.0

- **Chave com prazo protegida contra relógio**: o app grava a última data em UTC já vista e nunca a deixa voltar. Atrásar o relógio do Windows não revive uma chave expirada; adiantar também não adianta, porque a data mais alta continua valendo.
- **Aviso de validade**: a lateral passa a mostrar a licença ativa com a data e os dias restantes (`faltam N dia(s)`). Chaves perpétuas mostram apenas o titular. A tela de ativação também informa o prazo logo depois de colar a chave.
- **Regras puras e testadas**: `LicenseRules.EffectiveUtc`, `RemainingDays`, `StatusMessage` e `ActivatedMessage` ficaram isoladas de arquivo e relógio, com 7 testes novos.
- **Sem mudança de tranca**: `TrialDays = 0`, assinatura RSA, ID da máquina, 48 gates, UIA e preferências permanecem os mesmos. A gravação extra é só `license-clock.txt` em `%APPDATA%\PurgeX`.
- **Validação**: build com 0 avisos/0 erros, 117 testes de lógica, 33 verificações UIAutomation e auditoria com assinatura válida.

## Novidades da v0.65.0

- **Cabeçalho uniforme**: todas as páginas com título passam a usar o mesmo padrão — um selo `PURGEX` pequeno acima do nome da página em título-case. Chega de `LIMPEZA`, `CORRIGIR ERROS`, `INICIALIZAÇÃO`, `INSTALAR APPS`, `PORTAS COM`, `DRIVERS SERIAIS` e `OVERLAY` convivendo com `Sistema` e `Diagnóstico`.
- **Cores ligadas ao tema**: o fundo das prévias 3D do Bench e a seleção de texto agora vêm de recursos dinâmicos, então acompanham o tema claro. A janela do overlay continua sempre escura de propósito — ela aparece por cima do jogo.
- **Só aparência**: nenhum `x:Name`, `Tag`, `AutomationId`, gate, registry ou `settings.json` mudou. A alteração é limitada a TextBlocks de título e pincéis.
- **Validação**: build com 0 avisos/0 erros, 110 testes de lógica, 33 verificações UIAutomation, 22 páginas de layout/texto e auditoria com assinatura válida.

## Novidades da v0.64.0

- **Menu reorganizado por intenção**: *Visão geral*, *Diagnóstico* e *Atualizações* continuam no topo; as categorias passam a ser **Sistema** (inventário e leituras), **Jogos** (biblioteca, FPS, gargalo, overlay), **Desempenho** (benchmark, stress, OC), **Manutenção** (otimização, reparos, inicialização, apps), **Limpeza**, e **Hardware** (iluminação, drivers, portas COM, drivers seriais).
- **Agrupamentos mais naturais**: *Gargalo* voltou para Jogos, ao lado de *FPS estimado*; *Drivers* saiu do genérico “Ferramentas” e agora fica com os dispositivos em Hardware. O antigo “PURGEX FERRAMENTAS” deixou de ser caixa de depósito.
- **Subcategorias visuais**: dentro das categorias maiores, rótulos curtos guiam o olho sem exigir mais um clique — *Inventário* e *Leituras* em Sistema, *Ajustes e reparos* e *Rotina* em Manutenção, *Iluminação* e *Dispositivos* em Hardware.
- **Sensor em português**: o rótulo genérico `Memory` do LibreHardwareMonitor passa a aparecer como *Memória* na grade de sensores.
- **Atualização sem duplicidade**: o botão **VERIFICAR ATUALIZAÇÃO** foi removido do rodapé. A consulta continua em *Atualizações*, no topo do menu; o ponto de versão nova e o texto de status discretos permanecem na lateral.
- **Sem quebra de automação**: `x:Name`, `Tag`, `AutomationId`, os 48 gates, os textos de privacidade/telemetria em Otimização e as 33 verificações oficiais permanecem intactos; apenas a ordem e o grupo de cada item mudaram.
- **Validação**: build com 0 avisos/0 erros, 110 testes de lógica, 33 verificações UIAutomation e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.63.0

- **Janela de ativação sem botões vazando**: o conteúdo de `LicenseWindow` ficou rolável e os botões **SAIR** e **ATIVAR** passaram a ocupar uma linha fixa na parte inferior, dentro do cartão. É o mesmo padrão de enquadramento usado no diálogo do modo avançado.
- **Varredura dos diálogos do app**: revisadas as janelas secundárias (`AdvancedConfirmWindow`, `LicenseWindow`, `EulaWindow`, `OverlayWindow` e `ToastWindow`). As demais já usam grade com linha fixa para os botões ou `SizeToContent`; nenhuma alteração de comportamento, registry, `settings.json` ou `TweakBackup`.
- **Validação**: build com 0 avisos/0 erros, 110 testes de lógica, 33 verificações UIAutomation, auditoria com assinatura válida no pacote e no instalado, e checagem estática do enquadramento da janela de ativação.

## Novidades da v0.62.0

- **Abertura mais rápida**: os grupos WMI e as fontes da GPU (DXGI/NVML/WMI) agora são coletados em paralelo, mantendo a ordem das categorias e o tratamento de erro por bloco. O LibreHardwareMonitor foi dividido: CPU/GPU/placa-mãe abrem com a janela; memória, discos, rede e controladores entram logo depois, sem bloquear o dashboard. O hardware fica pronto em ~1,8 s (antes ~3,6 s) e a janela continua aparecendo em ~1 s.
- **Sensores completos preservados**: a grade passa de 116 para 194 leituras quando o grupo tardio termina, com novos chips de categoria e status atualizados. A RAM do cartão iniciante continua vindo de `Optimizer.MemoryStatus()`, sem depender do sensor tardio.
- **Caixa de aviso do modo avançado com o tema do app**: a confirmação deixou de ser o `MessageBox` do Windows e passou a ser uma janela própria com `Bg`, `CardBorder`, `Accent` e botões **Sim**/**Cancelar** nomeados na UIA. O caminho de confirmação, os 48 gates e a preferência gravada continuam os mesmos; cancelar não entra no modo avançado.
- **Textos e enquadramento revisados**: as setas corrompidas nos guias de overclock e na dica do OpenRGB voltaram a ser `›`. Varredura das 22 páginas em `1320x840`: 0 controles sem nome, 0 elementos fora da largura da janela e 0 textos de interface em inglês soltos; o diálogo novo fechou 8/8, com os botões dentro do cartão.
- **Validação**: build com 0 avisos/0 erros, 110 testes de lógica, 33 verificações UIAutomation, 22 páginas de layout/texto, 7 checagens do diálogo, sondas dedicadas e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.61.0

- **Mínimo, média e máximo no gráfico**: abaixo da legenda CPU/GPU aparece o resumo do período escolhido (1/5/15 min e temperatura/carga/consumo), com a quantidade de amostras. A regra pura `CoreLogic.RangeStatsText` calcula os valores já coletados, sem nova leitura de hardware.
- **Indicadores com cor de estado**: os três indicadores do cartão ficam brancos no estado normal, vermelhos no alerta (RAM < 10% livre, disco C com < 15 GB livres ou atualização disponível) e cinzas quando não há leitura. Usa os mesmos limites do “próximo passo” e não cria controles novos.
- **Selo “otimizado” no cartão**: depois de aplicar o preset, o selo muda de “1 clique”/“primeira vez” para “otimizado”. A mudança acontece no clique do usuário; abrir a página continua sem gravar `settings.json`.
- **Regras puras e testadas**: `BeginnerIndicatorTone`, `BeginnerBadgeText` e `RangeStatsText`, com testes próprios. `x:Name`, `Tag`, `AutomationId`, os 48 gates, registry, `TweakBackup` e as 33 verificações oficiais permanecem intactos.
- **Validação**: build sem avisos, 110 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, varredura UIA zerada, sondas dedicadas e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.60.0

- **“Próximo passo” contextual no dashboard**: o cartão iniciante agora prioriza RAM com menos de 10% livre (leva à Limpeza), disco C com menos de 15 GB livres (leva a Discos), avisos de hardware e só depois benchmark/preset. Antes ele olhava apenas hardware e benchmark.
- **Regra pura e testada**: `CoreLogic.BeginnerNextStep` decide o texto sem ler hardware, registry ou `settings.json`; o chamador reaproveita a leitura de memória do próprio ciclo de update. Os 3 indicadores, os 48 gates, `x:Name`/`Tag`/`AutomationId` e as 33 verificações oficiais continuam iguais.
- **Validação**: build sem avisos, 107 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, varredura UIA zerada, sonda com checagens dedicadas e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.59.0

- **Varredura de acessibilidade em todo o app**: as 19 páginas foram percorridas por UIAutomation e os **61 controles interativos sem nome** passaram a ter `AutomationProperties.Name`. Agora são **0 controles sem nome** na varredura completa (exceto as partes internas do template do Slider, que ficam sem nome de propósito para não quebrar o teste oficial de controles de tamanho zero).
- **Páginas abrangidas**: Limpeza (combos e itens), Integração (dispositivos, 9 cores e diagnóstico), Overclock (rótulo; as partes internas dos sliders continuam sem nome, como manda o template), Apps e Inicialização (itens), Programas/portas COM (itens), Launcher (busca), Teste de estresse (limites e duração), Atualizações (frequência, feed, pasta local e alerta) e Corrigir erros (busca e log).
- **Nada de comportamento mudou**: `x:Name`, `Tag`, `AutomationId`, os 48 gates, registry, `settings.json` e `TweakBackup` permanecem intactos. Só textos acessíveis foram acrescentados.
- **Validação**: build sem avisos, 106 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, varredura UIA das 19 páginas em zero, sonda com 27 checagens e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.58.2

- **Campo de busca nomeado na UIA**: o filtro de Otimização agora expõe `AutomationProperties.Name="Buscar ajuste por nome, descrição ou efeito"`. Leitores de tela param de anunciar um campo anônimo; `x:Name`, `Tag`, `AutomationId`, os chips e os 48 gates continuam iguais.
- **Plural do contador de filtro**: “1 resultado” / “N resultados” / “0 resultados · limpe a busca”. A regra permanece pura em `CoreLogic.TweakFilterStatusText`, com os 3 testes do contador atualizados; nenhum ajuste é lido, escrito ou restaurado pelo filtro.
- **Validação**: build sem avisos, 106 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, sonda com 27 checagens e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.58.1

- **Plural correto no cartão iniciante**: com um aviso de hardware o texto passa a dizer “Há **1 aviso** de hardware”; com vários, “Há **N avisos**”. A regra ficou pura em `CoreLogic.BeginnerHardwareWarning`, com teste próprio, sem ler registry ou gravar configuração.
- **Indicadores nomeados para leitores de tela**: os três atalhos do cartão agora expõem `AutomationProperties.Name` (“Memória livre — abrir Limpeza”, “Discos — abrir Discos” e “Versão e atualização — abrir Atualizações”). `x:Name`, `Tag`, `AutomationId`, gates e as 33 verificações oficiais permanecem intactos.
- **Validação**: build sem avisos, 106 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, sonda com 25 checagens e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.58.0

- **Menu com tolerância para recolher**: o hover passa a usar um `DispatcherTimer` de 500 ms antes de fechar a lista. Se o mouse sair e voltar nesse intervalo, o timer é cancelado e o menu continua aberto; a preferência em `settings.json` não é gravada pelo hover — só o botão ▤ fixa o estado.
- **Dashboard separado por modo**: no **modo iniciante** só o cartão simples aparece. Gráfico, benchmark, componentes, anéis, eventos e saúde ficam dentro de `AdvancedDashboard`, que só fica visível depois de ativar o **modo avançado** (mesma confirmação do cadeado). Voltar ao iniciante esconde os painéis de novo. Os 48 gates, `x:Name`/`Tag`/`AutomationId` e as 33 verificações oficiais continuam intactos.
- **Indicadores clicáveis**: memória livre abre *Limpeza*, discos abre *Discos* e versão/estado de atualização abre *Atualizações*. O novo estilo `IndicatorButton` mantém o visual dos cartões internos e só realça a borda em vermelho no hover; nenhum indicador lê registry, grava `settings.json` ou mexe em `TweakBackup`.
- **Validação**: build sem avisos, 105 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, sonda dedicada com 22 checagens (hover, separação de modos e atalhos) e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.57.0

- **Modo iniciante no dashboard**: primeira instalação abre com o cartão “MODO INICIANTE” (selo “primeira vez”) trazendo memória livre, discos, versão/estado de atualização e uma recomendação contextual. O botão **OTIMIZAR AGORA** aplica um preset curado de 16 ajustes HKCU, reversíveis, depois da mesma confirmação de impacto dos presets — sem BIOS, driver, energia (HAGS/`powercfg`), rede ou segurança. O botão **MODO AVANÇADO** usa a confirmação do cadeado da barra; o retorno fica no próprio cartão. Os 48 gates, `x:Name`/`Tag`/`AutomationId` existentes e as 33 verificações oficiais não mudaram.
- **`Alt+←` e `Alt+→`**: `Root_PreviewKeyDown` lê `e.SystemKey` (as setas com `Alt` chegam como `Key.System`) e usa o mesmo histórico dos botões ‹ › e dos botões laterais do mouse. Abrir uma página nova descarta só o futuro.
- **Atualização por pacote local, sem internet**: o card “PACOTE LOCAL (SEM INTERNET)” em *Atualizações* procura pastas `PurgeX-v<versão>` a partir da raiz configurada (ou detectada), confere `SHA-256.txt` depois de encontrar o `.exe` e só habilita **INSTALAR** quando o hash confere e a versão é mais nova. A instalação usa o `instalar.ps1` do pacote, elevado, sem tocar no feed do GitHub.
- **Relatório de ajustes em HTML/JSON**: botão em *Otimização* exporta título, ID, estado e as chaves de backup de cada ajuste, com aviso de somente leitura. O handler não chama `Settings.Save()`, não grava registry nem mexe em `TweakBackup`.
- **Prévia da reversão com `R`**: o diálogo de “Corrigir erros” mostra o que será desfeito (serviços, adaptadores e pastas renomeadas), incluindo entradas inváladas que serão ignoradas, antes de confirmar com `Enter`. A prévia usa o mesmo snapshot do resumo e não altera a confirmação.
- **Guia e histórico separados**: `README.md` virou guia de uso e `CHANGELOG.md` guarda o histórico longo; `NOVIDADES.md` continua com as notas por versão.
- **Backup do certificado**: `backup-certificado.ps1` exporta o `.pfx` do certificado local `CN=Srpapai` com a senha protegida por DPAPI; `importar-certificado.ps1` restaura em outro PC/usuário. Continua sendo certificado autoassinado local, sem timestamp e sem internet.
- **Abertura sem gravação**: dois eventos antigos gravavam `settings.json` só de abrir o app (alertas em *Atualizações* e auto-clean em *Limpeza*). Agora o preenchimento da interface é protegido por bandeira de restauração; abrir ou trocar de página não cria nem reescreve o arquivo.
- **Validação**: build sem avisos, 105 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, sondas específicas das novidades e auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.56.0

- **`AutomationProperties` nas listas de ajustes**: `Views/OptimizePage.xaml` declara `xmlns:auto` (`System.Windows.Automation`, `PresentationCore`) e os `CheckBox` de Jogos, Sistema e Privacidade passam a ter `auto:AutomationProperties.Name="{Binding Title}"` e `auto:AutomationProperties.AutomationId="{Binding Id}"`. O checkbox de seleção de programas recebe só o nome. `Tag`, `Click`, `x:Name` e o gate permanecem intactos.
- **`Ctrl+F` em qualquer página**: `Window.PreviewKeyDown` em `MainWindow` captura `Key.F` com `Control`, chama `NavigateToPage("PageOptimize")` quando necessário e `OptimizePage.FocusTweakSearch()`. O handler fica na `Window` (e não no `Border` interno) porque, na abertura, o foco está na própria janela e o túnel do `Border` não receberia a tecla. O foco é aplicado no dispatcher com prioridade `Loaded` e o conteúdo do campo fica selecionado. Nada disso lê registry, backup ou valores de ajuste.
- **Contador com estado vazio**: `CoreLogic.TweakFilterStatusText(tweaks, apps, filtered)` concentra o texto antes espalhado no code-behind, com teste para os casos normal, 1 resultado, múltiplos resultados e zero. `ApplyFilter` marca `TweakFilterStatus.Tag` com `Empty`/`Ok` e troca o `Foreground` para o recurso `Accent` quando não há resultados.
- **Rotação de `erros.log`**: confirmei que `ErrorLog.RotateIfNeeded()` já usava `Retention.ErrorLogMaxBytes` (1 MB) e `Retention.ErrorLogBackups` (3), com teste de `RotationSteps`. Não havia o que implementar; passei a checar isso na auditoria para evitar regressão.
- **Validação**: build sem avisos, 95 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.55.0

- **`assinar-para-mim.ps1`**: novo script versionado, chamado por `publicar-para-mim.bat` logo após `dotnet publish`. Reaproveita um certificado `CN=Srpapai` com chave privada em `Cert:\CurrentUser\My`; se não houver, cria um com `New-SelfSignedCertificate -Type CodeSigningCert -KeyAlgorithm RSA -KeyLength 2048 -HashAlgorithm SHA256 -NotAfter +5 anos`.
- **Confiança local**: exporta `.cer`, registra a parte pública em `Root` e `TrustedPublisher` do usuário atual via `X509Store` (sem diálogo de confirmação), apaga o `.cer` temporário e assina com `Set-AuthenticodeSignature`. Não usa `-TimestampServer`, portanto não abre internet.
- **Falha rápida**: se `Get-AuthenticodeSignature` não devolver `Valid`, a publicação aborta antes de copiar `LEIA-ME`, `LICENSE` ou escrever `SHA256.txt`.
- **Hash correto**: a linha do SHA-256 continua depois da assinatura, então pacote e instalado têm o mesmo hash da versão assinada.
- **Validação**: build sem avisos, 94 testes de lógica, 33 verificações UIAutomation, 19 de regressão de UI em 1320×840 e 3440×1440, auditoria com assinatura válida no pacote e no instalado.

## Novidades da v0.54.0

- **`CoreLogic.FoldForSearch`**: a busca do filtro rápido passa a normalizar texto com `NormalizationForm.FormD`, remover `UnicodeCategory.NonSpacingMark` e aplicar `char.ToLowerInvariant` antes de comparar com `StringComparison.Ordinal`. Antes, `Contains(..., OrdinalIgnoreCase)` ignorava só a caixa — o README prometia “sem acento” e o código não cumpria.
- **Simetria**: tanto `Alternancia` → `Alternância` quanto `Alternância` → `Alternancia` funcionam; `GRAVACAO` encontra `gravação`. O teste falso positivo (`Alternância` contra `Aderência`) continua negativo.
- **Nada além da regra**: a mudança é pura, sem WPF, registry, backup ou efeito nos containers das listas. O filtro continua na `CollectionView`, preservando foco, IDs e os 5 ajustes de privacidade.
- **UIA end-to-end**: a checagem que antes buscava `wer_off` agora busca `sem relatorio de erro` (sem acento), provando a correção na interface e não só na regra pura. O total segue em 33 verificações.
- **Corrida no modo avançado**: a suíte agora fecha o app antes de escrever `AdvancedMode` em `settings.json`; antes, o processo que saía podia sobrescrever o valor recém-gravado e causar falha intermitente na checagem final.
- **Validação**: build sem avisos, 94 testes de lógica, 33 verificações UIAutomation no build e no instalado, 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.53.0

- **`testar-uia.ps1` com 33 verificações**: mantém as 22 páginas e as 6 checagens anteriores e acrescenta 5 no `PageOptimize`: presença de `TweakSearch`/`BtnClearFilter`/`ChipAll`, `ToggleKeys` encontrado pelo ID, relatório de erro encontrado pelo ID e `LIMPAR` restaurando a lista completa.
- **Contagem pela raw view**: `Count-RawCheckboxes` usa `TreeWalker.RawViewWalker` porque, depois de filtrar, os `CheckBox` não aparecem na control view do UIA. As verificações só leem a árvore; nenhum ajuste é aplicado e nenhuma chave é escrita.
- **Estabilidade**: a checagem final do modo avançado agora tenta por até 6 s antes de declarar falha, evitando falsos negativos quando a página OC termina de carregar.
- **Validação**: build sem avisos, 93 testes de lógica, 33 verificações UIAutomation no build e no instalado, 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.52.0

- **Dois ajustes novos vindos do `Papai.bat`** (somente leitura; conceitos adaptados, código não copiado): `toggle_keys_off` escreve `Flags=58` em `HKCU\Control Panel\Accessibility\ToggleKeys` e volta para `62`; `wer_off` escreve `Disabled=1` em `HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting` e em `HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting`, voltando para `0`.
- **Reversão e barreira**: os dois novos specs entram em `CoreLogic.OptimizationAdditions`, passam por `IsOptimizationPathAllowed` e usam `BuildTweak`, com leitura do estado atual, `TweakBackup` por valor e restauração ao desligar. O catálogo agora tem 24 ajustes únicos; os cinco de privacidade e o filtro rápido continuam como na v0.51.0.
- **Validação**: build sem avisos, 93 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.51.0

- **Busca em Otimização**: `TweakSearch` usa a regra pura `CoreLogic.TweakMatchesSearch` (sem acento e sem caixa) sobre título, descrição, efeito, badge, status e ID. A busca é só uma consulta sobre objetos já carregados; nenhum `Read()`, `Write()` ou `Restore()` é chamado.
- **Chips de categoria**: `ChipAll`, `ChipGames`, `ChipSystem`, `ChipPrivacy` e `ChipApps` limitam as listas e escondem os cartões sem resultados. O chip ativo usa o mesmo acento vermelho dos demais controles ativos.
- **Salto ao primeiro resultado**: `ApplyFilter` reapresenta as listas e `FocusFirstResult` usa `BringIntoView` + `Keyboard.Focus` no primeiro item; Enter no campo de busca faz o mesmo. `RefreshTweakLists` (usado por desfazer/restaurar) passa a respeitar o filtro.
- **Preservação**: `OptTweaks`, `OptSystemTweaks`, `OptPrivacyTweaks`, `OptApps`, os 5 ajustes de privacidade, os gates e os IDs continuam intactos; `TweakBackup` e `erros.log` não são tocados.
- **Validação**: build sem avisos, 91 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.50.0

- **Mouse sem aceleração**: `mouse_no_accel` zera `MouseSpeed` e os dois limites em `HKCU\Control Panel\Mouse`, desligando a aceleração do ponteiro. Estado original preservado em `TweakBackup`.
- **Sem aviso de Teclas de Aderência**: `sticky_keys_off` escreve `Flags=506` em `HKCU\Control Panel\Accessibility\StickyKeys` (sem atalho e sem o aviso), com volta para `62`.
- **Menu ao passar o mouse**: `Sidebar_MouseEnter` expande a barra de 76 para 256 px sem chamar `Save()`; `Sidebar_MouseLeave` volta ao estado salvo. Clique no botão ▤ continua fixando a preferência em `settings.json`.
- **Histórico de páginas**: `_pageHistory` + `_historyIndex` em `MainWindow`; `Root_PreviewMouseDown` captura `XButton1`/`XButton2`, e `BtnBack`/`BtnForward` oferecem o mesmo controle na barra. Restaurar uma página do histórico usa o próprio `Nav_Checked`, sem gerar novo evento no histórico.
- **Validação**: build sem avisos, 89 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440, além de sonda real de mouse para hover e histórico.

## Novidades da v0.49.0

- **Game DVR desligado**: `game_dvr_off` escreve `GameDVR_Enabled`, `AppCaptureEnabled`, `HistoricalCaptureEnabled` e a política `AllowGameDVR`. Nada é desinstalado e a gravação pode ser reativada com um clique.
- **Sem overlay do Game Bar**: `gamebar_overlay_off` evita que o painel do Win+G abra sobre o jogo (`UseNexusForGameBarEnabled`, `ShowStartupPanel`, `GamePanelStartupTipIndex`).
- **Prioridade multimídia**: `mmcss_games_priority` ajusta `SystemResponsiveness` e `GPU Priority`/`Priority`/`Scheduling Category`/`SFIO Priority` em `Tasks\Games`. Tudo em HKLM, com backup por valor e dentro da barreira existente.
- **Testes**: 88 verificações de lógica; novo teste proíbe que dois ajustes escrevam o mesmo `hive|chave|valor`.
- **Validação**: build sem avisos, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.48.0

- **Listas mais curtas**: as três listas da aba Otimização passam a usar `UniformGrid` com colunas calculadas pela largura real da página (1 / 2 / 3, ou 2 / 3 / 4 no modo compacto). A regra mora em `CoreLogic.TweakColumnsForWidth` e tem testes próprios.
- **Botão COMPACTO**: esconde descrição, efeito e status dos ajustes, deixando só título e interruptor. O estado é `AppSettings.CompactTweaks`, salvo em `settings.json`; os 5 ajustes de privacidade, IDs, `Tag`, `AutomationId` e gates seguem intactos.
- **Botão ▣ (enquadrar)**: `AppSettings.FramedContent` limita o conteúdo a 1480 px em vez de 1600 px e mantém o acento vermelho no controle ativo. Padrão ligado, reversível com um clique.
- **Validação**: build sem avisos, 86 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em 1320×840 e 3440×1440.

## Novidades da v0.47.0

- **Otimização mais completa, layout idêntico**: 17 ajustes novos em *Ajustes de sistema e segurança* — teclado, transparência, animações, Copilot, Widgets, Chat, recomendações do Iniciar, extensões de arquivo, desligamento, busca local, Recall, Power Throttling, inicialização rápida, prioridade da janela, limite de rede e tela cheia exclusiva. Estado lido na abertura, backup por valor e restauração individual.
- **Privacidade e presets intactos**: os cinco ajustes de telemetria continuam com os mesmos IDs, textos, registry e backup; nada foi para `GameTweaks`. O catálogo novo fica em `CoreLogic` com barreira contra alvos de segurança, boot e Windows Update, e é coberto por testes.
- **Atalho em Drivers**: botão *CORRIGIR DISPOSITIVOS* leva a *Corrigir erros* com o filtro Dispositivos já marcado, sem duplicar ou executar ferramentas fora da aba de reparos.
- **Validação**: build sem avisos, 84 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em ultrawide.

## Novidades da v0.46.0

- **Leitura do log preservada**: ao rolar o log de `sfc`/`DISM` para o meio, linhas novas não removem mais as antigas — o trecho sob os olhos continua no mesmo lugar. A truncagem a 300 linhas só acontece quando o leitor está no fim.
- **Teste controlado**: quatro casos (fim, topo, meio e streaming com comando inofensivo) confirmaram o comportamento sem rodar reparos pesados.
- **Validação**: build sem avisos, 75 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em ultrawide.

## Novidades da v0.45.0

- **DISM paralelo**: recursos opcionais lidos de uma vez, em paralelo, com cache curto e invalidação após escrita. A aba OTIMIZA fica pronta em ~2,4 s em vez de ~4,7 s; o estado lido é o mesmo.
- **Auditoria de performance**: nenhum trabalho pesado desnecessário em páginas ocultas; navegação, gates e cache de 15 s permanecem intactos.
- **Validação**: build sem avisos, 71 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em ultrawide.

## Novidades da v0.44.0

- **Ultrawide verificado de verdade**: render em 3440×1440 com as 19 páginas; conteúdo centralizado e dentro dos 1600 px tanto com menu recolhido quanto aberto.
- **Regressão de tamanho**: `testar-ui.ps1 -Window 3440x1440` e o hook `--window=` tornam o teste reproduzível sem monitor ultrawide.
- **Validação**: build sem avisos, 66 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI em ultrawide.

## Novidades da v0.43.0

- **Ultrawide legível**: conteúdo limitado a 1600 px e centralizado; a janela de 1320 px continua igual.
- **Log de sfc/DISM**: acompanha o fim sozinho, mas respeita a leitura quando você rola para cima.
- **Validação**: build sem avisos, 62 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.42.0

- **Janela adaptada à tela**: o tamanho inicial respeita a área útil do monitor e é centralizado nela. Notebook 1366×768 abre sem cortar a barra; monitor grande mantém 1320×840.
- **Validação**: build sem avisos, 62 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.41.0

- **Sem CI, sem release automática**: removido `.github/workflows/publicar.yml`, que publicava no GitHub a cada push. Nada é enviado para fora; o build continua sendo apenas o `publicar-para-mim.bat` local.
- **Validação**: build sem avisos, 59 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.40.0

- **settings.json protegido**: JSON inválido é movido para `settings.json.invalid.*`, limitado a 3 quarentenas, e o app avisa que recomeçou com valores padrão. O erro também entra no relatório local.
- **Validação**: build sem avisos, 59 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.39.0

- **Launcher sem repetição**: perfis de jogo são gravados uma vez, 400 ms após a última alteração; o fechamento do app libera qualquer gravação pendente.
- **Drivers sem acúmulo**: instaladores baixados mantêm o mais recente por fabricante e os com até 30 dias. Processos em execução são preservados. Limpeza ao abrir a aba e antes de baixar.
- **Validação**: build sem avisos, 58 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.38.0

- **Limites de retenção**: benchmarks e histórico de OC guardam 10 registros por teste; log do Stress para em 200 linhas; quarentenas `repair-undo.json.invalid.*` ficam nas 3 mais recentes.
- **Cache de FPS sob controle**: entradas com mais de 7 dias e o excedente de 2.000 são removidos no carregamento e ao fim da varredura; as respostas da varredura são gravadas de uma vez só.
- **erros.log rotacionado**: arquivo ativo até 1 MB, 3 backups numerados e o mesmo cabeçalho usado pelo relatório de erros recentes.
- **Memória de sessão**: PIDs sem apresentação de frames por 5 minutos saem do `FrameMonitor`; timers de GPU e ray tracing são parados em `finally` e no fechamento, mesmo se a medição falhar.
- **Validação**: build sem avisos, 56 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.37.0

- **Snapshot confiável**: `repair-undo.json` passa por validação antes de qualquer reversão. Arquivo corrompido é separado em `repair-undo.invalid.*`; entradas inválidas são removidas com aviso, sem mover pastas ou tocar serviços arbitrários.
- **Reversão parcial consciente**: itens restaurados com sucesso saem da snapshot, o restante é regravado e uma nova tentativa não repete o que já foi feito. Falha ao gravar é informada e o estado em memória continua válido até o app fechar.
- **sc.exe sem palpite**: `START_TYPE`/`STATE` são interpretados de forma estrita; leitura ilegível não vira `DEMAND_START`. Adaptadores com identificador inesperado são ignorados antes de qualquer chamada WMI.
- **Validação**: build sem avisos, 51 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.36.1

- **Bundle sem compressão**: `publicar-para-mim.bat` não comprime mais os assemblies dentro do exe. O arquivo passa de ~87 MB para ~188 MB, mas a memória cai de ~333 MB para ~232 MB e a abertura aquecida de ~1,34 s para ~1,06 s. Continua sendo apenas um pacote local.

## Novidades da v0.36.0

- **Inicialização sob demanda**: bitmap do Bench, sessão ETW do Gargalo e consultas NVML do OC só quando a página abre. Pedidos feitos antes do hardware ficar pronto ficam pendentes e são atendidos ao fim da coleta. Construtor de ~717 ms para ~680 ms.
- **Menos custo recorrente**: health do dashboard com Event Log/registry/SetupDi só com a aba visível; painel de Stress e leitura do Gargalo condicionados à aba ou a uma sessão ativa; leitura lateral da CPU separada do painel completo.
- **Sem escrita redundante**: restaurar a limpeza automática no arranque e alertas sem novidade não chamam mais `Settings.Save()`. O último check WHEA em memória evita regravar `settings.json` a cada 10 s.
- **Perfil completo**: `--profile` passa a medir licença, EULA e cada coleta de hardware; as três chamadas a `WindowsTweaks.All()` viraram uma.
- **Validação**: build sem avisos, 42 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.35.0

- **Corrigir erros em mestre/detalhe**: filtros por categoria, busca com contador e estado vazio; seleção mostra descrição, impacto, alvo e o estado atual lido somente para leitura antes do Enter. Log em `Expander` para não roubar altura da lista.
- **Overlay mais útil**: prévia local com posição, escala, opacidade e métricas escolhidas; controles de opacidade e intervalo de atualização (250/500/1000 ms) aplicados na hora e salvos em `settings.json`. Presets rápidos e layout em duas colunas.
- **Acabamento visual**: padrão de cabeçalho com dica curta nas páginas afetadas, Limpeza reorganizada em duas colunas, privacidade com destaque em Otimização, tooltips na sidebar recolhida e barra ativa mais espessa.
- **Validação**: build sem avisos, 42 testes de lógica, 28 verificações UIAutomation e 19 de regressão de UI.

## Novidades da v0.34.0

- **Página Corrigir erros**: 15 ferramentas de conectividade, dispositivos e reparos do Windows, com confirmação individual por Enter e log de saída.
- **Reversão com R**: serviços, adaptadores de rede e pastas do Windows Update são capturados antes da correção e restaurados da última execução.
- **Privacidade em Otimização**: os cinco ajustes de telemetria e sugestões saíram da Limpeza e agora ficam ao lado dos demais ajustes do Windows, com os mesmos IDs e backup.
- **Validação**: build sem avisos, 42 testes de lógica, 27 verificações UIAutomation e 18 de regressão de UI.

## Novidades da v0.33.0

- **Interface modular**: todas as 24 páginas — incluindo gargalo, overlay, benchmarks, stress test, overclock e Visão geral — agora são UserControls em `Views/`. O `MainWindow.xaml` ficou só com a moldura, a sidebar e a navegação.
- **Estado compartilhado**: `PerfRuntime` concentra sensores, leitura de quadros, benchmarks e as travas de "um teste por vez", injetados nas páginas pela janela.
- **Janela enxuta**: atalhos, elevação, eventos, sidebar e troca de página continuam no host; a lógica de cada aba fica no seu próprio code-behind.
- **Validação**: build sem avisos, 42 testes de lógica, 26 verificações UIAutomation e 17 de regressão de UI.

## Novidades da v0.32.0

- **Página Diagnóstico**: 12 verificações num só lugar — acesso, sensores, vídeo, confiabilidade, integrações e ferramentas.
  Cada linha mostra o valor e o motivo da ausência, sem inventar leitura e sem instalar nada.
- **Leitura em segundo plano**: NVML, D3D12, Event Log e OpenRGB não travam a interface; botão para repetir a checagem.
- **UIA**: 25 verificações; a geometria do diagnóstico é auditada depois que as linhas carregam (86 controles).

## Novidades da v0.31.0

- **Cadeado sem brecha**: restauração em massa, histórico, presets, inicialização e drivers seriais também travam.
  São 48 pontos de entrada protegidos; o estado original de cada controle é preservado.
- **Tooltip explicativo**: botão travado diz que precisa do modo avançado e volta ao tooltip original quando liberado.
- **Cache dos controles**: trocar de página não varre mais a árvore visual inteira.
- **UIA**: 23 verificações, incluindo "Restaurar tudo" travado com dica visível.

## Novidades da v0.30.0

- **Modo avançado**: cadeado na barra de título trava ações permanentes/de alto impacto até confirmação explícita.
  33 controles marcados; o estado original de cada um é preservado ao desativar.
- **Fontes de leitura visíveis**: Sensores mostra LHM, PawnIO, NVML, administrador e o estado da CPU, com o motivo
  quando a temperatura não aparece.
- **UIA** confere o painel de fontes e o travamento/liberação de aplicar OC. A leitura do título passou a reobter a janela
  pelo PID e a esperar a interface responder, sem falsas falhas na abertura.

## Novidades da v0.29.0

- **Menu recolhível**: botão na barra de título expande/recolhe a sidebar; selecionar uma ação da esquerda recolhe sozinho.
- **Barra de ícones**: gerada dos botões reais de navegação (sem duplicar páginas), com tooltip, separadores e destaque vermelho.
- **Estado lembrado**: a preferência fica em `settings.json`; a página atual continua no título mesmo com o menu recolhido.
- **UIAutomation**: 21 verificações, incluindo expandir, escolher aba, confirmar recolhimento e navegar pelos atalhos.

## Novidades da v0.28.0

- **Histórico de alterações** persistido em `settings.json` (no máximo 100 entradas), visível na página Atualizações e
  exportado no relatório. Reaproveita o backup de tweaks que o app já tinha.
- **Restaurar tudo** devolve tweaks, inicialização, ComDB e drivers seriais. Usa os mecanismos de restauração existentes
  e preserva backups de itens que falharam. A confirmação deixa claro o que é permanente.
- **Relatório ampliado**: histórico, alertas, análise de overclock e erros recentes entram no HTML e no JSON.
- **Alertas configuráveis** de WHEA/reset de driver e temperatura da CPU (padrão 90 °C), sem internet e com intervalo
  de 10 minutos entre avisos iguais.
- **EULA local** exibida no primeiro uso, com aceite registrado em `eula.json`; minuta em `Eula.cs` aguardando revisão final.
- **Log global de exceções** para os handlers `async void`, e I/O restante (startup, apps, USB, COM, OpenRGB) movido para
  segundo plano.
- **Correção de UI**: o título da página de Atualizações não aparece mais como "?" por causa do pontinho de update.
- **UIAutomation de verdade**: `testar-uia.ps1` clica nos controles; 19 verificações passaram (18 páginas + EULA).

## Novidades da v0.27.0

- **Abertura enxuta**: nada de Event Log, registro USB/COM ou WHEA antes da janela; a ordem de inicialização foi corrigida
  para criar os sensores antes de navegar (`--page=`).
- **Cache de página (15 s)**: alternar abas não repete WMI/SetupDi/registry. Botões de atualização explícitos ignoram o cache.
- **Event Log compartilhado**: dashboard e PURGEX OC reaproveitam a mesma contagem de WHEA/resets por 60 s; *Analisar meu PC*
  força leitura nova.
- **GPU NVML compartilhada**: 8 leituras por segundo viraram 1; consumo da GPU também vem dessa leitura.
- **Aviso de sensores** verificado a cada 10 s em vez de 1 s.
- **Executável** de ~188 MB para ~83 MB (compressão no single-file). Feed padrão corrigido para `srpapai/purgex`.

## Novidades da v0.26.0

- **Analisador de overclock em PURGEX OC**: botão *Analisar meu PC* gera recomendações concretas (valor inicial, onde
  configurar, por quê e risco) a partir de sensores, WMI, NVML e do histórico de WHEA/resets.
- **Sem mudanças escondidas**: o analisador não escreve em BIOS, registro ou hardware. Há *Copiar passos* e
  *Reiniciar na BIOS* (`shutdown /r /fw`, com confirmação).
- **Ryzen Master detectado**: o caminho do PBO/Curve Optimizer é ajustado para citar o modo avançado do app da AMD;
  memória (EXPO/XMP) permanece na BIOS.
- **Travas de segurança**: WHEA/reset recente, sensores de CPU indisponíveis ou calor excessivo impedem sugestões de
  aumento.

## Novidades da v0.25.0

- **Titular das licenças**: `Srpapai`. Gerador, `LICENSE` e metadados atualizados; chave local reemitida.
- **Identidade documental**: `SECURITY.md` e o autor do integrador de iluminação apontam para o repositório privado
  `srpapai/purgex` (sem e-mail ou link antigo).
- **Assinatura**: `assinar.bat` passou a incluir os executáveis dos pacotes locais `PurgeX-v*`.
- **Layout**: espaçamento dos cards de Limpeza ajustado e comentário obsoleto corrigido. Auditoria de UI sem
  controles invisíveis nem estouro horizontal nas páginas de Limpeza e Otimização.

## Novidades da v0.24.0

- **Limpeza e Otimização separadas por natureza**:
  - A **limpeza automática de memória** saiu de Otimização e passou para o topo de **Limpeza**. O timer agora é
    iniciado no arranque do app, sem depender da abertura da página.
  - **Desempenho visual, serviços em segundo plano, SMB1/Telnet e IE11** saíram de "Ajustes de limpeza" e agora
    ficam em **Otimização**, no card *AJUSTES DE SISTEMA E SEGURANÇA* (categoria `Sistema`). Limpeza ficou com
    arquivos, memória, limpezas rápidas, manutenção e privacidade/telemetria.
  - Os presets continuam iguais: *Máximo desempenho* não desativa serviços e *Economia de bateria* usa `visualfx`.

## Novidades da v0.23.1

- **Caixas de seleção legíveis**: os `ComboBox` da página de Limpeza (intervalo e limiar da limpeza automática)
  e da página de Atualizações agora usam o tema do app. Antes o texto ficava invisível — a caixa parecia vazia,
  mas ainda era selecionável. O item escolhido aparece com o acento vermelho.

## Novidades da v0.23

- **Logo nova**: imagem própria do PURGEX com fundo transparente na barra de título, no tema claro, no selo e no ícone
  do executável (`app.ico` com 7 tamanhos). O gerador `aplicar-logo.ps1` permite trocar a imagem depois.
- **PURGEX ZERO**: o `ZERO` da barra de título agora aparece em vermelho.
- **Acento nos controles ativos**: botão primário, contorno dos botões secundários, item selecionado da sidebar
  (barra lateral vermelha + fundo `#2A1210`), abas, chips, toggles, foco dos campos, slider e barra de progresso
  agora usam o vermelho. Antes o acento aparecia só nos títulos e números.

## Novidades da v0.22

- **Identidade PURGEX ZERO**: o título da janela agora mostra `PURGEX ZERO`; o antigo `EXPLODE` foi removido.
- **Letras em vermelho**: títulos de página, números em destaque e a versão na lateral usam o acento vermelho
  (`#FF5544` no tema escuro e `#C52121` no tema claro). O texto corrido continua branco/cinza.

## Novidades da v0.21

**Tranca de uso**
- PURGEX agora exige ativação: tela inicial mostra o ID da máquina e o campo da chave.
- Chaves offline assinadas com RSA-2048/SHA-256; sem chave válida o aplicativo não abre.
- Gerador `gerar-licenca.ps1`: chave perpétua ou com expiração (`-Days`), opção `-Install` para ativar neste PC.
- Chave privada fica fora do pacote (`licenca-privada.xml`, no `.gitignore`). Para vender, guarde-a bem.

## Novidades da v0.20

**Página de atualizações**
- Novo item **Atualizações** no topo da sidebar: versão instalada, versão publicada, última verificação e resultado em texto claro.
- Botões **VERIFICAR AGORA** e **ABRIR SITE**. O botão antigo da lateral agora abre a página e já consulta.
- Avisos automáticos: verificar ao abrir o app, frequência (6 h / 12 h / 24 h / 7 dias) e notificação quando houver versão nova.
- Um ponto **●** aparece na sidebar enquanto houver versão mais recente disponível.

**Para quem distribui**
- Campo **Canal de atualização**: aponte a consulta para o seu repositório de releases (`.../releases/latest`).
- `publicar-para-mim.bat` aceita a URL como 2º argumento e grava `update-feed.txt` no pacote; sem URL, grava `sem-update.txt`
  e a verificação fica desativada. A escolha feita dentro do app sempre vence o padrão do build.
- 31 testes automatizados e 15 páginas no teste de regressão de UI (agora inclui Atualizações).

## Novidades da v0.19

**Instalação e atualização**
- Novo pacote `PurgeX-instalador.zip`: `instalar.bat` copia o app para `Program Files`, cria atalhos e o registro de desinstalação.
- `desinstalar.bat` remove arquivos e atalhos; por padrão mantém configurações, backups e histórico em `%AppData%\PurgeX`.
- Botão **VERIFICAR ATUALIZAÇÃO** na lateral: consulta a última release do GitHub e avisa quando há versão nova.
  Nada é baixado ou executado automaticamente. A versão mostrada na lateral agora vem do assembly (não é mais texto fixo).
- `publicar-para-mim.bat` gera um build pessoal sem git, sem upload e sem consulta ao GitHub (`sem-update.txt`).

**Qualidade e distribuição**
- `testar-ui.bat` renderiza 14 páginas com `--page=` + `--screenshot=` e falha se alguma tela ficar em branco ou o app travar.
- 29 testes automatizados, incluindo mapeamento página→sidebar e comparação de versões.
- `assinar.bat` cobre os executáveis de 64 e 32 bits, aceita certificado na loja ou PFX e verifica cada assinatura.
- `verificar-assinatura.bat` confere assinatura e SHA-256 de qualquer `.exe` recebido.
- Corrigido no workflow: o `.exe` x86 agora é renomeado **antes** de ser assinado (antes a assinatura ia para o arquivo errado).

## Novidades da v0.18

**Otimização e limpeza separadas**
- Otimização agora em seções colapsáveis: *MEMÓRIA RAM*, *PROGRAMAS E AJUSTES DO WINDOWS* e *PRESETS*.
- PURGEX LIMPEZA concentra todas as limpezas, incluindo as rápidas (DNS, área de transferência, Explorer, lixeira,
  pontos de restauração) e a manutenção do sistema (SFC/DISM).

**Manutenção com progresso de verdade**
- SFC e DISM mostram a saída linha a linha, barra de progresso, percentual e tempo decorrido; o log rola sem travar a janela.
- Novo botão **CANCELAR** encerra o comando e seus processos filhos; código de saída diferente de zero gera aviso no log.

**Auto-clean mais esperto**
- Só limpa a memória quando o uso de RAM passa do limite escolhido (60/70/80/90%) e nunca durante jogos em tela cheia,
  benchmarks, PURGEX BENCH ou testes de estresse.
- A detecção de jogo varre todas as janelas visíveis e usa o monitor de cada uma; a limpeza em si roda em segundo plano,
  sem travar a interface.

**Presets com impacto claro**
- *Otimizar para jogos* mexe só nos ajustes de jogo; hibernação e CompactOS ficam só em *Máximo desempenho*.
- *Economia de bateria* agora inclui as animações (`visualfx`).
- Antes de aplicar um preset, uma confirmação lista exatamente o que será alterado e lembra que é reversível.

**Falhas visíveis**
- Presets, restauração, limpeza automática e limpezas rápidas mostram o que falhou e por quê, em vez de reportar sucesso.
- `settings.json` agora é gravado de forma atômica (`.tmp` + troca), protegendo os backups dos ajustes.

**Histórico/undo por ação**
- Presets e ajustes individuais aparecem em *HISTÓRICO DE AÇÕES*.
- **Desfazer última ação** volta só ao estado anterior daquela ação; *Restaurar originais* continua desfazendo tudo.

**Qualidade e distribuição**
- Build sem avisos de nulabilidade.
- 26 testes automatizados (`PurgeX.Tests`) passam a rodar antes de cada publicação.
- Script de assinatura (`assinar.bat`) e etapa opcional no GitHub Actions com certificado de código.

## Novidades da v0.17

**Correções e melhorias pedidas pela comunidade**
- **Clock da CPU (#13):** a Visão Geral, o overlay e o PURGEX BENCH agora mostram o clock dos núcleos que estão trabalhando
  (carga a partir de 10%), como o Gerenciador de Tarefas, em vez da média de todos os núcleos, que caía por causa dos parados.
- **Stress test (#7):** o registro agora é redimensionável (arraste a divisória entre o gráfico e o registro) e mostra CPU, GPU e RAM da máquina.
- **Sistema (#7):** a data de instalação do Windows aparece em Sistema operacional, e Placa-mãe e BIOS ganhou o bloco
  "Computador / notebook" com fabricante, modelo, família e SKU (útil em notebooks Acer Nitro e outros que só trazem um código na placa-mãe).
- **Discos (#7):** novo teste de **setores defeituosos**, só leitura (modo rápido de 10% ou completo), com cancelamento.
- **Janela maximizada (#7):** não fica mais atrás da barra de tarefas, em qualquer lado da tela.
- **Segurança (#5):** `SECURITY.md` com canal privado para relatar vulnerabilidades, e `SHA256SUMS.txt` em cada release.
- **Windows 32 bits (#6):** as releases trazem também `PurgeX-x86.exe` (experimental: sensores de CPU, ray tracing e
  iluminação Corsair podem não estar disponíveis em 32 bits).

## Novidades da v0.16

**Nova página · PURGEX FERRAMENTAS › Inicialização**
- Lista os programas que abrem junto com o Windows: chaves Run do registro (usuário, todos os usuários, 32 e 64 bits)
  e pastas Inicializar, com descrição, fabricante e aviso quando o arquivo do programa não existe mais.
- Interruptor para ativar/desativar, igual ao Gerenciador de Tarefas: a entrada continua lá e pode ser religada.
- Botão **REMOVER** com confirmação; o programa continua instalado e tudo pode ser desfeito em **Restaurar removidos**.

**Nova página · PURGEX FERRAMENTAS › Instalar apps**
- Os essenciais depois de formatar o PC: Steam, Google Chrome, Discord, Lightshot, 7-Zip, WinRAR e VLC.
- Instala pelo winget (instalador de pacotes da Microsoft que já vem no Windows): versão oficial mais recente,
  sem janelas, um app de cada vez, com o resultado de cada um na lista.
- Mostra o que já está instalado; se o winget ainda não existir (PC recém-formatado), um botão abre a Microsoft Store
  para atualizar o "Instalador de Aplicativo".

**Nova categoria · PURGEX MAKER** (Arduino, ESP32 e conversores USB-serial)
- **Portas COM**: a limpeza de dispositivos fantasmas e de números COM presos saiu de Otimização e ganhou página própria.
- **Drivers seriais**: diagnóstico das placas com CH340/CH341, CP2102/CP210x, FTDI, Prolific PL2303 e Arduino
  (sem driver, código 10, código 43, FTDI falsificado travado em PID 0000), com a orientação de cada caso.
- **REINSTALAR** remove o dispositivo e faz o Windows detectar de novo com o melhor driver.
- Lista as versões de driver guardadas no Windows para cada chip, com **REMOVER** (backup antes): volta para uma versão
  anterior quando a nova não funciona com clones, ou desinstala de vez. **Restaurar removidos** desfaz.
- **Drivers incluídos no app**: CH340 4.0, CP210x 11.6, FTDI 2.12.36.20 e Arduino, oficiais e assinados, instalam sem internet
  (ideal logo depois de formatar), com a placa conectada ou não. Também abre a página oficial de cada fabricante.
- **Arduino IDE**: instalar/atualizar pelo winget, fechar programas que prendem a porta COM e limpar o cache de índices
  quando a IDE trava em "Downloading index".

**Novo benchmark · Ray tracing (GPU)**
- Teste em Direct3D 12 com DXR 1.1 que usa os núcleos de ray tracing (RTX 20+, Radeon RX 6000+, Intel Arc): 4 mil objetos,
  reflexos de reflexos, sombras suaves, oclusão de ambiente e iluminação indireta, com a cena refeita a cada frame.
- Feito para comparar com confiança: aquecimento sem medir, 3 passadas iguais, nota pela mediana e variação entre passadas
  (selo de "resultado confiável" abaixo de 3%); tempo de frame medido pelo relógio da própria GPU.
- Presets Normal, Alta e Extrema em 1080p, 1440p e 4K; histórico comparando só resultados do mesmo preset e resolução.
- Referência: RX 9070, Alta 1440p = 878 pts (87,8 FPS), variação 0,5%.

**Overlay personalizável**
- Na aba Overlay, escolha o que aparece: FPS, frametime, 1% low, gráfico; GPU (uso, temperatura, hotspot, clock do núcleo,
  clock da memória, consumo, tensão, ventoinha, limitador NVIDIA); VRAM (usada, %, temperatura); CPU (uso, núcleo mais
  ocupado, temperatura, clock médio, clock máximo, consumo); RAM (GB, %); nome do jogo e hora. Atalhos SÓ FPS, PADRÃO e TUDO.
- Cada componente vira uma linha só com os itens escolhidos; a escolha fica salva e vale na hora.

**PURGEX JOGOS**
- Novo atalho em Extras: **-allow_third_party_software** (CS2), que libera captura de jogo do OBS, ReShade e overlays
  bloqueados pelo modo confiável; o aviso sobre o Fator de Confiança aparece ao passar o mouse.

**Abertura mais rápida**
- A janela aparece em ~0,5 s (antes ~4,6 s). Informações do sistema, sensores e placa de vídeo carregam em paralelo,
  em segundo plano, e cada página é preenchida quando a sua parte fica pronta.
- O aviso "sem sensor da CPU" não aparece mais por engano enquanto o hardware ainda está sendo detectado.

**Correção · Overlay de jogos**
- O overlay agora fica por cima de jogos em janela sem borda que também se marcam como "sempre no topo"
  (ex.: GTA V e Cyberpunk 2077), inclusive depois de Alt+Tab.
- Aparece no monitor onde o jogo está, não só no monitor principal.
