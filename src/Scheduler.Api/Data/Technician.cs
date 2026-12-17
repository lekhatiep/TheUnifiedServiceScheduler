namespace Scheduler.Api.Data;

public class Technician
{
    public int Id { get; set; }
    public int DealershipId { get; set; }
    public required string Name { get; set; }
    public bool IsActive { get; set; }
}
