# ADR 0003 · WhatsApp Cloud API oficial

- **Status:** aceita
- **Data:** 06/12/2026

## Contexto

O canal do produto é o WhatsApp. Existem três caminhos: bibliotecas não oficiais que simulam o WhatsApp Web (Baileys, venom, whatsapp-web.js), provedores intermediários (BSPs) que revendem a API oficial, ou a WhatsApp Cloud API direto da Meta.

## Decisão

Integrar direto com a WhatsApp Cloud API da Meta, por um `HttpClient` tipado na Infrastructure, atrás da porta `IWhatsAppGateway` da Application. Cada clínica tem a própria conta da Meta e um número dedicado em nome dela.

## Consequências

- Sem risco de banimento do número por uso de automação não oficial, que seria fatal para a clínica.
- Sem a margem cobrada por intermediários. O custo é o da tabela da Meta, por mensagem e categoria.
- O webhook precisa de HTTPS público e validação da assinatura `X-Hub-Signature-256` em toda requisição.
- Fora da janela de 24 horas só é possível enviar templates aprovados pela Meta, o que molda o handoff e o retorno ao paciente.
- O cadastro de cada clínica na Meta (verificação da empresa, número, token) é manual no MVP.
