namespace WorkWiseAI.Models;

public class Vacancy
{
    public int Id { get; set; }
    public string? Title { get; set; }
    public string? CleanText { get; set; }
    public string? PhoneNumber { get; set; }
    public int? SalaryPerHour { get; set; }
    public string? Currency { get; set; }
    public string? Schedule { get; set; }
    public string? HebrewLevel { get; set; }
    public string? ContactName { get; set; }
    public string? PostUrl { get; set; }
    public DateTime? CreatedAt { get; set; }
    public int? CityId { get; set; }
    public string? City { get; set; }
    public string? CityName { get; set; } // Подтянем через JOIN
}