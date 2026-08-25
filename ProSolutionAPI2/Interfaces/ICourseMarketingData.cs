using ProSolutionAPI2.Models;

namespace ProSolutionAPI2.Interfaces
{
    public interface ICourseMarketingData
    {
        List<CourseMarketingDataModel>? CourseMarketingRecords { get; }
        CourseMarketingDataModel? CourseMarketingRecord { get; }

        Task<List<CourseMarketingDataModel>?> GetAllAsync(string? academicYearID);
        Task <CourseMarketingDataModel>? GetAsync(string? academicYearID, int? recordID);
        Task<List<SchemaModel>?> GetSchema();
    }
}
