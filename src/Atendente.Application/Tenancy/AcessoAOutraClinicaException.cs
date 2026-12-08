namespace Atendente.Application.Tenancy;

/// <summary>
/// Tentativa de gravar, alterar ou excluir dado de uma clínica diferente da clínica do escopo.
/// Como a <see cref="TenantNaoDefinidoException"/>, é sempre erro de programação e nunca deve ser engolida.
/// </summary>
public sealed class AcessoAOutraClinicaException(string message) : InvalidOperationException(message);
