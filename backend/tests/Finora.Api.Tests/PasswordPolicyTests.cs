using Finora.Api.Http;

namespace Finora.Api.Tests;

/// <summary>BR-016-01 (revised): composition rules. Passwords below are SIMULATED.</summary>
public class PasswordPolicyTests
{
    [Theory]
    [Trait("AC", "AC-016-13")]
    [InlineData("Orcamento-Mensal-2026!", null)]
    [InlineData("Curta-1a", "A senha deve ter entre 12 e 128 caracteres.")]
    [InlineData("sem-maiuscula-2026", "Inclua pelo menos uma letra maiúscula.")]
    [InlineData("SEM-MINUSCULA-2026", "Inclua pelo menos uma letra minúscula.")]
    [InlineData("Sem-Numero-Algum", "Inclua pelo menos um número.")]
    [InlineData("SemSimbolo2026abc", "Inclua pelo menos um símbolo (por exemplo ! @ # $ %).")]
    [InlineData("Com espaco 2026 abc", "Inclua pelo menos um símbolo (por exemplo ! @ # $ %).")] // a space is not a symbol
    [InlineData("Password@1234", "Senha muito comum ou baseada no e-mail.")]
    [InlineData("Ana.Pereira#2026", "Senha muito comum ou baseada no e-mail.")]
    public void Validates_each_requirement(string password, string? expected)
    {
        var errors = PasswordPolicy.Validate(password, "ana.pereira@example.test");
        if (expected is null)
        {
            Assert.Empty(errors);
        }
        else
        {
            Assert.Equal([expected], errors);
        }
    }
}
