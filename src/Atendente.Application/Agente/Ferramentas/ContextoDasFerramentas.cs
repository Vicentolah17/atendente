using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>
/// O atendimento em andamento: a clínica do escopo, o paciente e a conversa, já carregados.
/// As ferramentas alteram essas entidades; quem chamou o loop grava tudo junto no fim.
/// </summary>
public sealed record ContextoDasFerramentas(Clinica Clinica, Paciente Paciente, Conversa Conversa, DateTimeOffset Agora);
