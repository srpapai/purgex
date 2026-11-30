# Planos (Stark)

Estrutura leve de planejamento adaptada ao fluxo da Stark: **fatiar, delegar, monitorar, verificar e sintetizar**.

## Quando usar
- Tarefas com várias etapas, dependências ou validação.
- Mudanças que precisam de slices paralelos com checkpoints.
- Trabalho que pode bater no limite de passos se feito em uma tacada só.

## Estrutura
- egistry.md — quadro vivo de planos/fatias.
- 	emplates/slice-plan.md — modelo de fatia.
- 	emplates/closure.md — modelo de fechamento/verificação.
- rchive/ — opcional, para planos fechados.

## Regras
1. **Stark orquestra; workers executam.** Sem edição pesada pela Stark.
2. **Fatia pequena e clara.** Um objetivo, escopo, entradas, saída, checkpoint.
3. **Checkpoint obrigatório** em fatias reais: Goal, Done, Remaining, Decisions, Files touched, Blocker.
4. **Dependências explícitas.** Paralelo só quando independente; máx. 4 subagents simultâneos.
5. **Recuperação:** worker novo com estado compactado; máx. 3 tentativas por fatia.
6. **Fechamento honesto.** Só marcar concluído com evidência (build/testes/checkpoint/release/review). Erro não se esconde.

## Status sugeridos
proposed | ready | running | partial | blocked | done | cancelled
"@ | Set-Content -Path "C:\Users\lyona\OneDrive\Documentos\Novo painel\ResetExplode-latest\plans\README.md" -Encoding UTF8

@"
# Registry de planos

Quadro vivo. Não duplicar detalhes grandes — linkar checkpoint/plano.

| id | objetivo | status | agente/sessão | checkpoint | depends_on | notas |
|---|---|---|---|---|---|---|
|  |  |  |  |  |  |  |

## Regras rápidas
- Atualizar status ao despachar, receber resultado e fechar.
- locked: registrar motivo e próximo passo.
- Fechado: mover para seção abaixo ou para rchive/.

## Fechados
| id | objetivo | evidência | data | notas |
|---|---|---|---|---|
|  |  |  |  |  |
