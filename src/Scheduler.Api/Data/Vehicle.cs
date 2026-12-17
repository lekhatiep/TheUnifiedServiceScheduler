namespace Scheduler.Api.Data;

public class Vehicle
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public required string BrandModel { get; set; }
    public required string LicensePlate { get; set; }
}
