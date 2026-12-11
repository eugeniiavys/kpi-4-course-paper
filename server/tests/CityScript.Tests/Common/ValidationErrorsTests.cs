using CityScript.Api.Common.Validation;
using FluentValidation;

namespace CityScript.Tests.Common;

/// <summary>Тести мапінгу помилок FluentValidation у формат <c>{field, code, message}</c>.</summary>
public sealed class ValidationErrorsTests
{
    private sealed record Sample(string Email, int? BudgetPerPerson);

    private sealed class SampleValidator : AbstractValidator<Sample>
    {
        public SampleValidator()
        {
            RuleFor(x => x.Email).NotEmpty().WithMessage("Вкажіть email");
            RuleFor(x => x.BudgetPerPerson).InclusiveBetween(0, 20_000)
                .WithErrorCode("out_of_range").WithMessage("Бюджет має бути від 0 до 20 000 грн");
        }
    }

    [Fact]
    public void MapsFieldToCamelCase_AndCodeToSnakeCase()
    {
        var result = new SampleValidator().Validate(new Sample("", 30_000));

        var errors = ValidationErrors.ToFieldErrors(result);

        Assert.Contains(errors, e => e is { Field: "email", Code: "not_empty", Message: "Вкажіть email" });
        Assert.Contains(errors, e => e is { Field: "budgetPerPerson", Code: "out_of_range" });
    }
}
