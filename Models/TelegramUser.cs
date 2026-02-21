using System;
using System.Collections.Generic;

namespace WorkWiseAI.Models
{
    public class TelegramUser
    {
        public long ChatId { get; set; }
        public string FirstName { get; set; } = null!;
        public string? LastName { get; set; }
        public string? Username { get; set; }
        public string Language { get; set; } = "ru";
        public bool HasPremiumAlerts { get; set; }
        public string RefCode { get; set; } = null!;
        public string? InvitedByRefCode { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime LastActiveAt { get; set; }
        public bool IsAlertsEnabled { get; set; }

        public List<int> SelectedCityIds { get; set; } = new();
        public List<int> SelectedCategoryIds { get; set; } = new();

        public int SearchDepthDays { get; set; } = 7;
    }
}