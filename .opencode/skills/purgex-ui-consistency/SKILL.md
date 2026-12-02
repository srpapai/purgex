---
name: PurgeX UI Consistency Audit
description: Audita consistência visual de UI no PurgeX (WPF/XAML) usando Theme.xaml como fonte da verdade, gramática Dashboard e restrições do projeto. Use quando revisar páginas XAML, validar cores/estilos, checar acessibilidade WPF ou antes de publicar mudanças visuais.
---

# PurgeX UI Consistency Audit

Skill de **auditoria somente leitura** para verificar consistência visual no PurgeX. Não corrige automaticamente; reporta achados com evidência.

## Quando usar

- Ao revisar ou criar páginas em `Views/*.xaml` e estilos relacionados.
- Antes de publicar mudanças visuais (build/release).
- Quando houver dúvida sobre cor, brush, estilo, contraste ou acessibilidade.
- Quando quiser confirmar que uma mudança respeita o Theme.xaml e a gramática Dashboard.

## Fonte da verdade

- `Theme.xaml` é a fonte da verdade para brushes, estilos e tokens visuais.
- O `ThemeManager` reescreve recursos em runtime para temas Dark/Warm; não assumir cor fixa fora do tema.
- Preferir `DynamicResource` para brushes/tokens do tema. Evitar hex hardcoded em páginas.

## Gramática de cores (Dashboard)

Usar apenas brushes existentes e semântica:

| Semântica | Uso esperado |
|---|---|
| 🔵 Info | Informação/neutro informativo |
| 🟢 Success | Sucesso/estado ok |
| 🟠 Warn | Atenção/risco |
| 🔴 Accent | Destaque/ação principal/ativo |
| ⚪ Muted/Faint | Texto secundário, suporte, desabilitado visual |

**Regras:**
- Não inventar cor/hex novo.
- Não usar hex hardcoded quando houver brush equivalente no `Theme.xaml`.
- Verificar se a cor escolhida comunica a semântica correta (ex.: erro/atenção não deve parecer sucesso).

## Checklist de consistência visual

### 1) Cores e brushes
- [ ] Há hex hardcoded (`#...`) em XAML/C# de view? Se sim, é exceção justificada?
- [ ] Brushes usam `DynamicResource` quando vêm do tema?
- [ ] A semântica Info/Success/Warn/Accent/Muted/Faint está correta?
- [ ] Estados selecionado/hover/disabled usam brushes existentes.

### 2) Componentes e estilos
- [ ] `SectionLabel`, `CardBorder`, `StatusCard`, `Chip`/`FilterChip`, `NavGroup`/`NavSubHeader` seguem o padrão do `Theme.xaml`.
- [ ] Não há estilo órfão (definido e não usado) ou duplicado sem motivo.
- [ ] Não foi criado `Expander` novo.
- [ ] Não há duplicação de setters/templates que já existem no tema.

### 3) Layout e legibilidade
- [ ] Texto importante não usa tamanho menor que 11px sem justificativa forte.
- [ ] Espaçamento, margem e hierarquia visual são consistentes com páginas próximas.
- [ ] Estados vazios, loading, erro e sucesso são claros.

### 4) Acessibilidade WPF (adaptação prática)
- [ ] Controles interativos têm `FocusVisualStyle` ou foco visível equivalente.
- [ ] `AutomationProperties.Name`/rótulos úteis onde o conteúdo visual não basta.
- [ ] Contraste parece adequado para Dark/Warm; sinalizar risco quando duvidoso.
- [ ] Alvo de clique/toque não é pequeno demais.
- [ ] Não alegar conformidade WCAG web completa; reportar como verificação prática WPF.

## Restrições intocáveis

Não sugerir nem aplicar mudanças em:
- Hotkeys
- Tray
- Licença
- Otimização/desfazer

Também não:
- Criar `Expander` novo.
- Inventar hex/brush novo.
- Duplicar código/estilo sem necessidade.

## Como auditar

1. **Defina escopo**: página(s), componente(s) ou diff.
2. **Colete evidências**: leia `Theme.xaml` e os XAMLs alvo. Busque `#`, `Foreground=`, `Background=`, `BorderBrush=`, `Style="{StaticResource ...}"`, `AutomationProperties`.
3. **Compare com padrão**: confirme se o uso bate com Theme.xaml e gramática Dashboard.
4. **Classifique achados**: Alta/Média/Baixa, com motivo e impacto.
5. **Reporte com honestidade**: diga o que foi verificado e o que não foi (ex.: não vi renderização real, não medi contraste pixel a pixel).

## Formato de saída

Comece com uma frase de conclusão. Depois use:

## 🧭 Resumo
- Escopo auditado
- Estado geral

## 🔎 Achados
| Severidade | Arquivo:linha | Achado | Evidência | Recomendação segura |
|---|---|---|---|---|
| Alta/Média/Baixa | `Views/Exemplo.xaml:123` | ... | ... | ... |

## ✅ Pontos positivos
- O que já está consistente.

## ⚠️ Não verificado
- Limites da auditoria (render, Dark/Warm real, medição exata, etc.).

## Checkpoint (quando usado em tarefa)
Incluir campos exatos:
- `Goal`
- `Done`
- `Remaining`
- `Decisions`
- `Files touched`
- `Blocker`

## Exemplo de achado

| Severidade | Arquivo:linha | Achado | Evidência | Recomendação segura |
|---|---|---|---|---|
| Média | `Views/Exemplo.xaml:42` | Hex hardcoded em texto secundário | `Foreground="#777777"` | Trocar por brush existente `Muted`/`Faint` do `Theme.xaml`, se semanticamente correto. |

## Critério de qualidade

Uma auditoria boa é:
- **Específica**: aponta `arquivo:linha`.
- **Segura**: respeita restrições do PurgeX.
- **Honesta**: separa fato verificado de suposição.
- **Útil**: recomenda correção pequena e consistente com o tema.
