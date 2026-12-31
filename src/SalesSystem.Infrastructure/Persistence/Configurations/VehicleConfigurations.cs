using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SalesSystem.Domain.Entities.Vehicles;

namespace SalesSystem.Infrastructure.Persistence.Configurations;

public sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public void Configure(EntityTypeBuilder<Vehicle> builder)
    {
        builder.ToTable("Vehicles");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.PlateNumber).HasMaxLength(32).IsRequired();
        builder.HasIndex(x => x.PlateNumber).IsUnique();

        builder.Property(x => x.Make).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Model).HasMaxLength(64).IsRequired();
        builder.Property(x => x.PurchaseCost).HasPrecision(18, 4);
        builder.Property(x => x.CurrentOdometerReading).HasPrecision(18, 2);
        builder.Property(x => x.WeeklyCustodyTarget).HasPrecision(18, 4);
        builder.Property(x => x.ChassisNumber).HasMaxLength(64);
        builder.Property(x => x.EngineNumber).HasMaxLength(64);
        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.Property(x => x.CreatedBy).HasMaxLength(120).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(120);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.CurrentAssignment)
            .WithMany()
            .HasForeignKey(x => x.CurrentAssignmentId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(x => x.Status);
    }
}

public sealed class VehicleAssignmentConfiguration : IEntityTypeConfiguration<VehicleAssignment>
{
    public void Configure(EntityTypeBuilder<VehicleAssignment> builder)
    {
        builder.ToTable("VehicleAssignments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.OdometerAtHandover).HasPrecision(18, 2);
        builder.Property(x => x.OdometerAtReturn).HasPrecision(18, 2);
        builder.Property(x => x.VehicleConditionAtHandover).HasMaxLength(500);
        builder.Property(x => x.VehicleConditionAtReturn).HasMaxLength(500);
        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.Property(x => x.CreatedBy).HasMaxLength(120).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(120);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Vehicle)
            .WithMany(v => v.Assignments)
            .HasForeignKey(x => x.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SalesRepresentative)
            .WithMany()
            .HasForeignKey(x => x.SalesRepresentativeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        // Enforce maximum 1 active assignment per vehicle at the database level
        builder.HasIndex(x => x.VehicleId)
            .IsUnique()
            .HasFilter("[IsActive] = 1");

        builder.HasIndex(x => new { x.VehicleId, x.AssignmentStartDate });
    }
}

public sealed class VehicleExpenseConfiguration : IEntityTypeConfiguration<VehicleExpense>
{
    public void Configure(EntityTypeBuilder<VehicleExpense> builder)
    {
        builder.ToTable("VehicleExpenses");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ExpenseNumber).HasMaxLength(32).IsRequired();
        builder.HasIndex(x => x.ExpenseNumber).IsUnique();

        builder.Property(x => x.Amount).HasPrecision(18, 4);
        builder.Property(x => x.OdometerReading).HasPrecision(18, 2);
        builder.Property(x => x.FuelLiters).HasPrecision(18, 2);
        builder.Property(x => x.PricePerLiter).HasPrecision(18, 4);

        builder.Property(x => x.SupplierName).HasMaxLength(150);
        builder.Property(x => x.ReceiptNumber).HasMaxLength(80);
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.ApprovedBy).HasMaxLength(120);
        builder.Property(x => x.CancelledBy).HasMaxLength(120);
        builder.Property(x => x.CancellationReason).HasMaxLength(500);

        builder.Property(x => x.CreatedBy).HasMaxLength(120).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(120);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Vehicle)
            .WithMany(v => v.Expenses)
            .HasForeignKey(x => x.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.WeeklyCustody)
            .WithMany(c => c.Expenses)
            .HasForeignKey(x => x.WeeklyCustodyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.VehicleAssignment)
            .WithMany()
            .HasForeignKey(x => x.VehicleAssignmentId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(x => x.VehicleAssignmentId);
        builder.HasIndex(x => new { x.VehicleId, x.ExpenseDate });
        builder.HasIndex(x => x.Status);
    }
}

public sealed class VehicleWeeklyCustodyConfiguration : IEntityTypeConfiguration<VehicleWeeklyCustody>
{
    public void Configure(EntityTypeBuilder<VehicleWeeklyCustody> builder)
    {
        builder.ToTable("VehicleWeeklyCustodies");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.CarriedForwardFromPreviousWeek).HasPrecision(18, 4);
        builder.Property(x => x.DisbursedAmount).HasPrecision(18, 4);
        builder.Property(x => x.TotalAvailableFunds).HasPrecision(18, 4);
        builder.Property(x => x.TotalApprovedExpenses).HasPrecision(18, 4);
        builder.Property(x => x.BalanceDifference).HasPrecision(18, 4);
        builder.Property(x => x.CustodySupplementAmount).HasPrecision(18, 4);
        builder.Property(x => x.ReturnedAmount).HasPrecision(18, 4);
        builder.Property(x => x.CarriedForwardToNextWeekAmount).HasPrecision(18, 4);

        builder.Property(x => x.DisbursedBy).HasMaxLength(120).IsRequired();
        builder.Property(x => x.SettledBy).HasMaxLength(120);
        builder.Property(x => x.CancelledBy).HasMaxLength(120);
        builder.Property(x => x.CancellationReason).HasMaxLength(500);
        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.Property(x => x.CreatedBy).HasMaxLength(120).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(120);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Vehicle)
            .WithMany(v => v.WeeklyCustodies)
            .HasForeignKey(x => x.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CarriedForwardFromCustody)
            .WithMany()
            .HasForeignKey(x => x.CarriedForwardFromCustodyId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(x => x.InitialAssignment)
            .WithMany()
            .HasForeignKey(x => x.InitialAssignmentId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(x => x.InitialAssignmentId);

        builder.HasIndex(x => new { x.VehicleId, x.WeekStartDate });

        // Enforce at most 1 Active/Unsettled custody per vehicle and per responsible person
        builder.HasIndex(x => x.VehicleId)
            .HasDatabaseName("UX_VehicleWeeklyCustodies_ActiveVehicle")
            .IsUnique()
            .HasFilter("[Status] = 1");

        builder.HasIndex(x => new { x.ResponsiblePersonType, x.ResponsiblePersonId })
            .HasDatabaseName("UX_VehicleWeeklyCustodies_ActivePerson")
            .IsUnique()
            .HasFilter("[Status] = 1");

        // Enforce one-time carry-forward consumption per source custody
        builder.HasIndex(x => x.CarriedForwardFromCustodyId)
            .HasDatabaseName("UX_VehicleWeeklyCustodies_CarriedForwardFromCustodyId")
            .IsUnique()
            .HasFilter("[CarriedForwardFromCustodyId] IS NOT NULL AND [Status] <> 3");

        builder.HasIndex(x => new { x.VehicleId, x.Status });
    }
}

public sealed class VehicleOdometerLogConfiguration : IEntityTypeConfiguration<VehicleOdometerLog>
{
    public void Configure(EntityTypeBuilder<VehicleOdometerLog> builder)
    {
        builder.ToTable("VehicleOdometerLogs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Reading).HasPrecision(18, 2);
        builder.Property(x => x.ReferenceType).HasMaxLength(64);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.CorrectionReason).HasMaxLength(500);
        builder.Property(x => x.CorrectedBy).HasMaxLength(120);

        builder.Property(x => x.CreatedBy).HasMaxLength(120).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(120);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Vehicle)
            .WithMany(v => v.OdometerLogs)
            .HasForeignKey(x => x.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.VehicleId, x.ReadingDate });
    }
}

public sealed class VehicleCustodyHandoverConfiguration : IEntityTypeConfiguration<VehicleCustodyHandover>
{
    public void Configure(EntityTypeBuilder<VehicleCustodyHandover> builder)
    {
        builder.ToTable("VehicleCustodyHandovers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.BalanceAtHandover).HasPrecision(18, 4);
        builder.Property(x => x.HandedOverBy).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.Property(x => x.CreatedBy).HasMaxLength(120).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(120);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Custody)
            .WithMany(c => c.Handovers)
            .HasForeignKey(x => x.CustodyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Vehicle)
            .WithMany()
            .HasForeignKey(x => x.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.CustodyId, x.HandedOverAtUtc });
        builder.HasIndex(x => new { x.VehicleId, x.HandedOverAtUtc });
    }
}
