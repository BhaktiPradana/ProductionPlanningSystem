using System;
using System.Text.Json.Serialization;

namespace ProductionPlanningSystem.Models
{
    public class TargetApiData
    {
        public int ID { get; set; }
        public string? RUNDATE { get; set; }
        public DateTime? START { get; set; }
        public DateTime? END { get; set; }
        public string? LINE { get; set; }
        public string? CUSTOMER { get; set; }
        public string? PROJECTNO { get; set; }
        public string? WORKORDER { get; set; }
        public int? UPH { get; set; }
        public string? SIDE { get; set; }
        public int AGSOUTPUT { get; set; }
        public int? OUTPUT { get; set; }
    }
}
