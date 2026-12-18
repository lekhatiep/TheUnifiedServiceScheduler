using Microsoft.EntityFrameworkCore;

namespace Scheduler.Api.Data;

public class SchedulerDbContext : DbContext
{
    private const int NameMaxLength = 200;
    private const int PhoneMaxLength = 20;
    private const int LicensePlateMaxLength = 20;
    private const int StatusMaxLength = 20;

    public SchedulerDbContext(DbContextOptions<SchedulerDbContext> options)
        : base(options)
    {
    }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<Dealership> Dealerships => Set<Dealership>();
    public DbSet<ServiceType> ServiceTypes => Set<ServiceType>();
    public DbSet<Technician> Technicians => Set<Technician>();
    public DbSet<TechnicianServiceType> TechnicianServiceTypes => Set<TechnicianServiceType>();
    public DbSet<ServiceBay> ServiceBays => Set<ServiceBay>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Required for exclusion constraints that combine "=" on integers with "&&" on time ranges
        modelBuilder.HasPostgresExtension("btree_gist");

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.Property(c => c.Name).HasMaxLength(NameMaxLength);
            entity.Property(c => c.Phone).HasMaxLength(PhoneMaxLength);
            entity.Property(c => c.Address).HasMaxLength(NameMaxLength);
        });

        modelBuilder.Entity<Vehicle>(entity =>
        {
            entity.Property(v => v.BrandModel).HasMaxLength(NameMaxLength);
            entity.Property(v => v.LicensePlate).HasMaxLength(LicensePlateMaxLength);
            entity.HasIndex(v => v.LicensePlate).IsUnique();
            entity.HasOne<Customer>().WithMany().HasForeignKey(v => v.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Dealership>(entity =>
        {
            entity.Property(d => d.Name).HasMaxLength(NameMaxLength);
        });

        modelBuilder.Entity<ServiceType>(entity =>
        {
            entity.Property(s => s.Name).HasMaxLength(NameMaxLength);
            // Duration is a multiple of 30 minutes to match the start time slots
            entity.ToTable(table => table.HasCheckConstraint(
                "ck_service_types_duration_minutes",
                "duration_minutes > 0 AND duration_minutes % 30 = 0"));
        });

        modelBuilder.Entity<Technician>(entity =>
        {
            entity.Property(t => t.Name).HasMaxLength(NameMaxLength);
            entity.HasOne<Dealership>().WithMany().HasForeignKey(t => t.DealershipId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TechnicianServiceType>(entity =>
        {
            entity.HasKey(ts => new { ts.TechnicianId, ts.ServiceTypeId });
            entity.HasOne<Technician>().WithMany().HasForeignKey(ts => ts.TechnicianId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ServiceType>().WithMany().HasForeignKey(ts => ts.ServiceTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ServiceBay>(entity =>
        {
            entity.Property(b => b.Name).HasMaxLength(NameMaxLength);
            entity.HasOne<Dealership>().WithMany().HasForeignKey(b => b.DealershipId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Appointment>(entity =>
        {
            entity.Property(a => a.Status).HasMaxLength(StatusMaxLength);
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("ck_appointments_time_range", "end_time > start_time");
                table.HasCheckConstraint("ck_appointments_status", "status IN ('confirmed')");
            });

            entity.HasOne<Customer>().WithMany().HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Vehicle>().WithMany().HasForeignKey(a => a.VehicleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ServiceType>().WithMany().HasForeignKey(a => a.ServiceTypeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Dealership>().WithMany().HasForeignKey(a => a.DealershipId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Technician>().WithMany().HasForeignKey(a => a.TechnicianId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ServiceBay>().WithMany().HasForeignKey(a => a.ServiceBayId).OnDelete(DeleteBehavior.Restrict);

            // Supports loading one dealership's appointments for one day when booking
            entity.HasIndex(a => new { a.DealershipId, a.StartTime });

            // Exclusion constraints for technician, bay and vehicle are added with SQL in the migration,
            // because EF Core cannot model this kind of constraint
        });

        SeedData.Apply(modelBuilder);
    }
}
