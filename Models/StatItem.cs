namespace WorkWiseAI.Models
{
    public class StatItem
    {
        public int CategoryId { get; set; }
        public string CategoryName { get; set; } = null!;
        public int ProfessionId { get; set; }
        public string ProfessionName { get; set; } = null!;
        public int Count { get; set; }
    }
}