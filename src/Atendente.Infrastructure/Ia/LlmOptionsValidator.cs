using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Ia;

// O gerador de código do .NET escreve a validação dos atributos em tempo de compilação, sem reflection.
[OptionsValidator]
internal sealed partial class LlmOptionsValidator : IValidateOptions<LlmOptions>;
