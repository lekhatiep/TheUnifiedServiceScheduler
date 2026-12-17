using Microsoft.EntityFrameworkCore;

namespace Scheduler.Api.Data;

/// <summary>
/// Sample data loaded by the migration. Ids are fixed so tests and cURL examples can rely on them.
///
/// Dealership 1 (Downtown): 3 bays, 4 technicians (1 inactive), offers all 4 services.
/// Dealership 2 (Riverside): 1 bay, 2 technicians, offers only Oil Change and Periodic Maintenance.
/// Riverside is used to demo no availability (409) and service not offered (422).
/// </summary>
public static class SeedData
{
    public const int DowntownDealershipId = 1;
    public const int RiversideDealershipId = 2;

    public const int OilChangeId = 1;
    public const int PeriodicMaintenanceId = 2;
    public const int BrakeServiceId = 3;
    public const int EngineDiagnosticsId = 4;

    public static void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Dealership>().HasData(
            new Dealership { Id = DowntownDealershipId, Name = "Downtown Service Center" },
            new Dealership { Id = RiversideDealershipId, Name = "Riverside Service Center" });

        modelBuilder.Entity<ServiceType>().HasData(
            new ServiceType { Id = OilChangeId, Name = "Oil Change", DurationMinutes = 30 },
            new ServiceType { Id = PeriodicMaintenanceId, Name = "Periodic Maintenance", DurationMinutes = 60 },
            new ServiceType { Id = BrakeServiceId, Name = "Brake Service", DurationMinutes = 90 },
            new ServiceType { Id = EngineDiagnosticsId, Name = "Engine Diagnostics", DurationMinutes = 120 });

        modelBuilder.Entity<ServiceBay>().HasData(
            new ServiceBay { Id = 1, DealershipId = DowntownDealershipId, Name = "Downtown Bay A" },
            new ServiceBay { Id = 2, DealershipId = DowntownDealershipId, Name = "Downtown Bay B" },
            new ServiceBay { Id = 3, DealershipId = DowntownDealershipId, Name = "Downtown Bay C" },
            new ServiceBay { Id = 4, DealershipId = RiversideDealershipId, Name = "Riverside Bay A" });

        modelBuilder.Entity<Technician>().HasData(
            new Technician { Id = 1, DealershipId = DowntownDealershipId, Name = "Nguyen Van An", IsActive = true },
            new Technician { Id = 2, DealershipId = DowntownDealershipId, Name = "Tran Thi Binh", IsActive = true },
            new Technician { Id = 3, DealershipId = DowntownDealershipId, Name = "Le Van Chi", IsActive = true },
            new Technician { Id = 4, DealershipId = DowntownDealershipId, Name = "Pham Thi Dung", IsActive = false },
            new Technician { Id = 5, DealershipId = RiversideDealershipId, Name = "Hoang Van Em", IsActive = true },
            new Technician { Id = 6, DealershipId = RiversideDealershipId, Name = "Vo Thi Giang", IsActive = true });

        modelBuilder.Entity<TechnicianServiceType>().HasData(
            // An: basic services
            new TechnicianServiceType { TechnicianId = 1, ServiceTypeId = OilChangeId },
            new TechnicianServiceType { TechnicianId = 1, ServiceTypeId = PeriodicMaintenanceId },
            // Binh: basic services and brakes
            new TechnicianServiceType { TechnicianId = 2, ServiceTypeId = OilChangeId },
            new TechnicianServiceType { TechnicianId = 2, ServiceTypeId = PeriodicMaintenanceId },
            new TechnicianServiceType { TechnicianId = 2, ServiceTypeId = BrakeServiceId },
            // Chi: brakes and engine diagnostics
            new TechnicianServiceType { TechnicianId = 3, ServiceTypeId = BrakeServiceId },
            new TechnicianServiceType { TechnicianId = 3, ServiceTypeId = EngineDiagnosticsId },
            // Dung: qualified for everything but inactive, never selected
            new TechnicianServiceType { TechnicianId = 4, ServiceTypeId = OilChangeId },
            new TechnicianServiceType { TechnicianId = 4, ServiceTypeId = PeriodicMaintenanceId },
            new TechnicianServiceType { TechnicianId = 4, ServiceTypeId = BrakeServiceId },
            new TechnicianServiceType { TechnicianId = 4, ServiceTypeId = EngineDiagnosticsId },
            // Riverside: basic services only
            new TechnicianServiceType { TechnicianId = 5, ServiceTypeId = OilChangeId },
            new TechnicianServiceType { TechnicianId = 5, ServiceTypeId = PeriodicMaintenanceId },
            new TechnicianServiceType { TechnicianId = 6, ServiceTypeId = OilChangeId });

        modelBuilder.Entity<Customer>().HasData(
            new Customer { Id = 1, Name = "Dang Minh Khoa", Phone = "0901000001", Address = "12 Le Loi, District 1, HCMC" },
            new Customer { Id = 2, Name = "Bui Thu Lan", Phone = "0901000002", Address = "45 Nguyen Hue, District 1, HCMC" },
            new Customer { Id = 3, Name = "Do Quang Minh", Phone = "0901000003", Address = "78 Vo Van Tan, District 3, HCMC" });

        modelBuilder.Entity<Vehicle>().HasData(
            new Vehicle { Id = 1, CustomerId = 1, BrandModel = "Toyota Vios", LicensePlate = "51A-100.01" },
            new Vehicle { Id = 2, CustomerId = 1, BrandModel = "Honda CR-V", LicensePlate = "51A-100.02" },
            new Vehicle { Id = 3, CustomerId = 2, BrandModel = "Mazda 3", LicensePlate = "51A-100.03" },
            new Vehicle { Id = 4, CustomerId = 3, BrandModel = "Ford Ranger", LicensePlate = "51A-100.04" });
    }
}
