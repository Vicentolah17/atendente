namespace Atendente.Application.Agente;

/// <summary>
/// Lê os prompts versionados em /prompts, que entram no assembly como recursos embutidos.
/// </summary>
internal static class ModelosDePrompt
{
    public const string Base = "base.md";
    public const string Exemplos = "exemplos.md";
    public const string Resumo = "resumo.md";

    public static string Ler(string arquivo)
    {
        var recurso = $"Atendente.Prompts.{arquivo}";
        using var stream = typeof(ModelosDePrompt).Assembly.GetManifestResourceStream(recurso)
            ?? throw new InvalidOperationException($"O prompt {arquivo} não está no assembly (recurso {recurso}).");
        using var leitor = new StreamReader(stream);

        // Arquivos editados no Windows chegam com \r\n: o prompt sai igual em qualquer máquina.
        return leitor.ReadToEnd().ReplaceLineEndings("\n").Trim();
    }
}
