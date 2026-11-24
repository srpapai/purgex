# Política de segurança

Obrigado por ajudar a manter o PURGEX seguro. O programa roda como administrador e mexe em drivers, serviços e
configurações do Windows, então levamos relatos de segurança a sério.

## Como reportar uma vulnerabilidade

**Não abra uma issue pública com os detalhes.** Use um destes canais privados:

1. **Relato privado do GitHub (preferido):** na aba **Security** do repositório, clique em **Report a vulnerability**.
2. **E-mail:** gustavo@resethub.com.br, com o assunto `[SEGURANÇA] PURGEX`.

Inclua, se possível: versão do programa, passos para reproduzir, o impacto que você enxergou e, se tiver, uma sugestão de correção.

## O que esperar

- Confirmamos o recebimento em até **7 dias**.
- Avaliamos e respondemos com um plano em até **30 dias**.
- Quando a correção sair, publicamos uma nova versão e damos o crédito a você (se quiser).

## Versões que recebem correções

Apenas a **versão mais recente** publicada em [Releases](../../releases/latest).

## Sobre alertas de antivírus

O PURGEX usa funções administrativas do Windows (sensores, drivers, ajustes de sistema), o que pode gerar falsos positivos
em alguns antivírus. Quando o certificado de assinatura está configurado, os executáveis das releases são assinados com
carimbo de data/hora; sem ele, o build segue sem assinatura e o log do GitHub Actions avisa. De todo modo, confira sempre
o arquivo baixado: rode `verificar-assinatura.bat .\PurgeX.exe` (quando o Windows SDK estiver instalado) e compare o
SHA-256 com o `SHA256SUMS.txt` anexado à release. O código-fonte completo está neste repositório.

## Sobre a verificação de atualização

A página **Atualizações** faz uma consulta de leitura à API pública do GitHub (ou ao canal configurado por quem distribui
o app). Nenhum dado do computador é enviado, nada é baixado e nada é executado automaticamente: quando há versão nova,
o app apenas avisa e abre a página de download no navegador se você clicar em **ABRIR SITE**. A verificação pode ser
desativada na própria página ou com o arquivo `sem-update.txt` ao lado do `.exe`.
