using FluentValidation;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Catalog;

public sealed class ProductCategoryFilterValidator : PagedRequestValidator<ProductCategoryFilterRequest> { }

public sealed class CreateProductCategoryValidator : AbstractValidator<CreateProductCategoryRequest>
{
    public CreateProductCategoryValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
    }
}

public sealed class UpdateProductCategoryValidator : AbstractValidator<UpdateProductCategoryRequest>
{
    public UpdateProductCategoryValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class UnitFilterValidator : PagedRequestValidator<UnitFilterRequest> { }

public sealed class CreateUnitValidator : AbstractValidator<CreateUnitRequest>
{
    public CreateUnitValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(100);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(100);
    }
}

public sealed class UpdateUnitValidator : AbstractValidator<UpdateUnitRequest>
{
    public UpdateUnitValidator()
    {
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(100);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(100);
        RuleFor(x => x.RowVersion).NotEmpty();
    }
}

public sealed class ProductFilterValidator : PagedRequestValidator<ProductFilterRequest> { }

public sealed class SaveProductUnitValidator : AbstractValidator<SaveProductUnitRequest>
{
    public SaveProductUnitValidator()
    {
        RuleFor(x => x.UnitId).GreaterThan(0);
        RuleFor(x => x.ConversionFactor)
            .GreaterThan(0)
            .WithMessage("ConversionFactor must be greater than 0.");
    }
}

public sealed class CreateProductValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(1000);
        RuleFor(x => x.CategoryId).GreaterThan(0);
        RuleFor(x => x.BaseUnitId).GreaterThan(0);
        RuleFor(x => x.DefaultSellingPrice).GreaterThanOrEqualTo(0);
        RuleForEach(x => x.AdditionalUnits).SetValidator(new SaveProductUnitValidator());
        RuleFor(x => x.AdditionalUnits)
            .Must((req, units) => units.All(u => u.UnitId != req.BaseUnitId))
            .WithMessage("Additional units cannot duplicate the product base unit.")
            .Must(units => units.Select(u => u.UnitId).Distinct().Count() == units.Count)
            .WithMessage("Duplicate unit entries are not allowed.");
    }
}

public sealed class UpdateProductValidator : AbstractValidator<UpdateProductRequest>
{
    public UpdateProductValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(1000);
        RuleFor(x => x.CategoryId).GreaterThan(0);
        RuleFor(x => x.BaseUnitId).GreaterThan(0);
        RuleFor(x => x.DefaultSellingPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.RowVersion).NotEmpty();
        RuleForEach(x => x.AdditionalUnits).SetValidator(new SaveProductUnitValidator());
        RuleFor(x => x.AdditionalUnits)
            .Must((req, units) => units.All(u => u.UnitId != req.BaseUnitId))
            .WithMessage("Additional units cannot duplicate the product base unit.")
            .Must(units => units.Select(u => u.UnitId).Distinct().Count() == units.Count)
            .WithMessage("Duplicate unit entries are not allowed.");
    }
}

public sealed class ProductBatchFilterValidator : PagedRequestValidator<ProductBatchFilterRequest> { }

public sealed class CreateProductBatchValidator : AbstractValidator<CreateProductBatchRequest>
{
    public CreateProductBatchValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.BatchNumber).NotEmpty().MaximumLength(80);
        RuleFor(x => x.ExpirationDate)
            .Must((req, exp) => !exp.HasValue || !req.ProductionDate.HasValue || exp.Value >= req.ProductionDate.Value)
            .WithMessage("Expiration date cannot be earlier than production date.");
    }
}

public sealed class UpdateProductBatchValidator : AbstractValidator<UpdateProductBatchRequest>
{
    public UpdateProductBatchValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.BatchNumber).NotEmpty().MaximumLength(80);
        RuleFor(x => x.RowVersion).NotEmpty();
        RuleFor(x => x.ExpirationDate)
            .Must((req, exp) => !exp.HasValue || !req.ProductionDate.HasValue || exp.Value >= req.ProductionDate.Value)
            .WithMessage("Expiration date cannot be earlier than production date.");
    }
}
