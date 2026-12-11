using FluentValidation;

namespace CityScript.Api.Common.Validation;

/// <summary>Спільні правила складності пароля — однакові для реєстрації й зміни пароля (NFR-06).</summary>
public static class PasswordRules
{
    /// <summary>8–128 символів, щонайменше одна літера й одна цифра.</summary>
    public static IRuleBuilderOptions<T, string?> StrongPassword<T>(this IRuleBuilder<T, string?> rule) => rule
        .NotEmpty().WithMessage("Вкажіть пароль")
        .MinimumLength(8).WithErrorCode("too_short").WithMessage("Пароль — щонайменше 8 символів")
        .MaximumLength(128).WithErrorCode("too_long").WithMessage("Пароль — не більше 128 символів")
        .Must(p => p is null || (p.Any(char.IsLetter) && p.Any(char.IsDigit)))
        .WithErrorCode("too_weak").WithMessage("Пароль має містити літеру й цифру");
}
