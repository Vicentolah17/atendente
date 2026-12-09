using Atendente.Application.Ia;

namespace Atendente.Application.Agente;

/// <summary>O resultado de um atendimento: o texto para o paciente e quanto custou chegar nele.</summary>
/// <param name="Texto">A resposta final da IA. Pode vir vazio, por exemplo numa recusa.</param>
/// <param name="MotivoParada">Por que a última rodada parou. Fim é o caso normal.</param>
/// <param name="Uso">Tokens somados de todas as rodadas.</param>
/// <param name="Rodadas">Quantas chamadas à IA foram feitas.</param>
/// <param name="Modelo">O modelo que respondeu.</param>
public sealed record RespostaDoAgente(string Texto, MotivoParada MotivoParada, UsoDeTokens Uso, int Rodadas, string Modelo);
