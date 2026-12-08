using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.WhatsApp;

// O gerador de código do .NET escreve a validação dos atributos em tempo de compilação, sem reflection.
[OptionsValidator]
internal sealed partial class WhatsAppOptionsValidator : IValidateOptions<WhatsAppOptions>;
