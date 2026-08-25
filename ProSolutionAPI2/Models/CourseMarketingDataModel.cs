using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using static System.Net.Mime.MediaTypeNames;

namespace ProSolutionAPI2.Models
{
    public class CourseMarketingDataModel
    {
		[Key]
        public int CourseInformationID { get; set; }
        public string? AcademicYear { get; set; }
        public string? CourseInformationCode { get; set; }
		public string? CourseInformationTitle { get; set; }
        public int? CourseInformationSchoolID { get; set; }
        public string? CourseInformationSchoolCode { get; set; }
		public string? CourseInformationSchoolName { get; set; }
		public int? WebsiteAvailabilityCode { get; set; }
        public string? WebSiteAvailabilityName { get; set; }
        public int CourseID { get; set; }
		public int? CourseSchoolID { get; set; }
		public string? CourseSchoolCode { get; set; }
		public string? CourseSchoolName { get; set; }
		public string? CourseCode { get; set; }
        public string? CourseTitle { get; set; }
        public DateTime? CourseStartDate { get; set; }
        public DateTime? CourseEndDate { get; set; }
        public DateTime? CourseStartTime { get; set; }
        public DateTime? CourseEndTime { get; set; }
        public string? LearningAimCode { get; set; }
		public string? LearningAimTitle { get; set; }
		public string? LearningAimLevel { get; set; }
		public string? DayOfWeek { get; set; }

        [Display(Name = "Total Fees")]
        [Column(TypeName = "decimal(19,4)")]
        public decimal? TotalFees { get; set; }
		public string? CourseTitle2 { get; set; }
		public string? Level { get; set; }
		public string? TargetAudience { get; set; }
		public string? Duration { get; set; }
		public string? EntryRequirements { get; set; }
		public string? Content { get; set; }
		public string? TeachingAndLearning { get; set; }
		public string? Assessment { get; set; }
		public string? Progression { get; set; }
		public string? Other { get; set; }
		public string? CourseContact { get; set; }
		public string? CurriculumAreas { get; set; }
		public string? AttendanceTypes { get; set; }
		public string? Image { get; set; }
		public string? Event { get; set; }
		public string? TargetGroups { get; set; }
		public string? URL { get; set; }
    }
}
