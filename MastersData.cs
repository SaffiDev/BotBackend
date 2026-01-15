namespace BotBackend;

public static class MastersData
{
    public static readonly Master[] Masters = new[]
    {
        new Master { Name = "Елена", Specialization = "Топ мастер",Experience = 13,WorkingDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday] },
        new Master { Name = "Юлия", Specialization = "Маникюр", Experience = 13, WorkingDays = [DayOfWeek.Saturday, DayOfWeek.Sunday] }, 
        new Master { Name = "Наталья", Specialization = "Колорист",Experience = 13, WorkingDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday] }
    };
}