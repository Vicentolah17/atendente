# ADR 0002 · Multi-tenant por coluna ClinicaId

- **Status:** aceita
- **Data:** 06/12/2026

## Contexto

Uma mesma instância do Atendente atende várias clínicas. Os dados de pacientes são sensíveis (LGPD): uma clínica nunca pode ver nem alterar o dado de outra. As opções eram um banco por clínica, um schema por clínica ou um banco único com uma coluna identificando a clínica.

## Decisão

Banco único, schema único, com coluna `ClinicaId` em toda tabela que pertence a uma clínica. O isolamento é garantido em camadas:

- `ITenantContext` com o tenant da requisição ou da mensagem processada. Acessar sem tenant definido lança exceção.
- Filtro global do EF Core aplicando `WHERE ClinicaId = tenant atual` em toda entidade de tenant.
- Interceptor de `SaveChanges` que preenche a `ClinicaId` e bloqueia gravação em outro tenant.
- Testes de integração com PostgreSQL real provando que a clínica A não lê nem altera dado da clínica B.

## Consequências

- Uma migration, um backup e uma conexão para todas as clínicas: operação barata, adequada ao porte do MVP.
- O isolamento depende do código estar certo, não de uma barreira física. Por isso os testes de isolamento são obrigatórios e rodam no CI.
- Consultas que precisam passar por cima do filtro (como achar a clínica pelo `phone_number_id` no webhook) ficam explícitas e restritas a tabelas sem dado de paciente.
- Se uma clínica exigir banco próprio no futuro, a troca é possível, mas cara.
