# ADR 0004 · Fila no PostgreSQL

- **Status:** aceita
- **Data:** 06/12/2026

## Contexto

A Meta espera que o webhook responda rápido e reenvia a mensagem quando isso não acontece. Já a resposta do agente é lenta: chama a IA, executa ferramentas e envia pela Cloud API. Por isso o trabalho precisa ir para uma fila. As opções eram Redis, um broker (RabbitMQ), Hangfire ou uma tabela no próprio PostgreSQL.

## Decisão

Usar uma tabela `MensagemEntrada` no PostgreSQL como fila. O webhook grava a mensagem com status Pendente e responde 200. Um `BackgroundService` lê a fila com `SELECT ... FOR UPDATE SKIP LOCKED`, processa uma mensagem por escopo de injeção de dependência e controla status, tentativas e próximo processamento (espera crescente). O `wamid` tem índice único para descartar reenvios da Meta.

## Consequências

- Nenhuma peça extra de infraestrutura para hospedar, monitorar e pagar no MVP.
- Gravar a mensagem e os dados do atendimento acontece no mesmo banco e na mesma transação, sem risco de um lado gravar e o outro não.
- `SKIP LOCKED` permite mais de um worker sem processar a mesma mensagem duas vezes.
- A leitura é por consulta periódica (polling), com alguns segundos de atraso, aceitável para atendimento por WhatsApp.
- A vazão é menor que a de um broker dedicado. Se o volume crescer muito, a troca fica isolada na Infrastructure e vira uma nova ADR.
