# Comportamento compartilhado — materiais e fornecedores

Fonte das regras de negócio: `AGENTS.MD` e os casos de uso em `SGE.Application`. O backend continua responsável por autorização, estados, limites e integridade.

| Capability | Canonical owner | Source of truth | Allowed variants | Verification |
|---|---|---|---|---|
| Select/Listbox | `frontend/src/app/shared/selection/search-select.component.ts` e Angular Material Autocomplete | Este contrato, `DESIGN.md` | Material por descrição/código; fornecedor por nome/documento | `frontend/scripts/check-search-select.mjs` |
| Form | Angular Reactive Forms / ControlValueAccessor | Formulários existentes e DTOs | Valor por ID; texto livre não constitui seleção; touched/disabled/reset preservados | `frontend/scripts/check-search-select.mjs` |
| Toast | `frontend/src/app/shared/feedback/toast.service.ts` | Feedback compartilhado existente | sucesso, informação, erro | `frontend/scripts/check-quotation-approval.mjs` |
| CRUD | Services Angular e controllers ASP.NET existentes | `AGENTS.MD` e `SGE.Application` | Navegação e feedback existentes preservados | `backend/SGE.API.QuotationChecks`, `backend/SGE.API.SupplierChecks` |

As quatro seleções de material/fornecedor (criação e detalhe da solicitação, cotação e geração da OS) compartilham ordenação alfabética pt-BR e pesquisa local sem diferença de acentos ou caixa. Correspondências por prefixo precedem palavras contidas; sem pesquisa, a lista é A–Z. A pesquisa transitória não é persistida na URL.

O popup acompanha a largura do campo, tem altura limitada e posicionamento do Angular Material/CDK. Setas navegam, Enter seleciona, Escape fecha e Tab segue a ordem do formulário. Texto sem escolha não é enviado como ID. A ação Limpar remove o valor e retorna o foco ao campo. Nenhum resultado é anunciado em português. Carregamento e erro de dados permanecem nos estados já existentes das telas.

Adicionar anexo é independente da edição do orçamento: Compras/Administrador podem incluir durante rascunho e nas duas aprovações pendentes. Aprovação final bloqueia novas inclusões; leitura/download e os aprovadores já registrados permanecem. A regra vem de `Quotation.CanAddAttachments` e `QuotationController`.

Fornecedor duplicado produz conflito amigável (409) e conserva os campos para correção. A checagem local antecipa o erro; a normalização e o índice único existentes no backend decidem o resultado, inclusive em requisições simultâneas. Registros históricos não são excluídos nem mesclados.
