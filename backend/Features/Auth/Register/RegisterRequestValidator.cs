using FluentValidation;

namespace backend.Features.Auth.Register;

public class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        // Identity checks the password policy when it creates the user.
        RuleFor(request => request.Password).NotEmpty();
    }
}
