# Confiabilidade dos anexos — spec e tickets

Base: a61a01b. Escopo: NF/recebimento, comprovantes, medições, lotes de documentos e cotação.
Preservar perfis, saldos, aprovação parcial, frete, histórico e um anexo vigente por orçamento/fornecedor.
Não alterar schema, migrations ou registros históricos. Não criar documentos de teste em PRD.

## DOC-01 — Nota Fiscal no recebimento (alta)
- Enviar PDF/JPG/JPEG/PNG até 10 MB com o recebimento, inclusive quando o navegador não informa MIME.
- Rejeitar vazio, extensão inválida e MIME incompatível. Aceitar MIME genérico somente para extensão permitida.
- Persistir recebimento, quantidades e vínculo da NF no mesmo SaveChanges; falha não deve registrar recebimento incompleto.
- Não confiar em chaves/nome enviados no JSON; metadados são atribuídos pelo controller após upload privado.
- Exibir nome selecionado e erro amigável; bloquear clique repetido durante envio.
- Validar multipart real, download dos mesmos bytes, parcial, ausência de NF e permissões Admin/Almoxarife; Compras/Financeiro recebem 403.

## DOC-02 — Comprovantes na OS (alta)
- Mover seletor de comprovantes de Nova medição para Registrar pagamento, incluindo antecipação.
- Seleção, remoção da seleção e envio devem atingir o pagamento correspondente.

## DOC-03 — Pagamento salvo e upload falho (alta)
- OC e OS devem reter ID do pagamento salvo; repetir reenvia exclusivamente anexos.
- Bloquear edição dos dados financeiros nessa fase; permitir cancelar/fechar sem novo pagamento.
- Oferecer Anexar comprovantes no histórico do pagamento para recuperar o envio mesmo depois de recarregar a página, sem chamar pay novamente.
- Informar que o pagamento foi registrado e apenas o anexo falhou. Atualizar saldos/histórico.
- Validar dois cliques sequenciais com falha injetada: um pagamento e duas tentativas de upload.

## DOC-04 — Medição salva e upload falho (alta)
- Repetir após falha deve reenviar anexos para a mesma medição, sem criar/atualizar novamente.
- Recarregar saldos e bloquear edição da medição enquanto retentativa de anexos estiver pendente.
- Permitir retomar o envio pelo cartão da medição existente; abrir exclusivamente anexos, sem reenviar dados da medição.
- Validar uma criação para duas tentativas de upload; cancelar não desfaz medição já salva.

## DOC-05 — Integridade de lotes (alta)
- Anexos gerais da OS, pagamentos OC/OS, medições e adendos: validar todos os arquivos antes do primeiro upload.
- Usar transação de metadados para o lote: falha em qualquer arquivo desfaz os vínculos do lote.
- Limpeza nunca deve deixar metadado apontando para objeto removido; documentos anteriores não são afetados.
- Testar falha no segundo upload e falha de persistência com banco de teste isolado.

## DOC-06 — Limites consistentes (média)
- Manter 10 MiB por arquivo; permitir até 70 MiB de arquivos por lote e 80 MiB por requisição, reservando espaço para multipart.
- Aplicar frontend/backend, mostrar limite total e validar 4 arquivos de 8 MiB.
- Preservar formatos e permissões específicos de cada módulo.

## DOC-07 — Remoção por status (média)
- Cotação em elaboração: anexar, substituir, remover, visualizar e baixar.
- Aguardando aprovação: anexar/substituir, visualizar/baixar; não remover nem reiniciar aprovação.
- Aprovação final: somente visualizar/baixar. Aplicar no backend e frontend.
- Preservar histórico e proteção concorrente por fornecedor.

## DOC-08 — Pré-visualização na cotação e aprovação (média)
- Botão com olho, modal responsivo, nome, fechar, download, zoom e navegação PDF.
- Usar endpoint autenticado, sem URL pública, credencial, aba nova ou envio a serviço externo.
- PDF e imagens suportados; demais formatos mostram download. Falha de renderização preserva download.
- Reutilizar implementação local de preview existente, sem sobrescrever alterações locais.

## Entrega e validação
Os tickets DOC-01 a DOC-08 estão implementados. A entrega exige:
- Checks de armazenamento, cotação, PDFs, frontend e backend.
- Builds Linux das imagens e revisão do diff; sem migration.
- Commit/push e deploy Railway confirmados, sem testes que criem registros em PRD.
- Registro separado do resultado da execução e das limitações de validação. A conferência visual em navegador/dispositivos reais permanece pendente quando o navegador de automação estiver indisponível.

Falhas reproduzidas antes da correção: relatório output/attachment-audit-a61a01b.json no workspace principal.
