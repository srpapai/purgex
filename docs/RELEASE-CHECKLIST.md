# Checklist de release PurgeX

Use antes de publicar uma versão.

## Código e testes
- [ ] `dotnet run --project PurgeX.Tests/PurgeX.Tests.csproj -c Release` passou.
- [ ] `testar-uia.ps1` passou em sessão Windows interativa/desbloqueada (ou workflow `UIA smoke` validado).
- [ ] Mudanças de UI/mascote/overlay revisadas manualmente.

## Pacote
- [ ] Versão atualizada em `PurgeX.csproj`.
- [ ] Build/publish gerado com `publicar-para-mim.bat` ou fluxo equivalente.
- [ ] `update-feed.txt` aponta para o feed correto.
- [ ] `SHA256.txt` gerado.
- [ ] Assinatura aplicada (`assinar-para-mim.ps1` ou Azure).

## Instalação e publicação
- [ ] Instalado localmente e smoke manual ok.
- [ ] Commit/tag criados.
- [ ] Push em `master`.
- [ ] GitHub Release criada com `.zip` e notas.

## Pós-release
- [ ] `update-feed`/latest release resolve corretamente.
- [ ] Secrets não foram incluídos em arquivos, logs ou release.
