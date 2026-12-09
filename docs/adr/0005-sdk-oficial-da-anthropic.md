# ADR 0005 · SDK oficial da Anthropic para C#

- **Status:** aceita
- **Data:** 08/12/2026

## Contexto

O agente chama a Messages API da Anthropic com uso de ferramentas. Há dois caminhos: escrever o cliente HTTP à mão, como foi feito com a WhatsApp Cloud API (ADR 0003), ou usar o SDK oficial da Anthropic para C# (pacote `Anthropic` no NuGet).

A API muda com frequência: blocos de raciocínio que precisam voltar intactos no loop de ferramentas, novos motivos de parada, versões de API com mudanças de cabeçalho. Na versão `2026-10-21`, por exemplo, a chave passou a ir em `Authorization: Bearer` no lugar de `X-Api-Key`.

## Decisão

Usar o SDK oficial, na versão estável, dentro da Infrastructure (`AnthropicLlmClient`), atrás da porta `ILlmClient` da Application. O `HttpClient` continua vindo do `IHttpClientFactory` e é entregue ao SDK. A Application não conhece nenhum tipo do SDK: pedidos, blocos e respostas são tipos próprios (`PedidoLlm`, `BlocoLlm`, `RespostaLlm`).

## Consequências

- O formato das requisições, os cabeçalhos de versão e autenticação e as novas tentativas em erros passageiros (429, 5xx, rede) ficam com o SDK, que acompanha a API.
- Atualizar a versão da API é atualizar o pacote (a major do SDK fixa a versão da API), com os testes do cliente conferindo o JSON enviado.
- Os testes não chamam a Anthropic: um `HttpMessageHandler` falso responde no lugar dela, e o SDK roda de verdade.
- Trocar de provedor de IA é escrever outra implementação de `ILlmClient`; o resto do sistema não muda.
- Uma dependência externa a mais, com versão fixada em `Directory.Packages.props`.
