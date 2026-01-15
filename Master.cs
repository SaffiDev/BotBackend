namespace BotBackend;

public record Master
{
    public int Id { get; set; }
    public string Name { get; init; } = string.Empty;
    public string Specialization { get; init; } = string.Empty;
    public int Experience { get; set; }
    public string? Status { get; set; } = "Работает";
    public bool IsAvailable { get; set; } = true;
    
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public DayOfWeek[] WorkingDays { get; init; } = Array.Empty<DayOfWeek>();
}