namespace BotBackend;

public record Booking
{
 public int Id { get; set; }
 public string? Username { get; set; }
 public long UserId { get; set; }
 public string? Firstname { get; set; }
 public DateTime CreateTime { get; set; } = DateTime.UtcNow;
 public string Text { get; set; } = string.Empty;
 public string Status { get; set; } = "new";  
 public string? Service { get; set; } 
  public string? Master { get; set; }
 public DateTime? TimeSlot { get; set; }
 public string? Phone { get; set; }
}