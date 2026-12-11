# ADR 0006 · Produção numa VPS

- **Status:** aceita
- **Data:** 11/12/2026

## Contexto

A Fase 6 põe o Atendente no ar para a primeira clínica. São quatro peças: a Api com os workers no mesmo processo, o PostgreSQL, HTTPS com domínio próprio e backup. As opções eram serviços gerenciados de nuvem (aplicação e banco como serviço, na região do Brasil) ou uma VPS Linux em São Paulo com tudo em contêineres.

Com poucas clínicas, o volume é baixo: algumas mensagens por minuto nos horários de pico. O custo fixo pesa mais que a escala, e o serviço gerenciado de banco sozinho custa mais que a VPS inteira.

## Decisão

Rodar em produção numa VPS Linux em São Paulo com Docker Compose (`deploy/compose.yaml`): Caddy na frente com HTTPS automático, a Api e o PostgreSQL numa rede interna sem portas publicadas, e um contêiner que aplica as migrations antes de a Api subir. Backup diário por script (`pg_dump` e as chaves do Data Protection), com cópia criptografada fora do servidor pelo rclone. O passo a passo está em [deploy.md](../deploy.md).

## Consequências

- Custo fixo baixo e previsível, sem cobrança por uso de banco, rede ou armazenamento separada.
- A mesma imagem e o mesmo compose rodam em qualquer servidor com Docker: trocar de provedor é restaurar o backup em outro lugar.
- O que um serviço gerenciado faria fica por nossa conta: atualizações do sistema, firewall, backup, teste de restauração e monitoramento. O deploy documenta cada um, e os alertas ao operador (Telegram) cobrem falhas da aplicação.
- Um servidor só: sem alta disponibilidade. Uma pane da VPS para o atendimento até ela voltar ou o backup ser restaurado em outra. A Meta reenvia os webhooks por dias, então as mensagens recebidas no período não se perdem.
- O banco fica no mesmo servidor da Api, sem réplica. O backup diário limita a perda a um dia no pior caso.
- Se o número de clínicas crescer a ponto de um servidor não dar conta, a mudança para serviços gerenciados vira uma nova ADR. Nada no código depende da VPS: a configuração entra toda por variáveis de ambiente.
