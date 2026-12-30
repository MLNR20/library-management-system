using FluentValidation;
using LibraryManagementSystem.Server.Dtos.Auth;

namespace LibraryManagementSystem.Server.Validators
{
    public class RefreshRequestValidator : AbstractValidator<RefreshRequest>
    {
        public RefreshRequestValidator()
        {
            RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(200);
        }
    }

    public class TwoFactorSetupRequestValidator : AbstractValidator<TwoFactorSetupRequest>
    {
        public TwoFactorSetupRequestValidator() => RuleFor(x => x.Password).MaximumLength(128);
    }

    public class TwoFactorCodeRequestValidator : AbstractValidator<TwoFactorCodeRequest>
    {
        public TwoFactorCodeRequestValidator() => RuleFor(x => x.Code).NotEmpty().MaximumLength(20);
    }

    public class LoginRequestValidator : AbstractValidator<LoginRequest>
    {
        public LoginRequestValidator()
        {
            RuleFor(x => x.UserName)
                .NotEmpty()
                .MaximumLength(256);

            RuleFor(x => x.Password)
                .NotEmpty()
                .MaximumLength(128);

            RuleFor(x => x.Code).MaximumLength(20);
        }
    }
}
