namespace Finora.Api.Http;

/// <summary>
/// BR-016-01 (revised): 12–128 characters with at least one uppercase letter, one lowercase letter, one digit and one
/// symbol; rejected when it is on the local common-password list or contains the e-mail's local part.
/// The frontend mirrors these rules (frontend/src/lib/password.ts) to show a live checklist.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 12;
    public const int MaxLength = 128;

    /// <summary>Small local deny-list; the production list (top 100k) is a documented follow-up (docs/execution-log.md).</summary>
    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456789012", "1234567890123", "password1234", "senha1234567", "qwertyuiopas", "aaaaaaaaaaaa",
        "111111111111", "000000000000", "abcdefghijkl", "iloveyou1234", "passwordpassword", "senhasenha12",
        "123123123123", "abc123abc123", "qwerty123456", "admin1234567", "welcome12345", "letmein12345",
        "brasil123456", "flamengo1234", "corinthians1", "palmeiras123", "mudar1234567", "trocar123456",
        "Password@1234", "Senha@123456", "Brasil@12345", "Qwerty@12345", "Admin@123456", "Mudar@123456",
    };

    /// <summary>Returns the unmet requirements (empty when the password is acceptable).</summary>
    public static IReadOnlyList<string> Validate(string password, string email)
    {
        var errors = new List<string>();
        if (password.Length is < MinLength or > MaxLength)
        {
            errors.Add($"A senha deve ter entre {MinLength} e {MaxLength} caracteres.");
        }

        if (!password.Any(char.IsUpper))
        {
            errors.Add("Inclua pelo menos uma letra maiúscula.");
        }

        if (!password.Any(char.IsLower))
        {
            errors.Add("Inclua pelo menos uma letra minúscula.");
        }

        if (!password.Any(char.IsDigit))
        {
            errors.Add("Inclua pelo menos um número.");
        }

        if (!password.Any(IsSymbol))
        {
            errors.Add("Inclua pelo menos um símbolo (por exemplo ! @ # $ %).");
        }

        var local = email.Split('@')[0];
        if (CommonPasswords.Contains(password) || (local.Length >= 3 && password.Contains(local, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add("Senha muito comum ou baseada no e-mail.");
        }

        return errors;
    }

    public static bool IsSymbol(char c) => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c);
}
