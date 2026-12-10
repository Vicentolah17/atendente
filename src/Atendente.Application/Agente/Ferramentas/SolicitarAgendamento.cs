using System.Globalization;
using System.Text.Json;
using Atendente.Application.Agenda;
using Atendente.Application.Ia;
using Atendente.Application.Persistencia;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>
/// Registra o pedido de agendamento do paciente na agenda que a clínica escolheu. Confere antes se
/// o dia e o período fazem sentido: nada no passado, nem num horário em que a clínica está fechada.
/// </summary>
public sealed class SolicitarAgendamento(IAppDbContext banco, SeletorDeAgenda agendas) : IFerramentaDoAgente
{
    public const string Nome = "solicitar_agendamento";

    /// <summary>Até quando o paciente pode pedir: mais que isso, a recepção não tem como planejar.</summary>
    public const int DiasDeAntecedenciaMaxima = 180;

    private static readonly Dictionary<string, PeriodoDoDia> Periodos = new()
    {
        ["manha"] = PeriodoDoDia.Manha,
        ["tarde"] = PeriodoDoDia.Tarde,
        ["noite"] = PeriodoDoDia.Noite,
    };

    public FerramentaLlm Definicao { get; } = new(
        Nome,
        "Registra o pedido de agendamento do paciente para a equipe da clínica confirmar. Não marca horário: " +
        "use quando o paciente quiser agendar e você souber o procedimento; pergunte antes o dia e o período de " +
        "preferência. Se o paciente mudar a preferência do mesmo procedimento, chame de novo: o pedido é atualizado.",
        JsonDasFerramentas.Esquema(new
        {
            type = "object",
            properties = new
            {
                procedimento = new
                {
                    type = "string",
                    description = "O procedimento, com o nome que buscar_procedimentos devolveu. Se não estiver cadastrado, como o paciente disse.",
                },
                data_preferida = new
                {
                    type = "string",
                    description = "O dia que o paciente prefere, no formato AAAA-MM-DD. Deixe de fora se ele aceitar qualquer dia.",
                },
                periodo = new
                {
                    type = "string",
                    @enum = new[] { "manha", "tarde", "noite" },
                    description = "manha: até 12h. tarde: das 12h às 18h. noite: depois das 18h. Deixe de fora se for qualquer período.",
                },
                observacao = new
                {
                    type = "string",
                    description = "Algo que a recepção precisa saber para marcar, como \"só pode depois das 17h\". Sem dados de saúde.",
                },
            },
            required = new[] { "procedimento" },
        }));

    public async Task<string> ExecutarAsync(JsonElement entrada, ContextoDasFerramentas contexto, CancellationToken cancellationToken)
    {
        var procedimento = JsonDasFerramentas.TextoOpcional(entrada, "procedimento")
            ?? throw new EntradaInvalidaException("Informe o procedimento.");
        if (procedimento.Length > SolicitacaoAgendamento.TamanhoMaximoProcedimento)
        {
            throw new EntradaInvalidaException($"O procedimento deve ter até {SolicitacaoAgendamento.TamanhoMaximoProcedimento} caracteres.");
        }

        var observacao = JsonDasFerramentas.TextoOpcional(entrada, "observacao");
        if (observacao?.Length > SolicitacaoAgendamento.TamanhoMaximoObservacao)
        {
            throw new EntradaInvalidaException($"A observacao deve ter até {SolicitacaoAgendamento.TamanhoMaximoObservacao} caracteres.");
        }

        var hoje = DateOnly.FromDateTime(contexto.Clinica.HorarioLocal(contexto.Agora).DateTime);
        var data = LerData(JsonDasFerramentas.TextoOpcional(entrada, "data_preferida"), hoje);
        var periodo = LerPeriodo(JsonDasFerramentas.TextoOpcional(entrada, "periodo"));
        await ConferirHorarioDaClinicaAsync(data, periodo, cancellationToken);

        var pedido = new PedidoDeAgendamento(
            contexto.Clinica, contexto.Paciente, contexto.Conversa, procedimento, data, periodo, observacao, contexto.Agora);
        var resultado = await agendas.Para(contexto.Clinica).SolicitarAsync(pedido, cancellationToken);

        return JsonDasFerramentas.Escrever(new
        {
            Situacao = resultado.Situacao switch
            {
                SituacaoDoPedido.Registrado => "registrado",
                SituacaoDoPedido.Atualizado => "preferencia_atualizada",
                _ => "ja_estava_registrado",
            },
            Procedimento = procedimento,
            DataPreferida = data is { } dia ? Calendario.Data(dia) : "qualquer dia",
            Periodo = periodo is { } parte ? NomeDoPeriodo(parte) : "qualquer período",
            ProximoPasso = resultado.ProximoPasso,
        });
    }

    private static DateOnly? LerData(string? texto, DateOnly hoje)
    {
        if (texto is null)
        {
            return null;
        }

        if (!DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
        {
            throw new EntradaInvalidaException("A data_preferida deve estar no formato AAAA-MM-DD.");
        }

        if (data < hoje)
        {
            throw new EntradaInvalidaException(
                $"A data {Calendario.Data(data)} já passou: hoje é {Calendario.Data(hoje)}. Confirme o dia com o paciente.");
        }

        if (data > hoje.AddDays(DiasDeAntecedenciaMaxima))
        {
            throw new EntradaInvalidaException(
                $"A data {Calendario.Data(data)} está longe demais. Peça uma data nos próximos {DiasDeAntecedenciaMaxima} dias.");
        }

        return data;
    }

    private static PeriodoDoDia? LerPeriodo(string? texto)
    {
        if (texto is null)
        {
            return null;
        }

        return Periodos.TryGetValue(texto.ToLowerInvariant(), out var periodo)
            ? periodo
            : throw new EntradaInvalidaException("O periodo deve ser manha, tarde ou noite.");
    }

    /// <summary>
    /// Sem horários cadastrados, não há o que conferir: a recepção resolve. Com horários, o dia
    /// (ou, sem dia, a semana) precisa ter a clínica aberta no período pedido.
    /// </summary>
    private async Task ConferirHorarioDaClinicaAsync(DateOnly? data, PeriodoDoDia? periodo, CancellationToken cancellationToken)
    {
        if (data is null && periodo is null)
        {
            return;
        }

        // O filtro de clínica do DbContext garante que só vêm horários da clínica atual.
        var horarios = await banco.HorariosFuncionamento.AsNoTracking().ToListAsync(cancellationToken);
        if (horarios.Count == 0)
        {
            return;
        }

        var (inicio, fim) = periodo is { } pedido ? Faixa(pedido) : (TimeOnly.MinValue, TimeOnly.MaxValue);
        var aberta = horarios.Any(h =>
            (data is null || h.DiaDaSemana == data.Value.DayOfWeek) && h.Abertura < fim && h.Fechamento > inicio);
        if (aberta)
        {
            return;
        }

        var fechada = (data, periodo) switch
        {
            ({ } dia, { } parte) => $"A clínica não atende {Calendario.Data(dia)} {NoPeriodo(parte)}.",
            ({ } dia, null) => $"A clínica não abre {Calendario.Data(dia)}.",
            (null, { } parte) => $"A clínica não atende {NoPeriodo(parte)} em nenhum dia.",
            _ => string.Empty,
        };
        throw new EntradaInvalidaException(
            $"{fechada} Consulte consultar_horarios e ofereça ao paciente um dia e um período em que ela está aberta.");
    }

    private static string NoPeriodo(PeriodoDoDia periodo) => periodo switch
    {
        PeriodoDoDia.Manha => "de manhã",
        PeriodoDoDia.Tarde => "à tarde",
        _ => "à noite",
    };

    private static (TimeOnly Inicio, TimeOnly Fim) Faixa(PeriodoDoDia periodo) => periodo switch
    {
        PeriodoDoDia.Manha => (TimeOnly.MinValue, new TimeOnly(12, 0)),
        PeriodoDoDia.Tarde => (new TimeOnly(12, 0), new TimeOnly(18, 0)),
        _ => (new TimeOnly(18, 0), TimeOnly.MaxValue),
    };

    private static string NomeDoPeriodo(PeriodoDoDia periodo) => periodo switch
    {
        PeriodoDoDia.Manha => "manhã",
        PeriodoDoDia.Tarde => "tarde",
        _ => "noite",
    };
}
