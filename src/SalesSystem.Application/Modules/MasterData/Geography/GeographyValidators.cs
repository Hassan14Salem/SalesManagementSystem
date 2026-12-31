using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Geography;

public sealed class CountryFilterValidator : PagedRequestValidator<CountryFilterRequest> { }

public sealed class CreateCountryValidator : AbstractValidator<CreateCountryRequest>
{
    public CreateCountryValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
    }
}

public sealed class UpdateCountryValidator : AbstractValidator<UpdateCountryRequest>
{
    public UpdateCountryValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class CityFilterValidator : PagedRequestValidator<CityFilterRequest> { }

public sealed class CreateCityValidator : AbstractValidator<CreateCityRequest>
{
    public CreateCityValidator()
    {
        RuleFor(x => x.CountryId).GreaterThan(0);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
    }
}

public sealed class UpdateCityValidator : AbstractValidator<UpdateCityRequest>
{
    public UpdateCityValidator()
    {
        RuleFor(x => x.CountryId).GreaterThan(0);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class AreaFilterValidator : PagedRequestValidator<AreaFilterRequest> { }

public sealed class CreateAreaValidator : AbstractValidator<CreateAreaRequest>
{
    public CreateAreaValidator()
    {
        RuleFor(x => x.CityId).GreaterThan(0);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
    }
}

public sealed class UpdateAreaValidator : AbstractValidator<UpdateAreaRequest>
{
    public UpdateAreaValidator()
    {
        RuleFor(x => x.CityId).GreaterThan(0);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}
