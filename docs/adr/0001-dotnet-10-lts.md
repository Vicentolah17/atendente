# ADR 0001 · .NET 10 LTS

- **Status:** aceita
- **Data:** 06/12/2026

## Contexto

O Atendente vai rodar em produção para clínicas pagantes por anos. Hoje existem duas versões atuais do .NET: o 10, que é LTS (suporte longo, até novembro de 2028), e o 11, que é STS (suporte padrão, mais curto). A máquina de desenvolvimento tem as duas instaladas.

## Decisão

Usar o .NET 10 com C# 14. O SDK fica fixado no `global.json` com `rollForward: latestFeature`: aceita qualquer SDK 10.x mais novo, mas nunca pula para o 11. As configurações comuns (TargetFramework, Nullable, TreatWarningsAsErrors) ficam no `Directory.Build.props` e as versões de pacotes no `Directory.Packages.props`.

## Consequências

- Patches de segurança garantidos durante toda a vida do MVP e do piloto.
- Os pacotes usam a linha 10 (EF Core 10, ASP.NET Core 10). Pacotes de terceiros que já puxam dependências da linha 11 ficam na versão alinhada ao .NET 10.
- A migração para a próxima LTS (.NET 12) vira uma decisão planejada, em uma ADR própria, e não uma surpresa.
