using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Atendente.Api.Filters;

/// <summary>
/// Nas rotas de cadastro, a validação que só o domínio sabe fazer (fuso horário, telefone, link)
/// lança ArgumentException. Aqui ela vira 400 com o campo, no mesmo formato da validação do ASP.NET Core.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ErrosDeValidacaoDoDominioAttribute : Attribute, IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not ArgumentException erro)
        {
            return;
        }

        var campo = erro.ParamName ?? string.Empty;
        var detalhes = new ValidationProblemDetails(new Dictionary<string, string[]> { [campo] = [MensagemSemParametro(erro)] })
        {
            Status = StatusCodes.Status400BadRequest,
        };

        context.Result = new BadRequestObjectResult(detalhes);
        context.ExceptionHandled = true;
    }

    // O .NET acrescenta " (Parameter 'campo')" à mensagem; o campo já vai como chave.
    private static string MensagemSemParametro(ArgumentException erro)
    {
        var mensagem = erro.Message;
        if (erro.ParamName is { } campo && mensagem.EndsWith($"'{campo}')", StringComparison.Ordinal))
        {
            var inicio = mensagem.LastIndexOf(" (", StringComparison.Ordinal);
            if (inicio > 0)
            {
                return mensagem[..inicio];
            }
        }

        return mensagem;
    }
}
